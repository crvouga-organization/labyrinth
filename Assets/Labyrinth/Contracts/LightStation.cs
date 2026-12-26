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
