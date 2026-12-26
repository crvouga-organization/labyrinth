using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class AfterTime
    {
        // Retain the original dimensions separately, including the shared
        // masonry at a corner. Only perpendicular returns brace a free end.
        sealed class Run
        {
            internal Block Original;
            internal Point Along;
            internal float Half, Base, Bearing, Bond, SeedRoots, Wet, Slender;
            internal int Source, Parent;
            internal List<Run> Left, Right;
            internal float Weather, Seepage, Settlement;
            float exposure, roots, unbraced;
            internal float Damage, Intrusion, Remaining, Next;
            internal ushort Failure;

            internal float Height => Original.Top - Base;
            internal float Lost => Height - Remaining;
            internal float Bracing(List<Run> joint)
            {
                float strength = 0;
                foreach (var arm in joint)
                    if (arm.Along.Dot(Along) == 0)
                        strength = MathF.Max(strength, arm.Remaining / MathF.Max(arm.Height, Height * 0.5f));
                return strength;
            }

            // A local stepped crack needs a continuous bonded length
            // on each side. A jamb, a free end or a transverse return
            // interrupts it. Failed panels follow the full fall model.
            bool Straight(List<Run> joint)
            {
                if (joint.Count != 2) return false;
                Run other = joint[0] == this ? joint[1] : joint[0];
                return other.Half >= HalfBay && other.Along.Dot(Along) != 0;
            }

            internal bool Untied => Half >= HalfBay && Straight(Left) && Straight(Right);

            internal void Erode(int step)
            {
                float support = (Bracing(Left) + Bracing(Right)) * 0.5f;
                // An initially tight joint resists root entry. Later cohorts
                // exploit open joints and exert pressure while thickening.
                Intrusion += (SeedRoots - Intrusion) * (0.045f + 0.29f * Damage) * Wet;
                if (Failure == 0)
                {
                    float growth = 0.62f * Intrusion;
                    float loose = 0.31f * Slender * (1 - support);
                    float load = Weather + Seepage + Settlement + growth + loose;
                    float fatigue = load * (0.56f + 0.62f * Slender) * (1.14f - 0.55f * Bond);
                    float previous = Damage;
                    Damage = Saturate(Damage + fatigue * (1 + 0.24f * Damage) / Steps);
                    // Attribute only the increment that actually occurred.
                    // Colonisation after failure cannot become its cause.
                    float duration = (Damage - previous) / load;
                    exposure += duration;
                    roots += growth * duration;
                    unbraced += loose * duration;
                    if (Damage == 1) Failure = (ushort)(step * Interval);
                }
                float fraction = Damage * (0.05f + 0.29f * Damage);
                if (Failure != 0) fraction += 0.37f + 0.13f * (1 - support);
                // The bonded footing and the bearing of working lintels
                // remain. The lost upper courses can come down across a bay.
                Next = MathF.Max(Bearing, Height * (1 - fraction));
            }

            internal void Release(float drop)
            {
                Remaining -= drop;
                unbraced += drop / Height;
            }

            internal Cause Driver()
            {
                float largest = Weather;
                Cause why = Cause.Weather;
                if (Seepage > largest) { largest = Seepage; why = Cause.Seepage; }
                if (Settlement > largest) { largest = Settlement; why = Cause.Foundation; }
                largest *= exposure;
                if (roots > largest) { largest = roots; why = Cause.Roots; }
                if (unbraced > largest) why = Cause.Collapse;
                return why;
            }
        }

        // A free wall under its own weight carries a compressive
        // load across the whole bed while its centre of mass stays
        // within the middle third. Use lost bond as a proxy for both
        // the loss of bedding width and differential settlement towards
        // the crossfall of the footing. Dimensions are metres.
        internal static float DetachedHeight(float height, float held, float dip, float damage)
        {
            const float tie = Stonework.Thickness;
            float tilt = MathF.Abs(dip) * damage;
            float width = tie * (1 - damage);
            if (3 * height * tilt <= width || height - held < tie) return 0;
            float stable = width / (3 * tilt);
            // A local stepped fracture meets the bonded adjoining bays
            // on a one-in-one rake. Losing a whole panel or spilling
            // across the court requires the earlier full collapse.
            float open = MathF.Min(height - held, HalfBay + HalfStone);
            return tie * MathF.Min(MathF.Floor(open / tie), MathF.Ceiling((height - stable) / tie));
        }

        void ShedCourses()
        {
            // The original roof plate and the through course above
            // its mortises tie the two faces, even after timber loss.
            var plates = new Dictionary<Point, float>();
            foreach (var roof in built.Sites)
            {
                if (roof.Kind != Feature.Roof) continue;
                Point p = RoofBay(roof, out Point through);
                Point side = through.Right * HalfBay;
                void Seat(Point q)
                {
                    float h = roof.Y + roof.Height;
                    if (!plates.TryGetValue(q, out float previous) || h > previous) plates[q] = h;
                }
                Seat(p - side);
                Seat(p + side);
            }
            foreach (Run r in runs)
            {
                Point at = r.Original.Center;
                if (r.Failure != 0 || !r.Untied || plan.Court.Contains(at)) continue;
                float held = r.Bearing;
                if (plates.TryGetValue(at, out float top))
                    held = MathF.Max(held, top - r.Base + Stonework.Thickness);
                // Average signed fall across the two footing lines along
                // the span. Opposing dips do not lean the whole wall.
                Point side = r.Along.Right * HalfStone, end = r.Along * HalfBay;
                float Cross(Point p) => Floor(p + side).Y - Floor(p - side).Y;
                float fall = Cross(at - end) + 2 * Cross(at) + Cross(at + end);
                float dip = fall / (4 * Stonework.Thickness);
                r.Release(DetachedHeight(r.Remaining, held, dip, r.Damage));
            }
        }

        void Weather()
        {
            var joints = new Dictionary<Point, List<Run>>();
            List<Run> Tie(Point p, Run run)
            {
                if (!joints.TryGetValue(p, out var arms)) joints.Add(p, arms = new List<Run>(4));
                arms.Add(run);
                return arms;
            }

            int parent = 0;
            for (int i = 0; i < runs.Length; i++)
            {
                Block b = plan.Walls[i];
                while (parent < built.Sites.Count && built.Sites[parent].Kind != Feature.Wall) parent++;
                SiteRejected.Unless(parent < built.Sites.Count, "Missing original wall");
                var original = built.Sites[parent++];
                var r = runs[i] = Measure(b);
                SiteRejected.Unless(original.At.Distance(frame.ToGeographic(b.Center)) < 0.01f &&
                    MathF.Abs(original.Height + original.Y - b.Top) < 0.01f &&
                    MathF.Abs(original.Y - r.Base) < 0.01f && MathF.Abs(original.Radius - r.Half) < 0.01f &&
                    original.Direction.Dot(GeographicAxis(r.Along)) > 0.999f, "Lost original wall bearing");
                r.Parent = parent;
                Point end = r.Along * (r.Half - Stonework.Thickness / 2);
                r.Left = Tie(b.Center - end, r);
                r.Right = Tie(b.Center + end, r);
            }
            for (; parent < built.Sites.Count; parent++)
                SiteRejected.Unless(built.Sites[parent].Kind != Feature.Wall, "Unaccounted original wall");
            for (int step = 1; step <= Steps; step++)
            {
                token.ThrowIfCancellationRequested();
                // A broken return can affect its neighbour only in the next
                // interval. Traversal order cannot propagate a collapse.
                foreach (Run run in runs) run.Erode(step);
                foreach (Run run in runs) run.Remaining = run.Next;
            }
            ShedCourses();
            for (int i = 0; i < runs.Length; i++)
            {
                Run run = runs[i];
                Block old = run.Original;
                float top = MathF.Min(old.Top, Quantize(run.Base + run.Remaining, 100));
                plan.Walls[i] = new Block(old.Center, old.Half, top);
                run.Remaining = top - run.Base;
                sites.Add(new SiteRecord
                {
                    At = frame.ToGeographic(old.Center), Direction = GeographicAxis(run.Along),
                    Radius = run.Half, Y = run.Base, Height = run.Remaining, Kind = Feature.Ruin,
                    Subtype = built.Sites[run.Parent - 1].Subtype, Why = run.Driver(), From = Epoch.Ancients, Source = run.Source, Parent = run.Parent,
                    Year = run.Failure == 0 ? (ushort)Years : run.Failure
                });
                RecordStone(run);
            }
        }

        // A run keeps its bearing course above the fill it holds, not just
        // above the ground under its own centreline. Count only made ground
        // lifted above the natural surface within the water court's graded
        // footprint, on the half-metre ground mesh a body's radius can reach.
        // The court raises its dry shoulder against a wall by as much as
        // 4.6 m, which would otherwise leave a parapet the survey correctly
        // treats as passable. Natural slopes and the ordinary beds of other
        // bays are unchanged.
        const float Body = .31f, Mesh = .5f, Made = .05f;

        float Held(Block b)
        {
            float high = float.NegativeInfinity;
            Point reach = b.Half + new Point(Body, Body);
            Point low = (b.Center - reach) * (1 / Mesh), top = (b.Center + reach) * (1 / Mesh);
            for (int z = (int)MathF.Floor(low.Z); z <= MathF.Ceiling(top.Z); z++)
            for (int x = (int)MathF.Floor(low.X); x <= MathF.Ceiling(top.X); x++)
            {
                Point p = new Point(x, z) * Mesh;
                if (!plan.Court.Contains(p)) continue;
                float y = Floor(p).Y;
                if (y - plan.Natural(p).Y > Made) high = MathF.Max(high, y);
            }
            return high;
        }

        Run Measure(Block b)
        {
            Point along = b.Half.X > b.Half.Z ? East : North;
            float half = along.Dot(b.Half);
            float y = Floor(b.Center).Y;
            Point end = along * half;
            float a = Floor(b.Center - end).Y, c = Floor(b.Center + end).Y;
            float high = MathF.Max(y, MathF.Max(a, c));
            for (int offset = 1; offset < half; offset++)
                high = MathF.Max(high, MathF.Max(Floor(b.Center - along * offset).Y, Floor(b.Center + along * offset).Y));
            int i = Cell(b.Center);
            var soil = land[i];
            float rock = soil.Resistance / 255f;
            float bond = built[i].Bond / 255f;
            float wind = soil.Wind / 255f * (0.45f + 0.55f * MathF.Abs(
                GeographicAxis(along.Right).Dot(plan.Land.Wind)));
            float wet = MathF.Max(soil.Moisture / 255f, Saturate(1 - (y * 100 - HeadCm(soil)) / 100));
            float slope = MathF.Max(soil.Slope, MathF.Abs(a - c) / (2 * half));
            float weak = Saturate((1 - rock) * 0.70f + slope + soil.SoilCm / 600f);
            float roots = Roots(i);
            foreach (int d in Terrain.Adjacent)
                roots = MathF.Max(roots, 0.72f * Roots(i + d));
            float cycling = wet * (1 - wet);
            float frost = Saturate((60 - soil.Temperature10) / 90f);
            return new Run
            {
                Original = b, Along = along, Half = half, Source = i, Base = y,
                Bearing = MathF.Min(b.Top - y, MathF.Max(high, Held(b)) - y + (half < Stonework.Bay / 2 ? 6 : Stonework.Bearing)),
                Remaining = b.Top - y, Slender = Saturate((b.Top - high) / (16 * Stonework.Thickness)),
                Bond = bond, Wet = wet, SeedRoots = roots,
                Weather = 0.10f + 0.20f * wind + cycling * (0.27f + 0.7f * soil.Salt / 255f + 0.6f * frost),
                Seepage = 0.46f * wet + 0.24f * soil.Flood / 255f,
                Settlement = weak * (0.27f + 0.22f * wet)
            };
        }

        void RecordStone(Run r)
        {
            // Sample the span, including shared corners. A 4 m node stores
            // the tallest support it covers. The individual runs stay exact.
            Point axis = GeographicAxis(r.Along);
            Point shade = plan.Land.Climate.Latitude >= 0 ? North : -North;
            float shadow = MathF.Min(10, r.Remaining * 0.78f);
            int n = (int)MathF.Ceiling(r.Half / 2);
            for (int j = -n; j <= n; j++)
            {
                Point foot = r.Original.Center + r.Along * (r.Half * j / n);
                Point p = frame.ToGeographic(foot);
                float height = r.Remaining + r.Base - Floor(foot).Y;
                ref RuinCell here = ref cells[SurveyGrid.Index(p)];
                here.Fracture = Math.Max(here.Fracture, Fraction(r.Damage));
                here.Roots = Math.Max(here.Roots, Fraction(r.Intrusion));
                here.WallCm = Math.Max(here.WallCm, (ushort)Round(100 * height));
                here.Debris = Math.Max(here.Debris, Fraction(r.Lost / r.Height));
                here.Shade = Math.Max(here.Shade, Fraction(0.32f + 0.42f * Saturate(r.Remaining / 8)));
                // The fallen apron supplies dry crevices outside the solid,
                // where a second animal survey can actually reach them.
                for (int side = -1; side <= 1; side += 2)
                {
                    int margin = SurveyGrid.Index(p + axis.Right * (side * 2.75f));
                    float drop = r.Base - land[margin].Height;
                    float apron = Saturate(r.Lost / 9) * Rules.Clamp(0.36f + 0.13f * drop, 0, 0.70f);
                    cells[margin].Debris = Math.Max(cells[margin].Debris, Fraction(apron));
                }
                for (int m = 2; m < shadow; m += 2)
                {
                    int index = SurveyGrid.Index(p + shade * m);
                    float reach = Saturate((r.Remaining + r.Base - land[index].Height) / 7);
                    cells[index].Shade = Math.Max(cells[index].Shade, Fraction(reach * (1 - m / shadow)));
                }
            }
        }
    }
}
