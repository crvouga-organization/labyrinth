using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static bool ReviewApproach(IIsland land)
        {
            // The reservation measures a different gap. Check the occupied
            // footprints as well, including vacant houses and the outer walls.
            float gap = float.PositiveInfinity;
            foreach (var plot in land.Plots)
            foreach (var wall in land.Walls)
            {
                Point d = wall.Center - plot.Walls.Center;
                Point half = wall.Half + plot.Walls.Half;
                Point clear = new Point(MathF.Max(0, MathF.Abs(d.X) - half.X),
                                        MathF.Max(0, MathF.Abs(d.Z) - half.Z));
                gap = MathF.Min(gap, clear.Length);
            }
            Require(gap >= 90, $"Only {gap:F1} m between houses and stone on {land.Seed}");

            var observer = new Approach(land);
            var (first, best, confirmed) = observer.Walk();
            Console.WriteLine($"  {land.Seed} first three-course view " +
                (first == 0 ? "missing" : $"{first:F1} m from aperture") +
                $", house clearance={gap:F1} m, confirmed stations={confirmed}");
            if (!best.Open) return false;
            observer.CheckObstruction(best);
            float range = best.At.Distance(land.Works.Entrance.Center);
            string forward = FormattableString.Invariant($"({best.Forward.X:R}, 0, {best.Forward.Z:R})");
            Console.WriteLine($"  {land.Seed} eye={best.Position} forward={forward} " +
                              $"rays={best.Rays} adjacent={best.Run} range={range:F1} m");
            return true;
        }

        // Diagnostic only. A coarse player-height horizon includes nearer
        // masonry and simplified trunk/crown silhouettes. No survey decisions
        // can see this observation or the bearing of this walk.
        sealed class Approach
        {
            readonly IIsland land;
            readonly IReadOnlyList<Block> fitted;
            readonly List<Hit> walls = new List<Hit>();
            readonly List<Screen>[] trees = new List<Screen>[79];

            internal Approach(IIsland land)
            {
                this.land = land;
                fitted = land.FittedWalls();
                for (int k = 0; k < trees.Length; k++) trees[k] = new List<Screen>();
            }

            internal readonly struct View
            {
                internal readonly Point At, Forward;
                internal readonly float Eye;
                internal readonly int Rays, Run;
                internal bool Open => Rays >= 5 && Run >= 3;
                internal string Position => FormattableString.Invariant($"({At.X:R}, {Eye:R}, {At.Z:R})");
                internal bool WiderThan(View other) => Run > other.Run || (Run == other.Run && Rays > other.Rays);

                internal View(Point at, Point forward, float eye, int rays, int run)
                {
                    At = at;
                    Forward = forward;
                    Eye = eye;
                    Rays = rays;
                    Run = run;
                }
            }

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

            internal (float First, View Best, int Confirmed) Walk()
            {
                var road = land.Road;
                var apron = land.Works.Entrance.Center;
                float first = 0;
                int confirmed = 0;
                View best = default;
                bool outside = false;
                float remainder = 0;
                for (int j = 1; j < road.Count; j++)
                {
                    outside |= road[j - 1].Equals(land.Port.Exit);
                    if (!outside) continue;
                    Point d = road[j] - road[j - 1];
                    for (; remainder < d.Length; remainder += 4)
                    {
                        Point p = road[j - 1] + d.Unit * remainder;
                        float eye = land.Sample(p).Y + 1.60f;
                        View view = Observe(p, d.Unit, eye, null, out bool glimpse);
                        if (glimpse && first == 0) first = p.Distance(apron);
                        if (!view.Open) continue;
                        confirmed++;
                        if (view.WiderThan(best)) best = view;
                    }
                    remainder -= d.Length;
                }
                return (first, best, confirmed);
            }

            internal View Observe(Point p, Point forward, float eye, float? pitch, out bool glimpse)
            {
                glimpse = false;
                if (p.Distance(land.Works.Entrance.Center) < 28 ||
                    (p.Length > 180 && forward.Dot((-p).Unit) < 0.25f)) return default;
                ProjectTrees(p, forward, eye, land.Trees);
                glimpse = Look(p, forward, eye, 2, 0).Open;

                // Confirm at the same station and heading. A corner
                // shared by two blocks cannot supply a second layer.
                return glimpse ? Look(p, forward, eye, 0.5f, 4, pitch) : default;
            }

            internal void CheckObstruction(View view)
            {
                // The same eye just behind a trunk. Its 25 cm radius spans
                // the entire field at 30 cm. Only the test inventory changes.
                var trunk = new Stem(view.At + view.Forward * 0.30f, 8, 0);
                ProjectTrees(view.At, view.Forward, view.Eye, land.Trees.Append(trunk));
                Require(Look(view.At, view.Forward, view.Eye, 0.5f, 4).Rays == 0,
                        $"Saw stone through a foreground trunk on {land.Seed}");
            }

            const float Degree = MathF.PI / 180;
            static readonly float HalfField = new Player.Preferences().FieldOfView * Degree * 0.5f;

            // Project the upper and lower edges of the frame onto an
            // off-axis vertical plane through the recorded eye.
            static float Elevation(float limit, float cosine) =>
                MathF.Atan2(MathF.Sin(limit) * cosine, MathF.Cos(limit));

            void ProjectTrees(Point p, Point forward, float eye, IEnumerable<Stem> stems)
            {
                foreach (var ray in trees) ray.Clear();
                foreach (var stem in stems)
                {
                    Point d = stem.At - p;
                    if (d.Dot(forward) < 0 || d.Length > p.Length + 110) continue;
                    float bearing = 39 + MathF.Atan2(d.Dot(forward.Right), d.Dot(forward)) / Degree;
                    float radius = MathF.Min(4, stem.Height * 0.21f);
                    float range = MathF.Max(0.1f, d.Length);
                    float half = MathF.Atan2(radius, range) / Degree;
                    if (bearing + half < 0 || bearing - half > 78) continue;
                    float y = land.Sample(stem.At).Y - eye;
                    int a = Math.Max(0, (int)MathF.Ceiling(bearing - half));
                    int b = Math.Min(78, (int)MathF.Floor(bearing + half));
                    for (int j = a; j <= b; j++)
                    {
                        float baseY = MathF.Abs(bearing - j) * Degree * range <= 0.25f ? y : y + stem.Height * 0.45f;
                        trees[j].Add(new Screen(range, MathF.Atan2(baseY, range), MathF.Atan2(y + stem.Height, range)));
                    }
                }
            }

            View Look(Point p, Point forward, float eye, float spacing, float separation, float? pitch = null)
            {
                int total = 0, adjacent = 0, longest = 0;
                for (int j = 0; j < trees.Length; j++)
                {
                    float angle = Degree * (j - 39);
                    float cosine = MathF.Cos(angle);
                    Point ray = forward * cosine + forward.Right * MathF.Sin(angle);
                    walls.Clear();
                    foreach (var wall in fitted)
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
                    float low = pitch.HasValue ? Elevation(pitch.Value - HalfField, cosine) : float.NegativeInfinity;
                    float high = pitch.HasValue ? Elevation(pitch.Value + HalfField, cosine) : float.PositiveInfinity;
                    float horizon = -100, t = spacing, last = float.NegativeInfinity;
                    int courses = 0;
                    foreach (var wall in walls)
                    {
                        for (; t < wall.Distance; t += spacing)
                            horizon = MathF.Max(horizon, (land.Sample(p + ray * t).Y - eye) / t);
                        float top = (wall.Top - eye) / wall.Distance;
                        float a = MathF.Max(low, MathF.Atan(horizon)), b = MathF.Min(high, MathF.Atan(top));
                        horizon = MathF.Max(horizon, top);
                        if (b - a < 0.005f) continue;
                        foreach (var tree in trees[j])
                            if (tree.Distance < wall.Distance && tree.Base < b && tree.Top > a)
                            {
                                if (b - tree.Top > tree.Base - a) a = tree.Top;
                                else b = tree.Base;
                            }
                        if (b - a >= 0.005f && wall.Distance - last >= separation)
                        {
                            last = wall.Distance;
                            if (++courses >= 3) break;
                        }
                    }
                    if (courses < 3) { adjacent = 0; continue; }
                    total++;
                    longest = Math.Max(longest, ++adjacent);
                }
                return new View(p, forward, eye, total, longest);
            }
        }
    }
}
