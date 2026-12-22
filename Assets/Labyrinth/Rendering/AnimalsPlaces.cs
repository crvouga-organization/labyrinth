using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Somewhere to sit, and which way a bird faces on it with no wind to turn to.
    public readonly struct Perch
    {
        public readonly Vector3 At;
        public readonly float Yaw;
        public readonly bool Ground;
        public Perch(Vector3 at, float yaw, bool ground = false) { At = at; Yaw = yaw; Ground = ground; }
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
        public readonly List<Point> Beat = new List<Point>();       // the dog's way through the town
        public readonly List<(Point At, float Radius)> Shoals = new List<(Point, float)>();
        public readonly Point Mat;      // where the dog lies

        readonly Stones stones;
        readonly ulong seed;

        public AnimalPlaces(IIsland island, RunPlan plan, CancellationToken token = default)
        {
            Island = island; Plan = plan; Maze = Maze.For(island); stones = Stones.For(island, plan); seed = Rules.Stream(island.Seed, 0xa91a15);
            Fate = Themes.Card(plan?.Theme ?? default);
            Plenty = Rules.Clamp(1 - .75f * Fate.Snow - .7f * Fate.Ash, .2f, 1);
            Coast(token);
            Posts();
            Walls();
            Town();
            Mat = Beat.Count > 0 ? Beat[0] : island.Port.Center;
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
            float y = Level(p, out float water);
            if (water > y || y < Harbor.Sea + .03f || Grade(p) > steepest) return false;
            foreach (var plot in Island.Plots) if (plot.Walls.Contains(p, pad + .35f)) return false;
            foreach (var wall in Island.FittedWalls()) if (wall.Contains(p, pad)) return false;
            var port = Island.Port;
            if (port.Bridge.Contains(p, pad + .3f) || new Harbor(port.Landing).OnPier(p)) return false;
            foreach (var at in new[] { port.Well, port.Counter, port.Seller, port.Wheel, port.Beacon }) if ((p - at).Squared < (pad + 1.5f) * (pad + 1.5f)) return false;
            foreach (var tree in Island.Trees) if ((p - tree.At).Squared < (pad + .7f) * (pad + .7f)) return false;
            if (stones.Blocked(p, y, pad)) return false;
            if (Plan != null) foreach (var spot in Plan.Spots) if ((p - spot.At).Squared < (pad + spot.Solid + .3f) * (pad + spot.Solid + .3f)) return false;
            return true;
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
            var harbor = new Harbor(landing);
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
            return !sea.Equals(default(Point)) && !new Harbor(Island.Port.Landing).OnPier(sea);
        }

        void Posts()
        {
            var port = Island.Port;
            var harbor = new Harbor(port.Landing);
            for (int i = 0; i < QuayFitting.Piles; i++)
            {
                int side = i <= QuayFitting.Bays ? -1 : 1, bay = i % (QuayFitting.Bays + 1);
                var at = QuayFitting.Station(port.Landing, side, bay);
                float top = Harbor.Deck + (bay == QuayFitting.Mast(side) ? QuayFitting.MastHeight : QuayFitting.Head(Island.Seed, side, bay));
                Gulls.Add(new Perch(new Vector3(at.X, top, at.Z), side * PI / 2));
            }
            // The yards of the ship at her moorings.
            foreach (float across in new[] { -1.02f, -.62f, .62f, 1.02f }) for (int k = 0; k < 2; k++)
            {
                float height = k == 0 ? 11.95f : 14.15f, up = .754f * height, foot = k == 0 ? .85f : -4.65f;
                Gulls.Add(new Perch(new Vector3(harbor.Ship.X + across, Harbor.Deck + up + .065f, harbor.Ship.Z + foot - (up - 1.9f) * .052f), 0));
            }
            // Rocks that stand clear of the sea.
            foreach (var stone in stones.All)
                if (stone.Site is StoneSite.Surf or StoneSite.Head && stone.Top > Harbor.Sea + .3f && stone.Radius > .28f && stone.Top - stone.Y > .3f && stone.At.Distance(port.Landing) < 130 && Gulls.Count < 60)
                {
                    var at = new Vector3(stone.At.X, stone.Top - .02f, stone.At.Z);
                    if (Apart(Gulls, at, 1.2f)) Gulls.Add(new Perch(at, stone.Yaw));
                }
            for (int i = 0; i < Shore.Count && Gulls.Count < 96; i++)
            {
                var p = Shore[i];
                var at = new Vector3(p.X, Island.Sample(p).Y, p.Z);
                if (Apart(Gulls, at, 1.7f)) Gulls.Add(new Perch(at, Rules.Unit(seed, (ulong)(900 + i)) * 2 * PI, true));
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
                walls.Add((b.Center.Distance(gate.Center), i));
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
                    var p = b.Center + (along ? new Point(t, 0) : new Point(0, t));
                    var at = new Vector3(p.X, b.Top, p.Z);
                    if (Buried(all, p, b.Top) || !Apart(Crows, at, 1.4f)) continue;
                    Crows.Add(new Perch(at, (along ? 0 : PI / 2) + (Rules.Unit(seed, (ulong)(5000 + n)) > .5f ? PI : 0)));
                }
            }
        }

        // Under a higher wall that crosses this one.
        static bool Buried(IReadOnlyList<Block> all, Point p, float top)
        {
            foreach (var b in all) if (b.Top > top + .02f && b.Contains(p, .3f)) return true;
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
            // Along the road as far as the houses go. A road is kept clear.
            foreach (var p in Island.Road) if (p.Distance(port.Center) < 34 && Open(p, .4f, .45f) && (Beat.Count == 0 || Beat[Beat.Count - 1].Distance(p) > .8f)) Beat.Add(p);
            // The longest stretch without a break in it.
            int from = 0, best = 0, length = 0;
            for (int i = 1; i <= Beat.Count; i++)
                if (i == Beat.Count || Beat[i].Distance(Beat[i - 1]) > 4 || !Clear(Beat[i - 1], Beat[i], .3f, .5f))
                {
                    if (i - from > length) { length = i - from; best = from; }
                    from = i;
                }
            if (length < Beat.Count) { var kept = Beat.GetRange(best, length); Beat.Clear(); Beat.AddRange(kept); }
            if (port.Abandoned) { Beat.Clear(); return; }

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
                    if (spots != null) Yards.Add(spots);
                }
                if (Yards.Count > before) flocks++;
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
