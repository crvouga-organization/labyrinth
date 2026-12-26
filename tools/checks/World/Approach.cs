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
            // Count changes of course on the loaded road, including the
            // approach to the gate. A single grid diagonal is 45 degrees.
            // Emit the same measure for archived and newly surveyed pages.
            var road = land.Road;
            int start = 0, sharp = 0;
            while (start < road.Count && !road[start].Equals(land.Port.Exit)) ++start;
            Require(start + 1 < road.Count, $"Missing country road on {land.Seed}");
            float peak = 0, length = 0;
            for (int i = start + 1; i < road.Count; ++i)
            {
                Point incoming = road[i] - road[i - 1];
                length += incoming.Length;
                if (i + 1 == road.Count) continue;
                Point outgoing = road[i + 1] - road[i];
                float angle = MathF.Atan2(MathF.Abs(incoming.Right.Dot(outgoing)), incoming.Dot(outgoing)) * 180 / MathF.PI;
                if (angle > 40) ++sharp;
                peak = MathF.Max(peak, angle);
            }
            Console.WriteLine($"  {land.Seed} country {length:F1} m, turns over 40 degrees={sharp}, largest={peak:F1}");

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

            // Every tree of the woods is in the way, with its bole and its crown.
            var observer = new Approach(land, Woods.For(land));
            var (first, best, confirmed, stretch) = observer.Walk();
            Console.WriteLine($"  {land.Seed} first three-course view " +
                (first == 0 ? "missing" : $"{first:F1} m from aperture") +
                $", house clearance={gap:F1} m, confirmed stations={confirmed}, longest stretch={stretch:F0} m");
            // One gap between two trunks is a glimpse. A person who walks
            // on has to keep the stone in sight for a while.
            if (!best.Open || stretch < Approach.Stretch) return false;
            observer.CheckObstruction(best);
            float range = best.At.Distance(land.Works.Entrance.Center);
            string forward = FormattableString.Invariant($"({best.Forward.X:R}, 0, {best.Forward.Z:R})");
            Console.WriteLine($"  {land.Seed} eye={best.Position} forward={forward} " +
                              $"rays={best.Rays} adjacent={best.Run} range={range:F1} m");
            return true;
        }

        // Diagnostic only. A coarse player-height horizon includes nearer
        // masonry and every bole and crown as a solid shape. No survey
        // decisions can see this observation or the bearing of this walk.
        sealed class Approach
        {
            internal const float Stretch = 16, Stride = 4;
            readonly IIsland land;
            readonly Woods woods;
            readonly IReadOnlyList<Block> fitted;
            readonly List<Hit> walls = new List<Hit>();
            readonly List<Screen>[] trees = new List<Screen>[79];

            internal Approach(IIsland land, Woods woods)
            {
                this.land = land;
                this.woods = woods;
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

            internal (float First, View Best, int Confirmed, float Stretch) Walk(Action<Point, float, View> station = null)
            {
                var road = land.Road;
                var apron = land.Works.Entrance.Center;
                float first = 0, stretch = 0, walked = 0;
                int confirmed = 0, together = 0;
                View best = default;
                bool outside = false;
                float remainder = 0;
                for (int j = 1; j < road.Count; j++)
                {
                    outside |= road[j - 1].Equals(land.Port.Exit);
                    if (!outside) continue;
                    Point d = road[j] - road[j - 1];
                    for (; remainder < d.Length; remainder += Stride)
                    {
                        Point p = road[j - 1] + d.Unit * remainder;
                        float eye = land.Sample(p).Y + 1.60f;
                        View view = Observe(p, d.Unit, eye, null, out bool glimpse);
                        if (glimpse && first == 0) first = p.Distance(apron);
                        station?.Invoke(p, walked, view);
                        walked += Stride;
                        if (!view.Open) { together = 0; continue; }
                        confirmed++;
                        stretch = MathF.Max(stretch, Stride * ++together);
                        if (view.WiderThan(best)) best = view;
                    }
                    remainder -= d.Length;
                }
                return (first, best, confirmed, stretch);
            }

            internal View Observe(Point p, Point forward, float eye, float? pitch, out bool glimpse)
            {
                glimpse = false;
                if (p.Distance(land.Works.Entrance.Center) < 28 ||
                    (p.Length > 180 && forward.Dot((-p).Unit) < 0.25f)) return default;
                ProjectTrees(p, forward, eye, woods.Trunks);
                glimpse = Look(p, forward, eye, 2, 0).Open;

                // Confirm at the same station and heading. A corner
                // shared by two blocks cannot supply a second layer.
                return glimpse ? Look(p, forward, eye, 0.5f, 4, pitch) : default;
            }

            internal void CheckObstruction(View view)
            {
                // The same eye just behind a trunk. Its 25 cm radius spans
                // the entire field at 30 cm. Only the test inventory changes.
                var trunk = new Trunk(view.At + view.Forward * 0.30f, 8, .25f, 1.7f, Timber.Beech, 1, 0, 0, 0, false, false);
                ProjectTrees(view.At, view.Forward, view.Eye, woods.Trunks.Append(trunk));
                Require(Look(view.At, view.Forward, view.Eye, 0.5f, 4).Rays == 0,
                        $"Saw stone through a foreground trunk on {land.Seed}");
            }

            const float Degree = MathF.PI / 180;
            static readonly float HalfField = new Player.Preferences().FieldOfView * Degree * 0.5f;

            // Project the upper and lower edges of the frame onto an
            // off-axis vertical plane through the recorded eye.
            static float Elevation(float limit, float cosine) =>
                MathF.Atan2(MathF.Sin(limit) * cosine, MathF.Cos(limit));

            // Where the crown begins, as a share of the height.
            static float Under(in Trunk t) => t.Young ? .12f : t.Kind switch
            {
                Timber.Fir => .14f, Timber.Holm => .28f, Timber.Oak => .32f, Timber.Beech => .40f,
                Timber.Alder => .34f, Timber.Pine => .52f, Timber.Palm => .74f, _ => .5f
            };

            void ProjectTrees(Point p, Point forward, float eye, IEnumerable<Trunk> trunks)
            {
                foreach (var ray in trees) ray.Clear();
                foreach (var tree in trunks)
                {
                    Point d = tree.At - p;
                    if (d.Dot(forward) < 0 || d.Length > p.Length + 110) continue;
                    float bearing = 39 + MathF.Atan2(d.Dot(forward.Right), d.Dot(forward)) / Degree;
                    // A dead tree is a bole and a few bare limbs.
                    float radius = tree.Kind == Timber.Snag ? tree.Radius : tree.Crown;
                    float range = MathF.Max(0.1f, d.Length);
                    float half = MathF.Atan2(radius, range) / Degree;
                    if (bearing + half < 0 || bearing - half > 78) continue;
                    float y = land.Sample(tree.At).Y - eye;
                    int a = Math.Max(0, (int)MathF.Ceiling(bearing - half));
                    int b = Math.Min(78, (int)MathF.Floor(bearing + half));
                    for (int j = a; j <= b; j++)
                    {
                        float baseY = MathF.Abs(bearing - j) * Degree * range <= tree.Radius ? y : y + tree.Height * Under(tree);
                        trees[j].Add(new Screen(range, MathF.Atan2(baseY, range), MathF.Atan2(y + tree.Height, range)));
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
                    float u = 1 / (MathF.Abs(ray.X) < 1e-6f ? 1e-6f : ray.X);
                    float v = 1 / (MathF.Abs(ray.Z) < 1e-6f ? 1e-6f : ray.Z);
                    bool HitFace(Block wall, out float distance)
                    {
                        Point c = wall.Center - p;
                        float x = c.X * u, z = c.Z * v, halfX = wall.Half.X * MathF.Abs(u), halfZ = wall.Half.Z * MathF.Abs(v);
                        distance = MathF.Max(x - halfX, z - halfZ);
                        return distance > 0 && distance <= MathF.Min(x + halfX, z + halfZ);
                    }
                    for (int i = 0; i < fitted.Count; ++i)
                    {
                        if (!HitFace(fitted[i], out float distance)) continue;
                        // Project each step onto the nearer face. A single
                        // bay still contributes at most one layer.
                        var crown = fitted.Profile(i);
                        float top = crown.Bed.Top;
                        for (int k = 1; k <= crown.Steps; ++k)
                        {
                            var course = crown.Course(k);
                            if (HitFace(course, out float edge))
                                top = MathF.Max(top, eye + (course.Top - eye) * (distance / edge));
                        }
                        walls.Add(new Hit(distance, top));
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
