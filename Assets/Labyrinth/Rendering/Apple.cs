using System.Numerics;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // A broad red apple, about 15 cm across. The low ring sits directly
        // on the measured bearing. Five shallow ribs run up to the stem well.
        public static Fittings Apple()
        {
            var f = new Fittings();
            const int sides = 15;
            Vector3 Rib(int i, float radius, float height)
            {
                float angle = (i % sides) * (2 * PI / sides);
                float swell = Cos(5 * angle);
                return (Z * Cos(angle) + X * Sin(angle)) * (radius * (1 + 0.055f * swell)) +
                    Y * (height + (height > 0.105f ? 0.004f * swell : 0));
            }
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Rib(i, 0.021f, 0), b = Rib(i + 1, 0.021f, 0);
                f.Face(Y * 0.005f, b, a, 0x6a2922, Matte);
                void Band(float radius, float height, uint color)
                {
                    Vector3 c = Rib(i + 1, radius, height), d = Rib(i, radius, height);
                    f.Face(a, b, c, color, Matte);
                    f.Face(a, c, d, color, Matte);
                    a = d; b = c;
                }
                Band(0.046f, 0.011f, 0x92282a);
                Band(0.064f, 0.038f, 0xb93228);
                Band(0.074f, 0.081f, i < 4 ? 0xd94727u : 0xce3223u);
                Band(0.068f, 0.113f, i < 4 ? 0xe95828u : 0xd83726u);
                Band(0.044f, 0.136f, i < 4 ? 0xed782du : 0xeb5128u);
                Band(0.022f, 0.134f, 0xe78332);
                f.Face(a, b, Y * 0.119f, 0xa55123, Matte);
            }

            var stem = new Vector3(0.013f, 0.169f, 0.003f);
            f.Rod(Y * 0.116f, stem, 0.005f, 0.003f, Dark, Wood, 5);
            Vector3 root = stem - new Vector3(0.002f, 0.009f, 0);
            Vector3 ridge = root + new Vector3(0.034f, 0.018f, -0.009f);
            Vector3 tip = root + new Vector3(0.075f, 0.009f, -0.018f);
            foreach (int side in Sides)
            {
                Vector3 edge = ridge + Z * (0.021f * side) - Y * 0.009f;
                foreach (int face in Sides)
                {
                    uint color = face == side ? 0x97ae44u : 0x587432u;
                    f.Face(face > 0 ? root : tip, ridge, edge, color, Matte);
                    f.Face(edge, ridge, face > 0 ? tip : root, color, Matte);
                }
            }
            return f;
        }
    }
}
