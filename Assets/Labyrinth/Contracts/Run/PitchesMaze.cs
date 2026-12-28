using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    internal sealed partial class Pitches
    {
        // Dry, empty and no steeper than a stair. Enough for two feet.
        internal bool Foothold(Point p, float pad)
        {
            float at = Level(p, out float water);
            if (water > at || Solid(p, pad, .55f)) return false;
            foreach (var (keep, room) in kept) if (keep.Distance(p) < room + pad) return false;
            for (int i = 0; i < 4; i++)
                if (MathF.Abs(Level(p + Maze.Ways[i] * .5f, out _) - at) > .34f) return false;
            return true;
        }

        // What already stands in one court, gathered once so that a few
        // hundred questions about the same twelve metres stay cheap.
        internal sealed class Court
        {
            readonly Pitches land;
            readonly List<(Point At, float Radius)> discs = new List<(Point, float)>(), kept = new List<(Point, float)>();
            readonly List<HistoricalSlab> slabs = new List<HistoricalSlab>();
            readonly List<LogCrossing> logs = new List<LogCrossing>();
            readonly List<Cavern> caves = new List<Cavern>();
            readonly List<Block> screens = new List<Block>();   // surveyed walls that stand inside a court
            internal readonly Point At;
            internal readonly float Ceiling = float.MaxValue;   // under a roof the survey left whole

            internal Court(Pitches land, Point at)
            {
                this.land = land; At = at;
                const float reach = 9;
                foreach (var (p, r) in land.kept) if (p.Distance(at) < reach + r) kept.Add((p, r));
                foreach (var rock in land.boulders) if (rock.Center.Distance(at) < reach + rock.Radius) discs.Add(rock);
                foreach (var home in Guardians.For(land.island)) if (home.At.Distance(at) < reach) discs.Add((home.At, home.Radius));
                foreach (var slab in land.masonry)
                    if (slab.Kind == Feature.Roof) { if (slab.Contains(at)) Ceiling = MathF.Min(Ceiling, slab.Bottom); }
                    else if (slab.Center.Distance(at) < reach + slab.Bounds.Length) slabs.Add(slab);
                foreach (var log in land.logs) if (log.Center.Distance(at) < reach + log.Bounds.Length) logs.Add(log);
                foreach (var cave in land.caves) if (cave.Contains(at, reach)) caves.Add(cave);
                if (land.walls.TryGetValue(Key(at), out var courses))
                    foreach (var wall in courses) if (Gap(at, wall.Center, wall.Half) < 5 && !screens.Contains(wall)) screens.Add(wall);
            }

            static float Gap(Point p, Point at, Point half)
            {
                float x = MathF.Max(0, MathF.Abs(p.X - at.X) - half.X), z = MathF.Max(0, MathF.Abs(p.Z - at.Z) - half.Z);
                return MathF.Sqrt(x * x + z * z);
            }

            // Whether a box would stand on dry land, clear of what the survey
            // placed and of the room each thing keeps to itself. What needs
            // more height than there is under a roof stays out in the open.
            internal bool Room(Point at, Point half, float pad, float head = float.MaxValue)
            {
                if (head > Ceiling) return false;
                foreach (var (p, r) in kept) if (Gap(p, at, half) < r + pad) return false;
                foreach (var (p, r) in discs) if (Gap(p, at, half) < r + .05f) return false;
                for (float x = -half.X; x <= half.X + .01f; x += MathF.Max(.45f, half.X / 3))
                for (float z = -half.Z; z <= half.Z + .01f; z += MathF.Max(.45f, half.Z / 3))
                {
                    Point p = at + new Point(x, z);
                    foreach (var slab in slabs) if (slab.Contains(p, .15f)) return false;
                    foreach (var wall in screens) if (wall.Contains(p, .15f)) return false;
                    foreach (var log in logs) if (log.Covers(p, .15f)) return false;
                    foreach (var cave in caves) if (cave.Contains(p, .5f)) return false;
                }
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    if (Depth(at + new Point(x * half.X, z * half.Z)) > .02f) return false;
                return true;
            }

            float Depth(Point point)
            {
                float bed = land.Level(point, out float water);
                return MathF.Max(0, water - bed);
            }

            // Whether the survey left something here that stops a walker.
            internal bool Taken(Point p, float pad) => Taken(p, pad, out _);

            internal bool Taken(Point p, float pad, out float bed)
            {
                bed = float.NaN;
                foreach (var (at, r) in discs) if (at.Distance(p) < r + pad) return true;
                foreach (var slab in slabs) if (slab.Contains(p, pad)) return true;
                foreach (var wall in screens) if (wall.Contains(p, pad)) return true;
                foreach (var log in logs) if (log.Covers(p, pad)) return true;
                bed = land.Level(p, out float water);
                return water - bed > .3f;
            }

            internal void Keep(Point at, float radius) { land.Keep(at, radius); kept.Add((at, radius)); }

            internal void Ground(Point at, Point half, out float low, out float high)
            {
                low = float.MaxValue; high = float.MinValue;
                int nx = Math.Max(2, (int)MathF.Ceiling(half.X * 2)), nz = Math.Max(2, (int)MathF.Ceiling(half.Z * 2));
                for (int x = 0; x <= nx; x++)
                for (int z = 0; z <= nz; z++)
                {
                    float y = land.Level(at + new Point(half.X * (2f * x / nx - 1), half.Z * (2f * z / nz - 1)), out _);
                    low = MathF.Min(low, y); high = MathF.Max(high, y);
                }
            }
        }
    }
}
