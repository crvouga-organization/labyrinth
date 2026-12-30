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
        readonly Block bridge;
        readonly Maze maze;
        readonly IIslandLevels levels;
        readonly (Point Center, float Radius)[] boulders;
        readonly Plot[] plots;
        internal readonly Point[] Road;
        readonly HistoricalSlab[] masonry;
        readonly LogCrossing[] logs;
        readonly Cavern[] caves;
        readonly Dictionary<long, List<Point>> stems = new Dictionary<long, List<Point>>();
        readonly Dictionary<long, List<Block>> walls = new Dictionary<long, List<Block>>();
        readonly List<(Point At, float Radius)> kept = new List<(Point, float)>();

        internal Pitches(IIsland island)
        {
            this.island = island;
            maze = Maze.For(island);
            levels = island as IIslandLevels;
            var relief = IslandRelief.For(island);
            // Trail fitting may visit the same road and its surroundings
            // tens of thousands of times. Read each immutable list once.
            plots = Copy(island.Plots);
            Road = Copy(island.Road);
            masonry = Copy(relief.Masonry);
            boulders = new (Point, float)[relief.Rocks.Count];
            for (int i = 0; i < boulders.Length; i++)
            {
                var rock = relief.Rocks[i];
                boulders[i] = (rock.Center, rock.Radius * 1.25f);
            }
            logs = Copy(relief.Timber);
            caves = Copy(relief.Caves);
            foreach (var tree in island.Trees) Tiled(stems, tree.At).Add(tree.At);
            foreach (var wall in island.Walls)
                for (float x = wall.Center.X - wall.Half.X - 3; x <= wall.Center.X + wall.Half.X + 3 + Tile; x += Tile)
                for (float z = wall.Center.Z - wall.Half.Z - 3; z <= wall.Center.Z + wall.Half.Z + 3 + Tile; z += Tile)
                    Tiled(walls, new Point(x, z)).Add(wall);
            var port = island.Port;
            bridge = port.Bridge;
            Keep(port.Landing, 5); Keep(port.Beacon, 5); Keep(port.Wheel, 7); Keep(port.Well, 3.2f);
            Keep(port.Counter, 3.2f); Keep(port.Seller, 2.2f); Keep(port.Exit, 2.4f); Keep(port.Market, 1.6f);
            var farm = island.Farm;
            Keep(farm.Gate, 3); Keep(farm.Pasture, 7); Keep(farm.Shelter, 5); Keep(farm.Drink, 3);
            for (float t = 0; t <= 1; t += .1f) Keep(farm.Near * (1 - t) + farm.Far * t, 5);
            foreach (var home in Guardians.For(island)) Keep(home.At, 3.4f);
        }

        static T[] Copy<T>(IReadOnlyList<T> values)
        {
            if (values.Count == 0) return Array.Empty<T>();
            var copy = new T[values.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = values[i];
            return copy;
        }

        // Int64.GetHashCode folds the two halves together. Spread
        // diagonal tiles across buckets without aliasing coordinates.
        static long Key(Point p)
        {
            int x = (int)MathF.Floor(p.X / Tile), z = (int)MathF.Floor(p.Z / Tile);
            return ((long)x << 32) | unchecked((uint)z * 397u);
        }
        static List<T> Tiled<T>(Dictionary<long, List<T>> map, Point p)
        {
            long key = Key(p);
            if (!map.TryGetValue(key, out var list)) map.Add(key, list = new List<T>());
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
            // Keep the same neighbouring tiles and exact distance test
            // at the edges. Most steps fit inside a single tile.
            float reach = pad + bark;
            float left = MathF.Floor(p.X / Tile) * Tile, bottom = MathF.Floor(p.Z / Tile) * Tile;
            int right = left + Tile - p.X > reach ? 0 : 1, top = bottom + Tile - p.Z > reach ? 0 : 1;
            for (int x = p.X - left > reach ? 0 : -1; x <= right; x++)
            for (int z = p.Z - bottom > reach ? 0 : -1; z <= top; z++)
                if (stems.TryGetValue(Key(p + new Point(x, z) * Tile), out var list))
                    foreach (var at in list) if (at.Distance(p) < reach) return true;
            if (walls.TryGetValue(Key(p), out var courses))
                foreach (var wall in courses) if (wall.Contains(p, pad)) return true;
            foreach (var plot in plots)
                if (plot.Walls.Contains(p, pad + .5f) || plot.Door.Distance(p) < pad + 1.5f) return true;
            if (bridge.Contains(p, pad + 1)) return true;
            foreach (var rock in boulders) if (rock.Center.Distance(p) < rock.Radius + pad) return true;
            foreach (var slab in masonry) if (slab.Contains(p, pad)) return true;
            foreach (var log in logs) if (log.Covers(p, pad)) return true;
            foreach (var cave in caves) if (cave.Contains(p, pad + .5f)) return true;
            return false;
        }

        // Clear of everything standing and kept, whatever the ground is like.
        internal bool Free(Point p, float radius)
        {
            foreach (var (keep, room) in kept) if (keep.Distance(p) < room + radius) return false;
            return !Solid(p, radius, .55f);
        }

        internal float Level(Point point, out float water)
        {
            if (levels != null) return levels.Elevation(point, out water);
            var at = island.Sample(point);
            water = at.Water;
            return at.Y;
        }

        internal float Depth(Point point)
        {
            float bed = Level(point, out float water);
            return MathF.Max(0, water - bed);
        }

        // Level, dry and empty over a disc.
        internal bool Clear(Point p, float radius, bool road = true)
        {
            // A dry bank under the decking is still part of the working
            // pier. Keep the whole footprint clear, including side sheds.
            if (PlantSupport.OnTimber(island.Port.Harbor, p, radius)) return false;
            float at = Level(p, out float water);
            if (water > at || at < Harbor.Sea + .35f) return false;
            for (int i = 0; i < 4; i++)
            {
                float edge = Level(p + Maze.Ways[i] * radius, out water);
                if (water > edge || MathF.Abs(edge - at) > .12f + .3f * radius) return false;
            }
            foreach (var (keep, room) in kept) if (keep.Distance(p) < room + radius) return false;
            if (road && RoadGap(p) < radius + 1.1f) return false;
            return !Solid(p, radius, .55f);
        }

        internal float RoadGap(Point p)
        {
            float best = float.MaxValue;
            for (int i = 1; i < Road.Length; i++)
            {
                Point edge = Road[i] - Road[i - 1], d = p - Road[i - 1];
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
            float y = Level(a, out _);
            for (int i = 1; i <= steps; i++)
            {
                Point p = a + (b - a) * (i / (float)steps);
                float bed = Level(p, out float water);
                if (water - bed > RunPlan.TrailDepth || MathF.Abs(bed - y) > .42f * length / steps + .02f ||
                    Solid(p, shoulder, .35f)) return false;
                y = bed;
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
