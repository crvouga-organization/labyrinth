using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Diagnostic only. A coarse player-height horizon includes nearer
        // masonry and simplified trunk/crown silhouettes. No survey decisions
        // can see this observation or the bearing of this walk.
        static class Approach
        {
            readonly struct Hit : IComparable<Hit>
            {
                public readonly float Distance, Top;
                public Hit(float distance, float top) { Distance = distance; Top = top; }
                public int CompareTo(Hit other) => Distance.CompareTo(other.Distance);
            }

            readonly struct Screen
            {
                public readonly float Distance, Base, Top;
                public Screen(float distance, float bottom, float top)
                {
                    Distance = distance;
                    Base = bottom;
                    Top = top;
                }
            }

            internal static float FirstView(IIsland land)
            {
                var road = land.Road;
                var apron = land.Works.Entrance.Center;
                var walls = new List<Hit>();
                var trees = new List<Screen>[79];
                for (int k = 0; k < trees.Length; k++) trees[k] = new List<Screen>();
                bool outside = false;
                float remainder = 0;
                for (int j = 1; j < road.Count; j++)
                {
                    outside |= road[j - 1].Equals(land.Port.Exit);
                    if (!outside) continue;
                    Point d = road[j] - road[j - 1];
                    for (; remainder < d.Length; remainder += 4)
                    {
                        Point p = road[j-1] + d.Unit * remainder;
                        float range = p.Distance(apron);
                        if (range < 28 || (p.Length > 180 && d.Unit.Dot((-p).Unit) < 0.25f)) continue;
                        if (Glimpse(land, p, d.Unit, walls, trees)) return range;
                    }
                    remainder -= d.Length;
                }
                return 0;
            }

            static bool Glimpse(IIsland land, Point p, Point forward, List<Hit> walls, List<Screen>[] trees)
            {
                float eye = land.Sample(p).Y + 1.60f;
                const float degree = MathF.PI / 180;
                foreach (var ray in trees) ray.Clear();
                foreach (var stem in land.Trees)
                {
                    Point d = stem.At - p;
                    if (d.Dot(forward) < 0 || d.Length > p.Length + 110) continue;
                    float bearing = 39 + MathF.Atan2(d.Dot(forward.Right), d.Dot(forward)) / degree;
                    float radius = MathF.Min(4, stem.Height * 0.21f);
                    float range = MathF.Max(0.1f, d.Length);
                    float half = MathF.Atan2(radius, range) / degree;
                    if (bearing + half < 0 || bearing - half > 78) continue;
                    float y = land.Sample(stem.At).Y - eye;
                    int a = Math.Max(0, (int)MathF.Ceiling(bearing - half));
                    int b = Math.Min(78, (int)MathF.Floor(bearing + half));
                    for (int j = a; j <= b; j++)
                    {
                        float baseY = MathF.Abs(bearing - j) * degree * range <= 0.25f ? y : y + stem.Height * 0.45f;
                        trees[j].Add(new Screen(range, MathF.Atan2(baseY, range), MathF.Atan2(y + stem.Height, range)));
                    }
                }
                int total = 0, adjacent = 0, longest = 0;
                for (int j = 0; j < 79; j++)
                {
                    float angle = degree * (j - 39);
                    Point ray = forward * MathF.Cos(angle) + forward.Right * MathF.Sin(angle);
                    walls.Clear();
                    foreach (var wall in land.Walls)
                    {
                        Point c = wall.Center - p;
                        float u = 1 / (MathF.Abs(ray.X) < 1e-6f ? 1e-6f : ray.X);
                        float v = 1 / (MathF.Abs(ray.Z) < 1e-6f ? 1e-6f : ray.Z);
                        float x = c.X * u, z = c.Z * v, halfX = wall.Half.X * MathF.Abs(u), halfZ = wall.Half.Z * MathF.Abs(v);
                        float distance = MathF.Max(x - halfX, z - halfZ);
                        if (distance > 0 && distance <= MathF.Min(x + halfX, z + halfZ))
                            walls.Add(new Hit(distance, wall.Top));
                    }
                    if (walls.Count < 3) { adjacent = 0; continue; }
                    walls.Sort();
                    float horizon = -100, t = 2;
                    int courses = 0;
                    foreach (var wall in walls)
                    {
                        for (; t < wall.Distance; t += 2)
                            horizon = MathF.Max(horizon, (land.Sample(p + ray * t).Y - eye) / t);
                        float top = (wall.Top - eye) / wall.Distance;
                        float a = MathF.Atan(horizon), b = MathF.Atan(top);
                        horizon = MathF.Max(horizon, top);
                        if (b - a < 0.005f) continue;
                        foreach (var tree in trees[j])
                            if (tree.Distance < wall.Distance && tree.Base < b && tree.Top > a)
                            {
                                if (b - tree.Top > tree.Base - a) a = tree.Top;
                                else b = tree.Base;
                            }
                        if (b - a >= 0.005f && ++courses >= 3) break;
                    }
                    if (courses < 3) { adjacent = 0; continue; }
                    total++;
                    longest = Math.Max(longest, ++adjacent);
                    if (total >= 5 && longest >= 3) return true;
                }
                return false;
            }
        }
    }
}
