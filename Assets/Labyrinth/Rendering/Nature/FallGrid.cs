using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Small cards for whatever falls out of the sky. x, y and the fraction
    // of z are where a card starts in its box. The whole part of z is its
    // corner. LabyrinthFall.shader does the rest.
    internal static class FallGrid
    {
        public const int Cards = 6000;

        public static void Build(out Vector3[] points, out int[] faces)
        {
            points = new Vector3[Cards * 4];
            faces = new int[Cards * 6];
            for (int i = 0; i < Cards; i++)
            {
                ulong id = 0xFA11UL + (ulong)i;
                // In steps that a corner number in front of them doesn't
                // round, or the four corners would disagree on their card.
                float Step(ulong k) => (int)(Rules.Unit(id, k) * 8192) / 8192f;
                var seed = new Vector3(Step(1), Step(2), Step(3));
                for (int c = 0; c < 4; c++) points[4 * i + c] = seed + new Vector3(0, 0, c);
                int a = 4 * i, f = 6 * i;
                faces[f] = a; faces[f + 1] = a + 2; faces[f + 2] = a + 1;
                faces[f + 3] = a + 1; faces[f + 4] = a + 2; faces[f + 5] = a + 3;
            }
        }
    }
}
