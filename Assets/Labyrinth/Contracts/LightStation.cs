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
        public const int PerTurn = WindingStair.PerTurn, Turns = 4, Steps = PerTurn * Turns, Landing = WindingStair.Landing;
        public const float Floor = .082f, Rise = .155f, Pitch = Rise * PerTurn;
        public const float Watch = Floor + Pitch * Turns, Crown = 13.55f;
        public const float Core = WindingStair.Core, Rim = WindingStair.Rim, Pace = WindingStair.Pace;
        public const float Slab = .085f, Rail = .022f;
        public const int Upper = 24, Posts = 5;
        public const float Hand = .94f, PostRadius = .024f;
        public static Point Post(int index) => Radial(Landing) *
            (Core + .035f + index * ((Rim - Core - .105f) / (Posts - 1)));
        public const float Sleeve = 1.43f, Thick = .216f;
        public const float Start = WindingStair.Start, StepArc = WindingStair.StepArc;
        public const float LandingArc = WindingStair.LandingArc;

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

        public static readonly WindingStair Stair = new WindingStair(new Point(-1, 0), Steps, Floor, Rise, Slab);
        public static Point Radial(float step) => Stair.Radial(step);
        public static Point Oil => new Point(-.262f, .814f);

        internal static Point SleeveAxis(int side)
        {
            float a = 2 * MathF.PI * side / Upper;
            return new Point(MathF.Sin(a), MathF.Cos(a)) * Sleeve;
        }

        public static float Bearing(Point offset, float feet) => Stair.Bearing(offset, feet);
        public static float Nosing(int step) => Stair.Nosing(step);
        internal static bool Screens(Point a, float from, Point b, float to, float pad) =>
            Stair.Screens(a, from, b, to, pad);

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
