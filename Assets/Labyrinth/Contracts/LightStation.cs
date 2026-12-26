using System;

namespace Labyrinth.Contracts
{
    // The west clearing already belongs to the chart. Leave three facets
    // open there. Overlapping vertical drums follow the masonry round the
    // store so even a zero-width sound ray cannot slip between neighbours.
    public static class LightStation
    {
        public const int Faces = 16, West = 12, Walls = Faces - 3;
        public const float Soffit = 2.975f, Bore = 1.24f;
        public const float Jamb = .69f, DoorAxis = 1.45f, Cheek = .37f;
        public const float SillRadius = 1.69f, ShaftAxis = 1.55f, ShaftPad = .36f;
        public const float BenchAxis = 1.04f, BenchRadius = .39f, BenchHeight = 1.32f;
        public const int Bench = 2 * Walls + 2, Lower = Bench + 1;

        // Above a level masonry bed a cast-iron stair is hung from the
        // curved wall. Height and radii are metres from the surveyed foot.
        // A full revolution leaves 2.79 m between corresponding nosings.
        public const int PerTurn = 18, Turns = 4, Steps = PerTurn * Turns, Landing = 4;
        public const float Floor = .082f, Rise = .155f, Pitch = Rise * PerTurn;
        public const float Watch = Floor + Pitch * Turns, Crown = 13.55f;
        public const float Core = .397f, Rim = 1.23f, Pace = .803f;
        public const float Slab = .085f, Rail = .022f;
        public const int Upper = 24, Posts = 5;
        public const float Hand = .94f, PostRadius = .024f;
        public static Point Post(int index) => Radial(Landing) *
            (Core + .035f + index * ((Rim - Core - .105f) / (Posts - 1)));
        public const float Sleeve = 1.43f, Thick = .216f;
        public const float Start = 3 * StepArc, StepArc = 2 * MathF.PI / PerTurn;
        public const float LandingArc = StepArc * Landing;

        // A returning ship can carry the earlier sloping store. Preserve
        // that bed where there is no level bearing for the first flight.
        public static bool Seated(IIsland island, Point center, float y)
        {
            if (!island.Port.Harbor.Davits) return false;
            for (int i = 0; i < 8; ++i)
            {
                var q = island.Sample(center + compass[i]);
                if (MathF.Abs(q.Y - y) > Floor - .006f || q.Depth > 0) return false;
            }
            return true;
        }

        static readonly Point[] compass = {
            new Point(-1,0), new Point(1,0), new Point(0,-1), new Point(0,1),
            new Point(-1,-1), new Point(1,-1), new Point(1,1), new Point(-1,1)
        };

        public static Point Radial(float step)
        {
            float a = Start + StepArc * (step % PerTurn);
            return new Point(-MathF.Cos(a), -MathF.Sin(a));
        }
        public static Point Oil => new Point(-.262f, .814f);

        internal static Point SleeveAxis(int side)
        {
            float a = 2 * MathF.PI * side / Upper;
            return new Point(MathF.Sin(a), MathF.Cos(a)) * Sleeve;
        }

        // Distance round the spindle, positive on the way up. Select the
        // nearest revolution from the feet, so a crossing overhead cannot
        // pick up a person passing through the store.
        public static float Bearing(Point offset, float feet)
        {
            float r = offset.Squared;
            if (r > Rim * Rim) return float.NegativeInfinity;
            float level = Floor;
            if (r <= Core * Core) return level;
            float arc = MathF.Atan2(-offset.Z,-offset.X) - Start;
            if (arc < 0) arc += MathF.PI * 2;
            if (arc <= LandingArc && feet > Watch - .27f) return Watch;
            float h = Floor + arc * (Rise / StepArc);
            h += Pitch * MathF.Round((feet - h) / Pitch);
            if (h >= Floor && h <= Watch && h - feet <= .28f && feet - h < 1.25f)
                level = MathF.Max(level, h);
            return level;
        }

        public static float Nosing(int step) => Floor + Math.Min(step + 1, Steps) * Rise;

        // Clip a sight or sound ray against the two radial edges, heel,
        // toe and iron thickness of each tread it passes in elevation.
        internal static bool Screens(Point a, float from, Point b, float to, float pad)
        {
            float low = MathF.Min(from, to) - pad, high = MathF.Max(from, to) + pad;
            if (low > Watch || high < Floor - Slab) return false;
            if (QuayFitting.Crosses(default, Rim, Floor - Slab, Floor, a, from - pad, b, to - pad, pad, 2 * pad)) return true;
            Point delta = b - a;
            for (int i = 0; i < Steps + Landing; ++i)
            {
                float y = Nosing(i);
                if (low > y || high < y - Slab) continue;
                float first = 0, last = 1;
                bool Inside(float d, float rate)
                {
                    if (rate > 0) first = MathF.Max(first, -d / rate);
                    else if (rate < 0) last = MathF.Min(last, -d / rate);
                    else return d >= 0;
                    return first <= last;
                }
                bool Edge(Point n, float intercept) => Inside(a.Dot(n) - intercept + pad, delta.Dot(n));
                Point mid = Radial(i + .5f);
                float k = MathF.Cos(StepArc * .5f);
                if (Inside(y - from + pad, from - to) && Inside(from - y + Slab + pad, to - from) &&
                    Edge(mid, Core * k) && Edge(-mid, -Rim * k) &&
                    Edge(-Radial(i).Right, -.0001f) && Edge(Radial(i+1).Right, -.0001f))
                    return true;
            }
            return false;
        }

        public static bool Opening(int face) => Math.Abs(face - West) <= 1;

        static readonly Point[] offsets = Offsets();
        static Point[] Offsets()
        {
            var points = new Point[Lower];
            for (int i = 0; i < Walls; i++)
            {
                float angle = (West + 2 + i) * (2 * MathF.PI / Faces);
                var normal = new Point(MathF.Sin(angle), MathF.Cos(angle));
                points[i] = normal * SillRadius;
                points[i + Walls] = normal * ShaftAxis;
            }
            for (int i = 0; i < 2; i++)
                points[2 * Walls + i] = new Point(-DoorAxis, (2 * i - 1) * (Jamb + Cheek));
            points[Bench] = new Point(BenchAxis, 0);
            return points;
        }

        internal static Point Offset(int index) => offsets[index];
    }
}
