using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Whether there is room to stand something here without blocking a road,
    // a door, a stream or anything the survey already placed.
    internal sealed partial class Pitches
    {
        const int Tile = 8;
        readonly IIsland island;
        readonly IslandRelief relief;
        readonly Maze maze;
        readonly Dictionary<long, List<Point>> stems = new Dictionary<long, List<Point>>();
        readonly Dictionary<long, List<Block>> walls = new Dictionary<long, List<Block>>();
        readonly List<(Point At, float Radius)> kept = new List<(Point, float)>();

        internal Pitches(IIsland island)
        {
            this.island = island;
            maze = Maze.For(island);
            relief = IslandRelief.For(island);
            foreach (var tree in island.Trees) Tiled(stems, tree.At).Add(tree.At);
            foreach (var wall in island.Walls)
                for (float x = wall.Center.X - wall.Half.X - 3; x <= wall.Center.X + wall.Half.X + 3 + Tile; x += Tile)
                for (float z = wall.Center.Z - wall.Half.Z - 3; z <= wall.Center.Z + wall.Half.Z + 3 + Tile; z += Tile)
                    Tiled(walls, new Point(x, z)).Add(wall);
            var port = island.Port;
            Keep(port.Landing, 5); Keep(port.Beacon, 5); Keep(port.Wheel, 7); Keep(port.Well, 3.2f);
            Keep(port.Counter, 3.2f); Keep(port.Seller, 2.2f); Keep(port.Exit, 2.4f); Keep(port.Market, 1.6f);
            var farm = island.Farm;
            Keep(farm.Gate, 3); Keep(farm.Pasture, 7); Keep(farm.Shelter, 5); Keep(farm.Drink, 3);
            for (float t = 0; t <= 1; t += .1f) Keep(farm.Near * (1 - t) + farm.Far * t, 5);
            foreach (var home in Guardians.For(island)) Keep(home.At, 3.4f);
        }

        static long Key(Point p) => ((long)(int)MathF.Floor(p.X / Tile) << 32) ^ (uint)(int)MathF.Floor(p.Z / Tile);
        static List<T> Tiled<T>(Dictionary<long, List<T>> map, Point p)
        {
            if (!map.TryGetValue(Key(p), out var list)) map.Add(Key(p), list = new List<T>());
            return list;
        }

        internal void Keep(Point at, float radius) => kept.Add((at, radius));

        internal int Stems(Point p, float radius)
        {
            int n = 0;
            for (float x = -radius; x <= radius; x += Tile)
            for (float z = -radius; z <= radius; z += Tile)
                if (stems.TryGetValue(Key(p + new Point(x, z)), out var list))
                    foreach (var at in list) if (at.Distance(p) < radius) n++;
            return n;
        }

        bool Solid(Point p, float pad, float bark)
        {
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                if (stems.TryGetValue(Key(p + new Point(x, z) * Tile), out var list))
                    foreach (var at in list) if (at.Distance(p) < pad + bark) return true;
            if (walls.TryGetValue(Key(p), out var courses))
                foreach (var wall in courses) if (wall.Contains(p, pad)) return true;
            foreach (var plot in island.Plots)
                if (plot.Walls.Contains(p, pad + .5f) || plot.Door.Distance(p) < pad + 1.5f) return true;
            if (island.Port.Bridge.Contains(p, pad + 1)) return true;
            foreach (var rock in relief.Rocks) if (rock.Center.Distance(p) < rock.Radius * 1.25f + pad) return true;
            foreach (var slab in relief.Masonry) if (slab.Contains(p, pad)) return true;
            foreach (var log in relief.Timber) if (log.Covers(p, pad)) return true;
            foreach (var cave in relief.Caves) if (cave.Contains(p, pad + .5f)) return true;
            return false;
        }

        // Clear of everything standing and kept, whatever the ground is like.
        internal bool Free(Point p, float radius)
        {
            foreach (var (keep, room) in kept) if (keep.Distance(p) < room + radius) return false;
            return !Solid(p, radius, .55f);
        }

        // Level, dry and empty over a disc.
        internal bool Clear(Point p, float radius, bool road = true)
        {
            // A dry bank under the decking is still part of the working
            // pier. Keep the whole footprint clear, including side sheds.
            if (PlantSupport.OnTimber(island.Port.Harbor, p, radius)) return false;
            var at = island.Sample(p);
            if (at.Depth > 0 || at.Y < Harbor.Sea + .35f) return false;
            for (int i = 0; i < 4; i++)
            {
                var edge = island.Sample(p + Maze.Ways[i] * radius);
                if (edge.Depth > 0 || MathF.Abs(edge.Y - at.Y) > .12f + .3f * radius) return false;
            }
            foreach (var (keep, room) in kept) if (keep.Distance(p) < room + radius) return false;
            if (road && RoadGap(p) < radius + 1.1f) return false;
            return !Solid(p, radius, .55f);
        }

        internal float RoadGap(Point p)
        {
            var road = island.Road;
            float best = float.MaxValue;
            for (int i = 1; i < road.Count; i++)
            {
                Point edge = road[i] - road[i - 1], d = p - road[i - 1];
                float u = Rules.Clamp(d.Dot(edge) / MathF.Max(.0001f, edge.Squared), 0, 1);
                best = MathF.Min(best, (d - edge * u).Squared);
            }
            return MathF.Sqrt(best);
        }

        // A straight walk with room for shoulders and no step to climb.
        internal bool Walk(Point a, Point b, float shoulder = .5f)
        {
            float length = a.Distance(b);
            int steps = Math.Max(1, (int)MathF.Ceiling(length / .7f));
            float y = island.Sample(a).Y;
            for (int i = 1; i <= steps; i++)
            {
                Point p = a + (b - a) * (i / (float)steps);
                var s = island.Sample(p);
                if (s.Depth > RunPlan.TrailDepth || MathF.Abs(s.Y - y) > .42f * length / steps + .02f ||
                    Solid(p, shoulder, .35f)) return false;
                y = s.Y;
            }
            return true;
        }

        // Try a few bends. The result starts on the road and ends at the place.
        internal Point[] Trail(Point from, Point to)
        {
            if (Walk(from, to)) return new[] { from, to };
            Point d = to - from, side = d.Unit.Right;
            for (int k = 1; k <= 5; k++)
            for (int s = -1; s <= 1; s += 2)
            {
                Point bend = (from + to) * .5f + side * (s * k * 2.6f);
                if (Walk(from, bend) && Walk(bend, to)) return new[] { from, bend, to };
            }
            return null;
        }
    }
}
