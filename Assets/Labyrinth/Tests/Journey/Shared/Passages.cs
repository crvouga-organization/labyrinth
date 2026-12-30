using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Tests.Journey
{
    // The walker only knows the published site. In particular no construction
    // graph, generation verifier or preferred side of a door enters the test.
    internal sealed partial class Passages
    {
        const byte Stone = 16, Temporary = 32, All = 63;
        const byte Entrance = 1, Lock = 2, Shortcut = 4, Sluice = 8;
        internal const float GrazerRadius = 0.31f;
        internal const float BarrelRadius = Foundations.CaskRadius;
        readonly Point origin;
        readonly int width;
        readonly float spacing;
        readonly byte[] barriers;
        readonly float[] floor;
        readonly int[] previous, queue, offsets;
        readonly IIsland site;
        readonly float clearance;
        byte passable;
        List<(Point At, float Radius)> alive;
        readonly Wellhead well;
        readonly Farmstead fold;
        readonly BridgeRails rails;
        readonly float railClearance;
        Woods woods;
        readonly List<Block> facades = new List<Block>();

        internal Passages(IIsland island, Point low, Point high, float step, float padding, bool terrain,
                          bool loaded = false, float maxDepth = .01f)
        {
            site = island;
            clearance = padding;
            spacing = step;
            origin = new Point(MathF.Floor(low.X), MathF.Floor(low.Z));
            width = (int)MathF.Ceiling((high.X - origin.X) / step) + 1;
            int rows = (int)MathF.Ceiling((high.Z - origin.Z) / step) + 1;
            if (width < 3 || rows < 3 || (long)width * rows > 2000000)
                throw new InvalidDataException("District exceeds the walking survey budget");
            int count = width * rows;
            previous = new int[count];
            queue = new int[count];
            barriers = new byte[count];
            offsets = new[] { 1, width, -1, -width, width + 1, width - 1, -width - 1, 1 - width };
            foreach (var wall in site.Walls)
                if (terrain || StandsAboveGround(wall)) Cover(wall.Center, wall.Half, Stone);
            var w = site.Works;
            Door(w.Entrance, Entrance, DoorId.Entrance);
            Door(w.Lock, Lock, DoorId.Lock);
            Door(w.Shortcut, Shortcut, DoorId.Shortcut);
            Door(w.Sluice, Sluice, DoorId.Sluice);
            if (!terrain) return;
            well = new Wellhead(site);

            // Match the fixed counter and rear posts in the contact world.
            // The awning itself clears a standing sailor.
            var stand = TradeStand.Fit(site);
            if (stand.Installed(site))
            {
                Cover(stand.Table.Center, stand.Table.Half, Stone);
                var post = new Point(TradeStand.PostHalf, TradeStand.PostHalf);
                Cover(stand.Post(-1), post, Stone);
                Cover(stand.Post(1), post, Stone);
            }
            foreach (var part in MillShaft.Contacts(site)) Cover(part.Box.Center, part.Box.Half, Stone);
            foreach (var plot in site.Plots)
            {
                facades.Add(plot.Walls);
                Cover(plot.Walls.Center, plot.Walls.Half, Stone);
                // The doorposts project into a passing sailor's shoulder
                // space even when the rest of the facade is clear.
                if (!Interior.Shell(site, plot, out var room)) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    var jamb = room.Jamb(side);
                    facades.Add(jamb);
                    Cover(jamb.Center, jamb.Half, Stone);
                }
            }
            foreach (var tree in site.Trees)
            {
                float r = Rules.Clamp(tree.Height * 0.028f, 0.08f, 0.55f);
                Cover(tree.At, new Point(r, r), Stone);
            }
            Cover(w.Chest, Chest.WorldHalf(w), Stone);
            floor = new float[count];
            Block deck = site.Port.Bridge;
            rails = new BridgeRails(deck);
            railClearance = loaded ? Rules.FreightRadius : padding;
            var harbor = site.Port.Harbor;
            for (int i = 0; i < count; i++)
            {
                if ((barriers[i] & Stone) != 0) continue;
                Point p = At(i);
                if (!BridgeFooting(p, deck) || rails.Crosses(p, p, railClearance))
                {
                    barriers[i] |= Stone;
                    continue;
                }
                // A trader can supply the crew from the pier. Follow the
                // planks, preserving shoulder clearance from both edges.
                if (harbor.OnPier(p))
                {
                    if (MathF.Abs(p.X - harbor.Landing.X) + padding + step / 2 > Harbor.PierHalfWidth)
                        barriers[i] |= Stone;
                    floor[i] = Harbor.Deck;
                }
                else if (deck.Contains(p))
                {
                    // Enter a bridge over its abutments, never up the side
                    // from the bank or the riverbed below the planks.
                    if (MathF.Abs(p.Z - deck.Center.Z) + padding + step / 2 > deck.Half.Z)
                        barriers[i] |= Stone;
                    floor[i] = deck.Top;
                }
                else
                {
                    Surface s = site.Sample(p);
                    if (s.Depth > maxDepth) barriers[i] |= Stone;
                    floor[i] = MathF.Max(s.Y, s.Water - Mechanics.SwimDraft);
                }
            }

            fold = new Farmstead(site);
            for (int i = 0; i < fold.Count; i++)
            {
                var foot = fold[i];
                Cover(foot.At, new Point(foot.Radius, foot.Radius), Stone, (p, y) =>
                    foot.Blocks(p, y, p, y, padding, Mechanics.SailorHeight));
            }

            if (fold.Count > 0)
            {
                float reach = 3.1f + .42f * padding;
                Cover(fold.Center, new Point(reach, reach), Stone, (p, y) =>
                    fold.Roof(p, y, p, y, padding, Mechanics.SailorHeight));
            }
            if (fold.Field is { Raised: true } leaf)
            {
                float extra = padding * (MathF.Abs(leaf.Row.X) + MathF.Abs(leaf.Row.Z) - 1);
                Cover(leaf.Center, leaf.Bounds + new Point(extra, extra), Stone, (p, y) =>
                    leaf.Blocks(p, y, p, y, padding, Mechanics.SailorHeight));
            }

            // Only the walking survey includes props. The independent
            // bypass flood must still prove an unsolved gate from stone.
            void Quay(QuayFitting part)
            {
                var half = new Point(part.Radius, part.Radius);
                Cover(part.Center, half, Stone, (p, y) =>
                    part.Blocks(p, y, p, y, padding, Mechanics.SailorHeight));
            }
            foreach (var (wall, underside) in Wharf.Parts(site.Port.Harbor))
                Cover(wall.Center, wall.Half, Stone, (p, y) =>
                    wall.Contains(p, padding) && y < wall.Top && y + Mechanics.SailorHeight > underside);
            Quay(QuayFitting.Light(site));
            Quay(QuayFitting.Cask(site.Port.Landing));
            for (int i = 0; i < site.Port.Harbor.PierParts; ++i) Quay(QuayFitting.Timber(site, i));

            // Leave room to walk around the planted body on the way
            // to a visitor. The independent bypass flood still uses stone.
            foreach (var home in Guardians.For(site))
                Cover(home.At, new Point(home.Radius, home.Radius), Stone,
                    (p, y) => p.Distance(home.At) < home.Radius + clearance);

            // A rising bank can bring a sailor's head into the eaves
            // even when both feet clear the shaft and coping.
            Cover(well.Center, Wellhead.Bounds, Stone, (p, y) =>
                well.Crosses(p, p, clearance) || well.Blocks(p, y, p, y, clearance, Mechanics.SailorHeight));

            // A watchtower or a surviving outcrop can stand well outside
            // the district wall list. Clip only nearby cells and keep the
            // actual clearance under high roofs and suspended spans.
            var relief = IslandRelief.For(site);
            foreach (var slab in relief.Masonry)
            {
                float extra = padding * (MathF.Abs(slab.Along.X) + MathF.Abs(slab.Along.Z) - 1);
                Cover(slab.Center, slab.Bounds + new Point(extra, extra), Stone, (p, y) =>
                    slab.Blocks(p, y + .22f, p, y + .22f, padding, Mechanics.SailorHeight - .22f));
            }
            foreach (var log in relief.Timber)
                Cover(log.Center, log.Bounds, Stone, (p, y) =>
                    log.Blocks(p, y + .22f, p, y + .22f, padding, Mechanics.SailorHeight - .22f));
            foreach (var rock in relief.Rocks)
            {
                float radius = rock.Radius * 1.42f;
                Cover(rock.Center, new Point(radius, radius), Stone, (p, y) =>
                    rock.Contains(p, padding) && rock.Roof(p, padding) > y);
            }
        }

        // A waypoint on the abutment can still leave the feet on the
        // boards. The landing must clear Go's 45 mm stopping tolerance.
        const float LandingStep = .055f, FreeStep = 4 * Rules.Seconds;

        bool BridgeFooting(Point p, Block deck)
        {
            Point d = p - deck.Center;
            if (MathF.Abs(d.Z) >= deck.Half.Z ||
                MathF.Abs(MathF.Abs(d.X) - deck.Half.X) > spacing * .5f) return true;
            float reach = spacing * .5f + FreeStep;
            for (int i = -1; i <= 1; i++)
            for (int j = 0; j <= 1; j++)
            {
                float x = deck.Center.X + MathF.Sign(d.X) * (deck.Half.X + j * LandingStep);
                var bank = site.Sample(new Point(x, p.Z + i * reach));
                if (bank.Depth > .01f || MathF.Abs(bank.Y - deck.Top) > .22f) return false;
            }
            return true;
        }

        // On a rising bank the first full stride off the boards also
        // climbs the slope beyond the lip. Aim for the measured footing
        // first, so the ordinary approach controller shortens that step.
        void LandOnBank(Point from, List<Point> route)
        {
            Block deck = site.Port.Bridge;
            for (int i = 0; i < route.Count; i++)
            {
                Point to = route[i], delta = to - from;
                int side = MathF.Sign(delta.X);
                float x = deck.Center.X + side * (deck.Half.X + LandingStep);
                if ((x - from.X) * side > 0 && (to.X - x) * side > 0)
                {
                    Point edge = from + delta * ((x - from.X) / delta.X);
                    Point beyond = edge + new Point(side * (FreeStep - LandingStep), 0);
                    if (MathF.Abs(edge.Z - deck.Center.Z) < deck.Half.Z &&
                        site.Sample(beyond).Y - deck.Top > .22f) route.Insert(i++, edge);
                }
                from = to;
            }
        }

        static Point Min(Point a, Point b) => new Point(MathF.Min(a.X, b.X), MathF.Min(a.Z, b.Z));
        static Point Max(Point a, Point b) => new Point(MathF.Max(a.X, b.X), MathF.Max(a.Z, b.Z));

        internal static Passages District(IIsland site, float step, float pad, bool terrain = true)
        {
            Point low = site.Works.Entrance.Center, high = low;
            foreach (var wall in site.Walls)
            {
                low = Min(low, wall.Center - wall.Half);
                high = Max(high, wall.Center + wall.Half);
            }
            var margin = new Point(8, 8);
            return new Passages(site, low - margin, high + margin, step, pad, terrain);
        }

        internal static Passages Crossing(IIsland site, Point from, Point to, bool loaded)
        {
            Block deck = site.Port.Bridge;
            Point margin = deck.Half + new Point(8, 8);
            return new Passages(site, Min(Min(from, to), deck.Center) - margin,
                                Max(Max(from, to), deck.Center) + margin,
                                .25f, Mechanics.SailorRadius + .25f, true, loaded);
        }

        // The whole island for a run, with its furniture and any wall that
        // has come down. Bounds follow the places a run can send somebody.
        internal static Passages Country(IIsland site, RunPlan plan, float pad, bool fallen, int bars = 0,
                                         Point? from = null, Point? target = null)
        {
            Point low = site.Port.Landing, high = low;
            void Reach(Point p) { low = Min(low, p); high = Max(high, p); }
            foreach (var spot in plan.Spots) Reach(spot.At);
            foreach (var bay in plan.Maze.Bays) Reach(bay.At);
            foreach (var p in site.Road) Reach(p);
            if (from.HasValue) Reach(from.Value);
            if (target.HasValue) Reach(target.Value);
            Point margin = new Point(14, 14), size = high - low + margin * 2;
            float step = size.X * size.Z * 4 < 1900000 ? .5f : MathF.Sqrt(size.X * size.Z / 1900000);
            var map = new Passages(site, low - margin, high + margin, step, pad, true, pad > 1);
            map.RunContacts(plan, fallen, bars);
            return map;
        }

        void RunContacts(RunPlan plan, bool fallen = false, int bars = 0)
        {
            Stalls(plan);
            // What the run built between the walls. A floor overhead is no
            // obstacle, and a low step is.
            foreach (var box in plan.Built.All)
            {
                // The hut's deck and approach are connected by measured
                // treads. Its side walls still close the high edge of the bank.
                if (box.Bay < 0 && box.Kind == BuiltKind.Deck) continue;
                if (box.Kind == BuiltKind.Riser && !fallen) continue;
                Cover(box.At, box.Half + new Point(MathF.Abs(box.Travel.X), MathF.Abs(box.Travel.Z)), Stone, (p, y) =>
                    box.Bottom < y + Mechanics.SailorHeight && box.TopAt(p - box.At) > y + Buildings.Step * .8f);
            }
            woods = plan.Woods;
            // The surveyed stems are on every map already.
            foreach (var trunk in woods.Trunks)
                if (!trunk.Surveyed)
                    Cover(trunk.At, new Point(trunk.Radius, trunk.Radius), Stone, (p, y) => p.Distance(trunk.At) < trunk.Radius + clearance);
            foreach (var stone in Stones.For(site, plan).Bodies)
                Cover(stone.At, new Point(stone.Radius, stone.Radius), Stone, (p, y) => p.Distance(stone.At) < stone.Radius + clearance);
            void Wall(Fall fall) => Cover(fall.At, new Point(MathF.Abs(fall.Normal.X), MathF.Abs(fall.Normal.Z)) * Fall.Thick +
                new Point(MathF.Abs(fall.Normal.Z), MathF.Abs(fall.Normal.X)) * Fall.Half, Stone);
            if (fallen) foreach (var fall in plan.Falls) Wall(fall);
            for (int i = 0; i < plan.Bars.Count; i++) if ((bars & 1 << i) != 0) Wall(plan.Bars[i].Wall);
        }

        // From somewhere in the bay to the landing, round the hulls and the piles.
        internal static Passages Swim(IIsland site, Point from, int phase)
        {
            var harbor = site.Port.Harbor;
            Point margin = new Point(26, 12);
            var map = new Passages(site, Min(from, harbor.Landing) - margin, Max(from, harbor.Landing) + margin,
                                   .5f, .42f, true, maxDepth: float.PositiveInfinity);
            var boat = harbor.Passage(phase);
            float z = MathF.Abs(boat.Forward.Z), x = MathF.Abs(boat.Forward.X);
            map.Cover(boat.Center, new Point(harbor.LaunchHalfWidth*z+harbor.LaunchHalfLength*x,
                                             harbor.LaunchHalfWidth*x+harbor.LaunchHalfLength*z), Stone);
            map.Cover(harbor.Ship, new Point(3.3f, Harbor.ShipHalfLength), Stone);
            return map;
        }

        // The last flood around a point, north up: # solid, . reached, ~ not.
        internal string Sketch(Point at, float reach)
        {
            var text = new System.Text.StringBuilder();
            int center = Cell(at), n = (int)MathF.Ceiling(reach / spacing);
            for (int z = n; z >= -n; z--)
            {
                for (int x = -n; x <= n; x++)
                {
                    int i = center + x + z * width;
                    text.Append(x == 0 && z == 0 ? 'o' : (uint)i >= barriers.Length ? ' ' : (barriers[i] & Stone) != 0 ? '#' : previous[i] >= 0 ? '.' : '~');
                }
                text.Append('\n');
            }
            return text.ToString();
        }

        // Every place that cannot be walked to from here with all the gates
        // open, or all but the short way home.
        internal List<Point> Beyond(Point from, IEnumerable<Point> places, bool home = true)
        {
            var cut = new List<Point>();
            passable = (byte)(Entrance | Lock | Sluice | (home ? Shortcut : 0));
            try
            {
                Flood(Nearby(from), passable, diagonal: true);
                foreach (var place in places)
                {
                    bool found = false;
                    int center = Cell(place), reach = (int)MathF.Ceiling(2.5f / spacing);
                    for (int z = -reach; z <= reach && !found; z++)
                    for (int x = -reach; x <= reach && !found; x++)
                    {
                        int i = center + x + z * width;
                        found = (uint)i < previous.Length && previous[i] >= 0;
                    }
                    if (!found) cut.Add(place);
                }
            }
            finally { passable = 0; }
            return cut;
        }

        // A beached hull can stand on a bar cut off by shallow water.
        // Keep the dry survey up to the road. Check the actual spur with
        // a walking body in both directions, without opening the flats to
        // any other journey or granting permission to swim.
        internal bool AcrossShoal(RunPlan plan, bool fallen, Spot hull)
        {
            if (plan.SalvageTrail < 0 || hull.Kind != SpotKind.Wreck || (Wreckage)hull.Arg != Wreckage.Hull)
                return false;
            var trail = plan.Trails[plan.SalvageTrail];
            if (trail.Length < 2 || site.Sample(trail[^1]).Depth > 0 ||
                trail[^1].Distance(hull.At) > hull.Solid + 1.75f) return false;
            int start = Nearby(trail[0]);
            if (previous[start] < 0) return false;
            Point a = At(start), low = a, high = a;
            foreach (Point p in trail) { low = Min(low, p); high = Max(high, p); }
            Point border = new Point(2, 2);
            const float step = .125f;
            var foot = new Passages(site, low - border, high + border, step, Mechanics.SailorRadius, true,
                                    maxDepth: RunPlan.TrailDepth);
            foot.RunContacts(plan, fallen);
            bool wet = false;
            foreach (Point b in trail)
            {
                int from = foot.Cell(a), to = foot.Cell(b);
                if (foot.barriers[from] != 0 || foot.barriers[to] != 0 ||
                    !foot.Straight(from, to) || !foot.Straight(to, from)) return false;
                int count = Math.Max(1, (int)MathF.Ceiling(a.Distance(b) / step));
                for (int j = 1; j <= count; j++)
                {
                    float depth = site.Sample(a + (b - a) * (j / (float)count)).Depth;
                    if (depth > RunPlan.TrailDepth) return false;
                    wet |= depth > .01f;
                }
                a = b;
            }
            return wet;
        }

        // The same walk through whichever gates stand open.
        internal List<Point> Route(Expedition game, Point target, int seat, float open,
                                   List<(Point At, float Radius)> seen)
        {
            passable = 0;
            for (int i = 0; i < 4; i++) if (game[(DoorId)i].Lift >= open) passable |= (byte)(1 << i);
            alive = seen;
            try { return Route(game, target, seat); }
            finally { passable = 0; alive = null; }
        }

        // Isolate one return passage. Otherwise the ordinary walk can
        // silently go through the other lock and back up the wrong side.
        internal float ReturnLength(bool shortcut, bool reverse)
        {
            var w = site.Works;
            Point start = w.Sluice.Along(-3), end = w.Entrance.Along(3);
            passable = shortcut ? Shortcut : Lock;
            try { return reverse ? Length(end, start) : Length(start, end); }
            finally { passable = 0; }
        }

        // How far it is to walk, or infinity. For weighing one way against another.
        internal float Length(Expedition game, Point from, Point to, float open)
        {
            passable = 0;
            for (int i = 0; i < 4; i++) if (game[(DoorId)i].Lift >= open) passable |= (byte)(1 << i);
            try { return Length(from, to); }
            finally { passable = 0; }
        }

        float Length(Point from, Point to)
        {
            try
            {
                float length = 0;
                Point last = from;
                foreach (Point p in Route(from, to)) { length += p.Distance(last); last = p; }
                return length;
            }
            catch (InvalidDataException) { return float.PositiveInfinity; }
        }

        void Stalls(RunPlan plan)
        {
            foreach (var spot in plan.Spots)
                if (spot.Solid > 0)
                    Cover(spot.At, new Point(spot.Solid, spot.Solid), Stone,
                          (p, y) => p.Distance(spot.At) < spot.Solid + clearance);
        }

        internal static Passages Port(IIsland site, RunPlan plan = null)
        {
            Port p = site.Port;
            var margin = new Point(30, 30);
            Point low = Min(Min(p.Landing, p.Counter), Min(p.Exit, p.Bridge.Center));
            Point high = Max(Max(p.Landing, p.Counter), Max(p.Exit, p.Bridge.Center));
            // A half-cell cannot consume the clearance between a shoulder
            // and the corner of a house when straightening a street route.
            var map = new Passages(site, low - margin, high + margin, 0.25f, Mechanics.SailorRadius + 0.25f, true);
            if (plan != null) map.Stalls(plan);
            return map;
        }

        void Cover(Point center, Point half, byte mask, Func<Point, float, bool> occupies = null)
        {
            Point d = (center - origin) * (1 / spacing);
            Point r = (half + new Point(clearance, clearance)) * (1 / spacing);
            int x0 = Math.Max(0, (int)MathF.Ceiling(d.X - r.X));
            int z0 = Math.Max(0, (int)MathF.Ceiling(d.Z - r.Z));
            int x1 = Math.Min(width - 1, (int)MathF.Floor(d.X + r.X));
            int z1 = Math.Min(barriers.Length / width - 1, (int)MathF.Floor(d.Z + r.Z));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int i = z * width + x;
                if (occupies == null || occupies(At(i), floor[i])) barriers[i] |= mask;
            }
        }

        // For the permissive flood omit any run that might be low enough to
        // climb. Include every vertex of the half-metre ground mesh within a
        // capsule radius of the stone, rounded out to the surrounding cells.
        bool StandsAboveGround(Block wall)
        {
            const float radius = Mechanics.SailorRadius;
            Point extent = wall.Half + new Point(radius, radius);
            Point low = (wall.Center - extent) * 2, high = (wall.Center + extent) * 2;
            for (int z = (int)MathF.Floor(low.Z); z <= MathF.Ceiling(high.Z); z++)
            for (int x = (int)MathF.Floor(low.X); x <= MathF.Ceiling(high.X); x++)
                if (site.Sample(new Point(x * 0.5f, z * 0.5f)).Y + radius >= wall.Top) return false;
            return true;
        }

        internal static float HalfDepth(DoorId id) => id == DoorId.Entrance ? GateSize.Outer.HalfDepth :
            id == DoorId.Sluice ? GateSize.Sluice.HalfDepth : GateSize.Grille.HalfDepth;

        void Door(Portal opening, byte mask, DoorId id)
        {
            var normal = new Point(MathF.Abs(opening.Outward.X), MathF.Abs(opening.Outward.Z));
            Point half = normal * HalfDepth(id) + new Point(normal.Z, normal.X) * (opening.HalfWidth - Mechanics.Jamb);
            Cover(opening.Center, half, mask);
        }

        Point At(int i) => origin + new Point(i % width, i / width) * spacing;
        int Index(Point p)
        {
            Point q = (p - origin) * (1 / spacing);
            int x = (int)MathF.Round(q.X), z = (int)MathF.Round(q.Z);
            return (uint)x >= width || (uint)z >= barriers.Length / width ? -1 : z * width + x;
        }

        internal bool Covers(Point p) => Index(p) >= 0;

        int Cell(Point p)
        {
            int i = Index(p);
            if (i < 0) throw new InvalidDataException($"Outside walking survey at {p}");
            return i;
        }

        bool Reached(Point p) => previous[Cell(p)] >= 0;

        // In the deliberately permissive bypass search even a diagonal touch
        // connects cells. Walkable routes require dry shoulders on both sides.
        int Flood(int start, byte open, int goal = -1, bool diagonal = true, bool enclosed = false)
        {
            int blocked = All & ~open;
            Array.Fill(previous, -1);
            if ((barriers[start] & blocked) != 0)
                throw new InvalidDataException($"Blocked walking origin {At(start)} on {site.Seed}");
            previous[start] = start;
            queue[0] = start;
            int tail = 1;
            for (int head = 0; head < tail; head++)
            {
                int i = queue[head];
                if (i == goal) break;
                if (i < width || i >= previous.Length - width || i % width == 0 || i % width == width - 1)
                {
                    if (enclosed) throw new InvalidDataException($"Island {site.Seed} district leaks at {At(i)}");
                    continue;
                }
                for (int d = 0; d < (diagonal ? offsets.Length : 4); d++)
                {
                    int n = i + offsets[d];
                    if (previous[n] >= 0 || (barriers[n] & blocked) != 0) continue;
                    if (floor != null)
                    {
                        if (d >= 4 && ((barriers[i + offsets[d - 4]] |
                            barriers[i + offsets[(d - 3) % 4]]) & blocked) != 0) continue;
                        float length = d < 4 ? spacing : 1.414214f * spacing;
                        if (MathF.Abs(floor[n] - floor[i]) > Maze.LaneGrade * length ||
                            rails.Crosses(At(i), At(n), railClearance)) continue;
                    }
                    previous[n] = i;
                    queue[tail++] = n;
                }
            }
            return tail;
        }

        // A wall-only survey has no ground fittings at the map origin.
        // Settling on a road point can leave a carrier a centimetre inside
        // the turning room beside a rail. They may still step straight out.
        bool Obstructed(Point a, Point b, float pad, bool leaving = false) => floor != null &&
            (well.Crosses(a, b, pad) || rails.Crosses(a, b, railClearance, leaving));

        // A final short approach to an object can be closer than the margin
        // used for a full turn. The last metres still require actual steps.
        int Nearby(Point point, bool leaving = false)
        {
            int center = Cell(point), best = -1;
            float distance = 2 * 2;
            for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 4; x++)
            {
                int i = center + x + z * width;
                if ((uint)i >= barriers.Length || (barriers[i] & ~passable) != 0) continue;
                float d = (At(i) - point).Squared;
                if (d < distance && !Obstructed(point, At(i), MathF.Min(clearance, Mechanics.SailorRadius), leaving))
                {
                    best = i;
                    distance = d;
                }
            }
            if (best < 0) throw new InvalidDataException($"Island {site.Seed} no approach near {point}");
            return best;
        }

        bool Straight(int from, int to)
        {
            Point a = At(from), b = At(to), delta = b - a;
            // The centres of a chain of free cells can pass either
            // side of a trunk while the shortcut clips the bark.
            if (woods != null && woods.Meets(a, b, clearance, out _)) return false;
            foreach (var front in facades)
                if (front.Crosses(a, b, clearance)) return false;
            if (fold.Field is { Raised: true } leaf &&
                leaf.Blocks(a, floor[from], b, floor[to], clearance, Mechanics.SailorHeight)) return false;
            if (fold.Nearby(a, b, clearance))
            {
                if (fold.Roof(a, floor[from], b, floor[to], clearance, Mechanics.SailorHeight)) return false;
                for (int i = 0; i < fold.Count; i++)
                    if (fold[i].Blocks(a, floor[from], b, floor[to], clearance, Mechanics.SailorHeight)) return false;
            }
            if (Obstructed(a, b, clearance) || MeetsBank(from, a, delta)) return false;
            int span = (int)MathF.Ceiling(delta.Length * 4 / spacing);
            int prior = from;
            for (int j = 1; j <= span; j++)
            {
                int cell = Cell(a + delta * (j / (float)span));
                if (cell == prior) continue;
                if ((barriers[cell] & ~passable) != 0 || MeetsBank(cell, a, delta) ||
                    MathF.Abs(floor[cell] - floor[prior]) >
                    Maze.LaneGrade * At(cell).Distance(At(prior))) return false;
                if (cell / width != prior / width && cell % width != prior % width &&
                    ((barriers[cell / width * width + prior % width] & ~passable) != 0 ||
                     (barriers[prior / width * width + cell % width] & ~passable) != 0)) return false;
                prior = cell;
            }
            return true;
        }

        internal List<Point> Route(Expedition game, Point target, int seat)
        {
            for (int i = 0; i < barriers.Length; i++) barriers[i] &= All ^ Temporary;
            void Avoid(Body body, float radius)
            {
                if (body.Active) Cover(body.Position, new Point(radius, radius), Temporary);
            }
            Avoid(game[BodyId.Ballast], Mechanics.BallastHalf);
            Avoid(game[BodyId.Barrel], BarrelRadius);
            Avoid(game[BodyId.Grazer], GrazerRadius);
            Avoid(game[BodyId.Hunter], 0.38f);
            for (int i = 0; i < Rules.Crew; i++)
                if (i != seat) Avoid(game.Seat(i).Body, Mechanics.SailorRadius);

            if (alive != null)
                foreach (var body in alive) Cover(body.At, new Point(body.Radius, body.Radius), Temporary);
            return Route(game[seat].Position, target);
        }

        // A fresh local walk from where the sailor stands, with the same
        // bodies avoided and the occupants of the blocked passage.
        internal static List<Point> Detour(Expedition game, Point target, int seat,
                                           List<(Point At, float Radius)> occupants)
        {
            Point from = game[seat].Position, margin = new Point(12, 12);
            var map = new Passages(game.Island, Min(from, target) - margin, Max(from, target) + margin,
                                   .25f, Mechanics.SailorRadius + .1f, true, game.HeldBy(seat));
            // Yielding to a passer-by leaves the run’s
            // undergrowth, shutters and fallen masonry in place.
            if (game.HuntPlan != null && game.Hunt != null)
            {
                int bars = 0;
                for (int i = 0; i < game.HuntPlan.Bars.Count; i++)
                    if (game.Hunt.Barred(i)) bars |= 1 << i;
                map.RunContacts(game.HuntPlan, game.Hunt.Awake, bars);
            }
            foreach (var body in occupants)
                map.Cover(body.At, new Point(body.Radius, body.Radius), Stone);
            return map.Route(game, target, seat);
        }

        internal List<Point> Around(Point from, Point target, Point obstacle, float radius)
        {
            Cover(obstacle, new Point(radius, radius), Temporary);
            try { return Route(from, target); }
            finally
            {
                for (int i = 0; i < barriers.Length; i++) barriers[i] &= All ^ Temporary;
            }
        }

        internal List<Point> Route(Point from, Point target)
        {
            int start = Nearby(from, true), end = Nearby(target);
            Flood(start, passable, end);
            if (previous[end] < 0)
                throw new InvalidDataException($"Island {site.Seed} no walk from {from} to {target} " +
                    $"with {clearance:F2} m clearance ({At(start)} to {At(end)})");

            var path = new List<int> { end };
            while (path[path.Count - 1] != start) path.Add(previous[path[path.Count - 1]]);
            path.Reverse();
            var points = new List<Point>();
            if (from.Distance(At(start)) > 0.05f) points.Add(At(start));
            for (int a = 0; a + 1 < path.Count;)
            {
                int b = a + 1;
                while (b + 1 < path.Count && Straight(path[a], path[b + 1])) b++;
                points.Add(At(path[b]));
                a = b;
            }
            if (points.Count == 0 || target.Distance(points[points.Count - 1]) > 0.02f)
                points.Add(target);
            LandOnBank(from, points);
            Point prior = from;
            foreach (var p in points)
            {
                if (Obstructed(prior, p, MathF.Min(clearance, Mechanics.SailorRadius), prior.Equals(from)))
                    throw new InvalidDataException($"Island {site.Seed} through a fitting from {prior} to {p}");
                prior = p;
            }
            return points;
        }

        internal static int Survey(IIsland site)
        {
            Works w = site.Works;
            void Check(bool ok, string reason)
            {
                if (!ok) throw new InvalidDataException($"Island {site.Seed} {reason}");
            }
            void Sill(Portal opening, DoorId id, float travel)
            {
                int intervals = (int)MathF.Ceiling(2 * opening.HalfWidth / 0.25f);
                for (int i = 0; i <= intervals; i++)
                for (int side = -1; side <= 1; side++)
                {
                    float along = opening.HalfWidth * (2f * i / intervals - 1);
                    Point p = opening.Along(side * HalfDepth(id)) + opening.Outward.Right * along;
                    float gap = opening.Base - site.Sample(p).Y;
                    if (gap >= Mechanics.SailorHeight || gap + travel <= Mechanics.SailorHeight)
                        throw new InvalidDataException($"Island {site.Seed} {id} gap {gap:F3} m at {p}");
                }
            }
            Sill(w.Entrance, DoorId.Entrance, Mechanics.EntranceTravel);
            Sill(w.Lock, DoorId.Lock, Mechanics.LockTravel);
            Sill(w.Shortcut, DoorId.Shortcut, Mechanics.LockTravel);
            Sill(w.Sluice, DoorId.Sluice, Mechanics.SluiceTravel);
            // Cover a quarter-metre cell only when the square inscribed in the
            // sailor capsule meets stone everywhere in it. Omit trees and slopes.
            const float step = 0.25f;
            float pad = Mechanics.SailorRadius / MathF.Sqrt(2) - step / 2 - 0.02f;
            var rough = District(site, step, pad, false);
            int outside = rough.Cell(w.Entrance.Along(-3));
            rough.Flood(outside, 0);
            Check(!rough.Reached(w.Pan) && !rough.Reached(w.Plate) && !rough.Reached(w.Chest),
                "perimeter bypass");
            rough.Flood(outside, Entrance);
            Check(rough.Reached(w.Pan) && rough.Reached(w.Ballast) && !rough.Reached(w.Plate)
                && !rough.Reached(w.Chest), "lock bypass or missing pressure court");
            rough.Flood(outside, Entrance | Lock | Shortcut);
            Check(rough.Reached(w.Plate) && !rough.Reached(w.Latch) && !rough.Reached(w.Chest),
                "sluice bypass or missing inner court");
            rough.Flood(rough.Cell(w.Lock.Along(4)), Entrance | Sluice, enclosed: true);
            Check(rough.Reached(w.Shortcut.Along(4)) && rough.Reached(w.Plate)
                && !rough.Reached(w.Pan) && !rough.Reached(w.Ballast) && !rough.Reached(w.Lock.Along(-4))
                && !rough.Reached(w.Shortcut.Along(-4)) && !rough.Reached(w.Entrance.Center)
                && rough.previous[outside] < 0, "leaking upper court");

            // Count dry square metres behind the lock with a body margin.
            // Intersect with the sealed interior so the approach never pays.
            var walk = District(site, 1, Mechanics.SailorRadius + 0.5f);
            walk.Cover(w.Barrel, new Point(BarrelRadius, BarrelRadius), Stone);
            for (int i = 0; i < walk.floor.Length; i++)
                if (walk.floor[i] < Harbor.Sea + 0.5f) walk.barriers[i] |= Stone;
            int low = walk.Cell(w.Lock.Along(-4));
            int count = walk.Flood(low, Lock, diagonal: false);
            Check(walk.Reached(w.Lock.Along(4)) && walk.Reached(w.Plate) && !walk.Reached(w.Latch),
                "unusable unlocked district");
            int area = 0;
            for (int j = 0; j < count; j++)
                if (rough.Reached(walk.At(walk.queue[j]))) area++;
            walk.Flood(low, Shortcut, diagonal: false);
            Check(walk.Reached(w.Plate), "unusable shortcut");
            return area;
        }
    }
}
