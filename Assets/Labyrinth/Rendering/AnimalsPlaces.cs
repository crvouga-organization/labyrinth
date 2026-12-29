using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Art;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Somewhere to sit, and which way a bird faces on it with no wind to turn to.
    public readonly struct Perch
    {
        public readonly Vector3 At;
        public readonly float Yaw;
        public readonly bool Ground;
        public readonly float Lift;     // how far over the straight way to its circles a bird must climb to clear the land
        public Perch(Vector3 at, float yaw, bool ground = false, float lift = 0) { At = at; Yaw = yaw; Ground = ground; Lift = lift; }
        public Point Level => new Point(At.X, At.Z);
    }

    // Where each kind has its living on this island, read from the survey
    // once: dry sand and wet sand, posts and rocks, the tops of the old walls,
    // a door where grain is thrown. Every host reads the same.
    public sealed class AnimalPlaces
    {
        public readonly IIsland Island;
        public readonly RunPlan Plan;
        public readonly Maze Maze;
        public readonly ThemeCard Fate;
        public readonly float Plenty;   // of small life, for what has become of the island
        public readonly List<Perch> Gulls = new List<Perch>(), Crows = new List<Perch>();
        public readonly List<Point> Shore = new List<Point>();  // dry sand by the water
        public readonly List<(Point Sand, Point Water)> Burrows = new List<(Point, Point)>();
        public readonly List<Point[]> Yards = new List<Point[]>();  // for each hen, the few places she goes between
        public readonly List<Point> Nests = new List<Point>();      // and where she goes in for the night, by the door
        public readonly List<Point> Beat = new List<Point>();       // the dog's way through the town
        public readonly List<(Point At, float Radius)> Shoals = new List<(Point, float)>();
        public readonly List<int> Stops = new List<int>();          // where on it there is something to see to
        public readonly List<Perch> Waders = new List<Perch>();     // where the road is flooded, feet in the water
        public readonly List<(Point Bank, Point Water)> Banks = new List<(Point, Point)>(); // beside it, and the way in

        internal readonly QuayFlight Quay;
        readonly Stones stones;
        readonly ulong seed;

        // Whatever stands on the ground, by squares of eight metres.
        readonly struct Solid
        {
            public readonly Block Box;
            public readonly Point At;
            public readonly float Pad;  // of a round one, its radius; of a box, how much wider it counts
            public readonly bool Round;
            public Solid(Block box, float pad) { Box = box; At = box.Center; Pad = pad; Round = false; }
            public Solid(Point at, float radius) { Box = default; At = at; Pad = radius; Round = true; }
            public bool Meets(Point p, float pad) => Round ? (p - At).Squared < (Pad + pad) * (Pad + pad) : Box.Contains(p, Pad + pad);
        }
        const float Square = 8;
        readonly Dictionary<long, List<Solid>> solids = new Dictionary<long, List<Solid>>();
        static long Key(int x, int z) => ((long)x << 32) | unchecked((uint)z * 397u);

        public AnimalPlaces(IIsland island, RunPlan plan, CancellationToken token = default)
        {
            Island = island; Plan = plan; Maze = Maze.For(island); stones = Stones.For(island, plan); seed = Rules.Stream(island.Seed, 0xa91a15);
            Fate = Themes.Card(plan?.Theme ?? default);
            Plenty = Rules.Clamp(1 - .75f * Fate.Snow - .7f * Fate.Ash, .2f, 1);
            foreach (var plot in island.Plots) Stand(new Solid(plot.Walls, .35f), plot.Walls.Half);
            foreach (var (wall, _) in island.MasonryBlocks()) Stand(new Solid(wall, 0), wall.Half);
            foreach (var tree in island.Trees) Stand(new Solid(tree.At, .7f), default);
            if (plan != null) foreach (var spot in plan.Spots) Stand(new Solid(spot.At, spot.Solid + .3f), default);
            var port = island.Port;
            Stand(new Solid(port.Bridge, .3f), port.Bridge.Half);
            foreach (var at in new[] { port.Well, port.Counter, port.Seller, port.Wheel, port.Beacon }) Stand(new Solid(at, 1.5f), default);
            Coast(token);
            token.ThrowIfCancellationRequested();
            if (port.Harbor.Wharf.Count > 0) Quay = new QuayFlight(island);
            Posts();
            Walls();
            Town();
            Flood();
        }

        void Stand(in Solid solid, Point half)
        {
            float reach = solid.Pad + 1;    // nobody asks for more room than that
            Point a = solid.At - half, b = solid.At + half;
            for (int x = (int)Floor((a.X - reach) / Square); x <= (int)Floor((b.X + reach) / Square); x++)
            for (int z = (int)Floor((a.Z - reach) / Square); z <= (int)Floor((b.Z + reach) / Square); z++)
            {
                if (!solids.TryGetValue(Key(x, z), out var list)) solids.Add(Key(x, z), list = new List<Solid>());
                list.Add(solid);
            }
        }

        bool Bare(Point p, float pad)
        {
            if (solids.TryGetValue(Key((int)Floor(p.X / Square), (int)Floor(p.Z / Square)), out var list))
                foreach (var solid in list) if (solid.Meets(p, pad)) return false;
            return true;
        }

        float Level(Point p, out float water) { var s = Island.Sample(p); water = s.Water; return s.Y; }

        float Grade(Point p)
        {
            const float e = .6f;
            float x = Island.Sample(p + new Point(e, 0)).Y - Island.Sample(p - new Point(e, 0)).Y, z = Island.Sample(p + new Point(0, e)).Y - Island.Sample(p - new Point(0, e)).Y;
            return Sqrt(x * x + z * z) / (2 * e);
        }

        // Dry, level enough, and nothing built or grown on it.
        public bool Open(Point p, float pad, float steepest = .3f)
        {
            if (!Bare(p, pad)) return false;
            float y = Level(p, out float water);
            return water <= y && y >= Harbor.Sea + .03f && Grade(p) <= steepest && !Island.Port.Harbor.OnPier(p) && !stones.Blocked(p, y, pad);
        }

        public bool Clear(Point a, Point b, float pad, float steepest = .3f)
        {
            int steps = Math.Max(1, (int)Ceiling(a.Distance(b) / .4f));
            for (int i = 0; i <= steps; i++) if (!Open(a + (b - a) * (i / (float)steps), pad, steepest)) return false;
            return true;
        }

        static bool Apart(List<Perch> taken, Vector3 at, float gap)
        {
            foreach (var t in taken) if (Vector3.DistanceSquared(t.At, at) < gap * gap) return false;
            return true;
        }

        // The beach about the landing, in steps of two metres.
        void Coast(CancellationToken token)
        {
            var landing = Island.Port.Landing;
            var harbor = Island.Port.Harbor;
            var found = new List<(float Order, Point At)>();
            for (int j = -34; j <= 34; j++)
            {
                token.ThrowIfCancellationRequested();
                for (int i = -40; i <= 40; i++)
                {
                    ulong key = Rules.Stream(seed, (ulong)((j + 64) * 256 + i + 64));
                    var p = landing + new Point(i * 2 + Rules.Unit(key, 1) - .5f, j * 2 + Rules.Unit(key, 2) - .5f);
                    float y = Level(p, out float water);
                    if (y > Harbor.Sea + 1.3f || y < Harbor.Sea - 2.2f) continue;
                    found.Add((Rules.Unit(key, 3), p));
                }
            }
            found.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.At.X.CompareTo(b.At.X));
            foreach (var (_, p) in found)
            {
                float y = Level(p, out float water), over = y - Harbor.Sea;
                if (over > .14f && over < 1.1f && Shore.Count < 90 && Grade(p) < .24f && Open(p, .3f)) Shore.Add(p);
                if (over > .06f && over < .45f && Burrows.Count < 12 && Fate.Snow < .5f && Grade(p) < .22f && Open(p, .25f) && Down(p, out var sea))
                {
                    bool own = true;
                    foreach (var b in Burrows) own &= b.Sand.Distance(p) > 3 && b.Water.Distance(sea) > 1.6f;
                    if (own) Burrows.Add((p, sea));
                }
                if (over < -.55f && over > -1.7f && Shoals.Count < 4 && Fate.Snow < .5f && !harbor.OnPier(p) && p.Distance(harbor.Ship) > 14)
                {
                    bool own = true;
                    foreach (var s in Shoals) own &= s.At.Distance(p) > 14;
                    float radius = own ? Water(p, 3.4f) : 0;
                    if (radius > 1.2f) Shoals.Add((p, radius));
                }
            }
        }

        // How wide the water about a point is deep enough for a shoal.
        float Water(Point p, float most)
        {
            float radius = most;
            for (int k = 0; k < 12; k++)
            {
                var way = Point.Forward(k * PI / 6);
                float r = 0;
                while (r < radius) { float y = Level(p + way * (r + .4f), out _); if (y > Harbor.Sea - .42f) break; r += .4f; }
                radius = Min(radius, r);
            }
            return radius - .3f;
        }

        // Straight down the sand to where a crab is out of sight.
        bool Down(Point p, out Point sea)
        {
            sea = default;
            for (int k = 0; k < 16; k++)
            {
                var way = Point.Forward(k * PI / 8);
                float last = Level(p, out _);
                for (float r = .5f; r < 11; r += .5f)
                {
                    var q = p + way * r;
                    float y = Level(q, out _);
                    if (y > last + .02f || stones.Blocked(q, y, .2f)) break;
                    last = y;
                    if (y > Harbor.Sea - .42f) continue;
                    if (sea.Equals(default(Point)) || p.Distance(sea) > r) sea = q;
                    break;
                }
            }
            return !sea.Equals(default(Point)) && !Island.Port.Harbor.OnPier(sea);
        }

        void Posts()
        {
            var port = Island.Port;
            var harbor = port.Harbor;
            for (int i = 0; i < harbor.Piles; i++)
            {
                int side = i <= harbor.Bays ? -1 : 1, bay = i % (harbor.Bays + 1);
                var at = QuayFitting.Station(harbor, side, bay);
                float top = Harbor.Deck + (bay == QuayFitting.Mast(harbor, side) ? QuayFitting.MastHeight : QuayFitting.Head(Island.Seed, side, bay));
                // A wing cannot open on a piling under the overhang.
                // Each trestle with a roof offers a place on its cap.
                if (Quay != null && Quay.Ridge(side, bay, out var roof)) Gulls.Add(roof);
                else Gulls.Add(new Perch(new Vector3(at.X, top, at.Z), side * PI / 2));
            }
            if (harbor.Davits)
            {
                for (int hand = -1; hand <= 1; hand += 2)
                for (int mast = 0; mast < 2; mast++)
                    Gulls.Add(new Perch(Spreader.Seat(harbor, mast == 1, hand), 0));
            }
            // The broad yards of the original ship.
            else foreach (float across in new[] { -1.02f, -.62f, .62f, 1.02f }) for (int k = 0; k < 2; k++)
            {
                float height = k == 0 ? 11.95f : 14.15f, up = .754f * height, foot = k == 0 ? .85f : -4.65f;
                Gulls.Add(new Perch(new Vector3(harbor.Ship.X + across, Harbor.Deck + up + .065f, harbor.Ship.Z + foot - (up - 1.9f) * .052f), 0));
            }
            // Rocks that stand clear of the sea.
            foreach (var stone in stones.All)
                if (stone.Site is StoneSite.Surf or StoneSite.Head && stone.Top > Harbor.Sea + .3f && stone.Radius > .28f && stone.Top - stone.Y > .3f && stone.At.Distance(port.Landing) < 130 && Gulls.Count < 60)
                {
                    var at = new Vector3(stone.At.X, stone.Top - .02f, stone.At.Z);
                    if ((Quay == null || Quay.Open(at)) && Apart(Gulls, at, 1.2f)) Gulls.Add(new Perch(at, stone.Yaw));
                }
            for (int i = 0; i < Shore.Count && Gulls.Count < 96; i++)
            {
                var p = Shore[i];
                var at = new Vector3(p.X, Island.Sample(p).Y, p.Z);
                if ((Quay == null || Quay.Open(at)) && Apart(Gulls, at, 1.7f)) Gulls.Add(new Perch(at, Rules.Unit(seed, (ulong)(900 + i)) * 2 * PI, true));
            }
        }

        // The tops of the ancient walls, nearest the way in first.
        void Walls()
        {
            var gate = Island.Works.Entrance;
            var walls = new List<(float Gap, int Wall)>();
            var all = Island.FittedWalls();
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (Min(b.Half.X, b.Half.Z) < .3f || Max(b.Half.X, b.Half.Z) < 1.5f) continue;
                float rise = b.Top - Island.Sample(b.Center).Y;
                if (rise < 1.6f || Maze != null && !Beside(b)) continue;
                // The low ones first: a crow fifteen metres up is a speck.
                walls.Add((b.Center.Distance(gate.Center) + 9 * Max(0, rise - 4), i));
            }
            walls.Sort((a, b) => a.Gap != b.Gap ? a.Gap.CompareTo(b.Gap) : a.Wall.CompareTo(b.Wall));
            for (int n = 0; n < walls.Count && Crows.Count < 220; n++)
            {
                var b = all[walls[n].Wall];
                bool along = b.Half.X > b.Half.Z;
                float far = Max(b.Half.X, b.Half.Z) - .8f;
                for (int k = -1; k <= 1; k += 2)
                {
                    float t = far * k * (.25f + .7f * Rules.Unit(seed, (ulong)(4000 + walls[n].Wall * 2 + (k + 1) / 2)));
                    // At the edge, where whoever walks below sees it and it sees them.
                    float edge = Min(b.Half.X, b.Half.Z) - .14f, side = Rules.Unit(seed, (ulong)(5000 + n)) > .5f ? 1 : -1;
                    for (int turn = 0; turn < 2; turn++, side = -side)
                    {
                        var below = b.Center + (along ? new Point(t, side * (edge + 1.2f)) : new Point(side * (edge + 1.2f), t));
                        float head = all.Profile(walls[n].Wall).Head(b.Center + (along ? new Point(t, 0) : new Point(0, t)));
                        if (!Buried(all, below, head - 1)) break;
                    }
                    var p = b.Center + (along ? new Point(t, side * edge) : new Point(side * edge, t));
                    float y = all.Profile(walls[n].Wall).Head(p);
                    var at = new Vector3(p.X, y, p.Z);
                    if (Buried(all, p, y) || !Apart(Crows, at, 1.4f)) continue;
                    Crows.Add(new Perch(at, along ? side > 0 ? 0 : PI : side * PI / 2));
                }
            }
        }

        // Under a higher wall that crosses this one.
        static bool Buried(IReadOnlyList<Block> all, Point p, float top)
        {
            for (int i = 0; i < all.Count; i++)
                if (all[i].Contains(p, .3f) && all.Profile(i).Head(p) > top + .02f) return true;
            return false;
        }

        bool Beside(Block b)
        {
            foreach (var way in Maze.Ways) if (Maze.Contains(b.Center + way * 3)) return true;
            return false;
        }

        void Town()
        {
            var port = Island.Port;
            if (port.Abandoned) return;
            Rounds();

            // Hens go where somebody throws them something: the farm, the mill, the garden, the inn.
            var doors = new List<(int Order, Point At, Point Out)>();
            for (int i = 0; i < Island.Plots.Count; i++)
            {
                var plot = Island.Plots[i];
                int order = plot.Use switch { Trade.Grain => 0, Trade.Garden => 1, Trade.Mill => 2, Trade.Inn => 3, _ => 9 };
                if (order < 9) doors.Add((order * 100 + i, plot.Door, (plot.Door - plot.Walls.Center).Unit));
            }
            doors.Sort((a, b) => a.Order.CompareTo(b.Order));
            int hens = Math.Max(2, (int)Round(7 * Plenty)), flocks = 0;
            foreach (var (order, door, way) in doors)
            {
                if (flocks == 2) break;
                int before = Yards.Count;
                for (int side = 0; side < 6 && Yards.Count - before < (flocks == 0 ? hens : hens / 2); side++)
                {
                    var middle = door + way * (3.2f + 1.9f * (side / 2)) + way.Right * ((side & 1) == 0 ? 2.1f : -2.1f);
                    var spots = Patch(middle, 1.5f, 5, .16f, (ulong)(order * 8 + side));
                    if (spots == null) continue;
                    // The nearest place along the wall that she can walk to and nobody has.
                    var nest = spots[0];
                    foreach (var q in spots) if (q.Distance(door) < nest.Distance(door)) nest = q;
                    for (int k = 0; k < 12; k++)
                    {
                        var p = door + way * .5f + way.Right * ((.95f + .3f * (k / 2)) * ((k & 1) == 0 ? 1 : -1));
                        bool free = true;
                        foreach (var q in Nests) free &= q.Distance(p) > .25f;
                        foreach (var q in spots) free = free && Clear(q, p, .12f);
                        if (free) { nest = p; break; }
                    }
                    Yards.Add(spots); Nests.Add(nest);
                }
                if (Yards.Count > before) flocks++;
            }
        }

        // The dog's round: from the counter past the doors and the well to where
        // the road leaves for the maze, each time the short way over open ground.
        void Rounds()
        {
            const int side = 57;
            var port = Island.Port;
            Point low = port.Center - new Point(side / 2, side / 2);
            Point At(int k) => low + new Point(k % side, k / side);
            // 0 not looked at, 1 open, 2 not.
            var known = new byte[side * side];
            bool Free(int k) { if (known[k] == 0) known[k] = (byte)(Open(At(k), .42f, .42f) ? 1 : 2); return known[k] == 1; }
            // It lies down there, so rather a few steps further on than over a bump, a crest or a bank. In metres of that.
            float Rough(Point p)
            {
                float y = Island.Sample(p).Y, bump = 0, tilt = 0;
                for (int d = 0; d < 4; d++)
                {
                    Point to = Point.Forward(d * PI / 4) * .45f;
                    float a = Island.Sample(p + to).Y, b = Island.Sample(p - to).Y;
                    bump = Max(bump, Abs((a + b) * .5f - y)); tilt = Max(tilt, Abs(a - b) / .9f);
                }
                return 40 * bump + 12 * Max(0, tilt - .1f);
            }
            int Near(Point p)
            {
                int best = -1; float least = float.MaxValue;
                for (int k = 0; k < known.Length; k++)
                {
                    float gap = At(k).Distance(p);
                    if (gap >= 5.5f || gap >= least || !Free(k) || (gap += Rough(At(k))) >= least) continue;
                    least = gap; best = k;
                }
                return best;
            }
            var stops = new List<Point> { port.Counter };
            for (int i = 0; i < Island.Plots.Count && stops.Count < 5; i++)
            {
                var plot = Island.Plots[i];
                if (plot.Door.Distance(port.Center) < side * .45f) stops.Add(plot.Door + (plot.Door - plot.Walls.Center).Unit * 2.4f);
            }
            stops.Add(port.Well);
            Point way = port.Center;
            foreach (var p in Island.Road) if (p.Distance(port.Center) < side * .42f && p.Distance(Island.Works.Entrance.Center) < way.Distance(Island.Works.Entrance.Center)) way = p;
            stops.Add(way);
            int from = -1;
            var back = new int[side * side];
            var line = new Queue<int>();
            foreach (var stop in stops)
            {
                int to = Near(stop);
                if (to < 0 || to == from) continue;
                if (from < 0) { Beat.Add(At(to)); Stops.Add(0); from = to; continue; }
                Array.Fill(back, -1);
                back[from] = from; line.Clear(); line.Enqueue(from);
                while (line.Count > 0 && back[to] < 0)
                {
                    int k = line.Dequeue(), x = k % side, z = k / side;
                    for (int d = 0; d < 8; d++)
                    {
                        // Straight on before slantwise, and never between two corners.
                        int dx = d < 4 ? (d == 0 ? 1 : d == 1 ? -1 : 0) : (d & 1) * 2 - 1, dz = d < 4 ? (d == 2 ? 1 : d == 3 ? -1 : 0) : (d >> 1 & 1) * 2 - 1;
                        if (x + dx < 0 || x + dx >= side || z + dz < 0 || z + dz >= side) continue;
                        int n = k + dx + dz * side;
                        if (back[n] >= 0 || !Free(n) || d > 3 && (!Free(k + dx) || !Free(k + dz * side))) continue;
                        back[n] = k; line.Enqueue(n);
                    }
                }
                if (back[to] < 0) continue;
                var path = new List<Point>();
                for (int k = to; k != from; k = back[k]) path.Add(At(k));
                path.Reverse();
                // Cut off what corners can be cut.
                Point here = Beat[Beat.Count - 1];
                for (int i = 0; i < path.Count; )
                {
                    int far = i;
                    while (far + 1 < path.Count && far - i < 9 && Clear(here, path[far + 1], .38f, .46f)) far++;
                    Beat.Add(here = path[far]);
                    i = far + 1;
                }
                Stops.Add(Beat.Count - 1);
                from = to;
            }
            if (Stops.Count < 2) { Beat.Clear(); Stops.Clear(); }
        }

        // What a flood has left on the road draws herons and frogs. It is a
        // hand deep at most, and dry where the ground under it rises.
        void Flood()
        {
            if (Plan == null || Fate.Cold) return;
            for (int i = 0; i < Plan.Pools.Count; i++)
            {
                var pool = Plan.Pools[i];
                int here = Waders.Count, start = (int)(Rules.Unit(seed, (ulong)(0x7000 + i)) * 18);
                for (int k = 0; k < 18; k++)
                {
                    ulong own = Rules.Stream(seed, (ulong)(0x7100 + i * 32 + k));
                    var way = Point.Forward((start + k * 7 % 18) * PI / 9);
                    var p = pool.At + way * (pool.Radius * (.3f + .5f * Rules.Unit(own, 2)));
                    float floor = Level(p, out _), deep = pool.Y - floor;
                    var foot = new Vector3(p.X, floor, p.Z);
                    if (Waders.Count - here < 2 && deep > .04f && deep < .4f && Bare(p, .4f) && Apart(Waders, foot, 2.2f)) Waders.Add(new Perch(foot, Rules.Unit(own, 3) * 2 * PI, true));
                    if (Banks.Count >= 14) continue;
                    // From the first dry ground outside it back to where a frog is out of sight.
                    float dry = -1, wet = -1;
                    for (float r = pool.Radius + 2; r > 0 && wet < 0; r -= .15f)
                    {
                        deep = pool.Y - Level(pool.At + way * r, out _);
                        if (r > pool.Radius || deep < -.02f) dry = r; else if (deep > .075f) wet = r;
                    }
                    if (dry < 0 || wet < 0 || dry - wet > 2.6f) continue;
                    Point bank = pool.At + way * (dry + .15f), water = pool.At + way * wet;
                    bool alone = Bare(bank, .15f) && Bare(water, .15f) && Grade(bank) < .5f;
                    foreach (var b in Banks) alone &= b.Bank.Distance(bank) > 1.2f;
                    if (alone) Banks.Add((bank, water));
                }
            }
        }

        // A few places near one another with nothing between any two of them.
        Point[] Patch(Point middle, float reach, int count, float pad, ulong key)
        {
            var spots = new List<Point>();
            for (ulong k = 0; k < 40 && spots.Count < count; k++)
            {
                ulong own = Rules.Stream(seed, 0x9000 + key * 64 + k);
                var p = middle + Point.Forward(Rules.Unit(own, 1) * 2 * PI) * (reach * Sqrt(Rules.Unit(own, 2)));
                if (!Open(p, pad)) continue;
                bool all = true;
                foreach (var q in spots) all &= q.Distance(p) > .45f && Clear(p, q, pad);
                if (all) spots.Add(p);
            }
            return spots.Count >= 3 ? spots.ToArray() : null;
        }
    }
}
