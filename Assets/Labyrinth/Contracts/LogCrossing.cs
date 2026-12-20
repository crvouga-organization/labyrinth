using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A lodged, split stem. Distances in metres from the middle towards
    // the broken crown. The first plant fixes the root elevation. The
    // recorded centre and girth then fix the pitch to the other bank.
    public readonly struct LogCrossing
    {
        public const int Runs = 12, Sides = 8;
        // The heel presses into damp soil. The broken upper face
        // runs out below both measured transfers.
        public const float Embed = .16f;
        const float Seat = .10f;
        const float Tread = .40f, Depth = .64f;
        public readonly Point Center, Along;
        public readonly float HalfLength, Diameter, Pitch, Crown;
        readonly float bend;
        float Reach => .62f * Diameter + Abs(bend);
        public Point Bounds => new Point(Abs(Along.X) * HalfLength + Reach,
                                         Abs(Along.Z) * HalfLength + Reach);
        public Point Root => Center - Along * HalfLength;
        public Point Tip => Center + Along * HalfLength;

        // Issued erosion sites are the old single-surface earthworks.
        // No inference from the current relief or the rest of the ledger.
        public static bool Lodged(SiteRecord s) => s.Kind == Feature.FallenTree &&
            s.From == Epoch.Plants && s.Why == Cause.Support;

        public LogCrossing(SiteRecord s, Geography frame, SiteRecord tree)
        {
            if (!Lodged(s) || tree.Kind != Feature.Tree || tree.Cell != s.Source || tree.Subtype != s.Subtype ||
                !Rules.Finite(s.Y) || !Rules.Finite(tree.Y) ||
                !(s.Height > 0 && s.Height <= 1.1f && s.Radius > 0 && s.Radius * 2 <= .88f * tree.Height + .001f) ||
                !(Abs(s.Direction.Squared - 1) <= .001f &&
                  tree.At.Distance(s.At - s.Direction * s.Radius) <= .002f))
                throw new ArgumentException("Invalid lodged stem", nameof(s));
            Center = frame.ToWorld(s.At);
            Along = (frame.North.Right * s.Direction.X + frame.North * s.Direction.Z).Unit;
            HalfLength = s.Radius;
            Diameter = s.Height;
            bend = Crook(Diameter) * tree.Direction.Dot(s.Direction.Right);
            Crown = s.Y + s.Height;
            Pitch = (s.Y + Embed * Diameter - tree.Y) / s.Radius;
        }

        public bool Seated(Surface root, Surface tip) =>
            root.Depth == 0 && tip.Depth == 0 && Abs(root.Y - Bank(-HalfLength)) <= .002f &&
            Abs(tip.Y - Bank(HalfLength)) <= .002f;

        public float Station(int i) => HalfLength * ((i - Runs / 2) * (2f / Runs));
        public static float Width(float diameter, float fraction) => diameter *
            (1.06f - .14f * fraction + .18f * Max(0, 1 - fraction * 4));
        // Leave room for two foot lines, 16 cm either side of the
        // chord. The parent tree fixes which way the stem bends.
        public static float Crook(float diameter) => Min(.14f, Max(0, .36f * diameter - .16f));
        public float Girth(float x) => Width(Diameter, (x / HalfLength + 1) * .5f);
        public float Bank(float x) => Crown - (1 - Embed) * Diameter + Pitch * x;

        // The butt and broken end are embedded in soil. Keep the shallow
        // bow, taper and longitudinal splits piecewise planar so sight,
        // walking, the contact mesh and the bark meet at the same edges.
        Point Bow(int i)
        {
            float u = (i - Runs / 2) * (2f / Runs);
            float t = Abs(u);
            float spring = t * t * t * (2.4f - 1.4f * t);
            return new Point(2.55f * bend * u * (1 - u * u),
                             (spring + .15f * u * (1 - u * u)) * ((1 - Embed) * Diameter + Seat));
        }

        Point Profile(float x)
        {
            float u = (x / HalfLength + 1) * (Runs / 2);
            int i = (int)Rules.Clamp(u, 0, Runs - 1);
            Point a = Bow(i);
            return a + (Bow(i + 1) - a) * (u - i);
        }

        public float Top(float x) => Crown + Pitch * x - Profile(x).Z;
        public float Bottom(float x) => Top(x) - Depth * Girth(x);

        public bool Covers(Point p, float reach)
        {
            Point d = p - Center;
            if (Abs(d.Dot(Along.Right)) > reach + Reach) return false;
            float x = Rules.Clamp(d.Dot(Along), -HalfLength, HalfLength);
            float r = reach + .5f * Girth(x);
            return (d - Along * x - Along.Right * Profile(x).X).Squared <= r * r;
        }

        public bool Supports(Point p, out float y)
        {
            Point d = p - Center;
            float x = d.Dot(Along);
            float side = d.Dot(Along.Right);
            if (Abs(x) <= HalfLength && Abs(side) <= Reach)
            {
                Point bow = Profile(x);
                y = Crown + Pitch * x - bow.Z;
                return Abs(side - bow.X) <= Tread * Girth(x);
            }
            y = 0;
            return false;
        }

        // Across and down, as fractions of local diameter.
        static Point Section(int j) => j switch
        {
            0 => new Point(-Tread, 0), 1 => new Point(Tread, 0),
            2 => new Point(.5f, .20f), 3 => new Point(.46f, .48f),
            4 => new Point(.25f, Depth), 5 => new Point(-.25f, Depth),
            6 => new Point(-.46f, .48f), _ => new Point(-.5f, .20f)
        };

        public Point Corner(int i, int j, out float y)
        {
            float x = Station(i);
            Point edge = Section(j) * Girth(x);
            Point bow = Bow(i);
            y = Crown + Pitch * x - bow.Z - edge.Z;
            return Center + Along * x + Along.Right * (edge.X + bow.X);
        }

        // Clip against the eight planes between each pair of sections.
        // For an upright traveller allow horizontal clearance at the
        // flanks and height below the keel. A ray has both sizes zero.
        public bool Blocks(Point a, float ay, Point b, float by, float pad, float height, bool step = false)
        {
            Point p = a - Center, q = b - Center;
            float u = p.Dot(Along), v = q.Dot(Along), l = p.Dot(Along.Right), r = q.Dot(Along.Right);
            float side = Reach + pad;
            if (Min(l, r) > side || Max(l, r) < -side ||
                Min(u, v) > HalfLength + pad || Max(u, v) < -HalfLength - pad) return false;
            // A body slipping off a shoulder may already overlap its
            // clearance radius. It can still move away from that side.
            if (step && Abs(u) <= HalfLength && Abs(v) < HalfLength + pad)
            {
                float from = l - Profile(u).X, to = r - Profile(v).X;
                if (Abs(from) >= Tread * Girth(u) && from * (to - from) > 0 &&
                    Abs(to) - Abs(from) >= .5f * (Girth(v) - Girth(u))) return false;
            }
            for (int i = 0; i < Runs; i++)
            {
                float x = Station(i), z = Station(i + 1), start = 0, end = 1;
                float lo = i == 0 ? x - pad : x, hi = i == Runs - 1 ? z + pad : z;
                if (!Clip(u - lo, v - lo, ref start, ref end) ||
                    !Clip(hi - u, hi - v, ref start, ref end)) continue;
                Point bow = Bow(i), slope = (Bow(i + 1) - bow) * (1 / (z - x));
                Point left = bow + slope * (u - x), right = bow + slope * (v - x);
                float da = Crown + Pitch * u - left.Z - ay, db = Crown + Pitch * v - right.Z - by;
                float width = Girth(x), taper = (Girth(z) - width) / (z - x);
                float ga = width + (u - x) * taper, gb = width + (v - x) * taper;
                for (int j = 0; j < Sides; j++)
                {
                    Point c = Section(j), edge = Section((j + 1) % Sides) - c;
                    float offset = edge.Z * c.X - edge.X * c.Z;
                    float room = Abs(edge.Z) * pad - Min(0, edge.X) * height;
                    if (!Clip(edge.X * da - edge.Z * (l - left.X) + offset * ga + room,
                              edge.X * db - edge.Z * (r - right.X) + offset * gb + room, ref start, ref end))
                        break;
                    if (j == Sides - 1) return true;
                }
            }
            return false;
        }

        static bool Clip(float a, float b, ref float start, ref float end)
        {
            if (a < 0 && b < 0) return false;
            if (a < 0) start = Max(start, a / (a - b));
            if (b < 0) end = Min(end, a / (a - b));
            return start <= end;
        }
    }
}
