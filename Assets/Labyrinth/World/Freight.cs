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
            // On an eight-way grid an easy sloping traverse can look like
            // a succession of sharp turns. Survey once with the full swing
            // and once with just the run lost to the elbow. Reuse the same
            // bank measurements and price both fitted lines in level metres.
            internal List<Point> Haul(Point start, Point end, CancellationToken token)
            {
                var first = Survey(start, end, token, false, out float loaded);
                if (limits == null || cost[destination] == 0) return first;
                Array.Clear(cost, 0, count);
                var second = Survey(start, end, token, true, out float alternative);
                return second != null && alternative < loaded ? second : first;
            }

            // A diagonal can lose a shoulder between dry nodes. Check
            // both sides of the chosen path at quarter-metre intervals.
            // Retry in the same bank and price field, requiring an exact
            // sweep on edges touching each failed link from then on.
            List<Point> Survey(Point start, Point end, CancellationToken token, bool projected, out float charge)
            {
                while (true)
                {
                    Search(start, end, token, projected: projected);
                    if (cost[destination] == 0) break; // A fitted bench joins two fields.
                    bool ready = true;
                    for (int i = destination; previous[i] >= 0; i = previous[i])
                    {
                        int j = previous[i];
                        if (Loaded(PointAt(j), PointAt(i))) continue;
                        state[i] = state[j] = 3;
                        ready = false;
                    }
                    if (ready) break;
                    Array.Clear(cost, 0, count);
                }
                charge = 0;
                if (projected && cost[destination] == 0) return null;
                var route = To(end, "Loaded approach");
                if (limits != null && cost[destination] > 0) Ease(route, token, out charge);
                return route;
            }

            static float Carry(float length, float rise, float weight) =>
                length * weight + 3.8f * rise * rise / length + .64f * rise;

            // A bearing is the actual three-dimensional direction taken
            // by the load, including the grade at the end of this stride.
            internal readonly struct BearingLine
            {
                readonly Point run;
                readonly float rise, resistance;
                internal BearingLine(Point axis, float lift, float load = 1)
                {
                    float scale = 1 / MathF.Sqrt(axis.Squared + lift * lift);
                    resistance = load;
                    run = axis * scale;
                    rise = lift * scale;
                }

                internal float Swing(BearingLine next, float arm)
                {
                    float pitch = next.rise - rise;
                    float distance = arm * MathF.Sqrt((next.run - run).Squared + pitch * pitch);
                    return .5f * (resistance + next.resistance) * distance;
                }
            }

            struct Leg
            {
                internal float Charge;
                internal BearingLine Entry, Exit;
            }

            // Once the two banks are connected, a load need not follow
            // eight grid headings. Remove only a cheaper, supported bend
            // whose occupied strip still overlaps the surveyed tread.
            void Ease(List<Point> route, CancellationToken token, out float charge)
            {
                charge = 0;
                if (route.Count < 2) return;
                int last = route.Count - 1;
                var stages = new Leg[last];
                for (int k = 0; k < last; ++k)
                    Price(route[k], route[k + 1], false, out stages[k]);
                int count = 0;
                BearingLine incoming = default;
                for (int i = 0; i < last;)
                {
                    token.ThrowIfCancellationRequested();
                    Point a = route[i];
                    route[count++] = a;
                    int end = i + 1;
                    float saving = 0, old = stages[i].Charge;
                    if (i > 0) old += incoming.Swing(stages[i].Entry, radius);
                    Leg best = stages[i];
                    for (int j = i + 2; j <= last; ++j)
                    {
                        Point b = route[j];
                        int k = i + 1;
                        while (k < j && Segment(route[k], a, b) <= RoadRadius + radius) ++k;
                        if (k < j) break;
                        old += stages[j - 1].Charge + stages[j - 2].Exit.Swing(stages[j - 1].Entry, radius);
                        if ((b - a).Squared < step * step || !Price(a, b, true, out Leg leg)) continue;
                        float gain = old - leg.Charge;
                        if (i > 0) gain -= incoming.Swing(leg.Entry, radius);
                        if (j < last) gain += stages[j - 1].Exit.Swing(stages[j].Entry, radius) -
                                               leg.Exit.Swing(stages[j].Entry, radius);
                        if (!(gain > saving) || !Clear(a, b)) continue;
                        saving = gain;
                        end = j;
                        best = leg;
                    }
                    charge += best.Charge;
                    if (i > 0) charge += incoming.Swing(best.Entry, radius);
                    incoming = best.Exit;
                    i = end;
                }
                route[count++] = route[last];
                route.RemoveRange(count, route.Count - count);
            }

            const float BearingStep = .25f, Shoulder = .85f;

            // Pick the two tangents on either side of a kink together.
            // A traverse can span a whole hillside. The useful take-off is
            // often just short of the last bend. Reopen three grid
            // strides at each end beside a short link, leaving the
            // middle of a clear traverse alone.
            List<Point> Reconsider(List<Point> path, CancellationToken token)
            {
                if (path.Count < 4 || limits == null) return path;
                float overlap = RoadRadius + radius;
                var points = new List<Point> { path[0] };
                for (int j = 1; j < path.Count; ++j)
                {
                    Point a = path[j - 1], b = path[j], line = b - a;
                    float span = line.Length;
                    bool after = j > 1 && path[j - 2].Distance(a) < overlap;
                    bool before = j + 1 < path.Count && path[j + 1].Distance(b) < overlap;
                    if ((after || before) && span >= 2 * step)
                    {
                        int n = (int)(span / step);
                        for (int k = 1; k < n; ++k)
                            if ((after && k <= 3) || (before && n - k <= 3))
                                points.Add(a + line * ((float)k / n));
                    }
                    points.Add(b);
                }
                if (points.Count == path.Count) return path;
                Ease(points, token, out _);
                return points;
            }

            // A shorter traverse can trade several small steps for one
            // worse hairpin. Compare the tightest fitted turn, since a
            // bank may carry both approaches but refuse the turn itself.
            float Effort(List<Point> path, out float tightest)
            {
                tightest = 0;
                float burden = 0;
                BearingLine prior = default;
                for (int i = 1; i < path.Count; ++i)
                {
                    Point a = path[i - 1], b = path[i];
                    Price(a, b, false, out var stage);
                    burden += stage.Charge;
                    if (i > 1)
                    {
                        burden += prior.Swing(stage.Entry, radius);
                        float sweep = radius * ((a - path[i - 2]).Unit - (b - a).Unit).Length;
                        tightest = MathF.Max(tightest, sweep);
                    }
                    prior = stage.Exit;
                }
                return burden;
            }

            internal List<Point> Approach(List<Point> path, Point gate, CancellationToken token)
            {
                var alternative = Reconsider(path, token);
                path.Add(gate);
                var fitted = Turn(path, token);
                if (alternative == path || alternative.Count + plan.Road.Count > RoadLimit) return fitted;
                alternative.Add(gate);
                var next = Turn(alternative, token);
                if (Effort(next, out float after) < Effort(fitted, out float before) &&
                    after <= MathF.Max(BearingStep, before)) return next;
                return fitted;
            }

            // A turn in the cost grid is the intersection of the two
            // approaches. Set back along both to try a loaded circular
            // turn. Keep enough of each leg for its other end and never
            // cut beyond the overlap allowed for a straight traverse.
            internal List<Point> Turn(List<Point> line, CancellationToken token)
            {
                if (limits == null || line.Count < 3) return line;
                // Snapping an address to the nearest grid point can start
                // the haul by walking away from the first full stride.
                // If we will pass back through that address, start there.
                Point from = line[0] - line[1], next = line[2] - line[0];
                if (from.Dot(next) > 0 && from.Right.Dot(next) == 0 && Loaded(line[0], line[2]))
                    line.RemoveAt(1);

                int spare = RoadLimit - plan.Road.Count - line.Count;
                var fitted = new List<Point> { line[0] };
                // Adjacent headings sweep less than a quarter metre at
                // the outside of the load, the same spacing used by Loaded.
                float interval = 2 * MathF.Asin(.5f * BearingStep / radius);
                Span<Point> arc = stackalloc Point[2 + (int)MathF.Ceiling(MathF.PI / interval)];
                for (int i = 1; i + 1 < line.Count; ++i)
                {
                    token.ThrowIfCancellationRequested();
                    Point p = line[i], incoming = p - line[i - 1], outgoing = line[i + 1] - p;
                    Point along = incoming.Unit, away = outgoing.Unit;
                    float dot = Rules.Clamp(along.Dot(away), -1, 1);
                    float angle = MathF.Acos(dot);
                    float setback = .5f * (MathF.Min(incoming.Length, outgoing.Length) - BearingStep);
                    if (angle <= interval || dot <= -1 || setback <= 0)
                    {
                        fitted.Add(p);
                        continue;
                    }
                    float tangent = MathF.Tan(.5f * angle);
                    // The midpoint cuts inside the corner by the setback
                    // times tan(angle / 4). Stay within the surveyed strip.
                    setback = MathF.Min(setback, (RoadRadius + radius) / MathF.Tan(.25f * angle));
                    Point side = along.Right * MathF.Sign(along.Right.Dot(away));
                    int pieces = Math.Max(2, (int)MathF.Ceiling(angle / interval));
                    bool bent = false;
                    for (float reach = setback; pieces <= spare && reach >= BearingStep; reach *= .5f)
                    {
                        float turnRadius = reach / tangent;
                        if (turnRadius < radius) break;
                        arc[0] = p - along * reach;
                        arc[pieces] = p + away * reach;
                        for (int k = 1; k < pieces; k++)
                        {
                            float q = angle * k / pieces;
                            arc[k] = arc[0] + (along * MathF.Sin(q) + side * (1 - MathF.Cos(q))) * turnRadius;
                        }
                        if (!Carries(arc.Slice(0, pieces + 1), p)) continue;
                        for (int k = 0; k <= pieces; k++) fitted.Add(arc[k]);
                        spare -= pieces;
                        bent = true;
                        break;
                    }
                    if (!bent) fitted.Add(p);
                }
                fitted.Add(line[line.Count - 1]);
                return fitted;
            }

            bool Carries(ReadOnlySpan<Point> arc, Point bend)
            {
                Price(arc[0], bend, false, out var first);
                Price(bend, arc[arc.Length - 1], false, out var last);
                float budget = first.Charge + last.Charge + first.Exit.Swing(last.Entry, radius);
                BearingLine prior = default;
                for (int j = 1; j < arc.Length; j++)
                {
                    Point a = arc[j - 1], b = arc[j];
                    if (!Price(a, b, true, out var leg) || !Clear(a, b)) return false;
                    if (j > 1)
                    {
                        Point bisector = ((a - arc[j - 2]).Unit + (b - a).Unit).Unit;
                        Point side = bisector.Right * Shoulder;
                        if (!Seated(Bearing(a), Bearing(a - side), Bearing(a + side))) return false;
                    }
                    budget -= leg.Charge;
                    if (j > 1) budget -= prior.Swing(leg.Entry, radius);
                    prior = leg.Exit;
                }
                return budget > 0;
            }

            bool Price(Point a, Point b, bool newLeg, out Leg price)
            {
                price = default;
                Point axis = b - a;
                float span = axis.Length;
                int n = Math.Max(1, (int)MathF.Ceiling(span / step));
                float y = Bearing(a).Y, length = span / n;
                Point side = axis.Unit.Right * radius;
                for (int i = 1; i <= n; ++i)
                {
                    Point p = a + axis * ((float)i / n);
                    float high = Bearing(p).Y, rise = high - y;
                    if (newLeg && MathF.Abs(rise) > .43f * length) return false;
                    p -= axis * (.5f / n);
                    var ground = plan.Ground.Apply(plan.NaturalLevels(p), p);
                    float slope = (Bearing(p + side).Y - Bearing(p - side).Y) / (2 * radius);
                    float load = town.Access(p, ground.Wear) + town.CountryCost(p, ground.Wear);
                    var direction = new BearingLine(axis * (1f / n), rise, load);
                    if (i == 1) price.Entry = direction;
                    else price.Charge += price.Exit.Swing(direction, radius);
                    price.Exit = direction;
                    price.Charge += Carry(length, MathF.Abs(rise), load) + 3.8f * length * slope * slope;
                    y = high;
                }
                return true;
            }

            bool Clear(Point a, Point b)
            {
                Point axis = b - a;
                if (rails.Crosses(a, b, radius) || ThroughWell(a, b) ||
                    AcrossPier(plan.Site.Harbor, a, b, radius) || town.ThroughRefuge(a, b, radius)) return false;
                // Separate the segment from each expanded footprint along
                // the two map axes and the normal to the new traverse.
                Point middle = (a + b) * .5f;
                float dx = MathF.Abs(axis.X), dz = MathF.Abs(axis.Z);
                foreach (var block in limits)
                {
                    Point d = middle - block.Center;
                    float x = block.Half.X + radius, z = block.Half.Z + radius;
                    if (MathF.Abs(d.X) <= x + dx * .5f && MathF.Abs(d.Z) <= z + dz * .5f &&
                        MathF.Abs(d.Dot(axis.Right)) <= x * dz + z * dx) return false;
                }
                return Loaded(a, b);
            }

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
                            if (MathF.Abs(height[i] - reverse.height[j]) > 0.4f * length) continue;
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
                for (int x = (int)MathF.Min(a.X, b.X) - 3; x <= MathF.Max(a.X, b.X) + 3; x++)
                for (int z = (int)MathF.Min(a.Z, b.Z) - 3; z <= MathF.Max(a.Z, b.Z) + 3; z++)
                {
                    Point p = new Point(x, z);
                    float run = (p - a).Dot(axis);
                    float offset = MathF.Abs((p - a).Dot(axis.Right));
                    float weight = Saturate(2.55f - offset) * Saturate((0.9f + MathF.Min(run, length - run)) / 2);
                    if (weight <= 0) continue;
                    Surface s = plan.NaturalLevels(p);
                    if (s.Depth > 0 || s.Y < Harbor.Sea + 0.4f || p.Distance(plan.Port.Landing) < 125 ||
                        !town.Free(p, 1) || plan.Region.Contains(plan.Site.Frame.ToGeographic(p))) return false;
                    float rise = (start + run * grade - s.Y) * weight;
                    peak = MathF.Max(peak, MathF.Abs(rise));
                    if (peak > 1.7f || s.Y + rise < s.Water + 0.03f) return false;
                    cut += MathF.Max(0, -rise);
                    fill += MathF.Max(0, rise);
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

            Surface Bearing(Point p) =>
                town.Crossing && bridge.Contains(p) ?
                    new Surface(bridge.Top, Harbor.Sea, 0, 0, 0, 0, 0, default) : Levels(p);

            static bool Seated(Surface s, Surface l, Surface r) =>
                s.Depth <= 0 && l.Depth <= 0 && r.Depth <= 0 &&
                MathF.Abs(s.Y - l.Y) <= .51f && MathF.Abs(s.Y - r.Y) <= .51f;

            bool Loaded(Point a, Point b)
            {
                int n = (int)MathF.Ceiling(a.Distance(b) / BearingStep);
                Point stride = (b - a) * (1f / n);
                Point across = stride.Unit.Right * Shoulder;
                Surface prior = default, left = default, right = default;
                for (int k = 0; k <= n; k++)
                {
                    Point p = a + stride * k;
                    Surface s = Bearing(p), l = Bearing(p - across), r = Bearing(p + across);
                    if (!Seated(s, l, r)) return false;
                    float rise = stride.Length * 0.58f + 0.045f;
                    if (k > 0 && (MathF.Abs(s.Y - prior.Y) > rise || MathF.Abs(l.Y - left.Y) > rise ||
                                  MathF.Abs(r.Y - right.Y) > rise)) return false;
                    prior = s;
                    left = l;
                    right = r;
                }
                return true;
            }
        }
    }
}
