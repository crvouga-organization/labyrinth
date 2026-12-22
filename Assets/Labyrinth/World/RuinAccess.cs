using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class AfterTime
    {
        const int Bay = Stonework.Bay, HalfBay = Bay / 2;
        const float HalfStone = Stonework.Thickness / 2;
        readonly HashSet<Point> dividers = new HashSet<Point>();
        readonly List<Point> protectedSites = new List<Point>();
        readonly HashSet<Point> interior = new HashSet<Point>();
        readonly Dictionary<Point, bool> dry = new Dictionary<Point, bool>();

        (Point From, Point To)? blocked;
        float districtWidth;

        void Courts()
        {
            // Read the actual runs. A jamb is part of a closed doorway when
            // checking if two places already have an independent connection.
            foreach (Run r in runs)
                if (r.Half >= HalfBay) dividers.Add(r.Original.Center);
            foreach (var site in built.Sites)
                if (site.Kind == Feature.Shrine || site.Kind == Feature.Guardian ||
                    site.Kind == Feature.Cistern || site.Kind == Feature.Canal)
                    protectedSites.Add(frame.ToWorld(site.At));
            var w = plan.Works;
            dividers.Add(w.Entrance.Center);
            dividers.Add(w.Lock.Center);
            dividers.Add(w.Shortcut.Center);
            dividers.Add(w.Sluice.Center);
            var queue = new Queue<Point>();
            queue.Enqueue(w.Entrance.Along(HalfBay));
            queue.Enqueue(w.Lock.Along(HalfBay));
            while (queue.Count != 0)
            {
                Point p = queue.Dequeue();
                if (!interior.Add(p)) continue;
                // A missing outer wall is for the full perimeter proof to
                // reject. Never extend the fit into unbounded open country.
                if (interior.Count > runs.Length * 2) return;
                foreach (var d in Axes)
                    if (!dividers.Contains(p + d * HalfBay)) queue.Enqueue(p + d * Bay);
            }
            // An offering screen is a solid even though it is shorter than
            // a partition. Its chamber cannot certify an alternate crossing.
            foreach (Run r in runs)
                if (r.Half < HalfBay) interior.Remove(r.Original.Center);
            Point low = w.Entrance.Center, high = low;
            foreach (var p in interior)
            {
                low = new Point(Scalar.Min(p.X, low.X), Scalar.Min(p.Z, low.Z));
                high = new Point(Scalar.Max(p.X, high.X), Scalar.Max(p.Z, high.Z));
            }
            districtWidth = Scalar.Max(high.X - low.X, high.Z - low.Z) + Bay;
            Topple();
            Inundate();
        }

        bool Reserved(Point p)
        {
            foreach (var at in protectedSites)
                if (p.Distance(at) < Bay) return true;
            var w = plan.Works;
            return p.Distance(w.Entrance.Center) < Bay || p.Distance(w.Lock.Center) < Bay ||
                p.Distance(w.Shortcut.Center) < Bay || p.Distance(w.Sluice.Center) < Bay ||
                Segment(p, w.Pan, w.Ballast) < 10 || Segment(p, w.Plate, w.Barrel) < 10 ||
                p.Distance(w.Fruit) < 9 || p.Distance(w.Pen) < 9 || p.Distance(w.Den) < 9 ||
                p.Distance(w.Latch) < 9 || p.Distance(w.Chest) < 12;
        }

        // Local screen for a spare passage inside one pressure compartment.
        // Both shoulders of the laden crossing must have continuous footing.
        // The independent one-metre proof below also checks all lock states.
        bool Sound(Point centre, Point along)
        {
            if (dry.TryGetValue(centre, out bool sound)) return sound;
            for (int k = -1; k <= 1; k++)
            {
                Point line = centre + along.Right * k;
                float y = Floor(line - along * HalfBay).Y;
                for (int j = -HalfBay; j <= HalfBay; j++)
                {
                    var s = Floor(line + along * j);
                    if (s.Depth > 0 || Scalar.Abs(s.Y - y) > 0.56f) return dry[centre] = false;
                    y = s.Y;
                }
            }
            return dry[centre] = true;
        }

        bool Detour(Point from, Point to, Point removed)
        {
            if (!interior.Contains(from) || !interior.Contains(to) || from.Equals(removed) || to.Equals(removed))
                return false;
            var seen = new HashSet<Point> { from };
            var queue = new Queue<(Point At, int Metres)>();
            queue.Enqueue((from, 0));
            while (queue.Count != 0)
            {
                var (p, metres) = queue.Dequeue();
                // A trip farther than the whole district is wide is not a
                // local way round a fall. Keep that stone in the apron.
                if (metres + Bay > districtWidth) return false;
                foreach (Point axis in Axes)
                {
                    Point joint = p + axis * HalfBay, next = p + axis * Bay;
                    if (joint.Equals(removed) || next.Equals(removed) || dividers.Contains(joint) ||
                        !interior.Contains(next) || seen.Contains(next) || !Sound(joint, axis)) continue;
                    if (next.Equals(to)) return true;
                    seen.Add(next);
                    queue.Enqueue((next, metres + Bay));
                }
            }
            return false;
        }

        void Topple()
        {
            // Only a failed end whose lost height can span the gap can leave
            // a cross-bay pile. Resolve the largest unsupported fall first.
            const float span = Bay - Stonework.Thickness;
            var choices = new List<(float Score, int Run, int Side, int End)>();
            for (int i = 0; i < runs.Length; i++)
            {
                var r = runs[i];
                if (r.Failure == 0 || r.Lost < span || r.Half < HalfBay) continue;
                for (int end = -1; end <= 1; end += 2)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Point across = r.Along.Right * sign;
                    Point near = r.Original.Center + r.Along * (HalfBay * end);
                    Point mid = near + across * HalfBay;
                    Point far = near + across * Bay;
                    if (dividers.Contains(mid) || Reserved(mid) ||
                        !interior.Contains(mid - r.Along * HalfBay) || !interior.Contains(mid + r.Along * HalfBay))
                        continue;
                    bool stop = false;
                    foreach (Block b in plan.Walls)
                        if (b.Contains(far)) { stop = true; break; }
                    if (!stop) continue;
                    float drop = Floor(near).Y - Floor(far).Y;
                    float thrust = GeographicAxis(across).Dot(plan.Land.Wind) * land[r.Source].Wind / 255f;
                    float brace = r.Bracing(end < 0 ? r.Left : r.Right);
                    float reach = r.Lost + drop + thrust - 2 * brace;
                    if (reach >= span && drop + thrust > 0) choices.Add((-reach, i, sign, end));
                }
            }
            choices.Sort();
            foreach (var choice in choices)
            {
                Run r = runs[choice.Run];
                Point across = r.Along.Right * choice.Side;
                Point mid = r.Original.Center + (r.Along * choice.End + across) * HalfBay;
                if (!Sound(mid, r.Along) ||
                    !Detour(mid - r.Along * HalfBay, mid + r.Along * HalfBay, mid)) continue;
                float y = Floor(mid).Y;
                float high = Scalar.Max(y, Scalar.Max(Floor(mid - across * (span / 2)).Y,
                                                     Floor(mid + across * (span / 2)).Y));
                // The compacted prism cannot use more masonry than fell.
                float top = Quantize(high + 3.12f + 0.52f * Saturate((r.Lost - span) / span), 100);
                if ((top - y) * span > 2 * r.Half * r.Lost) continue;
                Point half = across.X == 0 ? new Point(HalfStone, span / 2) : new Point(span / 2, HalfStone);
                plan.Walls.Add(new Block(mid, half, top));
                dividers.Add(mid);
                blocked = (mid - r.Along * HalfBay, mid + r.Along * HalfBay);
                Proof.AgedPassages(plan, token);
                sites.Add(new SiteRecord
                {
                    At = frame.ToGeographic(mid), Direction = GeographicAxis(across), Y = y,
                    Radius = span / 2, Height = top - y, Kind = Feature.Rubble, Why = Cause.Collapse,
                    From = Epoch.Ancients, Source = r.Source, Parent = r.Parent, Year = r.Failure
                });
                for (int j = -HalfBay + 1; j < HalfBay; j++)
                {
                    ref RuinCell here = ref cells[Cell(mid + across * j)];
                    here.Debris = here.Fracture = 255;
                    here.WallCm = Math.Max(here.WallCm, (ushort)Round((top - y) * 100));
                    here.Shade = Scalar.Max(here.Shade, Fraction(0.42f));
                }
                // Resolve one coherent overturn at this scale. The remaining
                // broken courses contribute to their local aprons of stone.
                return;
            }
        }
    }

    internal static partial class Proof
    {
        // Use the finished-geometry solver before accepting each new barrier.
        // This part of the proof needs only the works, relief and obstacles.
        internal static void AgedPassages(Plan plan, CancellationToken token)
        {
            var route = new Passage(new SurveyedIsland(plan)).Check(token);
            SiteRejected.Unless(route.Added >= MinimumFloor, "Lost usable floor during abandonment");
        }
    }
}
