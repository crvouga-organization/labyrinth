using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class AfterTime
    {
        void Windthrow()
        {
            // A saturated bank fails towards the undercut channel. Use the
            // actual stand on the bank and keep only lodged, spanning boles.
            var falls = new List<(float Stress, int Tree, int Channel)>();
            for (int n = 0; n < plants.Sites.Count; n++)
            {
                if ((n & 255) == 0) token.ThrowIfCancellationRequested();
                SiteRecord tree = plants.Sites[n];
                if (tree.Kind != Feature.Tree || tree.Height < 8 || !Terrain.Inside(tree.At, tree.Height)) continue;
                int root = tree.Cell;
                LandCell soil = land[root];
                if (soil.Depth > 0 || built[root].Zone != Precinct.Wild || soil.Salt > 32) continue;
                float strongest = 0;
                int channel = -1;
                foreach (int d in Terrain.Adjacent)
                {
                    int j = root + d;
                    var stream = land[j];
                    if (stream.Depth < 0.25f || stream.Current.Squared < 0.04f || stream.WaterCm <= Terrain.Tide)
                        continue;
                    Point v = SurveyGrid.At(j) - tree.At;
                    if (v.Length > tree.Height * 0.65f || MathF.Abs(stream.Current.Unit.Dot(v.Unit)) > 0.72f)
                        continue;
                    float drop = (tree.Y - stream.Height) / v.Length;
                    float gust = soil.Wind / 255f * plan.Land.Wind.Dot(v.Unit);
                    float scour = drop * stream.Current.Length * (1 - 0.65f * soil.Resistance / 255f);
                    float stress = scour + 0.32f * gust + soil.Flood / 510f;
                    if (stress > strongest) { strongest = stress; channel = j; }
                }
                // A deeper root plate and a sounder bank resist overturn.
                float anchor = 0.29f + 0.24f * Saturate(soil.SoilCm / 100f) + 0.16f * soil.Resistance / 255f;
                if (strongest > anchor) falls.Add((anchor - strongest, n, channel));
            }

            falls.Sort();
            int first = sites.Count;
            foreach (var fall in falls)
            {
                token.ThrowIfCancellationRequested();
                SiteRecord tree = plants.Sites[fall.Tree];
                Point root = frame.ToWorld(tree.At);
                Point bank = frame.ToWorld(SurveyGrid.At(fall.Channel));
                Point axis = (bank - root).Unit;
                float length = bank.Distance(root);
                // The crown may splinter. Retain at least one metre of dry
                // bearing past the channel, within the available stem length.
                float reach = tree.Height * 0.88f;
                while (length <= reach && plan.Natural(root + axis * length).Depth > 0) length += 0.25f;
                length += 1;
                if (length > reach) continue;
                Point tip = root + axis * length, middle = (root + tip) * 0.5f;
                Surface start = plan.Natural(root), end = plan.Natural(tip);
                if (start.Depth > 0 || end.Depth > 0 || MathF.Abs(start.Y - end.Y) > 0.20f * length ||
                    !ClearSpan(root, tip, first, tree.Height)) continue;

                // Same girth estimate as a standing stem's collision cylinder.
                float radius = Rules.Clamp(tree.Height * 0.028f, 0.08f, 0.55f);
                if (!SupportLog(root, tip, start.Y, end.Y, radius)) continue;
                sites.Add(new SiteRecord
                {
                    Kind = Feature.FallenTree, From = Epoch.Plants, Parent = fall.Tree + 1,
                    Source = tree.Cell, Subtype = tree.Subtype, Why = Cause.Erosion, Year = Years,
                    At = frame.ToGeographic(middle), Direction = GeographicAxis(axis),
                    Radius = length / 2, Y = plan.Sample(middle).Y - 2 * radius, Height = 2 * radius
                });
                // The root plate is disturbed. Timber is not masonry debris.
                cells[tree.Cell].Roots = 255;
            }
            // Spans only add dry support in open country. They cannot alter
            // an aperture or remove any existing stone. Verify the result.
            if (sites.Count > first) Proof.AgedPassages(plan, token);
        }

        bool ClearSpan(Point start, Point end, int firstLog, float height)
        {
            // A natural stream crossing cannot span or climb a district
            // barrier. Also keep both banks clear of rock and earlier falls.
            foreach (var b in plan.Walls)
                if (Segment(b.Center, start, end) <= b.Half.Length + 3) return false;
            Point a = frame.ToGeographic(start), bGeo = frame.ToGeographic(end);
            foreach (var s in land.Sites)
                if (Segment(s.At, a, bGeo) <= s.Radius + 1.5f) return false;
            // A lodged crown catches later wood from the same short reach.
            // Resolve the strongest failure first, and separate these jams
            // by the tree lengths available on the affected banks.
            for (int i = firstLog; i < sites.Count; i++)
                if (Segment(sites[i].At, a, bGeo) <= sites[i].Radius + height) return false;
            return true;
        }

        // The occupied one-metre grid supplies the tread to contact, sight
        // and shading together. Keep the natural bed and current untouched.
        // This single-surface representation cannot model an underpass.
        bool SupportLog(Point a, Point b, float low, float high, float radius)
        {
            float length = a.Distance(b);
            Point axis = (b - a).Unit;
            int x0 = (int)MathF.Floor(MathF.Min(a.X, b.X) - 2);
            int z0 = (int)MathF.Floor(MathF.Min(a.Z, b.Z) - 2);
            int x1 = (int)MathF.Ceiling(MathF.Max(a.X, b.X) + 2);
            int z1 = (int)MathF.Ceiling(MathF.Max(a.Z, b.Z) + 2);
            var trial = new Occupation();
            var changes = new List<(int X, int Z, Change Change)>();
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                Point p = new Point(x, z);
                if (Segment(p, a, b) > radius + 0.84f) continue;
                int cell = Cell(p);
                if (cell < 0 || built[cell].Zone != Precinct.Wild || land[cell].Catchment == 0) return false;
                float d = (p - a).Dot(axis);
                var support = plan.Natural(p);
                float y = low + (high - low) * Saturate(d / length) + MathF.Min(0.28f, radius);
                var existing = plan.Sample(p);
                if (support.Water >= y || support.Y > y + 0.25f || y - support.Y > 4 ||
                    existing.Y != support.Y || existing.Water != support.Water || existing.Wear > 0) return false;
                ref var change = ref trial.Edit(x, z);
                change.Rise = Cm(MathF.Max(0, y - support.Y));
                change.Clear = 255;
                changes.Add((x, z, change));
            }

            // Include the transfers onto the banks and both sides of the
            // foot line before committing a single edit. Absolute grades
            // apply in either direction.
            if (!Walkable(plan, trial, a, b, .58f)) return false;
            foreach (var edit in changes)
            {
                ref var change = ref plan.Ground.Edit(edit.X, edit.Z);
                change.Rise = edit.Change.Rise;
                change.Clear = edit.Change.Clear;
            }
            return true;
        }

        // Recheck on the fitted ground after any further cuts. Allow for
        // a sub-millimetre round trip through the geographic record. The
        // material at the middle of the span must still meet its tread.
        internal static bool CrossingsHold(Plan plan, LayerMap<RuinCell> ruins)
        {
            var frame = plan.Site.Frame;
            foreach (var site in ruins.Sites)
            {
                if (site.Kind != Feature.FallenTree) continue;
                Point half = site.Direction * site.Radius;
                Point a = frame.ToWorld(site.At - half), b = frame.ToWorld(site.At + half);
                float y = plan.Sample(frame.ToWorld(site.At)).Y;
                if (MathF.Abs(y - site.Y - site.Height) > .002f ||
                    !Walkable(plan, null, a, b, .60f)) return false;
            }
            return true;
        }

        static bool Walkable(Plan plan, Occupation trial, Point a, Point b, float grade)
        {
            var cuts = new List<float>(96);
            Point axis = (b - a).Unit;
            for (int side = -1; side <= 1; side++)
            {
                Point offset = axis.Right * (.16f * side);
                if (!FootLine(plan, trial, a + offset - axis * .75f, b + offset + axis * .75f,
                              grade, cuts)) return false;
            }
            return true;
        }

        // A fixed stride can miss a short steep piece just before a turn
        // between triangles. Split the toe line at *every* triangle edge
        // of the north-up ground, rotated edits and half-metre contact mesh.
        static bool FootLine(Plan plan, Occupation trial, Point start, Point end, float grade, List<float> cuts)
        {
            var frame = plan.Site.Frame;
            cuts.Clear();
            cuts.Add(0); cuts.Add(1);
            void Cross(float a, float b)
            {
                if (a == b) return;
                int first = (int)MathF.Floor(MathF.Min(a, b)) + 1;
                for (int i = first; i < MathF.Max(a, b); i++) cuts.Add((i - a) / (b - a));
            }
            void Split(Point a, Point b, bool opposite = false)
            {
                Cross(a.X, b.X);
                Cross(a.Z, b.Z);
                if (opposite) Cross(a.X + a.Z, b.X + b.Z);
                else Cross(a.X - a.Z, b.X - b.Z);
            }
            Split(frame.ToGeographic(start) * (1f / SurveyGrid.Step),
                  frame.ToGeographic(end) * (1f / SurveyGrid.Step));
            Split(start, end);
            Split(start * (1 / Foundations.Cell), end * (1 / Foundations.Cell), opposite: true);
            cuts.Sort();

            Point run = end - start;
            float length = run.Length, last = 0, contact = 0, previous = -1;
            foreach (float distance in cuts)
            {
                if (distance == previous) continue;
                Point p = start + run * distance;
                var s = Tread(plan, trial, p);
                float mesh = Footing(plan, trial, p, out _);
                // The actual face needs an upward normal above .85 to
                // support a body. A level path along a steep bank can still
                // have an unsafe transverse grade. Test inside each face.
                if (previous >= 0)
                {
                    Point middle = start + run * ((previous + distance) * .5f);
                    Footing(plan, trial, middle, out float slope2);
                    if (slope2 > grade * grade) return false;
                }
                float rise = grade * length * (distance - previous) + .001f;
                if (s.Depth > 0 || mesh < s.Water || MathF.Abs(s.Y - mesh) > .15f ||
                    previous >= 0 && (MathF.Abs(s.Y - last) > rise || MathF.Abs(mesh - contact) > rise)) return false;
                last = s.Y;
                contact = mesh;
                previous = distance;
            }
            return true;
        }

        // Spans are restricted to open ground outside the fitted works.
        static Surface Tread(Plan plan, Occupation trial, Point p)
        {
            var surface = plan.Sample(p);
            return trial == null ? surface : trial.Apply(surface, p, levelsOnly: true);
        }

        // Faces in the physical terrain join the north-west and south-east
        // corners. The occupied surface beneath is a sum of two other grids.
        static float Footing(Plan plan, Occupation trial, Point p, out float slope2)
        {
            float Height(Point q) => Tread(plan, trial, q).Y;
            float step = Foundations.Cell;
            Point scaled = p * (1 / step);
            Point origin = new Point(MathF.Floor(scaled.X), MathF.Floor(scaled.Z));
            float x = scaled.X - origin.X, z = scaled.Z - origin.Z;
            Point corner = origin * step;
            if (x + z > 1)
            {
                corner += new Point(step, step);
                x = 1 - x;
                z = 1 - z;
                step = -step;
            }
            float y = Height(corner), dx = Height(corner + East * step) - y, dz = Height(corner + North * step) - y;
            slope2 = (dx * dx + dz * dz) / (step * step);
            return y + dx * x + dz * z;
        }
    }
}
