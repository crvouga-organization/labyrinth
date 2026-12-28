using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Journey
{
    // Portable test fixture only. Clip a single bounded drive against surveyed
    // footprints and give Expedition the resulting bearings. No friction, torque,
    // capsule slopes, articulated lid or rigid-body impulse model. The Edit Mode
    // test must still complete the same journey with Unity Physics.
    internal sealed class SurveyContacts : IVoyageContacts
    {
        readonly Dictionary<(int, int), List<(Block, bool)>> solids = new Dictionary<(int, int), List<(Block, bool)>>();
        readonly Dictionary<Block, float> headers = new Dictionary<Block, float>();
        readonly HashSet<Block> shipBoards = new HashSet<Block>();
        readonly HashSet<Block> loftBoards = new HashSet<Block>();
        readonly List<InnLoft> galleries = new List<InnLoft>();
        readonly Dictionary<(int, int), List<(Block, bool)>> boards = new Dictionary<(int, int), List<(Block, bool)>>();
        readonly Guide[] guides = new Guide[(int)DoorId.Count];
        readonly float[] lift = new float[(int)DoorId.Count];
        readonly List<QuayFitting> quay = new List<QuayFitting>();
        QuayFitting tower;
        readonly Point[] at = new Point[(int)BodyId.Count];
        readonly float[] bottom = new float[(int)BodyId.Count];
        readonly DeferredSolids deferred = new DeferredSolids();
        readonly List<MillPart> machinery = new List<MillPart>();
        readonly List<BridgeTimber> timbers = new List<BridgeTimber>();
        BridgeRails rails;
        IIsland site;
        Wellhead? well;
        IslandRelief relief;
        FarmContacts fold;
        Harbor harbor;
        Works works;
        Point boat, chestHalf;
        BoatPose craft;
        readonly bool[] launch = new bool[3];

        readonly bool yielding;

        // A recorded walk must never need a ledge. A fight can meet one.
        public SurveyContacts(bool yielding = false) => this.yielding = yielding;

        public void Bind(IIsland island, MotionFrame start)
        {
            site = island;
            relief = IslandRelief.For(island);
            works = island.Works;
            chestHalf = Chest.WorldHalf(works);
            harbor = island.Port.Harbor;
            boat = start.Boat;
            craft = start.Launch;
            solids.Clear();
            deferred.Clear();
            Array.Clear(launch, 0, launch.Length);
            ShipContacts.BindLaunch(start, deferred, side => launch[side + 1] = true, portable: true);
            well = null;
            var head = new Wellhead(island);
            deferred.InstallWhenClear(start, frame => frame.Occupied(head, squarePad: true), () => well = head);
            rails = new BridgeRails(island.Port.Bridge);
            timbers.Clear();
            BridgeContacts.Bind(island, start, deferred, timbers.Add, portable: true);
            machinery.Clear();
            foreach (var part in MillShaft.Contacts(site))
                deferred.InstallWhenClear(start,
                    f => f.Occupied(part.Box.Center, part.Box.Half, part.Bottom, part.Box.Top, squarePad: true),
                    () => machinery.Add(part));
            fold = new FarmContacts(island, start, deferred, portable: true);
            var stand = TradeStand.Fit(site);
            if (stand.Installed(site))
            {
                var table = stand.Table;
                float baseY = stand.Floor(site, table.Center);
                float top = stand.Level(site) + TradeStand.Eave;
                void Install()
                {
                    var half = new Point(TradeStand.PostHalf, TradeStand.PostHalf);
                    for (int i = -1; i <= 1; i += 2) Add(new Block(stand.Post(i), half, top));
                    Add(new Block(table.Center, table.Half, baseY + table.Top));
                }
                if (stand.Exchange)
                    deferred.InstallWhenClear(start, f => f.Occupied(table.Center, table.Half, baseY - .5f, top, squarePad: true), Install);
                else Install();
            }
            boards.Clear();
            loftBoards.Clear();
            galleries.Clear();
            headers.Clear();
            shipBoards.Clear();
            ShipContacts.Bind(harbor, start, deferred, part =>
            {
                var block = new Block(harbor.Ship + part.Center, part.Half, Harbor.Deck + part.Top);
                Add(block);
                headers.Add(block, Harbor.Deck + part.Bottom);
                if (part.Kind == ShipLayout.Part.Deck || part.Kind == ShipLayout.Part.Sole)
                    shipBoards.Add(block);
            }, portable: true);
            var plots = new HashSet<Block>();
            foreach (var plot in site.Plots)
            {
                if (!plots.Add(plot.Walls)) continue;
                if (!Interior.Shell(site, plot, out var room)) { Add(plot.Walls); continue; }
                foreach (var part in room.Solids(plot.Walls))
                    Add(part);
                foreach (var (header, low) in room.Headers(plot.Walls.Top))
                {
                    Add(header);
                    headers.Add(header, low);
                }
                Add(room.Boards, boards);
                Add(room.Threshold, boards);
                if (room.Furnished) Add(room.Bedding, boards);
                if (room.Loft.Built)
                {
                    galleries.Add(room.Loft);
                    foreach (var plate in room.Loft.Boards()) loftBoards.Add(plate);
                    for (int i = 0; i < InnLoft.Steps; i++) loftBoards.Add(room.Loft.Step(i));
                }
            }
            foreach (var (wall, bottom) in site.WallContacts())
            {
                if (plots.Contains(wall)) continue;
                Add(wall);
                if (bottom.HasValue) headers.Add(wall, bottom.Value);
            }
            foreach (var tree in Bole.Of(site, start.Woods))
            {
                Add(new Block(tree.At, new Point(tree.Radius, tree.Radius), site.Sample(tree.At).Y + tree.Height), round: true);
            }
            foreach (var (wall, low) in Wharf.Parts(harbor))
            {
                Add(wall);
                headers.Add(wall, low);
            }
            quay.Clear();
            tower = default;
            QuayContacts.Bind(site, start, deferred, part =>
            {
                quay.Add(part);
                if (part.Winding) tower = part;
            }, flatEnds: true);
            Add(new Block(works.Chest, chestHalf, site.Sample(works.Chest).Y + Chest.Rim));
            for (int i = 0; i < guides.Length; i++)
            {
                guides[i] = start[(DoorId)i];
                lift[i] = guides[i].Lift;
            }
        }

        static int Tile(float n) => (int)MathF.Floor(n / 8);
        void Add(Block block, Dictionary<(int, int), List<(Block, bool)>> index = null, bool round = false)
        {
            index ??= solids;
            Point half = block.Half;
            if (index == boards) half += new Point(Interior.SupportTolerance, Interior.SupportTolerance);
            Point low = block.Center - half, high = block.Center + half;
            for (int z = Tile(low.Z); z <= Tile(high.Z); z++)
            for (int x = Tile(low.X); x <= Tile(high.X); x++)
            {
                if (!index.TryGetValue((x, z), out var list))
                    index.Add((x, z), list = new List<(Block, bool)>());
                list.Add((block, round));
            }
        }

        // Clip a swept footprint against the actual sill axes, including
        // transverse locks and approaches from either direction.
        static bool Hit(Point a, Point b, Point half)
        {
            Point mid = (a + b) * 0.5f, d = (b - a) * 0.5f;
            return MathF.Abs(mid.X) < half.X + MathF.Abs(d.X) &&
                   MathF.Abs(mid.Z) < half.Z + MathF.Abs(d.Z) &&
                   MathF.Abs(mid.Dot(d.Right)) <= half.X * MathF.Abs(d.Z) + half.Z * MathF.Abs(d.X);
        }

        static bool InDoor(Guide guide, Point a, Point b, float pad)
        {
            Portal p = guide.Opening;
            Point Local(Point q) => new Point((q - p.Center).Dot(p.Outward.Right), (q - p.Center).Dot(p.Outward));
            var half = new Point(p.HalfWidth - Mechanics.Jamb + pad, guide.Depth / 2 + pad);
            return Hit(Local(a), Local(b), half);
        }

        bool Blocked(Point a, Point b, float low, float high, float pad, bool cargo = false,
                     float? sightFrom = null, float? sightTo = null, BoatPose? boatFrom = null)
        {
            if (MathF.Max(a.Z, b.Z) > boat.Z - 8 && MathF.Min(a.Z, b.Z) < boat.Z + 8)
            {
                var source = boatFrom ?? craft;
                float y = sightFrom ?? low, yTo = sightTo ?? low;
                float height = sightFrom.HasValue ? 2 * pad : high - low;
                if (craft.Davits)
                {
                    for (var gear = Tender.Gear.Brow; gear <= Tender.Gear.SternYoke; ++gear)
                    {
                        if (gear == Tender.Gear.Brow && !sightFrom.HasValue) continue;
                        if ((gear == Tender.Gear.GateBoard || gear == Tender.Gear.UpperGate) && craft.Shut == 0 && !sightFrom.HasValue) continue;
                        var fit = craft.Fit(harbor,gear);
                        if (GearBlocks(fit,a,y,b,yTo,pad,height)) return true;
                    }
                    bool lowered = source.HeadY == Tender.Drop && craft.HeadY == Tender.Drop &&
                                   y >= source.Floor(a)-.06f;
                    if (TenderBlocks(source.Local(a),y-source.Sole,craft.Local(b),yTo-craft.Sole,pad,height,
                                     sightFrom.HasValue,lowered)) return true;
                }
                else if (LaunchBlocks(a-source.Center,y,b-boat,yTo,pad,height)) return true;
            }
            // A supported body may slide along the top face. Sight and
            // reach keep the exact endpoints, including a grazing hit.
            if (well is Wellhead head &&
                head.Blocks(a, sightFrom ?? low + .001f, b, sightTo ?? low + .001f, pad,
                            sightFrom.HasValue ? 2 * pad : high - low - .001f) &&
                (sightFrom.HasValue || !head.Egress(a, b, pad) ||
                 !head.Blocks(a, low + .001f, a, low + .001f, pad, high - low - .001f))) return true;
            if (fold.Blocks(a, sightFrom ?? low, b, sightTo ?? low, pad,
                            sightFrom.HasValue ? 2 * pad : high - low)) return true;
            for (int i = 0; i < guides.Length; i++)
            {
                float sill = guides[i].Opening.Base + lift[i];
                if (high > sill && low < sill + guides[i].Height && InDoor(guides[i], a, b, pad)) return true;
            }
            foreach (var part in quay)
                if (part.Blocks(a, sightFrom ?? low, b, sightTo ?? low, pad,
                                sightFrom.HasValue ? 2 * pad : high - low)) return true;
            var extra = new Point(pad, pad);
            for (int z = Tile(MathF.Min(a.Z, b.Z) - pad); z <= Tile(MathF.Max(a.Z, b.Z) + pad); z++)
            for (int x = Tile(MathF.Min(a.X, b.X) - pad); x <= Tile(MathF.Max(a.X, b.X) + pad); x++)
            {
                if (!solids.TryGetValue((x, z), out var list)) continue;
                foreach (var (s, round) in list)
                {
                    if (s.Top <= low || (cargo && s.Center.Equals(works.Chest))) continue;
                    // The walking projection uses the continuous pitch
                    // through the opening. Sight still meets each deck.
                    if (!sightFrom.HasValue && (shipBoards.Contains(s) || loftBoards.Contains(s))) continue;
                    Point start = a, end = b;
                    // For an inclined sight line, intersect only the part of
                    // the ray below the top. A rim is lower than the handle.
                    if (sightFrom.HasValue && MathF.Max(sightFrom.Value, sightTo.Value) > s.Top)
                    {
                        float t = (s.Top - sightFrom.Value) / (sightTo.Value - sightFrom.Value);
                        Point cut = a + (b - a) * t;
                        if (sightFrom.Value > s.Top) start = cut; else end = cut;
                    }
                    if (!Hit(start - s.Center, end - s.Center, s.Half + extra)) continue;
                    if (round)
                    {
                        // Unity fits a cylinder to each bole. The square
                        // indexes the tiles but its corners have no bark.
                        Point line = end - start;
                        float t = line.Squared == 0 ? 0 : Rules.Clamp((s.Center - start).Dot(line) / line.Squared, 0, 1);
                        if ((start + line * t).Distance(s.Center) >= s.Half.X + pad) continue;
                    }
                    if (headers.TryGetValue(s, out float underside))
                    {
                        if (high <= underside) continue;
                        if (sightFrom.HasValue && low + 2 * pad < underside)
                        {
                            float t = (underside - 2 * pad - sightFrom.Value) / (sightTo.Value - sightFrom.Value);
                            Point cut = a + (b - a) * t;
                            if (sightFrom.Value < sightTo.Value) start = cut; else end = cut;
                            if (!Hit(start - s.Center, end - s.Center, s.Half + extra)) continue;
                        }
                    }
                    return true;
                }
            }
            return false;
        }

        // Whoever comes off the top of a low wall onto the stair beside it ends
        // up half in the wall. The engine pushes them out the short way. Here
        // every step is refused from inside, so do the same, a little at a time.
        bool Free(Point at, float low, float high, float pad, out Point to)
        {
            Point clear = at;
            for (int z = Tile(at.Z - pad); z <= Tile(at.Z + pad); z++)
            for (int x = Tile(at.X - pad); x <= Tile(at.X + pad); x++)
            {
                if (!solids.TryGetValue((x, z), out var list)) continue;
                foreach (var (s, round) in list)
                {
                    if (s.Top <= low || loftBoards.Contains(s) ||
                        headers.TryGetValue(s, out float underside) && high <= underside) continue;
                    Point d = clear - s.Center;
                    if (round)
                    {
                        float overlap = s.Half.X + pad - d.Length;
                        if (overlap > 0 && overlap <= pad + .05f) clear += d.Unit * (overlap + .001f);
                        continue;
                    }
                    float dx = s.Half.X + pad - MathF.Abs(d.X), dz = s.Half.Z + pad - MathF.Abs(d.Z);
                    if (dx <= 0 || dz <= 0 || MathF.Min(dx, dz) > pad + .05f) continue;
                    clear += dx < dz ? new Point(d.X < 0 ? -dx - .001f : dx + .001f, 0) : new Point(0, d.Z < 0 ? -dz - .001f : dz + .001f);
                }
            }
            Point way = clear - at;
            to = way.Length > .05f ? at + way.Unit * .05f : clear;
            return way.Squared > 0 && !Blocked(clear, clear, low, high, pad);
        }

        bool HitsRail(Point a, float y, Point b, float to, float pad, float height)
        {
            if (!rails.Near(a, b, pad)) return false;
            foreach (var part in timbers)
                if (part.Blocks(a, y, b, to, pad, height)) return true;
            return false;
        }

        // The engine casts a sphere. The square expansion used for upright
        // movement also catches the air around a stone edge or a plank end.
        internal static bool SweepsSlab(HistoricalSlab slab, Point a, float ay, Point b, float by, float radius)
        {
            if (!slab.Blocks(a, ay - radius, b, by - radius, radius, 2 * radius)) return false;
            if (radius == 0 || slab.Watch != null) return true;

            Point p = a - slab.Center, q = b - slab.Center;
            var start = new Vector3(p.Dot(slab.Along), ay, p.Dot(slab.Along.Right));
            var delta = new Vector3(q.Dot(slab.Along), by, q.Dot(slab.Along.Right)) - start;
            var low = new Vector3(-slab.Half.X, slab.Bottom, -slab.Half.Z);
            var high = new Vector3(slab.Half.X, slab.Top, slab.Half.Z);

            // Crossing a face plane changes which coordinates contribute
            // to squared distance. Minimise each of at most seven quadratics.
            Span<float> cuts = stackalloc float[8];
            cuts[0] = 0;
            cuts[1] = 1;
            int count = 2;
            Split(cuts, ref count, start.X, delta.X, low.X, high.X);
            Split(cuts, ref count, start.Y, delta.Y, low.Y, high.Y);
            Split(cuts, ref count, start.Z, delta.Z, low.Z, high.Z);
            for (int i = 1; i < count; i++)
            {
                float left = cuts[i - 1], right = cuts[i];
                float t = (left + right) * .5f;
                var middle = start + delta * t;
                var offset = middle - Vector3.Clamp(middle, low, high);
                var rate = new Vector3(offset.X == 0 ? 0 : delta.X,
                                       offset.Y == 0 ? 0 : delta.Y,
                                       offset.Z == 0 ? 0 : delta.Z);
                float speed2 = rate.LengthSquared();
                if (speed2 > 0) t = Math.Clamp(t - Vector3.Dot(offset, rate) / speed2, left, right);
                var closest = start + delta * t;
                if (Vector3.DistanceSquared(closest, Vector3.Clamp(closest, low, high)) <= radius * radius)
                    return true;
            }
            return false;
        }

        static void Split(Span<float> cuts, ref int count, float at, float velocity, float low, float high)
        {
            if (velocity == 0) return;
            for (int side = 0; side < 2; side++)
            {
                float t = ((side == 0 ? low : high) - at) / velocity;
                if (t <= 0 || t >= 1) continue;
                int i = count;
                while (t < cuts[i - 1]) { cuts[i] = cuts[i - 1]; i--; }
                cuts[i] = t;
                count++;
            }
        }

        public bool Clear(Point a, float yA, Point b, float yB, float radius = 0)
        {
            if (MathF.Min(yA, yB) - radius < Harbor.Deck &&
                StairBlocks(a - harbor.Ship, yA, b - harbor.Ship, yB, radius)) return false;
            if (HitsRail(a, yA - radius, b, yB - radius, radius, 2 * radius)) return false;
            foreach (var part in machinery)
                if (part.Crosses(a, yA - radius, b, yB - radius, radius, 2 * radius)) return false;
            if (relief.TimberBlocks(a, yA - radius, b, yB - radius, radius, 2 * radius)) return false;
            for (int i = 0; i < relief.Masonry.Count; i++)
                if (SweepsSlab(relief.Masonry[i], a, yA, b, yB, radius)) return false;
            if (Blocked(a, b, MathF.Min(yA, yB) - radius, MathF.Max(yA, yB) + radius, radius,
                sightFrom: yA - radius, sightTo: yB - radius)) return false;
            int n = Math.Max(1, (int)MathF.Ceiling(a.Distance(b) * 2));
            if (n > 128) throw new InvalidDataException("Sight request exceeds local contact fixture");
            for (int j = 0; j <= n; j++)
            {
                float t = j / (float)n;
                Point p = a + (b - a) * t;
                if (relief.Obscures(p, yA + (yB - yA) * t, site.Sample(p).Y, radius)) return false;
            }
            return true;
        }

        // Clip sight in the inclined frame of the actual stair bearing.
        static bool StairBlocks(Point a, float ay, Point b, float by, float radius)
        {
            float t0 = 0, t1 = 1;
            bool Cut(float from, float to, float low, float high)
            {
                low -= radius; high += radius;
                if (from == to) return from >= low && from <= high;
                float min = (low - from) / (to - from), max = (high - from) / (to - from);
                t0 = MathF.Max(t0, MathF.Min(min, max));
                t1 = MathF.Min(t1, MathF.Max(min, max));
                return t0 <= t1;
            }
            if (!Cut(a.X, b.X, ShipLayout.Inner, ShipLayout.Outer)) return false;
            float run = ShipLayout.Run, drop = ShipLayout.Drop;
            float length = MathF.Sqrt(run * run + drop * drop);
            var dir = new Point(run, drop) * (1 / length);
            float toe = ShipLayout.Toe, sole = ShipLayout.Floor;
            Point p = new Point(a.Z - toe, ay - sole);
            Point q = new Point(b.Z - toe, by - sole);
            return Cut(p.Dot(dir), q.Dot(dir), 0, length) &&
                   Cut(p.Dot(dir.Right), q.Dot(dir.Right), 0, ShipLayout.DeckThickness);
        }

        static bool Inside(Point d, float halfX, float halfZ) =>
            MathF.Abs(d.X) <= halfX && MathF.Abs(d.Z) <= halfZ;

        static bool GearBlocks(Tender.Contact fit, Point a, float ay, Point b, float by, float pad, float height)
        {
            float enter = 0, exit = 1;
            bool Cut(float p, float q, float half)
            {
                if (p == q) return MathF.Abs(p) <= half;
                float s = (-half-p)/(q-p), t = (half-p)/(q-p);
                enter = MathF.Max(enter,MathF.Min(s,t));
                exit = MathF.Min(exit,MathF.Max(s,t));
                return enter <= exit;
            }
            Point f = Point.Forward(fit.Yaw);
            float pitch = fit.Pitch, roll = fit.Roll, halfY = height*.5f;
            float ca = MathF.Cos(pitch), sa = MathF.Sin(pitch), cb = MathF.Cos(roll), sb = MathF.Sin(roll);
            (float X, float Y, float Z) Local(Point q, float y)
            {
                q -= fit.At;
                y += halfY-fit.Y;
                float x = q.Dot(f.Right), z = q.Dot(f), h = ca*y+sa*z;
                return (cb*x+sb*h,cb*h-sb*x,ca*z-sa*y);
            }
            var p = Local(a,ay); var q = Local(b,by);
            return Cut(p.X,q.X,fit.Half.X + MathF.Abs(cb)*pad+MathF.Abs(sb)*halfY) &&
                Cut(p.Z,q.Z,fit.Half.Z + ca*pad+MathF.Abs(sa)*halfY) &&
                Cut(p.Y,q.Y,.5f*fit.Height + MathF.Abs(ca*cb)*halfY+(MathF.Abs(sa)+MathF.Abs(sb))*pad);
        }

        static bool TenderBlocks(Point a, float ay, Point b, float by, float pad, float height, bool ray, bool lowered)
        {
            for (int i = 0; i < Tender.Boards.Count; ++i)
            {
                var part = Tender.Boards[i];
                if (!ray && part.Kind == ShipLayout.Part.Deck &&
                    (part.Top < Tender.Drop || lowered || MathF.Max(ay,by) > Tender.Drop-.24f ||
                     a.Z < Tender.Head && b.Z <= a.Z+.0001f)) continue;
                if (MathF.Min(ay,by) >= part.Top || MathF.Max(ay,by)+height <= part.Bottom) continue;
                float enter = 0, exit = 1;
                if (ay != by)
                {
                    float low = (part.Bottom-height-ay)/(by-ay), high = (part.Top-ay)/(by-ay);
                    enter = MathF.Max(0, MathF.Min(low,high));
                    exit = MathF.Min(1, MathF.Max(low,high));
                }
                Point start = a - part.Center;
                if (Hit(start+(b-a)*enter, start+(b-a)*exit, part.Half+new Point(pad,pad))) return true;
            }
            return false;
        }

        bool LaunchBlocks(Point a, float ay, Point b, float by, float pad, float height)
        {
            if (launch[1] && QuayFitting.Crosses(LaunchLayout.Mast, LaunchLayout.MastRadius,
                Harbor.Deck, Harbor.Deck + LaunchLayout.MastHeight, a, ay, b, by, pad, height)) return true;
            const float top = Harbor.Deck + LaunchLayout.SeatHeight;
            if (MathF.Min(ay,by) >= top || MathF.Max(ay,by) + height <= Harbor.Deck) return false;
            float enter = 0, exit = 1;
            if (ay != by)
            {
                float heel = (Harbor.Deck-height-ay)/(by-ay), crown = (top-ay)/(by-ay);
                enter = MathF.Max(0, MathF.Min(heel,crown));
                exit = MathF.Min(1, MathF.Max(heel,crown));
            }
            Point half = LaunchLayout.BenchHalf + new Point(pad,pad);
            for (int side = -1; side <= 1; side += 2)
            {
                if (!launch[side+1]) continue;
                Point offset = a - LaunchLayout.Bench(side);
                if (Hit(offset+(b-a)*enter, offset+(b-a)*exit, half)) return true;
            }
            return false;
        }

        float Floor(BodyId id, Point p, float y, out Support surface)
        {
            if (harbor.OnShip(p))
            {
                if (y > Harbor.Deck - .5f && p.Distance(harbor.Cradle) <= Mechanics.CradleRadius)
                {
                    surface = Support.Cradle;
                    return Harbor.Deck + Harbor.Lip;
                }
                surface = Support.Ship;
                return ShipLayout.Bearing(p - harbor.Ship, y);
            }
            if (craft.Contains(p))
            {
                surface = Support.Boat;
                if (craft.Davits) return (int)id < Rules.Crew ? TenderStep.Bearing(craft, p) : craft.Floor(p);
                int side = p.X < boat.X ? -1 : 1;
                if (launch[side+1] && y >= Harbor.Deck + LaunchLayout.SeatHeight - .12f &&
                    Inside(p - boat - LaunchLayout.Bench(side), LaunchLayout.BenchHalf.X, LaunchLayout.BenchHalf.Z))
                    return Harbor.Deck + LaunchLayout.SeatHeight;
                return Harbor.Deck;
            }
            if (harbor.OnPier(p)) { surface = Support.Pier; return Harbor.Deck; }
            if (tower.Winding && (p - tower.Center).Squared <= LightStation.Rim * LightStation.Rim)
            {
                surface = Support.Ground;
                return tower.Datum + LightStation.Bearing(p - tower.Center, y - tower.Datum);
            }
            Block bridge = site.Port.Bridge;
            if (bridge.Contains(p)) { surface = Support.Bridge; return bridge.Top; }
            if (Inside(p - works.Pan, Mechanics.PanHalf, Mechanics.PanHalf))
            {
                surface = Support.Pan;
                return works.Lock.Base + Mechanics.PanLip;
            }
            if (id == BodyId.Ballast)
            {
                surface = Support.Other;
                return works.Lock.Base + Mechanics.PanLip;
            }
            if (Inside(p - works.Plate, Mechanics.PlateHalf, Mechanics.PlateHalf))
            {
                surface = Support.Plate;
                return site.Sample(works.Plate).Y + Mechanics.PanLip;
            }
            if (Inside(p - works.Chest, chestHalf.X, chestHalf.Z))
            {
                surface = Support.Chest;
                return site.Sample(works.Chest).Y + Chest.Rest;
            }
            if (boards.TryGetValue((Tile(p.X), Tile(p.Z)), out var room))
            {
                float bearing = float.NegativeInfinity;
                foreach (var (step, _) in room)
                    if (step.Contains(p, Interior.SupportTolerance)) bearing = MathF.Max(step.Top, bearing);
                if (bearing > float.NegativeInfinity)
                {
                    surface = Support.Other;
                    foreach (var loft in galleries)
                        bearing = MathF.Max(bearing, loft.Bearing(p, y));
                    return bearing;
                }
            }
            surface = Support.Ground;
            float floor = relief.Bed(p, y, site.Sample(p).Y);
            if (id != BodyId.Tideglass && id != BodyId.Barrel &&
                relief.OnTimber(p, out float top) && y >= top - .22f && top > floor)
            {
                surface = Support.Bridge;
                floor = top;
            }
            for (int j = 0; j < relief.Masonry.Count; j++)
            {
                var slab = relief.Masonry[j];
                if (slab.Watch == null && slab.Contains(p) && y >= slab.Top - .22f && slab.Top > floor)
                {
                    surface = slab.Kind == Feature.Bridge ? Support.Bridge : Support.Other;
                    floor = slab.Top;
                }
            }
            return floor;
        }

        void Push(Point start, ref Point end, ref Point stone)
        {
            Point axis = (works.Pan - works.Ballast).Unit;
            const float touch = Mechanics.SailorRadius + Mechanics.BallastHalf;
            if (MathF.Abs((end - stone).Dot(axis.Right)) >= touch ||
                MathF.Abs((end - stone).Dot(axis)) >= touch) return;
            float contact = (stone - start).Dot(axis);
            if (MathF.Abs(contact) < touch - 0.01f || contact * (end - start).Dot(axis) <= 0)
            {
                end = start;
                return;
            }
            float sign = MathF.Sign(contact);
            float stroke = (end - works.Ballast).Dot(axis) + sign * touch;
            stone = works.Ballast + axis * Rules.Clamp(stroke, 0,
                works.Ballast.Distance(works.Pan) + Mechanics.RailStop);
            end += axis * ((stone - end).Dot(axis) - sign * touch);
        }

        // A resting base shares the launch's incremental motion. A load
        // put down while the boat is moving first slips until dry friction
        // can match it. Use the weaker of the deck and cylinder contacts,
        // one gravity impulse per step, and never tow a lifting load.
        internal static Point Slide(MotionFrame motion, BodyDrive drive)
        {
            Point v = drive.Velocity;
            if (!drive.Start.On(Support.Boat)) return v;
            float change = .75f * (Mechanics.Gravity * Rules.Seconds - drive.Vertical);
            if (change <= 0) return v;
            Point deck = motion.Launch.DriftTo(motion.LaunchTo, drive.Start.Position) * Rules.Hz;
            Point slip = v - deck;
            return slip.Squared <= change * change ? deck : v - slip.Unit * change;
        }

        // The engine fits cylinders to the hoops, piles and tower sections.
        // A grazing load loses the inward part of its drive at contact. A
        // full stop here lets the porter walk right through a stranded load.
        // Recheck the entire projected chord against all solids below.
        Point AlongQuay(in BodyDrive d, Point velocity)
        {
            Body b = d.Start;
            if (velocity.Squared == 0) return velocity;
            foreach (var part in quay)
            {
                Point end = b.Position + velocity * Rules.Seconds;
                if (!part.Blocks(b.Position, b.Y, end, b.Y, d.Radius, d.Height)) continue;
                for (int j = 0; j < part.Count; ++j)
                {
                    var s = part.Section(j);
                    if (b.Y >= s.Top || b.Y + d.Height <= s.Bottom) continue;
                    // Leave half a millimetre for rounding the tangent back
                    // to world coordinates. Keep the exact solid test.
                    velocity = GuardianContacts.Slide(b.Position - part.SectionCenter(j), velocity,
                                                      s.Radius + d.Radius + .0005f, false);
                }
            }
            return velocity;
        }

        // An absent passenger rides by the exact displacement in Crew.Sail.
        // Converting that displacement to a velocity and back can put an
        // idle connected passenger on the other side of a rounding boundary.
        internal static Point RiderTravel(in BoatPose from, in BoatPose to, Point at, Point velocity)
        {
            Point drift = from.DriftTo(to, at);
            return velocity.Equals(drift * Rules.Hz) ? drift : velocity * Rules.Seconds;
        }

        public void Solve(MotionFrame motion, ContactReport report)
        {
            deferred.Retry(motion);
            boat = motion.BoatTo;
            craft = motion.LaunchTo;
            Point stone = motion[BodyId.Ballast].Start.Position;
            for (int i = 0; i < at.Length; i++)
            {
                BodyId id = (BodyId)i;
                BodyDrive d = motion[id];
                Body b = d.Start;
                at[i] = b.Position;
                bottom[i] = b.Y;
                if (!b.Active || d.Fixed) continue;
                bool loose = id == BodyId.Tideglass || id == BodyId.Barrel;
                Point drive = loose ? AlongQuay(d, Slide(motion, d)) : d.Velocity;
                Point q = b.Position + (i < Rules.Crew && b.On(Support.Boat)
                    ? RiderTravel(motion.Launch, craft, b.Position, drive) : drive * Rules.Seconds);
                float vertical = d.Vertical - Mechanics.Gravity * Rules.Seconds;
                float y = b.Y + vertical * Rules.Seconds;
                if (id == BodyId.Ballast) q = stone;
                if (Blocked(b.Position, q, b.Y, b.Y + d.Height, d.Radius, id == BodyId.Tideglass, boatFrom: motion.Launch) ||
                    relief.InsideRock(q, b.Y, d.Radius) ||
                    relief.HitsEdge(q, b.Y, site.Sample(q).Y, d.Radius, d.Height) ||
                    relief.Blocked(b.Position, b.Y + .22f, q, b.Y + .22f, d.Radius,
                                   MathF.Max(0, d.Height - .22f), step: true))
                {
                    // A stopped rider still shares the moving boat's drift.
                    // Recheck that path against any independent obstruction.
                    Point carry = b.Position + motion.Launch.DriftTo(craft,b.Position);
                    if (craft.Davits && i < Rules.Crew && b.On(Support.Boat) &&
                        !Blocked(b.Position,carry,b.Y,b.Y+d.Height,d.Radius,false,boatFrom:motion.Launch))
                    {
                        q = carry;
                        float rise = TenderStep.Bearing(craft, q) - TenderStep.Bearing(motion.Launch, b.Position);
                        vertical = rise * Rules.Hz - Mechanics.Gravity * Rules.Seconds;
                        y = b.Y+vertical*Rules.Seconds;
                    }
                    else q = yielding && i < Rules.Crew && Free(b.Position, b.Y, b.Y + d.Height, d.Radius, out Point freed) ? freed : b.Position;
                }
                if (i < Rules.Crew) Push(b.Position, ref q, ref stone);
                bool rim = false;
                if (id == BodyId.Tideglass)
                {
                    Point delta = b.Position - works.Chest;
                    Point half = chestHalf;
                    float top = site.Sample(works.Chest).Y + Chest.Rim;
                    const float allowance = Chest.Wall + Harbor.CargoRadius;
                    Point u = q - works.Chest;
                    if (Inside(delta, half.X - allowance, half.Z - allowance) && b.Y < top && y < top)
                    {
                        q = works.Chest + new Point(Rules.Clamp(u.X, allowance - half.X, half.X - allowance),
                                                    Rules.Clamp(u.Z, allowance - half.Z, half.Z - allowance));
                    }
                    // A load lowering onto the rim must bear there, never
                    // snap back inside the box after clearing its edge.
                    else rim = b.Y >= top && Inside(u, half.X + d.Radius, half.Z + d.Radius)
                                         && !Inside(u, half.X - allowance, half.Z - allowance);
                }
                float floor = Floor(id, q, b.Y, out Support surface);
                float bearing = well?.Bearing(q, b.Y, d.Radius) ?? float.NegativeInfinity;
                if (bearing > floor) { surface = Support.Other; floor = bearing; }
                // A descending body can clear the side but meet the top
                // before reaching the bank or pier in this same step.
                foreach (var part in quay)
                {
                    float distance = (q - part.Center).Squared;
                    float reach = part.Radius + d.Radius;
                    if (distance >= reach * reach) continue;
                    for (int j = 0; j < part.FootSections; ++j)
                    {
                        var s = part.Section(j);
                        if (s.Top <= floor || s.Top > b.Y) continue;
                        reach = s.Radius + d.Radius;
                        if ((q - part.SectionCenter(j)).Squared >= reach * reach) continue;
                        floor = s.Top;
                        surface = Support.Other;
                    }
                }
                foreach (var part in machinery)
                {
                    Block box = part.Box;
                    if (b.Y >= box.Top)
                    {
                        if (box.Contains(q, d.Radius) && box.Top > floor)
                        {
                            floor = box.Top;
                            surface = Support.Other;
                        }
                        continue;
                    }
                    if (part.Crosses(b.Position, b.Y, q, MathF.Max(floor, y), d.Radius, d.Height))
                    {
                        q = b.Position;
                        floor = Floor(id, q, b.Y, out surface);
                        if (b.Y + d.Height <= part.Bottom && box.Contains(q, d.Radius))
                        {
                            y = MathF.Min(y, part.Bottom - d.Height);
                            vertical = MathF.Min(vertical, 0);
                        }
                    }
                }
                if (HitsRail(b.Position, b.Y, q, MathF.Max(floor, y), d.Radius, d.Height))
                {
                    // A loose glass can start below a rail. Clip the lift
                    // without pinning it there while the carrier backs away.
                    if (HitsRail(b.Position, b.Y, q, MathF.Max(floor, b.Y), d.Radius, d.Height))
                    {
                        q = b.Position;
                        floor = Floor(id, q, b.Y, out surface);
                    }
                    float to = MathF.Max(floor, y);
                    if (HitsRail(b.Position, b.Y, q, to, d.Radius, d.Height))
                    {
                        float clear = b.Y;
                        for (int j = 0; j < 12; j++)
                        {
                            float trial = (clear + to) / 2;
                            if (HitsRail(b.Position, b.Y, q, trial, d.Radius, d.Height)) to = trial;
                            else clear = trial;
                        }
                        if (clear >= y) { floor = clear; surface = Support.Other; }
                        else { y = clear; vertical = 0; }
                    }
                }
                if (id == BodyId.Tideglass || id == BodyId.Barrel)
                for (int w = 0; w < relief.Timber.Count; ++w)
                {
                    var log = relief.Timber[w];
                    if (!LogBearing.Range(log, q, d.Radius, out float low, out float high)) continue;
                    // Keep the lip above the wood even when the centre has
                    // cleared the tread. A load below it cannot step through.
                    const float gap = .0001f;
                    if (high + gap - b.Y > .22f && MathF.Max(floor, b.Y) + d.Height > low)
                    {
                        // Reject lateral entry, allowing an old overlap to
                        // withdraw under the same rule as a slipping walker.
                        if (LogBearing.Range(log, b.Position, d.Radius, out float under, out float over) &&
                            b.Y < over && b.Y + d.Height > under)
                        {
                            // Do not lift an already embedded base through
                            // the timber. The lower exit stays available.
                            if (b.Y + d.Height * .5f < (under + over) * .5f && y > b.Y)
                            {
                                y = b.Y;
                                vertical = 0;
                            }
                            continue;
                        }
                        q = b.Position;
                        floor = Floor(id, q, b.Y, out surface);
                        if (!LogBearing.Range(log, q, d.Radius, out low, out high)) continue;
                    }
                    if (b.Y + d.Height <= low)
                    {
                        if (y + d.Height > low - gap)
                        {
                            y = low - gap - d.Height;
                            vertical = MathF.Min(0, vertical);
                        }
                    }
                    else if (high + gap > floor)
                    {
                        surface = Support.Bridge;
                        floor = high + gap;
                    }
                }
                if (id == BodyId.Tideglass && fold.Bears(q, b.Y, d.Radius, out float lip) && lip > floor)
                {
                    surface = Support.Other;
                    floor = lip;
                }
                if (rim)
                {
                    surface = Support.Chest;
                    floor = site.Sample(works.Chest).Y + Chest.Rim;
                }
                Point velocity = (q - b.Position) * Rules.Hz;
                if (y <= floor + 0.001f)
                {
                    if (floor - b.Y > 0.22f && yielding && id != BodyId.Ballast)
                    {
                        // Somebody thrown at a ledge stops at its face.
                        q = b.Position;
                        floor = Floor(id, q, b.Y, out surface);
                    }
                    if (floor - b.Y > 0.22f)
                        throw new InvalidDataException($"Unsupported step for {id} at {q}: {floor - b.Y} m, " +
                            $"{b.Support} to {surface}, phase {motion.Launch.Tick} to {craft.Tick}, " +
                            $"local {motion.Launch.Local(b.Position)} to {craft.Local(q)}, " +
                            $"sole {b.Y-motion.Launch.Sole:F3} to {floor-craft.Sole:F3}");
                    y = floor;
                    vertical = 0;
                    report.Bear(id, surface, 1, d.Kg * Mechanics.Gravity * Rules.Seconds);
                    if (id == BodyId.Ballast || (loose && surface != Support.Boat)) velocity = default;
                }
                report.Resolve(id, q, y, velocity, vertical);
                at[i] = q;
                bottom[i] = y;
            }

            for (int i = 0; i < Rules.Crew; i++)
                if (motion[(BodyId)i].Start.Active && at[i].Distance(at[(int)BodyId.Hunter]) < 0.70f &&
                    MathF.Abs(bottom[i] - bottom[(int)BodyId.Hunter]) < 1.05f &&
                    Clear(at[i], bottom[i] + 1, at[(int)BodyId.Hunter], bottom[(int)BodyId.Hunter] + 1))
                    report.HunterContact(i);

            for (int i = 0; i < guides.Length; i++)
            {
                Guide g = guides[i] = motion[(DoorId)i];
                float low = g.Minimum;
                for (int j = 0; j < at.Length; j++)
                {
                    BodyDrive b = motion[(BodyId)j];
                    if (!b.Start.Active || !InDoor(g, at[j], at[j], b.Radius)) continue;
                    float top = bottom[j] + b.Height - g.Opening.Base;
                    if (top <= g.Lift + 0.002f) low = MathF.Max(low, top);
                }
                lift[i] = Rules.Clamp(g.Lift + g.Velocity * Rules.Seconds, low, g.Maximum);
                report.Resolve((DoorId)i, lift[i], lift[i] == low || lift[i] == g.Maximum ? 0 : g.Velocity);
            }
        }

        public void Dispose()
        {
            deferred.Clear();
            timbers.Clear();
            machinery.Clear();
            solids.Clear();
            boards.Clear();
            loftBoards.Clear();
            galleries.Clear();
            headers.Clear();
            shipBoards.Clear();
        }
    }

    // Vertical range of a lodged stem inside a load's circular footprint.
    // The portable contact uses an upright cylinder with a flat bottom.
    internal static class LogBearing
    {
        public static bool Range(LogCrossing log, Point center, float radius, out float bottom, out float top)
        {
            float high = float.NegativeInfinity, low = float.PositiveInfinity;
            Point offset = center - log.Center;
            float station = offset.Dot(log.Along);
            float rr = radius * radius;
            Point bounds = log.Bounds;
            if (MathF.Abs(offset.X) <= bounds.X + radius && MathF.Abs(offset.Z) <= bounds.Z + radius)
            for (int i = 0; i < LogCrossing.Runs; ++i)
            {
                float x = log.Station(i) - station, u = log.Station(i + 1) - station;
                if (x > radius || u < -radius) continue;
                for (int j = 0; j < LogCrossing.Sides; ++j)
                {
                    int k = (j + 1) % LogCrossing.Sides;
                    Point a = Corner(i, j, x, out float ay);
                    Point b = Corner(i + 1, j, u, out float by);
                    Point c = Corner(i, k, x, out float cy);
                    Point d = Corner(i + 1, k, u, out float dy);
                    Edge(a, ay, b, by);
                    Edge(a, ay, c, cy);
                    Edge(b, by, d, dy);

                    // A plane can also meet the rim between its edges.
                    // Follow its gradient up on the crown or down below.
                    float across = (cy - ay) / (c.Z - a.Z);
                    float along = (by - ay - (b.Z - a.Z) * across) / (u - x);
                    Point slope = new Point(along, across);
                    Point p = slope.Unit * (c.Z > a.Z ? radius : -radius);
                    if (p.X < x || p.X > u) continue;
                    float t = (p.X - x) / (u - x);
                    float z1 = a.Z + (b.Z - a.Z) * t, z2 = c.Z + (d.Z - c.Z) * t;
                    if (p.Z >= MathF.Min(z1, z2) && p.Z <= MathF.Max(z1, z2)) Include(ay + slope.Dot(p - a));
                }
            }
            bottom = low;
            top = high;
            return low <= high;

            Point Corner(int section, int edge, float x, out float y) =>
                new Point(x, (log.Corner(section, edge, out y) - center).Dot(log.Along.Right));

            void Include(float y)
            {
                low = MathF.Min(low, y);
                high = MathF.Max(high, y);
            }

            // Clip the projected edge to the disk. Height varies linearly
            // between the two surviving ends, even on a pitched shoulder.
            void Edge(Point a, float ay, Point b, float by)
            {
                Point d = b - a;
                float t = -a.Dot(d) / d.Squared;
                float room = rr - (a + d * t).Squared;
                if (room < 0) return;
                float reach = MathF.Sqrt(room / d.Squared);
                if (t + reach < 0 || t - reach > 1) return;
                Include(ay + (by - ay) * MathF.Max(0, t - reach));
                Include(ay + (by - ay) * MathF.Min(1, t + reach));
            }
        }
    }
}
