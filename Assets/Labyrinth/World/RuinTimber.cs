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
                    if (v.Length > tree.Height * 0.65f || Scalar.Abs(stream.Current.Unit.Dot(v.Unit)) > 0.72f)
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
                if (start.Depth > 0 || end.Depth > 0 || Scalar.Abs(start.Y - end.Y) > 0.20f * length ||
                    !ClearSpan(root, tip, first, tree.Height)) continue;

                // Same girth estimate as a standing stem's collision cylinder.
                float radius = Rules.Clamp(tree.Height * 0.028f, 0.08f, 0.55f);
                var fallSite = new SiteRecord
                {
                    Kind = Feature.FallenTree, From = Epoch.Plants, Parent = fall.Tree + 1,
                    Source = tree.Cell, Subtype = tree.Subtype, Why = Cause.Support, Year = Years,
                    At = frame.ToGeographic(middle), Direction = GeographicAxis(axis),
                    Radius = length / 2, Height = 2 * radius,
                    Y = (tree.Y + end.Y) * .5f - LogCrossing.Embed * 2 * radius
                };
                var log = new LogCrossing(fallSite, frame, tree);
                if (!SupportLog(log, root, tip, start.Y, end.Y, bank)) continue;
                sites.Add(fallSite);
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

        // Require an opening above the flowing bed. The one-metre
        // occupation grid records crushed vegetation only. It never
        // carries the weight of the stem across the channel.
        bool SupportLog(LogCrossing log, Point a, Point b, float low, float high, Point channel)
        {
            float length = a.Distance(b);
            Point axis = (b - a).Unit;
            var stream = plan.Sample(channel);
            float keel = log.Bottom((channel - log.Center).Dot(log.Along));
            if (stream.Depth < .24f || keel - stream.Y < .20f) return false;
            // Retain the stand's original fall-clearance survey. Measure
            // the swept swath at metre spacing with the same centimetre
            // rounding as the other works. Relaxing this test changes which
            // trees displace one another and the subsequent plant census.
            var swath = new Occupation();
            int x0 = Scalar.Floor(Scalar.Min(a.X, b.X) - 2);
            int z0 = Scalar.Floor(Scalar.Min(a.Z, b.Z) - 2);
            int x1 = (int)MathF.Ceiling(Scalar.Max(a.X, b.X) + 2);
            int z1 = (int)MathF.Ceiling(Scalar.Max(a.Z, b.Z) + 2);
            var changes = new List<(int X, int Z)>();
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                Point p = new Point(x, z);
                if (Segment(p, a, b) > log.Diameter * .5f + .84f) continue;
                int cell = Cell(p);
                if (cell < 0 || built[cell].Zone != Precinct.Wild || land[cell].Catchment == 0) return false;
                var support = plan.Natural(p);
                float d = (p - a).Dot(axis);
                float y = low + (high - low) * Saturate(d / length) + Scalar.Min(.28f, log.Diameter * .5f);
                var existing = plan.Sample(p);
                if (support.Water >= y || support.Y > y + .25f || y - support.Y > 4 ||
                    existing.Y != support.Y || existing.Water != support.Water || existing.Wear > 0) return false;
                swath.Edit(x, z).Rise = Cm(Scalar.Max(0, y - support.Y));
                changes.Add((x, z));
            }
            // Discard the envelope. Only the narrow timber can bear a
            // traveller and it must pass again on the untouched banks.
            if (!FootLines(plan, a, b, .58f, swath, null) || !Walkable(plan, log, .58f)) return false;
            foreach (var edit in changes) plan.Ground.Edit(edit.X, edit.Z).Clear = 255;
            return true;
        }

        // Recheck the same two seats and transfers after later earthwork.
        // The recorded pitch stays fixed when somebody cuts a bank away.
        internal static bool CrossingsHold(Plan plan, LayerMap<RuinCell> ruins, LayerMap<PlantCell> plants)
        {
            foreach (var site in ruins.Sites)
            {
                if (!LogCrossing.Lodged(site)) continue;
                if ((uint)(site.Parent - 1) >= plants.Sites.Count) return false;
                var tree = plants.Sites[site.Parent - 1];
                if (tree.At.Distance(site.At - site.Direction * site.Radius) > .002f ||
                    !Walkable(plan, new LogCrossing(site, plan.Site.Frame, tree), .60f)) return false;
            }
            return true;
        }

        static bool Walkable(Plan plan, LogCrossing log, float grade) =>
            log.Seated(plan.Sample(log.Root), plan.Sample(log.Tip)) &&
            FootLines(plan, log.Root, log.Tip, grade, null, log);

        static bool FootLines(Plan plan, Point a, Point b, float grade, Occupation swath, LogCrossing? log)
        {
            var cuts = new List<float>(96);
            Point axis = (b - a).Unit;
            for (int side = -1; side <= 1; side++)
            {
                Point offset = axis.Right * (.16f * side);
                if (!FootLine(plan, a + offset - axis * .75f, b + offset + axis * .75f,
                              grade, cuts, swath, log)) return false;
            }
            return true;
        }

        // Split the three walking lines on both terrain grids, the contact
        // triangles and every change of pitch. Within a segment the upper
        // envelope can change from bank to timber once in either direction.
        static bool FootLine(Plan plan, Point start, Point end, float grade, List<float> cuts,
                             Occupation swath, LogCrossing? log)
        {
            FaceEdges(plan.Site.Frame, start, end, cuts);
            Point run = end - start;
            float length = run.Length;
            if (log is LogCrossing wood)
            {
                for (int i = 0; i <= LogCrossing.Runs; i++)
                    cuts.Add((wood.HalfLength + .75f + wood.Station(i)) / length);
                cuts.Sort();
            }
            float last = 0, contact = 0, previous = -1;
            bool ground = false;
            foreach (float distance in cuts)
            {
                if (distance == previous) continue;
                Point p = start + run * distance;
                var s = Survey(plan, swath, p);
                float mesh = Footing(plan, swath, p, out _);
                float crown = log.HasValue && log.Value.Supports(p, out float top) ? top : float.NegativeInfinity;
                float y = Scalar.Max(s.Y, crown), surface = Scalar.Max(mesh, crown);
                bool exposed = mesh >= crown;
                if (previous >= 0 && (ground || exposed))
                {
                    Point middle = start + run * ((previous + distance) * .5f);
                    Footing(plan, swath, middle, out float slope2);
                    if (slope2 > grade * grade) return false;
                }
                float rise = grade * length * (distance - previous) + .001f;
                if (y < s.Water || surface < s.Water || Scalar.Abs(y - surface) > .15f ||
                    previous >= 0 && (Scalar.Abs(y - last) > rise || Scalar.Abs(surface - contact) > rise)) return false;
                last = y;
                contact = surface;
                ground = exposed;
                previous = distance;
            }
            return true;
        }

        static Surface Survey(Plan plan, Occupation swath, Point p)
        {
            var s = plan.Sample(p);
            return swath == null ? s : swath.Apply(s, p, levelsOnly: true);
        }

        // Faces in the physical terrain join the north-west and south-east
        // corners. The occupied surface beneath is a sum of two other grids.
        static float Footing(Plan plan, Occupation swath, Point p, out float slope2)
        {
            float Height(Point q) => Survey(plan, swath, q).Y;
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
