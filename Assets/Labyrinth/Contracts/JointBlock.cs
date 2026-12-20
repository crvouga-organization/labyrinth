using System;
using System.Collections.Generic;
using static System.MathF;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.Contracts
{
    // The first Sides vertices are the exposed ends of the side joints.
    // Their projections bound both the rock and the buried part. The upper
    // envelope is convex so its planes are also exact collision half-spaces.
    public sealed partial class JointBlock
    {
        public readonly struct Corner
        {
            public readonly Point At;
            public readonly float Y;
            internal Corner(Point at, float y) { At = at; Y = y; }
        }

        readonly struct Face
        {
            public readonly int A, B, C;
            public readonly Point Rise;
            public readonly float Slope;

            internal Face(List<Corner> points, int a, int b, int c)
            {
                A = a; B = b; C = c;
                Corner p = points[a], q = points[b], r = points[c];
                Point u = q.At - p.At, v = r.At - p.At;
                Rise = (u.Right * (r.Y - p.Y) - v.Right * (q.Y - p.Y)) * (1 / v.Dot(u.Right));
                Slope = Rise.Length;
            }
        }

        readonly List<Corner> points = new List<Corner>(32);
        readonly List<Face> faces = new List<Face>(28);
        readonly Point[] inward;
        public readonly Point Axis, Dip;
        public readonly float Width, Wear;
        public int Sides => inward.Length;
        public int Count => points.Count;
        public int RoofFaces => faces.Count;
        public int Triangles => RoofFaces + 2 * Sides;
        public Corner this[int index] => points[index];

        public int Index(int i)
        {
            int t = i / 3;
            if (t < RoofFaces)
            {
                Face f = faces[t];
                return i % 3 == 0 ? f.A : i % 3 == 1 ? f.B : f.C;
            }
            // Two triangles for each buried heel. The heel reaches below
            // the nearest soundings and travels with its supporting corner.
            int side = (t - RoofFaces) / 2, next = (side + 1) % Sides;
            int foot = Count - Sides;
            return ((i - 3 * RoofFaces) % 6) switch
            {
                0 or 5 => side, 1 => foot + side, 2 or 3 => foot + next, _ => next
            };
        }

        internal bool Contains(Point p, float pad)
        {
            for (int i = 0; i < Sides; i++)
                if ((p - points[i].At).Dot(inward[i]) < -pad) return false;
            return true;
        }

        internal float Roof(Point p, float pad)
        {
            float y = float.PositiveInfinity;
            foreach (var f in faces)
            {
                Corner a = points[f.A];
                y = Min(y, a.Y + f.Rise.Dot(p - a.At) + pad * f.Slope);
            }
            return y;
        }

        // Signed clearance of a vertical cylinder expanding equally
        // horizontally and vertically against the same support planes.
        // Negative inside, in metres. Ground tint uses this at fitting.
        public float Clearance(Point p, float y)
        {
            float distance = float.NegativeInfinity;
            for (int i = 0; i < Sides; i++)
                distance = Max(distance, (points[i].At - p).Dot(inward[i]));
            foreach (var f in faces)
            {
                Corner a = points[f.A];
                distance = Max(distance, (y - a.Y - f.Rise.Dot(p - a.At)) / (1 + f.Slope));
            }
            return distance;
        }

        // Clip the swept centre against the footprint and all exposed
        // planes. Advance and retreat use exactly the same margins.
        public bool Blocks(Point a, Point b, float pad, float feet) => Blocks(a, b, pad, feet, 0);

        // Both height and radius may vary linearly. A narrowing root
        // gives back lateral clearance before the toe reaches the rock.
        public bool Blocks(Point a, Point b, float pad, float feet, float rise, float padChange = 0)
        {
            float enter = 0, leave = 1;
            Point d = b - a;
            bool Clip(Point n, Point origin, float clearance, float change)
            {
                float gap = n.Dot(a - origin) + clearance;
                float travel = n.Dot(d) + change;
                if (travel == 0) return gap >= 0;
                if (travel > 0) enter = Max(enter, -gap / travel);
                else leave = Min(leave, -gap / travel);
                return enter <= leave;
            }
            for (int i = 0; i < Sides; i++)
                if (!Clip(inward[i], points[i].At, pad, padChange)) return false;
            foreach (var f in faces)
            {
                Corner p = points[f.A];
                if (!Clip(f.Rise, p.At, p.Y - feet + pad * f.Slope, padChange * f.Slope - rise)) return false;
            }
            return true;
        }

        static float Signed(float value) => Rules.Clamp(value, -1, 1);
        static float Unit(float value) => Rules.Clamp(value, 0, 1);

        internal static Point Descent(LayerMap<LandCell> land, int i)
        {
            if (i < Side || i >= SurveyGrid.Count - Side || i % Side == 0 || i % Side == Side - 1)
                return default;
            return new Point(land[i-1].Height - land[i+1].Height, land[i-Side].Height - land[i+Side].Height)
                 * (.5f / Step);
        }

        internal JointBlock(SiteRecord site, Geography frame, LayerMap<LandCell> land,
                            Func<Point,Surface> bank, bool attached)
        {
            if (attached && site.Kind == Feature.Outcrop)
            {
                var section = new Section(site, land);
                Axis = (frame.North.Right * site.Direction.X + frame.North * site.Direction.Z).Unit;
                Dip = Axis * section.Along + Axis.Right * section.Across;
                Wear = section.Wear;
                inward = new Point[section.Rim.Count];
                Width = Slab(site, frame, section, bank, land);
                return;
            }
            LandCell rock = land[site.Source], toe = land[site.Cell];
            bool ledge = site.Kind == Feature.Outcrop, water = site.Why == Cause.Deposition;
            bool bedded = rock.Rock is Lithology.Shale or Lithology.Tuff or Lithology.Sandstone;
            float strength = rock.Resistance / 255f;
            float h = site.Height, radius = site.Radius;
            Point path = site.Direction.Squared < .0001f ? new Point(0, 1) : site.Direction.Unit;
            Point source = Descent(land, site.Source), bed = Descent(land, site.Cell);
            float shear = Signed(source.Dot(path.Right) * (ledge ? .61f : 2.1f));
            float bend = Signed(bed.Dot(ledge ? path : path.Right) * 3.3f);
            float impact = Unit((rock.Height - site.Y) / (19 * radius));
            float exposure = Unit(.37f * Sqrt(rock.Catchment) + .37f * rock.Slope - .38f);
            float aspect = Signed((rock.Slope - source.Length) * 2);
            Wear = water ? .91f : Unit(.08f + .23f * exposure + .51f * impact - .21f * strength);
            // A steeper traverse tips a falling layer out of its original
            // bedding. The intact ledge follows the strike across the hill.
            Point Map(Point p) => frame.North.Right * p.X + frame.North * p.Z;
            float turn = ledge ? 0 : 1.25f * shear - .67f * bend;
            Axis = Map((path + path.Right * turn).Unit).Unit;
            Dip = Map(source.Unit * (ledge ? -.19f : -.21f * strength) - bed * .23f);

            // Free a slab between two intersecting sets of joints. Widen
            // the cross section in massive stone and skew it under shear.
            float width = (bedded ? .46f : water ? .78f : .67f) + .15f * strength +
                          .13f * aspect - .12f * Abs(bend);
            float rake = .37f * shear + .29f * bend - .23f * aspect;
            Point u = Axis, v = (Axis.Right + Axis * rake) * width;
            var outline = new List<Point>(water ? 12 : 8);
            for (int i = 0; i < 4; i++)
            {
                float x = i == 0 || i == 3 ? 1 : -1, z = i < 2 ? 1 : -1;
                Point c = u * x + v * z;
                // Corner retreat responds to both exposed faces. A stream
                // bevels the cut again while sheltered corners stay sharp.
                float weather = .13f + Wear * .29f + .13f * x * (impact - .4f) +
                                .16f * z * bend + .14f * x * z * (shear - aspect);
                if (weather < .088f) { outline.Add(c); continue; }
                float along = Rules.Clamp(weather + x * .13f * shear, .08f, .41f);
                float across = Rules.Clamp(weather - z * .16f * aspect, .08f, .41f);
                Point a = c - v * (2 * z * across), b = c - u * (2 * x * along);
                outline.Add(i % 2 == 0 ? a : b);
                if (water) outline.Add((a + b) * .25f + c * .5f);
                outline.Add(i % 2 == 0 ? b : a);
            }
            inward = new Point[outline.Count];
            float longest = 0;
            foreach (var p in outline) longest = Max(longest, p.Length);
            Point center = frame.ToWorld(site.At);
            // The occupied bank can cut across a bare survey cell at
            // an angle. Seat the whole joint plane below its lowest
            // bearing, preserving the plan used to cost the quarry.
            Point slope = Map(bed);
            if (bank != null)
            {
                Point along = Axis * radius, across = Axis.Right * radius;
                slope = (along * (bank(center-along).Y - bank(center+along).Y) +
                         across * (bank(center-across).Y - bank(center+across).Y)) * (.5f / (radius * radius));
            }
            slope *= Min(.92f, (ledge ? .84f : .52f) * h / Max(.001f, slope.Length * radius));
            float seam = site.Y + (ledge ? -.09f : water ? .03f : .07f) * h;
            float heel = site.Y - radius * (.71f + toe.Slope) - .3f;
            Width = 0;
            for (int i = 0; i < Sides; i++)
            {
                Point d = outline[i] * (radius / longest);
                outline[i] = d;
                Width = Max(Width, Abs(d.Dot(Axis.Right)));
                if (bank == null) continue;
                float y = bank(center + d).Y;
                heel = Min(heel, y - .26f);
                float limit = ledge ? y - .06f : y + .11f * h;
                seam = Min(seam, limit + slope.Dot(d));
            }
            foreach (var d in outline) points.Add(new Corner(center + d, seam - slope.Dot(d)));

            // Tilt the upper bedding plane toward the toe, then intersect
            // it with the fracture planes. Both truncation and the crest
            // move as the fall turns or the local gradient changes.
            float lift = site.Y + h;
            Point peak = center + Axis * (radius * (.21f * aspect - .18f * impact))
                                + Axis.Right * (Width * (.16f * shear - .23f * bend));
            points.Add(new Corner(peak, lift));
            StartCap();
            var border = new List<(int, int)>(12);
            for (int i = 0; i < Sides; i++)
            {
                var rim = points[i];
                Point ray = rim.At - peak;
                float across = ray.Dot(Axis.Right) / Width, along = ray.Dot(Axis) / radius;
                float turnOut = Signed(shear * across + bend * along + aspect * across * along);
                float rise = Signed(Dip.Dot(ray) / h);
                float span = Rules.Clamp(.75f + .17f * turnOut + .12f * strength - .16f * Wear, .53f, .93f);
                float cut = Rules.Clamp(.39f + .31f * turnOut - .67f * rise + .16f * aspect, .12f, .84f);
                if (water) { span = .86f; cut = .48f - .09f * turnOut; }
                float dropToRim = lift - rim.Y;
                float split = ledge ? Max(cut, .65f * span) : cut;
                Chip(new Corner(peak + ray * span, lift - dropToRim * split), border);
                if (water || cut > .44f || ledge || bedded)
                {
                    float cap = water ? .45f : .31f + .25f * strength + .11f * turnOut;
                    float drop = water ? .12f : Rules.Clamp(.066f - .29f * rise + .08f * turnOut, .016f, .23f);
                    float depth = ledge ? Max(h * drop, .45f * cap * dropToRim) : h * drop;
                    Chip(new Corner(peak + ray * cap, lift - depth), border);
                }
            }
            if (attached && site.Why == Cause.Rockfall) RefitCreases(border);
            for (int i = 0; i < Sides; i++)
                points.Add(new Corner(points[i].At, Min(heel, points[i].Y - .08f)));
        }

        void StartCap()
        {
            for (int i = 0; i < Sides; i++)
            {
                int next = (i + 1) % Sides;
                inward[i] = (points[next].At - points[i].At).Right.Unit;
                faces.Add(new Face(points, Sides, i, next));
            }
        }

        // Two chips and the rim meet along a radial section. Rounding
        // a straight crease to world coordinates can make it a tiny
        // extra facet whose slope cuts through the rest of the block.
        // Refit only if the hull actually contains one of these slivers.
        void RefitCreases(List<(int, int)> border)
        {
            const float tolerance = .00005f;
            bool Between(int i, int j, int k)
            {
                if (j <= Sides) return false; // Keep every bearing and the crest.
                Corner a = points[i], b = points[j], c = points[k];
                Point u = b.At-a.At, v = c.At-a.At;
                float rise = b.Y-a.Y, height = c.Y-a.Y;
                float t = (u.Dot(v)+rise*height)/(v.Squared+height*height);
                float dy = rise-t*height;
                return t > 0 && t < 1 && (u-v*t).Squared+dy*dy < tolerance*tolerance;
            }
            bool Supports(Face face)
            {
                Corner a = points[face.A];
                foreach (var p in points)
                    if (!(p.Y-a.Y <= face.Rise.Dot(p.At-a.At)+.0002f)) return false;
                return true;
            }
            void Rebuild()
            {
                int first = Sides+1;
                var chips = points.GetRange(first,points.Count-first);
                points.RemoveRange(first,chips.Count);
                faces.Clear();
                StartCap();
                foreach (var chip in chips) Chip(chip,border,true);
            }
            // A subsequent chip can hide the tiny facet and leave
            // a reversed horizon in its place. Recompute the horizon
            // by testing orientation before dividing by projected area.
            bool refitted = false;
            for (int i = 0; i < faces.Count; i++)
            {
                Face f = faces[i];
                Point p = points[f.A].At;
                Point u = points[f.B].At-p, v = points[f.C].At-p;
                float area = u.Right.Dot(v);
                if (area <= 0 && !refitted)
                {
                    Rebuild();
                    refitted = true;
                    i = -1;
                    continue;
                }
                if (area > tolerance*(Abs(u.X)+Abs(u.Z)+Abs(v.X)+Abs(v.Z))) continue;
                int drop = Between(f.A,f.B,f.C) ? f.B : Between(f.A,f.C,f.B) ? f.C :
                           Between(f.B,f.A,f.C) ? f.A : -1;
                // A thin plane can meet its own corners yet cut across
                // the next fracture. Check the entire convex cap.
                if (drop < 0 || Supports(f)) continue;
                points.RemoveAt(drop);
                Rebuild();
                i = -1;
            }
        }

        // Incremental upper convex hull. A new extreme replaces the
        // visible facets. Opposing edges cancel inside the replaced patch.
        void Chip(Corner p, List<(int A, int B)> border, bool bed = false)
        {
            void Edge(int a, int b)
            {
                for (int i = 0; i < border.Count; i++)
                    if (border[i].A == b && border[i].B == a) { border.RemoveAt(i); return; }
                border.Add((a, b));
            }
            border.Clear();
            for (int i = faces.Count - 1; i >= 0; i--)
            {
                Face f = faces[i];
                Corner a = points[f.A];
                if (bed ? !Above(a, points[f.B], points[f.C], p)
                        : p.Y <= a.Y + f.Rise.Dot(p.At - a.At)) continue;
                Edge(f.A, f.B); Edge(f.B, f.C); Edge(f.C, f.A);
                faces.RemoveAt(i);
            }
            if (border.Count == 0) return;
            int index = points.Count;
            points.Add(p);
            foreach (var (a, b) in border) faces.Add(new Face(points, index, a, b));
        }
    }
}
