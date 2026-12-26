using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using static System.MathF;

namespace Labyrinth.Player
{
    // A presentation query, in world metres. Build the stationary index
    // once per island. Borrow the nearby list only until this sailor's Step.
    internal sealed class SpearSpace : ISpearSpace
    {
        // A standing shoulder, a fully extended arm, the weapon and room
        // to begin the fold all fit within this distance of the sailor.
        const float Range = 3;
        static int Cell(float v) => (int)Floor(v / (2 * Range));
        static Vector3 At(Point p, float y) => new Vector3(p.X, y, p.Z);
        static Point Plan(Vector3 p) => new Point(p.X, p.Z);

        readonly struct Solid
        {
            readonly Vector3 center, half;
            readonly Quaternion inverse;
            readonly bool round;
            readonly float descent;
            public readonly Point Travel;
            public readonly Point Bounds;
            public Point Position => Plan(center);

            public Solid(Vector3 center, Vector3 half, float yaw = 0, float pitch = 0, bool round = false,
                         float descent = 0, Point travel = default, float roll = 0)
            {
                this.center = center;
                this.half = half;
                this.round = round;
                this.descent = descent;
                Travel = travel;
                var rotation = Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll);
                inverse = Quaternion.Conjugate(rotation);
                if (yaw == 0 && pitch == 0 && roll == 0) Bounds = Plan(half);
                else
                {
                    var width = Vector3.Abs(Vector3.Transform(Vector3.UnitX, rotation)) * half.X;
                    var height = Vector3.Abs(Vector3.Transform(Vector3.UnitY, rotation)) * half.Y;
                    var depth = Vector3.Abs(Vector3.Transform(Vector3.UnitZ, rotation)) * half.Z;
                    Bounds = Plan(width + height + depth);
                }
            }

            public bool Near(Point p) => Abs(p.X - center.X) <= Range + Bounds.X &&
                                         Abs(p.Z - center.Z) <= Range + Bounds.Z;

            public bool Overlaps(Point low, Point high) =>
                center.X + Bounds.X >= low.X && center.X - Bounds.X <= high.X &&
                center.Z + Bounds.Z >= low.Z && center.Z - Bounds.Z <= high.Z;

            static bool Clip(float a, float d, float extent, ref float lo, ref float hi)
            {
                if (d == 0) return Abs(a) <= extent;
                float x = (-extent - a) / d, y = (extent - a) / d;
                lo = Max(lo, Min(x, y));
                hi = Min(hi, Max(x, y));
                return lo <= hi;
            }

            public bool Crosses(Vector3 a, Vector3 b, float r, float extra)
            {
                float across = r + extra;
                r += Min(.05f, extra);
                if (round)
                    return QuayFitting.Crosses(Position, half.X, center.Y - half.Y, center.Y + half.Y,
                                               Plan(a), a.Y - r, Plan(b), b.Y - r, across, r * 2);
                Vector3 p = Vector3.Transform(a - center, inverse);
                Vector3 d = Vector3.Transform(b - a, inverse);
                float lo = 0, hi = 1;
                if (!Clip(p.X, d.X, half.X + across, ref lo, ref hi) ||
                    !Clip(p.Z, d.Z, half.Z + across, ref lo, ref hi)) return false;
                float sweep = extra > 0 ? descent * .5f : 0;
                // Blocks with no lower face continue down into the ground.
                return half.Y == 0 ? p.Y + Min(lo * d.Y, hi * d.Y) <= r :
                    Clip(p.Y + sweep, d.Y, half.Y + sweep + r, ref lo, ref hi);
            }
        }

        readonly Dictionary<(int, int), List<int>> fixedParts = new Dictionary<(int, int), List<int>>();
        readonly List<Solid> parts = new List<Solid>();
        readonly List<Solid> nearby = new List<Solid>(64);
        readonly IIsland island;
        readonly QuayFitting light;
        readonly IslandRelief relief;
        readonly Farmstead farm;
        readonly Wellhead well;
        readonly Works works;
        readonly float rim;
        Point origin, travel;
        float ahead, feet;
        WeaponFit fit = WeaponFit.Of(Ware.Spear);
        Buildings built;
        RunState run;
        RunPlan cast;
        readonly List<(int index, float height, Peddler cart)> people =
            new List<(int, float, Peddler)>((int)Person.Count);

