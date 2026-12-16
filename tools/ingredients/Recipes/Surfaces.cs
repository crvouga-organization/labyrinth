using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static byte UNorm(float x) => (byte)Byte(255 * x);

        // Integer lattice periods keep the first derivative continuous at a
        // wrap. Sample texel centres and never duplicate the end row or column.
        static float Field(ulong seed, float u, float v, int period)
        {
            int i = (int)Floor(u), j = (int)Floor(v);
            int Wrap(int n) => (n % period + period) % period;
            float Corner(int x, int y) => Rules.Unit(seed, (ulong)(Wrap(x) + period * Wrap(y)));
            float a = Rules.Ease(u - i), b = Rules.Ease(v - j);
            float p = (1 - a) * Corner(i, j) + a * Corner(i + 1, j);
            float q = (1 - a) * Corner(i, j + 1) + a * Corner(i + 1, j + 1);
            return (1 - b) * p + b * q;
        }

        internal static IngredientFamily Clouds(ulong seed)
        {
            const int n = 256;
            var rgba = new byte[n * n * 4];
            // Follow the sky's three mass weights. Round the folded octave
            // to a commensurate frequency, keeping the 3:4:5 rotation.
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + .5f) / n, v = (y + .5f) / n;
                float mass = Field(seed, 10 * u, 10 * v, 10);
                float fold = Field(seed ^ 0x8cc7, 20 * u + 15 * v, 20 * v - 15 * u, 5);
                float detail = Field(seed ^ 0x96bf, 61 * u, 61 * v, 61);
                int at = (x + y * n) * 4;
                rgba[at] = UNorm(.64f * mass + .25f * fold + .11f * detail);
                rgba[at + 1] = UNorm(mass);
                rgba[at + 2] = UNorm(detail);
                rgba[at + 3] = 255;
            }
            return new IngredientFamily(tiles: new[] { new IngredientTile("clouds", n, n, true, rgba) });
        }

        internal static IngredientFamily Glazes(ulong seed, int grain)
        {
            const int n = 128;
            IngredientTile Relief(string name, float depth, float roughness)
            {
                float Height(float u, float v)
                {
                    float warp = Field(seed, 4 * u, 4 * v, 4);
                    float tooth = Field(seed ^ 0xa529, 44 * u, 44 * v, 44);
                    if (name == "timber")
                        return .5f + .28f * Sin(Tau * (grain * u + .8f * warp)) + .22f * (tooth - .5f);
                    if (name == "linen")
                    {
                        float a = Sin(16 * Tau * u), b = Sin(16 * Tau * v);
                        return .5f + .22f * Max(a, b) + .16f * a * b + .12f * tooth;
                    }
                    return .53f * warp + .27f * Field(seed ^ 0x7be1, 16 * u, 16 * v, 16) + .2f * tooth;
                }
                var rgba = new byte[n * n * 4];
                const float step = 1f / n;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) / n, v = (y + .5f) / n;
                    float dx = Height(u + step, v) - Height(u - step, v);
                    float dy = Height(u, v + step) - Height(u, v - step);
                    var normal = V.Normalize(new V(-dx * depth, -dy * depth, 2 * step));
                    int at = (x + y * n) * 4;
                    rgba[at] = UNorm(.5f + normal.X * .5f);
                    rgba[at + 1] = UNorm(.5f + normal.Y * .5f);
                    rgba[at + 2] = UNorm(.5f + normal.Z * .5f);
                    rgba[at + 3] = UNorm(roughness + (.5f - Height(u, v)) * .23f);
                }
                return new IngredientTile(name, n, n, true, rgba);
            }
            return new IngredientFamily(tiles: new[] {
                Relief("timber", .009f, .53f), Relief("stone", .032f, .75f), Relief("linen", .012f, .84f)
            });
        }

        internal static IngredientFamily Pigments()
        {
            int[] paint = { Tar, Iron, Pine, Jade, Gold, Brass, Copper, Red, Linen, Hemp, Teak, Oak, Pitch, Umber, Glow };
            const int n = 32;
            var colors = new byte[paint.Length * n * 4];
            for (int y = 0; y < paint.Length; y++)
            for (int x = 0; x < n; x++)
            {
                float wet = x / (n - 1f);
                int c = Tint(Mix(paint[y], Iron, .12f * wet), 1 - .25f * wet);
                int at = (x + y * n) * 4;
                colors[at] = (byte)(c >> 16);
                colors[at + 1] = (byte)(c >> 8);
                colors[at + 2] = (byte)c;
                colors[at + 3] = 255;
            }
            return new IngredientFamily(tiles: new[] { new IngredientTile("wetness", n, paint.Length, false, colors) });
        }
    }
}
