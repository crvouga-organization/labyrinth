using System;

namespace Labyrinth.Baking
{
    // Slow change over tens of metres, so that no wall or slope is one tint.
    // Both tiles wrap and are 512 texels wide. The first carries light, warmth,
    // growth and wear, all round one half. The second carries the slope of the
    // broad relief, rain streaks that run down from ledges, and small patches.
    internal static class Macro
    {
        internal const int Size = 512;

        static float Hash(int x, int y, int salt)
        {
            uint h = unchecked((uint)x * 374761393u + (uint)y * 668265263u + (uint)salt * 2246822519u);
            h = unchecked((h ^ h >> 13) * 1274126177u);
            return ((h ^ h >> 16) & 0xffffff) / 16777216f;
        }

        // Gradient noise with a whole number of cells across the tile.
        static float Noise(float x, float y, int cells, int salt)
        {
            x *= cells; y *= cells;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float u = x - x0, v = y - y0;
            float Corner(int i, int j)
            {
                float turn = 6.2831853f * Hash(((x0 + i) % cells + cells) % cells, ((y0 + j) % cells + cells) % cells, salt);
                return MathF.Cos(turn) * (u - i) + MathF.Sin(turn) * (v - j);
            }
            static float Ease(float t) => t * t * t * (t * (t * 6 - 15) + 10);
            float a = Corner(0, 0), b = Corner(1, 0), c = Corner(0, 1), d = Corner(1, 1), s = Ease(u);
            return a + (b - a) * s + (c + (d - c) * s - a - (b - a) * s) * Ease(v);
        }

        static float Octaves(float x, float y, int cells, int count, int salt, float fall = .5f)
        {
            float sum = 0, weight = 1;
            for (int k = 0; k < count; k++, cells *= 2, weight *= fall) sum += weight * Noise(x, y, cells, salt + k);
            return sum;
        }

        // Even out a field so that its mean is one half and it fills the byte.
        static void Level(float[] field, float spread)
        {
            double mean = 0, square = 0;
            foreach (float v in field) mean += v;
            mean /= field.Length;
            foreach (float v in field) square += (v - mean) * (v - mean);
            float scale = spread / (float)Math.Sqrt(square / field.Length);
            for (int i = 0; i < field.Length; i++) field[i] = Math.Clamp(.5f + (float)(field[i] - mean) * scale, 0, 1);
        }

        internal static (byte[] fields, byte[] marks) Draw()
        {
            const int n = Size;
            var maps = new float[8][];
            for (int c = 0; c < 8; c++) maps[c] = new float[n * n];
            var hill = new float[n * n];
            for (int i = 0; i < n * n; i++)
            {
                float x = (i % n + .5f) / n, y = (i / n + .5f) / n;
                // Bend the ground plan first, so that patches have tongues.
                float bx = x + .05f * Octaves(x, y, 4, 3, 11), by = y + .05f * Octaves(x, y, 4, 3, 23);
                maps[0][i] = Octaves(bx, by, 3, 6, 101, .6f);
                maps[1][i] = Octaves(bx, by, 4, 4, 211);
                float growth = Octaves(bx, by, 6, 6, 307, .62f);
                maps[2][i] = MathF.Tanh(growth * 4);
                hill[i] = Octaves(x, y, 4, 5, 401, .45f);
                // Wear follows the high ground and thins where growth sits.
                maps[3][i] = hill[i] * .8f + Octaves(bx, by, 12, 4, 503, .6f) * .5f - .2f * maps[2][i];
                maps[7][i] = MathF.Tanh(3 * Octaves(bx, by, 32, 4, 601, .55f));
            }
            for (int i = 0; i < n * n; i++)
            {
                int x = i % n, y = i / n;
                maps[4][i] = hill[y * n + (x + n - 1) % n] - hill[y * n + (x + 1) % n];
                maps[5][i] = hill[(y + n - 1) % n * n + x] - hill[(y + 1) % n * n + x];
            }
            // Water runs from a sill until it dries. Narrow runs join broad ones.
            var streaks = maps[6];
            for (int k = 0; k < 900; k++)
            {
                float long_ = 30 + 190 * MathF.Pow(Hash(k, 1, 71), 2), wide = .8f + 5 * MathF.Pow(Hash(k, 2, 71), 3), strong = .25f + .75f * Hash(k, 3, 71);
                float left = Hash(k, 4, 71) * n;
                int sill = (int)(Hash(k / 6, 5, 71) * n);
                for (int down = 0; down < (int)long_; down++)
                {
                    float t = down / long_, half = wide * (.5f + .5f * MathF.Min(1, down / 14f)) * (1 + .5f * t), middle = left + 3 * Noise(k / 900f, down / (float)n, 16, 77);
                    float fresh = MathF.Min(1, down / (5 + 18 * Hash(k, 6, 71))), ink = strong * (1 - t) * (1 - t) * fresh * fresh * (3 - 2 * fresh);
                    for (int x = (int)(middle - 2 * half - 1); x <= middle + 2 * half + 1; x++)
                    {
                        // Darkest in the middle, with a soft rim.
                        float off = (x + .5f - middle) / (half + .4f), cover = MathF.Exp(-1.6f * off * off);
                        int at = ((sill - down) % n + n) % n * n + (x % n + n) % n;
                        streaks[at] += (1 - streaks[at]) * ink * cover * .6f;
                    }
                }
            }
            for (int c = 0; c < 8; c++) if (c != 6) Level(maps[c], c == 2 || c == 7 ? .26f : .18f);
            byte[] Pack(int first)
            {
                var bytes = new byte[4 * n * n];
                for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(maps[first + (i & 3)][i / 4] * 255 + .5f);
                return bytes;
            }
            return (Pack(0), Pack(4));
        }
    }
}
