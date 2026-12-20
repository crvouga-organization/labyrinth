using System;
using System.Collections.Generic;
using System.Threading;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class WildRange
    {
        // Seconds from waking, food then water for each visitor.
        // Only these times survive installation. No shared cursor, so
        // checkpoint replay and arbitrary observations agree.
        readonly float[] starts;

        internal sealed class Departures
        {
            // One oriented footprint travelling between measured
            // stations or turning in place throughout a visit. Extents
            // in metres, times in seconds from the start of this trip.
            readonly struct Span
            {
                readonly Point centre, axis;
                readonly float reach, width, bounds, radius, pace;
                public readonly float From, To;

                public Span(TrailPoint a, TrailPoint b, float length, float start, float end)
                {
                    centre = (a.At + b.At) * .5f;
                    Point line = b.At - a.At;
                    float run = line.Length;
                    axis = run < .00001f ? new Point(0, 1) : line * (1 / run);
                    radius = .6f * length;
                    pace = run / Max(.0001f, end - start);
                    reach = run * .5f + radius;
                    width = run < .00001f ? radius : .236f * length;
                    bounds = reach + width;
                    From = start;
                    To = end;
                }

                // Forbid start offsets when the two boxes overlap at
                // any common time. First reject the full spatial sweeps.
                // Then clip that offset on both pairs of axes and on
                // the normal to relative motion. Allow one tick each
                // side for acceleration within a short station interval.
                public bool Meets(in Span b, out float low, out float high)
                {
                    Point d = centre - b.centre;
                    low = high = 0;
                    float pad = bounds + b.bounds;
                    if (Abs(d.X) > pad || Abs(d.Z) > pad || d.Squared > pad * pad) return false;
                    float cross = axis.Right.Dot(b.axis), dot = axis.Dot(b.axis);
                    float c = Abs(dot), s = Abs(cross);
                    if (Abs(axis.Right.Dot(d)) > width + s * b.reach + c * b.width ||
                        Abs(b.axis.Right.Dot(d)) > b.width + s * reach + c * width ||
                        Abs(axis.Dot(d)) > reach + c * b.reach + s * b.width ||
                        Abs(b.axis.Dot(d)) > b.reach + c * reach + s * width) return false;
                    float aHalf = .5f * (To - From), bHalf = .5f * (b.To - b.From);
                    high = aHalf + bHalf;
                    low = -high;
                    if (!Clip(axis.Dot(d), pace, dot * b.pace, radius + c * b.radius + s * b.width,
                              aHalf, bHalf, ref low, ref high) ||
                        !Clip(axis.Right.Dot(d), 0, cross * b.pace, width + s * b.radius + c * b.width,
                              aHalf, bHalf, ref low, ref high) ||
                        !Clip(b.axis.Dot(d), dot * pace, b.pace, b.radius + c * radius + s * width,
                              aHalf, bHalf, ref low, ref high) ||
                        !Clip(b.axis.Right.Dot(d), -cross * pace, 0, b.width + s * radius + c * width,
                              aHalf, bHalf, ref low, ref high)) return false;
                    Point normal = (axis * pace - b.axis * b.pace).Right;
                    float breadth = radius * Abs(normal.Dot(axis)) + width * Abs(normal.Dot(axis.Right)) +
                                    b.radius * Abs(normal.Dot(b.axis)) + b.width * Abs(normal.Dot(b.axis.Right));
                    if (!Limit(normal.Dot(d), normal.Dot(axis) * pace, breadth, ref low, ref high)) return false;
                    float mid = (b.From + b.To - From - To) * .5f;
                    low += mid - .04f;
                    high += mid + .04f;
                    return true;
                }

                // Relative speed expands each axis by the distance it
                // can cover in the other body's half interval.
                static bool Clip(float p, float a, float b, float span, float t, float u,
                                 ref float low, ref float high)
                {
                    float speed = Abs(a - b);
                    return Limit(p, a, span + speed * u, ref low, ref high) &&
                           Limit(p, b, span + speed * t, ref low, ref high);
                }

                static bool Limit(float p, float v, float width, ref float low, ref float high)
                {
                    if (Abs(v) < 1e-6f) return Abs(p) <= width + .00001f;
                    float mid = p / v, extent = width / Abs(v);
                    low = Max(low, mid - extent);
                    high = Min(high, mid + extent);
                    return low <= high;
                }
            }

            sealed class Track
            {
                public readonly Span[] Footprint;
                public readonly float Duration;
                public readonly List<Conflict> Avoid = new List<Conflict>();
                public readonly WildRange Range;
                public readonly bool Drinking;
                public readonly List<float> Traffic = new List<float>();
                public readonly Point Low, High;

                public Track(WildRange r, bool drinking)
                {
                    Range = r;
                    Drinking = drinking;
                    WildTrail leg = drinking ? r.Water : r.Food;
                    float outTime = drinking ? r.drink : r.forage;
                    float visit = drinking ? Sip : r.meal;
                    float inTime = drinking ? r.fromWater : r.fromFood;
                    Duration = outTime + visit + inTime;
                    float length = r.Species.Length;
                    Point pad = new Point(length, length);
                    Low = r.Minimum - pad;
                    High = r.Maximum + pad;
                    Footprint = new Span[leg.Count + leg.Inbound.Count - 1];
                    int used = 0;
                    Path(leg, 0, outTime, false);
                    var stop = leg[leg.Count - 1];
                    Footprint[used++] = new Span(stop, stop, length, outTime, outTime + visit);
                    Path(leg.Inbound, outTime + visit, inTime, true);

                    void Path(WildTrail line, float offset, float duration, bool back)
                    {
                        if (duration == 0) return;
                        // Invert Leg at each real station, including
                        // braking and the independent return distance.
                        float ramp = Ramp(duration);
                        float pace = line.Length / (duration - ramp);
                        int start = back ? line.Count - 1 : 0, step = back ? -1 : 1;
                        float previous = 0;
                        for (int j = 1; j < line.Count; ++j)
                        {
                            int i = start + j * step;
                            var p = line[i];
                            float d = Min(p.Along, line.Length - p.Along);
                            float t = d < .5f * ramp * pace ? Sqrt(2 * ramp * d / pace) : d / pace + .5f * ramp;
                            if (back == (p.Along <= line.Length * .5f)) t = duration - t;
                            Footprint[used++] = new Span(line[i - step], p, length, offset + previous, offset + t);
                            previous = t;
                        }
                    }
                }
            }

            readonly struct Conflict
            {
                public readonly Track Other;
                public readonly float Early, Late;

                public Conflict(Track other, float low, float high)
                {
                    Other = other; Early = low; Late = high;
                }

                public float Wait(float time)
                {
                    var list = Other.Traffic;
                    int n = list.Count;
                    if (n == 0 || list[0] + Early > time || list[n - 1] + Late <= time) return time;
                    int low = 0;
                    while (low + 1 < n)
                    {
                        int mid = (low + n) / 2;
                        if (list[mid] + Early <= time) low = mid;
                        else n = mid;
                    }
                    return Max(time, list[low] + Late);
                }
            }

            readonly List<Track> occupied = new List<Track>();

            public float[] Fit(WildRange r)
            {
                if (r.first > 0) occupied.Add(new Track(r, false));
                if (r.cycle > r.first) occupied.Add(new Track(r, true));
                return new float[2 * (int)Ceiling(r.span / r.cycle) * r.Slots];
            }

            // Serve visitors in local waking order. An earlier claim
            // may force a wait back at the refuge. Never shorten the
            // return or send a visitor out after its last safe start.
            readonly struct Call : IComparable<Call>
            {
                public readonly Track Line;
                public readonly int Number;
                public readonly float Due;

                public Call(Track line, int n)
                {
                    Line = line; Number = n;
                    var r = line.Range;
                    Due = n % r.Slots * r.spacing + n / r.Slots * r.cycle + (line.Drinking ? r.first : 0);
                }

                public int CompareTo(Call other)
                {
                    int c = Due.CompareTo(other.Due);
                    if (c == 0) c = Line.Range.Index.CompareTo(other.Line.Range.Index);
                    if (c == 0) c = Number.CompareTo(other.Number);
                    return c;
                }

                public void Leave()
                {
                    var r = Line.Range;
                    int n = Number;
                    bool drink = Line.Drinking;
                    var times = r.starts;
                    int idx = n * 2 + (drink ? 1 : 0);
                    float t = Due;
                    if (drink && r.first > 0) t = Max(t, times[idx - 1] + r.first);
                    else if (n >= r.Slots)
                    {
                        int k = (n - r.Slots) * 2;
                        t = Max(t, r.cycle == r.first ? times[k] + r.first : times[k + 1] + r.cycle - r.first);
                    }
                    if (n % r.Slots == 0 || (drink ? r.drink : r.forage) > 0)
                    {
                        t += r.wake;
                        var prior = Line.Traffic;
                        if (prior.Count > 0) t = Max(t, prior[prior.Count - 1]);
                        float previous;
                        do
                        {
                            previous = t;
                            foreach (var c in Line.Avoid) t = c.Wait(t);
                        }
                        while (t > previous && t + Line.Duration <= r.wake + r.span);
                        if (t + Line.Duration <= r.wake + r.span) prior.Add(t);
                        else t = r.wake + r.span;
                        t -= r.wake;
                    }
                    times[idx] = t;
                }
            }

            public void Settle(CancellationToken token)
            {
                int count = 0;
                foreach (var track in occupied) count += track.Range.starts.Length / 2;
                var calls = new Call[count];
                int i = 0;
                foreach (var line in occupied)
                {
                    token.ThrowIfCancellationRequested();
                    Build(line);
                    for (int j = 0; j < line.Range.starts.Length / 2; ++j) calls[i++] = new Call(line, j);
                }
                Array.Sort(calls);
                foreach (var call in calls) call.Leave();
            }

            void Build(Track track)
            {
                var result = track.Avoid;
                for (int n = 0; n < occupied.Count; ++n)
                {
                    var other = occupied[n];
                    if (other.Low.X > track.High.X || other.Low.Z > track.High.Z ||
                        track.Low.X > other.High.X || track.Low.Z > other.High.Z) continue;
                    int begin = result.Count;
                    foreach (ref readonly var a in track.Footprint.AsSpan())
                    foreach (ref readonly var b in other.Footprint.AsSpan())
                    {
                        if (!a.Meets(b, out float low, out float high)) continue;
                        for (int i = result.Count - 1; i >= begin; --i)
                        {
                            var hit = result[i];
                            if (low > hit.Late || high < hit.Early) continue;
                            low = Min(low, hit.Early); high = Max(high, hit.Late);
                            result.RemoveAt(i);
                        }
                        result.Add(new Conflict(other, low, high));
                    }
                    // A nocturnal neighbour can straddle this range's
                    // dawn. Compare both adjacent days as well.
                    if (other.Range == track.Range) continue;
                    int end = result.Count;
                    for (int i = begin; i < end; i++)
                    {
                        var hit = result[i];
                        result.Add(new Conflict(other, hit.Early + Day, hit.Late + Day));
                        result.Add(new Conflict(other, hit.Early - Day, hit.Late - Day));
                    }
                }
            }
        }
    }

    public sealed partial class WildlifeRoutes
    {
        sealed partial class Fitting
        {
            // Follow the trail up to the edge of the visiting prey's
            // tracks. The hunter can search those tracks without waiting
            // inside the entrance. Keep the same source and route.
            void Investigate(AnimalSpecies s, WildRange prey)
            {
                int end = steps.Count - 1;
                if (end == 0) return;
                float room = .68f * s.Length + .61f * prey.Species.Length;
                if (Clear(steps[end])) return;
                int first = end;
                while (first > 0 && !Clear(steps[first]) &&
                       steps[end].Along - steps[first].Along < 2.3f * room) --first;
                var start = steps[first];
                Point axis = steps[first + 1].At - start.At;
                int cell = prey.Colony.Cell;
                float low = 0, high = 1;
                TrailPoint point = start;
                for (int j = 0; j < 6; ++j)
                {
                    float t = (low + high) * .5f;
                    Point at = start.At + axis * t;
                    float bed = TrailLevel(s, at, out float water);
                    var next = Footing(s, at, bed, water);
                    if (Passage(s, water - bed) != TrailEnd.Resource || !Clear(next)) high = t;
                    else { low = t; point = next; }
                }
                returning.Clear();
                returning.AddRange(steps);
                if (SurveyGrid.Index(frame.ToGeographic(point.At)) == cell && Clear(point) &&
                    Reach(point.At)) { Join(); return; }

                // The trail may lead right along that approach. Test
                // alternatives in this cell, including its edges, and
                // sweep the entire last leg against the same obstacles.
                Point centre = frame.ToWorld(SurveyGrid.At(cell));
                float best = 2.6f * room + .6f;
                bool found = false;
                for (int i = -4; i <= 4; ++i)
                for (int j = -4; j <= 4; ++j)
                {
                    Point at = centre + (frame.North * i + frame.North.Right * j) * .495f;
                    float run = start.At.Distance(at);
                    if (run >= best || SurveyGrid.Index(frame.ToGeographic(at)) != cell) continue;
                    float y = TrailLevel(s, at, out float w);
                    if (Passage(s, w - y) != TrailEnd.Resource || !Clear(Footing(s, at, y, w)) ||
                        !Reach(at)) continue;
                    best = run;
                    point = steps[steps.Count - 1];
                    found = true;
                }
                if (found && Reach(point.At)) { Join(); return; }
                steps.Clear();
                steps.AddRange(returning);

                void Join()
                {
                    steps.RemoveAt(0);
                    returning.RemoveRange(first + 1, end - first);
                    returning.AddRange(steps);
                    steps.Clear();
                    steps.AddRange(returning);
                }

                bool Reach(Point at)
                {
                    if (first == 0 && at.Distance(start.At) < .01f) return false;
                    steps.Clear();
                    steps.Add(start);
                    corners.Clear();
                    corners.Add(start.At);
                    corners.Add(at);
                    return Walk(s, false, false, 0, default, 0, default, cell, false, out _) == TrailEnd.Resource;
                }

                bool Clear(TrailPoint p) => Away(p, prey.Food) && Away(p, prey.Water);
                bool Away(TrailPoint p, WildTrail path) =>
                    Past(p, path) && (path.Inbound == path || Past(p, path.Inbound));
                bool Past(TrailPoint p, WildTrail path)
                {
                    Point offset = p.At - path[0].At;
                    float height = p.Y - path[0].Y;
                    float radius = room * room;
                    if (offset.Squared + height * height < radius) return false;
                    for (int j = 1; j < path.Count; ++j)
                    {
                        Point d = path[j].At - path[j - 1].At;
                        float dy = path[j].Y - path[j - 1].Y;
                        float t = Rules.Clamp((offset.Dot(d) + height * dy) / Max(.000001f, d.Squared + dy * dy), 0, 1);
                        float h = height - t * dy;
                        if ((offset - d * t).Squared + h * h < radius) return false;
                        offset -= d;
                        height -= dy;
                    }
                    return true;
                }
            }
        }
    }
}
