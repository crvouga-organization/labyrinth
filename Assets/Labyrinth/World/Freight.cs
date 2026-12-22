using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static partial class Travel
    {
        internal sealed partial class Field
        {
            // A disconnected freight field can have a dry contour path
            // with one shoulder too high and the other too low. Try one
            // short bench between genuinely reached banks. Never fill a
            // watercourse, cut through old work or level a whole hillside.
            bool Terrace(CancellationToken token)
            {
                var reverse = new Field(plan, origin, PointAt(count - 1), step, radius, town, town.Routes.Reverse);
                reverse.Search(PointAt(destination), null, token);
                var links = new List<(int price, int i, int j)>();
                for (int i = 0; i < count; i++)
                {
                    if ((i & 2047) == 0) token.ThrowIfCancellationRequested();
                    if (cost[i] <= 0 || previous[i] < 0) continue;
                    Point a = PointAt(i);
                    if (a.Distance(plan.Port.Landing) < 145 || a.Squared < 124 * 124) continue;
                    foreach (int d in delta)
                    {
                        if (cost[i + d] != 0) continue;
                        // Include a short run-in at either end of a saddle.
                        for (int k = 2; k <= 9; k++)
                        {
                            int j = i + k * d;
                            if ((uint)j >= count || reverse.cost[j] == 0 || reverse.previous[j] < 0) continue;
                            Point b = PointAt(j);
                            float length = a.Distance(b);
                            if (length > 18) break;
                            if (Scalar.Abs(height[i] - reverse.height[j]) > 0.4f * length) continue;
                            int price = cost[i] + reverse.cost[j] + Round(6000 * length);
                            links.Add((price, i, j));
                        }
                    }
                }
                links.Sort();
                foreach (var link in links)
                {
                    token.ThrowIfCancellationRequested();
                    int i = link.i, j = link.j;
                    Point a = PointAt(i), b = PointAt(j);
                    if (!Bench(a, b, PointAt(previous[i]), PointAt(reverse.previous[j]))) continue;
                    while (j >= 0)
                    {
                        previous[j] = i;
                        i = j;
                        j = reverse.previous[j];
                    }
                    return true;
                }
                return false;
            }

            bool Bench(Point a, Point b, Point before, Point after)
            {
                float start = Levels(a).Y;
                float length = a.Distance(b);
                float grade = (Levels(b).Y - start) / length;
                Point axis = (b - a).Unit;
                float cut = 0, fill = 0, peak = 0;
                // A 2.6 m tread and feathered edges. Count volumes on the
                // same metre lattice that collision and the chart consume.
                var patch = new List<(int x, int z, short rise)>();
                for (int x = (int)Scalar.Min(a.X, b.X) - 3; x <= Scalar.Max(a.X, b.X) + 3; x++)
                for (int z = (int)Scalar.Min(a.Z, b.Z) - 3; z <= Scalar.Max(a.Z, b.Z) + 3; z++)
                {
                    Point p = new Point(x, z);
                    float run = (p - a).Dot(axis);
                    float offset = Scalar.Abs((p - a).Dot(axis.Right));
                    float weight = Saturate(2.55f - offset) * Saturate((0.9f + Scalar.Min(run, length - run)) / 2);
                    if (weight <= 0) continue;
                    Surface s = plan.NaturalLevels(p);
                    if (s.Depth > 0 || s.Y < Harbor.Sea + 0.4f || p.Distance(plan.Port.Landing) < 125 ||
                        !town.Free(p, 1) || plan.Region.Contains(plan.Site.Frame.ToGeographic(p))) return false;
                    float rise = (start + run * grade - s.Y) * weight;
                    peak = Scalar.Max(peak, Scalar.Abs(rise));
                    if (peak > 1.7f || s.Y + rise < s.Water + 0.03f) return false;
                    cut += Scalar.Max(0, -rise);
                    fill += Scalar.Max(0, rise);
                    if (cut + fill > 52 || plan.Ground.Apply(s, p, levelsOnly: true).Y != s.Y) return false;
                    patch.Add((x, z, Cm(rise)));
                }
                if (fill > cut + 4 || peak < 0.05f) return false;
                var added = new List<int>();
                foreach (var node in patch)
                {
                    int key = Occupation.Key(node.x, node.z);
                    if (!plan.Ground.Tiles.ContainsKey(key)) added.Add(key);
                    plan.Ground.Edit(node.x, node.z).Rise = node.rise;
                }
                if (!Loaded(before, a) || !Loaded(a, b) || !Loaded(b, after))
                {
                    foreach (var node in patch) plan.Ground.Edit(node.x, node.z).Rise = 0;
                    foreach (int key in added) plan.Ground.Tiles.Remove(key);
                    return false;
                }
                Point middle = (a + b) * 0.5f;
                town.Record(Feature.Terrace, middle, TownSurvey.Present, Cause.Access, town.Cell(middle),
                            length * 0.5f, peak, axis, 26);
                return true;
            }

            bool Loaded(Point a, Point b)
            {
                int n = (int)MathF.Ceiling(a.Distance(b) * 4);
                Point stride = (b - a) * (1f / n);
                Point across = stride.Unit.Right * 0.85f;
                Surface prior = default, left = default, right = default;
                for (int k = 0; k <= n; k++)
                {
                    Point p = a + stride * k;
                    Surface s = Levels(p), l = Levels(p - across), r = Levels(p + across);
                    if (s.Depth > 0 || l.Depth > 0 || r.Depth > 0 ||
                        Scalar.Abs(s.Y - l.Y) > 0.51f || Scalar.Abs(s.Y - r.Y) > 0.51f) return false;
                    float rise = stride.Length * 0.58f + 0.045f;
                    if (k > 0 && (Scalar.Abs(s.Y - prior.Y) > rise || Scalar.Abs(l.Y - left.Y) > rise ||
                                  Scalar.Abs(r.Y - right.Y) > rise)) return false;
                    prior = s;
                    left = l;
                    right = r;
                }
                return true;
            }
        }
    }
}
