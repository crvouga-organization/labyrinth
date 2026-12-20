using System;
using System.Collections.Generic;
using static System.MathF;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.Contracts
{
    public sealed partial class JointBlock
    {
        // A bed can meet its neighbour along a shared edge. The smallest
        // dynamic terrain window is three metres around a moving body.
        // Leave room for the diagonal half-width of a ballast as well.
        public const float SectionReach = 2.18f;

        public static SiteRecord MeasureBed(SiteRecord site, LayerMap<LandCell> land)
        {
            var section = new Section(site, land);
            float radius = 0;
            foreach (var p in section.Rim) radius = Max(radius, p.Distance(site.At));
            site.Radius = radius + .0003f;
            site.Height += section.High - site.Y;
            return site;
        }

        static float Level(LayerMap<LandCell> land, Point p)
        {
            float x = p.X / Step, z = p.Z / Step;
            int u = (int)Floor(x), v = (int)Floor(z);
            int i = (v+SurveyGrid.Half)*Side + u + SurveyGrid.Half;
            Facet(i, x-u, z-v, land[i].CrossBank, out int a, out int b, out int c,
                  out float first, out float second, out float third);
            return land[a].Height * first + land[b].Height * second + land[c].Height * third;
        }

        readonly struct Section
        {
            internal readonly List<Point> Rim;
            internal readonly List<SiteRecord> Adjoining;
            internal readonly Point Crest;
            internal readonly float Wear, Along, Across, Shear, High;

            internal Section(SiteRecord site, LayerMap<LandCell> land)
            {
                int i = site.Source;
                LandCell rock = land[i];
                Point axis = site.Direction, up = axis.Right;
                Point descent = Descent(land, i);
                Point shift = site.At - At(i);
                float hard = rock.Resistance / 255f;
                float creep = shift.Dot(axis), retreat = shift.Dot(up);
                bool layered = rock.Rock is Lithology.Shale or Lithology.Tuff or Lithology.Sandstone;
                float grade = Max(0, -descent.Dot(up));
                Shear = Signed(descent.Dot(axis) - .86f * creep);
                Along = -.57f * Shear;
                Across = grade * (layered ? .61f : .42f) - .31f * retreat;
                Wear = Unit(.11f + .12f * Sqrt(rock.Catchment) + .23f * retreat - .16f * hard);

                // The cross-joint truncates both faces of a slab.
                // Release is strongest towards the unsupported corner.
                var corners = new List<Point>(14);
                float section = Signed(rock.Slope - grade);
                float width = (layered ? .25f : .38f) + .41f * hard + .18f * grade + .42f * section;
                float length = .37f + .94f * hard + .38f * Unit(grade) - .31f * Wear;
                for (int side = -1; side <= 1; side += 2)
                {
                    float spread = length * (1 + side * .26f * Shear);
                    Point end = axis * (spread * side);
                    Point across = up + axis * (.31f * Shear);
                    float toe = width * (1 - .64f * retreat + side * .87f * Shear);
                    float cap = width * (.73f + .47f * retreat - side * .59f * Shear);
                    Add(end + across * (width * (side * creep + .17f * retreat)));
                    Add(end * (.69f + .23f * retreat) + across * cap);
                    Add(end * (.57f + .36f * side * creep) - across * toe);
                }
                void Add(Point d)
                {
                    Point p = site.At + d * Min(1, 1.91f / d.Length);
                    Point delta = p - At(i);
                    corners.Add(At(i) + new Point(Rules.Clamp(delta.X,-1.83f,1.83f),
                                                 Rules.Clamp(delta.Z,-1.83f,1.83f)));
                }

                // A pair of attached sections has two common break points.
                // Find these in the geographic frame before either rotation.
                Adjoining = new List<SiteRecord>(4);
                foreach (var next in land.Sites)
                {
                    if (next.Kind != Feature.Outcrop || rock.Rock != land[next.Source].Rock) continue;
                    int gap = Math.Abs(next.Source - i);
                    if (gap != 1 && gap != Side) continue;
                    Point mid = (At(i) + At(next.Source)) * .5f;
                    Point normal = gap == 1 ? new Point(1,0) : new Point(0,1);
                    Point tangent = normal.Right;
                    float Span(Point p)
                    {
                        float d = (p-mid).Dot(normal);
                        return Sqrt(Max(0, 2.16f*2.16f-d*d));
                    }
                    float a = (site.At-mid).Dot(tangent), b = (next.At-mid).Dot(tangent);
                    float low = Max(-1.73f, Max(a - Span(site.At), b - Span(next.At)));
                    float high = Min(1.73f, Min(a + Span(site.At), b + Span(next.At)));
                    float strike = Abs((axis + next.Direction).Dot(normal) * .5f);
                    float bend = (axis - next.Direction).Length;
                    float roll = Abs((site.At - At(i) - (next.At - At(next.Source))).Dot(tangent));
                    float lockup = .21f + .24f * strike + .49f * ((rock.Resistance + land[next.Source].Resistance) / 510f);
                    float hold = Unit(lockup - .42f * bend - .23f * roll);
                    float reach = (high - low) * .5f * hold;
                    if (reach < .11f) continue;
                    Adjoining.Add(next);
                    float center = (high + low) * .5f;
                    corners.Add(mid + tangent * (center - reach));
                    corners.Add(mid + tangent * (center + reach));
                }
                Rim = Outline(corners, At(i));
                // Locate the upper break on the interior rise. Keep
                // the rim shared, while each ledge tips with its own bed.
                Point rise = up - axis * (.38f * Shear);
                float distance = float.PositiveInfinity;
                for (int k = 0; k < Rim.Count; k++)
                {
                    Point normal = (Rim[(k+1) % Rim.Count] - Rim[k]).Right;
                    if (normal.Dot(rise) >= 0) continue;
                    distance = Min(distance, (Rim[k]-site.At).Dot(normal) / normal.Dot(rise));
                }
                float pitch = Rules.Clamp(.24f + .49f * retreat + .22f * section - .24f * Wear,.08f,.61f);
                Crest = site.At + rise * (distance * pitch);
                High = Max(site.Y, Level(land, Crest));
                // Trace the upper break along strike to the adjoining
                // section. It can be higher at the end than at the centre.
                foreach (var next in Adjoining)
                {
                    Point normal = (At(next.Source)-At(i)).Unit;
                    float strike = Abs(normal.Dot(axis));
                    if (strike < .67f) continue;
                    Point mid = default;
                    foreach (var p in Rim)
                        if ((p-At(i)).Dot(normal) == .5f*Step) mid += p*.5f;
                    Point bearing = site.At + (mid-site.At)*(.53f+.38f*strike);
                    float level = Level(land,bearing);
                    if (level <= High) continue;
                    Crest = bearing;
                    High = level;
                }
            }

            // Upper and lower chains of the convex footprint. Remove
            // splinters too short to carry an independent supporting plane.
            static List<Point> Outline(List<Point> corners, Point cell)
            {
                corners.Sort((a,b) => a.X == b.X ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
                var rim = new List<Point>(corners.Count);
                void Chain(int start, int end, int step)
                {
                    int first = rim.Count;
                    for (int i = start; ; i += step)
                    {
                        Point p = corners[i];
                        while (rim.Count > first + 1)
                        {
                            Point a = rim[rim.Count-2], b = rim[rim.Count-1];
                            if ((p-b).Dot((b-a).Right) > 0) break;
                            rim.RemoveAt(rim.Count-1);
                        }
                        rim.Add(p);
                        if (i == end) break;
                    }
                    rim.RemoveAt(rim.Count-1);
                }
                Chain(0, corners.Count-1, 1);
                Chain(corners.Count-1, 0, -1);
                for (int k = rim.Count-1; k >= 0 && rim.Count > 3; k--)
                {
                    Point p = rim[k];
                    if (Max(Abs(p.X-cell.X),Abs(p.Z-cell.Z)) >= Step*.5f) continue;
                    Point a = p-rim[(k+rim.Count-1)%rim.Count], b = rim[(k+1)%rim.Count]-p;
                    if (a.Length < .09f || a.Unit.Dot(b.Unit) > .9987f) rim.RemoveAt(k);
                }
                return rim;
            }
        }

        float Slab(SiteRecord site, Geography frame, Section bed, Func<Point, Surface> bank,
                   LayerMap<LandCell> land)
        {
            Point center = frame.ToWorld(site.At);
            float lift = site.Y + site.Height;
            float rise = lift - bed.High;
            float width = 0, heel = site.Y - site.Radius * (1 + land[site.Source].Slope);

            // Retreat below daylight at a free end. A joint holds its
            // bearing across the common edge of two adjoining sections.
            foreach (var p in bed.Rim)
            {
                Point at = frame.ToWorld(p);
                Point offset = p - At(site.Source);
                bool joined = Max(Abs(offset.X),Abs(offset.Z)) >= Step * .5f;
                float ground = bank == null ? Level(land, p) : bank(at).Y;
                float breakY = ground - .11f;
                if (joined)
                {
                    int j = site.Source + (Abs(offset.X) > Abs(offset.Z) ? Sign(offset.X) : Side * Sign(offset.Z));
                    var a = land[site.Source];
                    var b = land[j];
                    float seam = ground - (a.Height + b.Height) * .5f;
                    float damage = Abs(a.Slope - b.Slope);
                    float bearing = Unit(.27f + .23f * (a.Slope + b.Slope) - damage - .36f * seam);
                    // Both plates finish on the same edge. Set the
                    // exposed height using the lesser of the two caps.
                    foreach (var next in bed.Adjoining)
                    {
                        if (next.Source != j) continue;
                        float lip = Min(lift, next.Y + next.Height) - .036f;
                        float height = Min(site.Height,next.Height);
                        breakY = Min(lip, ground + bearing * Min(.59f,.93f*height) - .046f);
                    }
                }
                points.Add(new Corner(at, Min(lift - .003f, breakY)));
                heel = Min(heel, ground - .31f);
                width = Max(width, Abs((p-site.At).Dot(site.Direction.Right)));
            }
            RimFaces(0, Sides-1);
            for (int i = 0; i < Sides; i++)
                inward[i] = (points[(i+1)%Sides].At - points[i].At).Right.Unit;

            // A high line recessed from the lip, a dipping shelf,
            // then the steeper joint to the toe. Follow the local
            // section back towards the bearing, not a lathed ring.
            var border = new List<(int, int)>(12);
            Point peak = frame.ToWorld(bed.Crest);
            Chip(new Corner(peak, lift), border, true);
            if (peak.Distance(center) > .15f)
                Chip(new Corner(center, site.Y + .62f * rise), border, true);
            for (int i = 0; i < Sides; i++)
            {
                Point ray = points[i].At - center;
                float shear = bed.Shear * ray.Dot(Axis) / site.Radius;
                float around = ray.Dot(Axis.Right) / width;
                if (around > .41f) continue;
                float length = Rules.Clamp(.78f + .15f * shear + .27f * around - .36f * Wear,.33f,.87f);
                Point p = center + ray * length;
                float ground = bank == null ? Level(land, frame.ToGeographic(p)) : bank(p).Y;
                float ledge = ground + rise * Rules.Clamp(.83f + .48f * shear - .34f * around,.17f,1.26f);
                float cap = lift - .095f * rise + Min(0, Dip.Dot(p - peak));
                Chip(new Corner(p, Min(ledge, cap)), border, true);
            }
            for (int i = 0; i < Sides; i++)
                points.Add(new Corner(points[i].At, Min(heel, points[i].Y - .08f)));
            return width;
        }

        // The crest can carry several corners on one bedding plane.
        // Test the side of a face before rounding a slope or dividing by
        // triangle area. Otherwise an interior edge of that plane can be
        // mistaken for a boundary while extending the convex hull.
        static bool Above(Corner a, Corner b, Corner c, Corner p)
        {
            double ux = (double)b.At.X - a.At.X, uz = (double)b.At.Z - a.At.Z, uy = (double)b.Y - a.Y;
            double vx = (double)c.At.X - a.At.X, vz = (double)c.At.Z - a.At.Z, vy = (double)c.Y - a.Y;
            double dx = (double)p.At.X - a.At.X, dz = (double)p.At.Z - a.At.Z, dy = (double)p.Y - a.Y;
            return dy * (uz * vx - ux * vz) > dx * (uz * vy - vz * uy) + dz * (vx * uy - ux * vy);
        }

        // The daylight intersections have distinct elevations. Hinge a
        // plane around the closing edge until it touches the highest
        // remaining corner, then fit the two shorter chains in turn.
        void RimFaces(int start, int end)
        {
            if (end - start < 2) return;
            Corner a = points[end], b = points[start];
            Point edge = b.At - a.At;
            float slope = (b.Y - a.Y) / edge.Squared;
            float steepest = float.NegativeInfinity;
            int next = start + 1;
            for (int k = start + 1; k < end; k++)
            {
                Point d = points[k].At - a.At;
                float rise = points[k].Y - a.Y - slope * edge.Dot(d);
                float grade = rise / edge.Right.Dot(d);
                if (grade <= steepest) continue;
                steepest = grade;
                next = k;
            }
            faces.Add(new Face(points, end, start, next));
            RimFaces(start, next);
            RimFaces(next, end);
        }
    }
}