        void Install(Solid part)
        {
            int index = parts.Count;
            parts.Add(part);
            var p = part.Position;
            var half = part.Bounds;
            for (int x = Cell(p.X - half.X - Range); x <= Cell(p.X + half.X + Range); ++x)
            for (int z = Cell(p.Z - half.Z - Range); z <= Cell(p.Z + half.Z + Range); ++z)
            {
                if (!fixedParts.TryGetValue((x, z), out var cell)) fixedParts.Add((x, z), cell = new List<int>());
                cell.Add(index);
            }
        }

        static Solid Post(Point at, float bottom, float top, float radius, Point travel = default) =>
            new Solid(At(at, (bottom + top) * .5f), new Vector3(radius, (top - bottom) * .5f, radius), round: true, travel: travel);

        public SpearSpace(IIsland island, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            this.island = island;
            works = island.Works;
            rim = island.Sample(works.Chest).Y + Chest.Rim;
            Install(new Solid(At(works.Chest, rim - Chest.Rim * .5f),
                              At(Chest.Half, Chest.Rim * .5f), works.Sluice.Outward.Yaw));
            void Wall(Block wall, float? low = null)
            {
                float h = low.HasValue ? (wall.Top - low.Value) * .5f : 0;
                Install(new Solid(At(wall.Center, wall.Top - h), At(wall.Half, h)));
            }

            var plots = new HashSet<Block>();
            foreach (var plot in island.Plots)
            {
                token.ThrowIfCancellationRequested();
                if (!plots.Add(plot.Walls)) continue;
                if (!Interior.Shell(island, plot, out var room)) { Wall(plot.Walls); continue; }
                foreach (var part in room.Solids(plot.Walls)) Wall(part);
                foreach (var (header, low) in room.Headers(plot.Walls.Top)) Wall(header, low);
                if (room.Furnished) Wall(room.Bedding);
            }
            foreach (var (wall, bottom) in island.MasonryBlocks())
                if (!plots.Contains(wall)) Wall(wall, bottom);
            foreach (var tree in Bole.Of(island, Woods.For(island)))
            {
                token.ThrowIfCancellationRequested();
                float y = island.Sample(tree.At).Y;
                Install(Post(tree.At, y, y + tree.Height, tree.Radius));
            }
            foreach (var g in Guardians.For(island)) Install(Post(g.At, g.Y, g.Y + g.Height, g.Radius));
            relief = IslandRelief.For(island);
            foreach (var part in relief.Masonry)
            {
                if (part.Watch != null) continue;
                float h = (part.Top - part.Bottom) * .5f;
                Install(new Solid(At(part.Center, part.Top - h), At(part.Half, h), part.Along.Yaw - PI / 2));
            }
            foreach (var rock in relief.Rocks)
                Install(new Solid(At(rock.Center, (rock.Base + rock.Top) * .5f),
                    new Vector3(rock.Width, (rock.Top - rock.Base) * .5f, rock.Radius), rock.Axis.Yaw));
            var stand = TradeStand.Fit(island);
            if (stand.Installed(island))
            {
                var table = stand.Table;
                float bottom = stand.Floor(island, table.Center);
                Wall(new Block(table.Center, table.Half, bottom + table.Top), bottom);
                for (int side = -1; side <= 1; side += 2)
                    Install(Post(stand.Post(side), bottom, stand.Level(island) + TradeStand.Eave, TradeStand.PostHalf));
            }
            well = new Wellhead(island);
            farm = new Farmstead(island);
            for (int i = 0; i < farm.Count; ++i)
            {
                var foot = farm[i];
                Install(Post(foot.At, foot.Bottom, foot.Top, foot.Radius));
            }
            var field = farm.Field;
            if (field != null && field.Raised)
                Install(new Solid(At(field.Center, (field.Top + field.Bottom) * .5f),
                    At(FieldMargin.Half, (field.Top - field.Bottom) * .5f), field.Row.Yaw));
            foreach (var part in MillShaft.Contacts(island)) Wall(part.Box, part.Bottom);
            var rails = new BridgeRails(island.Port.Bridge);
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < BridgeRails.Pieces; ++i)
            {
                var t = rails.Piece(island, side, i);
                Install(new Solid(At(t.Center, (t.Bottom + t.Top) * .5f), At(t.Size, t.Top - t.Bottom) * .5f));
            }
            void Quay(QuayFitting part)
            {
                for (int i = 0; i < part.Count; ++i)
                {
                    var s = part.Section(i);
                    Install(Post(part.SectionCenter(i), s.Bottom, s.Top, s.Radius));
                }
            }
            foreach (var (wall, low) in Wharf.Parts(island.Port.Harbor)) Wall(wall, low);
            Point hull = island.Port.Harbor.Ship;
            foreach (var part in ShipLayout.Aboard(island.Port.Harbor))
                Wall(new Block(hull + part.Center, part.Half, Harbor.Deck + part.Top), Harbor.Deck + part.Bottom);
            // The body follows the stair nosings. Give the shaft the
            // same pitched face and a clear aperture above the treads.
            const float thickness = ShipLayout.DeckThickness;
            float pitch = -Atan(ShipLayout.Grade);
            Point mid = hull + new Point(ShipLayout.Mid, (ShipLayout.Head + ShipLayout.Toe) * .5f);
            var top = At(mid, Harbor.Deck - ShipLayout.Drop * .5f);
            var bearing = Vector3.Transform(Vector3.UnitY, Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch));
            Install(new Solid(top - bearing * (thickness * .5f),
                new Vector3(ShipLayout.Outer - ShipLayout.Inner, thickness, ShipLayout.Run / Cos(pitch)) * .5f,
                pitch: pitch));
            light = QuayFitting.Light(island);
            Quay(light);
            Quay(QuayFitting.Cask(island.Port.Landing));
            for (int i = 0; i < island.Port.Harbor.PierParts; ++i) Quay(QuayFitting.Timber(island, i));
            token.ThrowIfCancellationRequested();
        }

        void Add(Solid part)
        {
            if (part.Near(origin)) nearby.Add(part);
        }

        // Folding an extended guard takes about a fifth of a second. A
        // running sailor can cross more than a metre in that time. Ignore
        // cuts and cap the lookahead at about one sprint's worth of travel.
        Point Travel(Point before, Point current)
        {
            var d = current - before;
            if (ahead == 0 || d.Squared > 1) return default;
            d *= ahead;
            return d.Squared > 1.2f * 1.2f ? d.Unit * 1.2f : d;
        }

        void Sleeper(in BedSupport bed) =>
            Add(new Solid(At(bed.Bed, bed.MatY + .24f),
                          new Vector3(bed.HalfWidth, .24f, bed.HalfLength), bed.Headward.Yaw));

        // The keepers, potential companions and people of the maze live in the
        // expedition's spots, outside the village's actor list. Index the
        // cast once per plan and follow the two displayed snapshots.
        void Visitors(in ViewFrame frame)
        {
            var plan = frame.Current.HuntPlan;
            if (plan == null || run == null) return;
            if (cast != plan)
            {
                cast = plan;
                people.Clear();
                for (int i = 0; i < plan.Spots.Count; ++i)
                {
                    var s = plan.Spots[i];
                    if (s.Kind == SpotKind.Person)
                        people.Add((i, HuntCast.Height(plan, (Person)s.Arg), plan.Keeper(s)));
                }
            }
            var a = frame.Previous;
            var last = a.Run == frame.Current.Run && a.HuntPlan == plan ? a.Hunt : null;
            foreach (var (i, standing, cart) in people)
            {
                if (!run.Present(i)) continue;
                var s = plan.Spots[i];
                Point from = s.PersonAt, to = from;
                float y = s.Y, height = standing;
                if (cart != null)
                {
                    byte now = run.Spots[i], before = last?.Spots[i] ?? now;
                    from = cart.At(before);
                    to = cart.At(now);
                    if ((to - origin).Squared > (Range + 2) * (Range + 2)) continue;
                    y = cart.Floor(from + (to - from) * frame.Alpha);
                    if (from.Equals(to)) height += Peddler.Eye(now) - Peddler.Eye(0);
                }
                else if ((Person)s.Arg == Person.Sedge && plan.Hut != null)
                {
                    var home = plan.Hut;
                    var before = last?.Host ?? run.Host;
                    from = before.At(home);
                    to = run.Host.At(home);
                    y = home.Deck;
                    float rest = frame.Blend(before.Rest, run.Host.Rest);
                    if (rest > 0)
                    {
                        Sleeper(BedSupport.AtHut(home));
                        if (rest >= 1) continue;
                        height *= 1 - Rules.Ease((rest - .41f) / .59f);
                    }
                }
                Add(Post(from + (to - from) * frame.Alpha, y, y + height, .32f, Travel(from, to)));
            }
        }

        void Gate(Portal site, GateSize size, float from, float to, float alpha)
        {
            float lift = from + (to - from) * alpha;
            float h = size.Height * .5f;
            // On the way down the leaf can close off the entire raise.
            // Anticipate its sweep while there is still room in front of it.
            float sweep = from > to && Abs((origin - site.Center).Dot(site.Outward)) > size.HalfDepth + .25f ? lift : 0;
            Add(new Solid(At(site.Center, site.Base + lift + h),
                new Vector3(site.HalfWidth, h, size.HalfDepth), site.Outward.Yaw, descent: sweep));
        }

        // The static index includes Range metres on either side of a
        // cell. A line of length 2*Range therefore fits the middle cell,
        // without disturbing the live spear sweep borrowed for a frame.
        public bool InSight(Point eye, float eyeY, Point at, float y)
        {
            if ((at - eye).Squared > 4 * Range * Range || light.Stairs(eye, eyeY, at, y, 0) ||
                relief.Watch != null && relief.Watch.Screens(eye, eyeY, at, y, 0)) return false;
            Point half = (at + eye) * .5f;
            if (!fixedParts.TryGetValue((Cell(half.X), Cell(half.Z)), out var cell)) return true;
            Vector3 from = At(eye, eyeY), to = At(at, y);
            foreach (int i in cell)
                if (parts[i].Crosses(from, to, 0, 0)) return false;
            return true;
        }

        public SpearSpace Around(in ViewFrame frame, int seat, Point at)
        {
            var a = frame.Previous.Crew[seat];
            var b = frame.Current.Crew[seat];
            return Around(frame, seat, at, frame.Blend(a.Y, b.Y), a.Position, b.Position);
        }

        // A hired guard has no crew seat. All four sailors can be in
        // the way when the guard rounds a corner or turns in a doorway.
        public SpearSpace AroundCompanion(in ViewFrame frame, int index, Point at, float y)
        {
            var a = frame.Previous.Hunt;
            ref var b = ref frame.Current.Hunt.Foes[index];
            bool same = a != null && index < a.FoeCount && a.Foes[index].Kind == b.Kind;
            return Around(frame, -1, at, y, same ? a.Foes[index].At : b.At, b.At);
        }

        SpearSpace Around(in ViewFrame frame, int seat, Point at, float bottom, Point before, Point current)
        {
            origin = at;
            nearby.Clear();
            if (fixedParts.TryGetValue((Cell(at.X), Cell(at.Z)), out var cell))
                for (int i = 0; i < cell.Count; ++i) Add(parts[cell[i]]);

            var a = frame.Previous;
            var b = frame.Current;
            run = b.Hunt;
            built = run == null ? null : b.HuntPlan?.Built;
            fit = WeaponFit.Of(seat < 0 || run == null ? Ware.Spear : run.Crew[seat].Weapon);
            feet = bottom;
            ahead = b.Run == a.Run && b.Tick > a.Tick ? .18f * Rules.Hz / (b.Tick - a.Tick) : 0;
            travel = Travel(before, current);
            var offset = at - frame.Boat;
            if (frame.Launch.Davits)
            {
                var harbor = island.Port.Harbor;
                var craft = frame.Launch;
                var from = harbor.Passage(a.Phase); var to = harbor.Passage(b.Phase);
                for (int i = 0; i < Tender.Boards.Count; i++)
                {
                    var timber = Tender.Boards[i];
                    var mid = timber.Center;
                    float y = craft.Sole + frame.Ride.Lift(mid) + (timber.Top+timber.Bottom)*.5f;
                    Add(new Solid(At(craft.World(mid),y), At(timber.Half,(timber.Top-timber.Bottom)*.5f),
                        craft.Yaw, travel: Travel(from.World(mid),to.World(mid))));
                }
                for (var gear = Tender.Gear.Brow; gear <= Tender.Gear.SternYoke; ++gear)
                {
                    var fit = craft.Fit(harbor,gear);
                    Point drift = Travel(from.Fit(harbor,gear).At,to.Fit(harbor,gear).At);
                    Add(new Solid(At(fit.At,fit.Y), At(fit.Half,fit.Height*.5f), fit.Yaw, fit.Pitch,
                        travel: drift, roll: fit.Roll));
                }
            }
            else if (Abs(offset.X) <= Harbor.BoatHalfWidth + Range && Abs(offset.Z) <= Harbor.BoatHalfLength + Range)
            {
                var harbor = island.Port.Harbor;
                Point sail = Travel(harbor.Boat(a.Phase), harbor.Boat(b.Phase));
                Point mast = frame.Boat + LaunchLayout.Mast;
                float step = Harbor.Deck + frame.Ride.Lift(LaunchLayout.Mast);
                Add(Post(mast, step, step + LaunchLayout.MastHeight, LaunchLayout.MastRadius, sail));
                for (int side = -1; side <= 1; side += 2)
                {
                    Point lateral = LaunchLayout.Bench(side);
                    float seatY = Harbor.Deck + frame.Ride.Lift(lateral) + LaunchLayout.SeatHeight * .5f;
                    Add(new Solid(At(frame.Boat + lateral, seatY),
                        At(LaunchLayout.BenchHalf, LaunchLayout.SeatHeight * .5f), travel: sail));
                }
                float z = (LaunchLayout.Aft + LaunchLayout.Fore) * .5f;
                Add(new Solid(At(frame.Boat + new Point(0,z), Harbor.Deck + ShipLayout.Ceiling + .0475f),
                    new Vector3(LaunchLayout.Eaves, .0475f, (LaunchLayout.Fore - LaunchLayout.Aft)*.5f), travel: sail));
            }
            Gate(works.Entrance, GateSize.Outer, a.Entrance, b.Entrance, frame.Alpha);
            Gate(works.Lock, GateSize.Grille, a.Gate, b.Gate, frame.Alpha);
            Gate(works.Shortcut, GateSize.Grille, a.Shortcut, b.Shortcut, frame.Alpha);
            Gate(works.Sluice, GateSize.Sluice, a.Sluice, b.Sluice, frame.Alpha);
            if ((at - works.Chest).Squared < (Range + 2) * (Range + 2))
            {
                // Match DistrictView's displayed tick and back-rim hinge.
                float pitch = Chest.LidAngle(b.LidTicks), yaw = works.Sluice.Outward.Yaw;
                float h = (Chest.Crown - Chest.Rim) * .5f;
                var center = At(Chest.Hinge(works), rim) + Vector3.Transform(new Vector3(0, h, -Chest.Half.Z),
                                                                           Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0));
                Add(new Solid(center, At(Chest.Half, h) + new Vector3(Chest.Wall), yaw, pitch));
            }
            var block = frame.Ballast;
            if (block.Visible) Add(new Solid(At(block.At, block.Bottom + Foundations.BallastHalf),
                                              new Vector3(Foundations.BallastHalf), block.Yaw,
                                              travel: Travel(a.Ballast.At, b.Ballast.At)));
            var barrel = frame.Barrel;
            if (barrel.Visible) Add(Post(barrel.At, barrel.Bottom, barrel.Bottom + Foundations.CaskHeight,
                                         Foundations.CaskRadius, Travel(a.Barrel.At, b.Barrel.At)));
            var glass = frame.Cargo;
            if (glass.Visible) Add(Post(glass.At, glass.Bottom, glass.Bottom + 2 * Harbor.CargoHalfHeight,
                                        Harbor.CargoRadius, Travel(a.Cargo.At, b.Cargo.At)));

            for (int i = 0; i < b.Crew.Count; ++i)
            {
                if (i == seat || !b.Crew[i].Online || b.Crew[i].Life == Condition.Dead) continue;
                var p = frame.SailorAt(i, out _);
                float height = new CrewReach((ulong)i).Height;
                if (p.Life == Condition.Down)
                    Add(new Solid(At(p.Position, p.Y + .2f), new Vector3(.32f, .2f, height * .5f), p.Yaw));
                else Add(Post(p.Position, p.Y, p.Y + height, .32f, Travel(a.Crew[i].Position, b.Crew[i].Position)));
            }
            Visitors(frame);
            int previous = 0;
            for (int i = 0; i < b.Actors.Count; ++i)
            {
                var actor = b.Actors[i];
                if (!actor.Body.Visible || actor.Kind == ActorKind.Bird ||
                    (actor.Body.At - at).Squared > (Range + 2) * (Range + 2)) continue;
                while (previous < a.Actors.Count && a.Actors[previous].Id < actor.Id) ++previous;
                var from = previous < a.Actors.Count && a.Actors[previous].Id == actor.Id ?
                    a.Actors[previous].Body : actor.Body;
                var body = ViewFrame.Interpolate(from, actor.Body, frame.Alpha);
                var move = Travel(from.At, actor.Body.At);
                if (actor.Kind == ActorKind.Resident)
                {
                    var input = new BodyInput { Position = body.At, Bottom = body.Bottom };
                    WorkObservation.Bedroom(island, actor, ref input);
                    var bed = input.Bed;
                    if (bed.Active) Sleeper(bed);
                    else Add(Post(body.At, body.Bottom, body.Bottom + (actor.Appearance?.Height ?? 1.8f), .32f, move));
                }
                else
                    Add(Post(body.At, body.Bottom, body.Bottom + (actor.Kind == ActorKind.Hunter ? 1.35f : 1), .57f, move));
            }
            return this;
        }

        public bool AtElbow(Vector3 elbow, float radius)
        {
            if (light.Stairs(Plan(elbow), elbow.Y, Plan(elbow), elbow.Y, radius)) return true;
            if (built != null && built.Crosses(Plan(elbow), elbow.Y, Plan(elbow), elbow.Y, run, run.Ticks, radius)) return true;
            for (int i = 0; i < nearby.Count; ++i)
                if (nearby[i].Crosses(elbow, elbow, radius, 0)) return true;
            return false;
        }

        bool Ground(Vector3 p, float radius)
        {
            var at = Plan(p);
            float y = island is IIslandLevels levels ? levels.Elevation(at, out _) : island.Sample(at).Y;
            return p.Y < y + radius && relief.Obscures(at, p.Y, y, radius);
        }

        public bool Blocked(Vector3 hand, Vector3 axis, float reserve)
        {
            var start = hand - axis * fit.Butt;
            var tip = hand + axis * fit.Tip;
            if (fit.Neck == 0) return Blocked(hand, start, tip, fit.Radius, reserve);
            // A broad bit can touch a jamb while the haft still clears.
            // Keep the two spans separate in a narrow window or doorway.
            var neck = hand + axis * fit.Neck;
            return Blocked(hand, start, neck, .09f, reserve) || Blocked(hand, neck, tip, fit.Radius, reserve);
        }

        bool Blocked(Vector3 hand, Vector3 start, Vector3 tip, float width, float reserve)
        {
            if (light.Stairs(Plan(start), start.Y, Plan(tip), tip.Y, width + reserve)) return true;
            var pad = new Point(1, 1) * (Max(.09f, width) + reserve);
            var lo = Plan(Vector3.Min(start, tip)) - pad;
            var hi = Plan(Vector3.Max(start, tip)) + pad;
            for (int i = 0; i < nearby.Count; ++i)
            {
                var part = nearby[i];
                if (part.Overlaps(lo, hi) && (part.Crosses(start, tip, width, reserve) ||
                    part.Crosses(hand, hand, .09f, Min(.04f, reserve)))) return true;
                if (reserve > 0)
                {
                    var relative = travel - part.Travel;
                    if (relative.Squared < .04f * .04f) continue;
                    int samples = relative.Squared <= .6f * .6f ? 1 : relative.Squared <= 1.2f * 1.2f ? 2 : 4;
                    for (int step = 1; step <= samples; ++step)
                    {
                        var d = relative * (step / (float)samples);
                        if (!part.Overlaps(lo + d, hi + d)) continue;
                        var shift = At(d, 0);
                        if (part.Crosses(start + shift, tip + shift, width, reserve)) return true;
                    }
                }
            }
            float radius = width + Min(reserve, .05f);
            Point a = Plan(start), b = Plan(tip);
            if (built != null && built.Crosses(a, start.Y, b, tip.Y, run, run.Ticks, radius) ||
                well.Blocks(a, start.Y - radius, b, tip.Y - radius, radius, radius * 2) ||
                farm.Roof(a, start.Y - radius, b, tip.Y - radius, radius, radius * 2) ||
                relief.TimberBlocks(a, start.Y - radius, b, tip.Y - radius, radius, radius * 2) ||
                relief.Watch != null && relief.Watch.Screens(a, start.Y, b, tip.Y, radius)) return true;
            // A low point can meet a rising bank before reaching the wall.
            // Use the occupied ground, including open cuts below the bank.
            return tip.Y < feet + 1.45f &&
                (Ground(tip, radius) || Ground(Vector3.Lerp(start, tip, .6f), radius));
        }
    }
}
