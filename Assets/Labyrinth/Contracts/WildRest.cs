using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class WildlifeRoutes
    {
        sealed partial class Fitting
        {
            // A swept section reserved at fit time for a moving animal.
            // Widths and lengths use horizontal metres in mounted space.
            readonly struct Run
            {
                readonly Point p, d;
                readonly float scale, rr;

                public Run(Point a, Point b, float clearance)
                {
                    p = a;
                    d = b - a;
                    scale = 1 / Max(.000001f, d.Squared);
                    rr = clearance * clearance;
                }

                public bool Through(Point at)
                {
                    Point v = at - p;
                    return (v - d * Rules.Clamp(v.Dot(d) * scale, 0, 1)).Squared < rr;
                }
            }

            // A branch has to clear every earlier step to its fork and
            // every newly surveyed step beyond it. Reject at the first
            // blocked step, while the remaining slope is still unmeasured.
            bool BedStep(Point from, Point to)
            {
                if (relief.OnTimber(to, out _)) return false;
                foreach (var n in neighbours)
                    if (new Run(from, to, n.clearance).Through(n.p)) return false;
                return true;
            }

            readonly List<Run> busy = new List<Run>();
            readonly List<(Point p, float clearance)> neighbours = new List<(Point, float)>();

            // Keep sleeping animals clear of the entrance, occupied walks
            // and each other. A stationary cat also needs room for its tail.
            // A later herd must leave its neighbours' resting room intact.
            // A crowded site can exhaust several thousand candidates.
            // Null pauses leave the current attempt private. The only
            // array yielded is the finished set, even for a failed fit.
            public IEnumerable<WildTrail[]> Beds(WildRange r, WildRange[] herd, bool resettling = false)
            {
                var s = r.Species;
                int cell = r.Colony.Cell;
                var origin = r.Food[0];
                float length = s.Length;
                int n = r.Colony.Population;
                var result = new WildTrail[n];
                float inner = r.BedRadius;
                float reach = inner + 9 * length;
                float outer = Max(reach, Min(r.Colony.RangeMetres, 28 * length));
                busy.Clear();
                neighbours.Clear();
                bool cat = s.Form == Creature.Cat;
                float approach = (cat ? 1.37f : .98f) * length;
                foreach (var existing in herd)
                {
                    var group = existing.Index == r.Index ? r : existing;
                    if (!WildRange.Walker(group.Species) || group.HomeStatus != TrailEnd.Resource) continue;
                    // A sleeping body keeps the same clearance whether
                    // this group or its neighbour fits first.
                    float guard = Separation(r, group);
                    float far = 1.21f * outer + guard + group.Species.Length;
                    if (group.Minimum.X > origin.At.X + far || group.Maximum.X < origin.At.X - far ||
                        group.Minimum.Z > origin.At.Z + far || group.Maximum.Z < origin.At.Z - far) continue;
                    Take(group.Food, guard);
                    Take(group.Water, guard);
                    if (group.Index == r.Index) continue;
                    for (int h = 0; h < group.BedCount; ++h)
                    {
                        var path = group.Bed(h);
                        Take(path, guard);
                        var p = path[path.Count - 1].At;
                        float room = (.64f + (cat ? .13f : 0)) * length +
                                     (group.Species.Form == Creature.Cat ? 1.06f : .65f) * group.Species.Length;
                        if (p.Distance(origin.At) < 1.21f * outer + room) neighbours.Add((p, room));
                    }
                }
                if (resettling) ReserveLanes(r, 1.21f * outer);
                int free = busy.Count, neighboursAtStart = neighbours.Count;
                int found = 0;
                WildTrail[] best = Array.Empty<WildTrail>();
                bearing = -1;
                int tried = 0;

                // Try level ground first. When the near arc is too small,
                // change the starting bearing and allow a steeper hillside.
                // Each alternate layout is still dry, walkable and clear.
                for (int pass = 0; pass < 5; ++pass)
                {
                    busy.RemoveRange(free, busy.Count - free);
                    neighbours.RemoveRange(neighboursAtStart, neighbours.Count - neighboursAtStart);
                    found = 0;
                    float gap = pass * .91f;
                    for (int row = 0; row < 9 && found < n; ++row)
                    {
                        float distance = inner + (pass > 0 ? (gap + row * .92f) % 8 : row * .83f) * length;
                        int m = (int)Ceiling((pass == 0 ? 8 : 22) * distance / length);
                        for (int j = 0; j < m && found < n; ++j)
                        {
                            if (++tried == 8) { tried = 0; yield return null; }
                            const float GoldenAngle = 2.399963f;
                            float theta = r.Facing.Yaw + pass * 1.12f + row * 1.22f + j * GoldenAngle;
                            Point dir = Point.Forward(theta);
                            Point p = origin.At + dir * (distance + .18f * length * Sin(theta * 7));
                            if (!Available(p, pass == 0 ? .081f : .185f)) continue;
                            if (!Find(p))
                            {
                                if (row < 1) continue;
                                int offset = 1;
                                bool hit = Along(p, r.Food) || Along(p, r.Water);
                                for (int k = 0; k < found && !hit; ++k)
                                    hit = Along(p, result[k]);
                                for (int k = 0; k < 6 && !hit; ++k)
                                {
                                    Point mid = (p + origin.At) * .5f + dir.Right * (offset * (1 + k / 2) * length);
                                    if (Find(p, mid)) { hit = true; break; }
                                    offset = -offset;
                                }
                                if (!hit) continue;
                            }
                            Occupy(new WildTrail(steps, TrailEnd.Resource));
                        }
                    }
                    if (found == n) { yield return result; yield break; }
                    if (found <= best.Length) continue;
                    best = new WildTrail[found];
                    Array.Copy(result, best, found);
                }

                // A narrow bank or an occupied lane can divide the
                // group. Look for a second dry patch beside the same
                // food and water paths, keeping the whole approach.
                busy.RemoveRange(free, busy.Count - free);
                neighbours.RemoveRange(neighboursAtStart, neighbours.Count - neighboursAtStart);
                found = 0;
                foreach (var bed in best) Occupy(bed);
                foreach (var _ in Further(r.Food)) yield return null;
                foreach (var _ in Further(r.Water)) yield return null;
                if (found != n) Array.Resize(ref result, found);
                yield return result;

                IEnumerable<object> Further(WildTrail line)
                {
                    float last = 0;
                    for (int j = 1; j < line.Count && found < n; ++j)
                    {
                        var step = line[j];
                        if (step.Along > outer) yield break;
                        if (step.Along - last < length * .5f || step.Support != WildSupport.Ground) continue;
                        last = step.Along;
                        yield return null;
                        float yaw = (step.At - line[j - 1].At).Yaw;
                        for (int row = 0; row < 5 && found < n; ++row)
                        for (int k = 0; k < 10 && found < n; ++k)
                        {
                            var dir = Point.Forward(yaw + (k % 2 == 0 ? 1 : -1) * (1.37f + (k / 2 - 2) * .384f));
                            Point p = step.At + dir * ((1.42f + row) * length);
                            if (!Available(p, .185f) || !Find(p, null, line, j)) continue;
                            Occupy(new WildTrail(steps, TrailEnd.Resource));
                        }
                    }
                }

                bool Available(Point p, float tolerance)
                {
                    if (Crowded(p)) return false;
                    if (resettling && LostShelter(atlas, SurveyGrid.Index(frame.ToGeographic(p)))) return false;
                    // A resting body can occupy a stance all day even on
                    // unworn ground. Reserve the customer radius from
                    // TradeStand.AtCounter/AtSlot and the working apron.
                    // Keep historic slot numbers for saved encounters.
                    float bound = (cat ? 1.08f : .64f) * length;
                    if (atlas.RegionalFlora &&
                        (p.Distance(port.Counter) < 1.12f + bound ||
                         stand.Exchange && p.Distance(stand.Slot) < 1.12f + bound ||
                         p.Distance(well.Center) < Wellhead.Apron + bound)) return false;
                    var soil = island.Sample(p);
                    if (soil.Depth > .002f || soil.Wear > .42f || relief.OnTimber(p, out _)) return false;
                    if (!Sheltered(p, soil.Y, tolerance)) return false;
                    var pad = new TrailPoint(p, soil.Y, WildSupport.Ground);
                    return !Blocked(pad, pad, bound) && !MeetsTree(pad, pad, bound, out _);
                }

                void Occupy(WildTrail bed)
                {
                    Point p = bed[bed.Count - 1].At;
                    result[found++] = bed;
                    Take(bed, approach);
                    busy.Add(new Run(p, p, length * (cat ? 1.893f : 1.28f)));
                    neighbours.Add((p, approach));
                }

                void Take(WildTrail line, float guard)
                {
                    float bound = 1.21f * outer + guard;
                    for (int i = 1; i < line.Count; ++i)
                    {
                        var a = line[i - 1].At;
                        var b = line[i].At;
                        if (new Run(a, b, bound).Through(origin.At))
                            busy.Add(new Run(a, b, guard));
                    }
                    Point end = line[line.Count - 1].At;
                    if (end.Distance(origin.At) < bound)
                        busy.Add(new Run(end, end, guard + .27f * length));
                    if (line.Inbound != line) Take(line.Inbound, guard);
                }

                bool Sheltered(Point p, float y, float tolerance)
                {
                    float half = .39f * length;
                    for (int k = 0; k < 4; ++k)
                    {
                        var at = island.Sample(p + Point.Forward(k * (PI * .5f)) * half);
                        if (at.Depth > .002f || at.Wear > .46f || Abs(at.Y - y) > tolerance * length) return false;
                    }
                    return true;
                }

                bool Crowded(Point p)
                {
                    foreach (var b in busy)
                        if (b.Through(p)) return true;
                    return false;
                }

                // A path can fork off another cleared approach, including
                // another member's path. Keep all original bearings.
                bool Along(Point p, WildTrail path)
                {
                    float last = 0;
                    for (int i = 1; i < path.Count; ++i)
                    {
                        if (path[i].Along > reach) return false;
                        if (path[i].Along < last + .67f * length ||
                            path[i].Support != WildSupport.Ground) continue;
                        last = path[i].Along;
                        Point side = path[i].At;
                        if (p.Distance(side) > p.Distance(origin.At) * .96f + length ||
                            (p - side).Dot(side - path[i - 1].At) < -.27f * length) continue;
                        if (Find(p, null, path, i)) return true;
                    }
                    return false;
                }

                bool Find(Point p, Point? mid = null, WildTrail pathway = null, int cut = 0)
                {
                    steps.Clear();
                    if (pathway != null)
                        for (int i = 1; i <= cut; i++)
                            if (!BedStep(pathway[i - 1].At, pathway[i].At)) return false;
                    var first = pathway == null ? origin : pathway[cut];
                    steps.Add(first);
                    corners.Clear();
                    corners.Add(first.At);
                    if (mid.HasValue) corners.Add(mid.Value);
                    corners.Add(p);
                    surveyed.Clear();
                    surveyed.AddRange(corners);
                    if (Walk(s, false, false, 0, default, 0, default, cell, false, out _, toBed: true) !=
                        TrailEnd.Resource) return false;
                    if (steps.Count < 2 || steps[steps.Count - 1].Along > outer * 1.21f) return false;
                    if (pathway != null)
                        for (int i = cut - 1; i >= 0; --i) steps.Insert(0, pathway[i]);
                    return true;
                }
            }
        }
    }

    public sealed partial class WildRange
    {
        // Open lairs are a group of sleeping places on the actual ground.
        // Every resident has a separate body and its own path to the common
        // trail. A mouth of a burrow can still serve successive residents.
        const float Rise = .79f;
        readonly WildTrail[] beds;
        readonly WildPose[] sleeping;
        readonly Grade[] bedding;
        readonly Grade outFood, backFood, outBank, backBank;
        readonly int streams;
        readonly float lead;

        public int BedCount => beds?.Length ?? 0;
        public WildTrail Bed(int member) => beds[member];

        // The fore and rear feet can be on different levels when the
        // animal turns in place, even though its centre stays fixed.
        // Measure the two components of the slope once at each support
        // at the bed, the fork and a feeding stop. No sampling in play.
        readonly struct Grade
        {
            readonly Point[] incline;
            readonly float blendAt, length;

            public Grade(IIsland island, WildTrail line, float size, bool entrance, bool meal = false)
            {
                blendAt = entrance ? 2 * size : float.PositiveInfinity;
                length = size;
                int n = line.Count;
                if (entrance)
                {
                    n = 1;
                    while (n < line.Count && line[n - 1].Along < blendAt + size) n++;
                }
                // A long food trail only needs its last support during a
                // meal. Fit runs inside the first three lengths, so the
                // missing middle never enters an interpolation.
                incline = new Point[meal && n < line.Count ? n + 1 : n];
                float half = WildTrail.HalfStance * size;
                var x = new Point(half, 0);
                var z = new Point(0, half);
                for (int i = 0; i < incline.Length; ++i)
                {
                    Point at = line[i < n ? i : line.Count - 1].At;
                    incline[i] = new Point(Level(at + x) - Level(at - x),
                                           Level(at + z) - Level(at - z)) * (.5f / half);
                }

                float Level(Point at) => island is IIslandLevels levels ?
                    levels.Elevation(at, out _) : island.Sample(at).Y;
            }

            public Point Last => incline[incline.Length - 1];

            public float Fit(WildTrail line, int i, float along, Point dir, ref float pitch)
            {
                if (i + 1 >= incline.Length) return 0;
                float f = Rules.Clamp((along - line[i].Along) / Max(.0001f, line[i + 1].Along - line[i].Along), 0, 1);
                var rise = incline[i] + (incline[i + 1] - incline[i]) * f;
                float blend = along <= blendAt ? 1 : Rules.Ease(1 - (along - blendAt) / length);
                pitch += (dir.Dot(rise) - pitch) * blend;
                return dir.Right.Dot(rise) * blend;
            }
        }

        WildPose Lie(int member)
        {
            var bed = beds[member];
            var end = bed[bed.Count - 1];
            var next = bed[bed.Count - 2];
            var dir = Point.Forward((next.At - end.At).Yaw + RestYaw(member));
            var rise = bedding[member].Last;
            return new WildPose(end.At, end.Y, dir, dir.Dot(rise), 0, 0,
                                WildAction.Rest, WildSupport.Ground, 1, crossSlope: dir.Right.Dot(rise));
        }

        static float RestYaw(int member) => 1.34f * Sin(2.1f + member * 3.7f);

        // Seconds from the common trail head. Walk this last stretch
        // in both directions and come to a complete stop at either end.
        WildPose Approach(int member, float t, bool returning)
        {
            var bed = beds[member];
            var p = sleeping[member];
            float duration = Duration(bed);
            if (t >= duration + Rise) return p;
            if (t > duration)
            {
                float rest = Rules.Ease((t - duration) / Rise);
                float delta = RestYaw(member);
                float arc = returning ? (delta < 0 ? -PI : PI) - delta : -delta;
                var dir = Point.Forward(p.Forward.Yaw + arc * (1 - rest));
                var rise = bedding[member].Last;
                return new WildPose(p.At, p.Y, dir, dir.Dot(rise), 0, 0,
                                    WildAction.Rest, WildSupport.Ground, rest, crossSlope: dir.Right.Dot(rise), pivot: arc);
            }
            float along = Leg(t, duration, bed.Length, out float speed);
            int i = bed.At(along, out var point, out var forward, out float grade, Min(.82f * Species.Length, .36f * Pace));
            if (!returning) { forward = -forward; grade = -grade; }
            float blend = Rules.Ease(t / Min(duration, .54f));
            if (blend < 1)
            {
                Point axis = (bed[1].At - bed[0].At) * (returning ? 1 : -1);
                float angle = Atan2(Facing.Right.Dot(axis), Facing.Dot(axis));
                forward = Point.Forward(forward.Yaw - angle * (1 - blend));
            }
            float side = bedding[member].Fit(bed, i, along, forward, ref grade);
            return new WildPose(point.At, point.Y, forward, grade, speed, returning ? along : bed.Length - along,
                                returning ? WildAction.Return : WildAction.Outward, WildSupport.Ground, 0,
                                crossSlope: side);
        }
    }
}
