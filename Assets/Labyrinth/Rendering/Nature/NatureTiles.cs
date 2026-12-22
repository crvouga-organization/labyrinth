using System;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Textures that are cheaper to work out than to download. The same bytes
    // on every machine. Bake them with the art, never inside a frame.
    internal static class NatureTiles
    {
        // One repeating patch of rippled sea: slopes along x and z, a web of
        // foam and the light that ripples gather on the bed.
        public const int Ripple = 512;

        public static byte[] Ripples()
        {
            const int n = Ripple;
            var slopeX = new float[n * n];
            var slopeZ = new float[n * n];
            var height = new float[n * n];
            // Whole waves across the tile, so it repeats without a seam.
            var table = new float[n];
            for (int i = 0; i < n; i++) table[i] = MathF.Sin(2 * MathF.PI * i / n);
            const int waves = 56;
            for (int w = 0; w < waves; w++)
            {
                float size = 2 + 46 * MathF.Pow(Rules.Unit(71, (ulong)w * 3), 1.7f);
                float turn = 2.4f * (Rules.Unit(71, (ulong)w * 3 + 1) - .5f) + (w % 5 == 0 ? 1.2f : 0);
                int kx = (int)MathF.Round(size * MathF.Cos(turn)), kz = (int)MathF.Round(size * MathF.Sin(turn));
                float k = MathF.Sqrt(kx * kx + kz * kz);
                if (k < 1) continue;
                float tall = 1 / MathF.Pow(k, 1.35f);
                int at = (int)(Rules.Unit(71, (ulong)w * 3 + 2) * n);
                for (int z = 0; z < n; z++)
                {
                    int phase = ((kz * z + at) % n + n) % n;
                    int step = (kx % n + n) % n;
                    for (int x = 0; x < n; x++)
                    {
                        int i = z * n + x;
                        float s = table[phase], c = table[(phase + n / 4) % n];
                        height[i] += tall * s;
                        slopeX[i] += tall * kx * c;
                        slopeZ[i] += tall * kz * c;
                        phase += step;
                        if (phase >= n) phase -= n;
                    }
                }
            }
            float steep = 0;
            for (int i = 0; i < n * n; i++) steep += slopeX[i] * slopeX[i] + slopeZ[i] * slopeZ[i];
            steep = MathF.Sqrt(steep / (2 * n * n));
            var lace = Cells(n, 26, 911, warp: height);
            var fine = Cells(n, 61, 377, warp: height);
            var light = Cells(n, 15, 1207, warp: height);
            var rgba = new byte[n * n * 4];
            for (int i = 0; i < n * n; i++)
            {
                rgba[4 * i] = Channel(.5f + slopeX[i] / steep * .16f);
                rgba[4 * i + 1] = Channel(.5f + slopeZ[i] / steep * .16f);
                // Bubbles gather along the walls between cells.
                float web = 1 - MathF.Pow(1 - Rules.Clamp(1 - lace[i] * 3.4f, 0, 1), 1.4f) * 1f;
                float small = 1 - Rules.Clamp(1 - fine[i] * 2.7f, 0, 1);
                rgba[4 * i + 2] = Channel(Rules.Clamp(1 - web, 0, 1) * .72f + small * .28f);
                float beam = Rules.Clamp(1 - light[i] * 2.6f, 0, 1);
                rgba[4 * i + 3] = Channel(beam * beam * beam);
            }
            return rgba;
        }

        static byte Channel(float x) => (byte)(Rules.Clamp(x, 0, 1) * 255 + .5f);

        // How far each texel lies from the wall between its two nearest seeds,
        // in cells. The seeds repeat with the tile.
        static float[] Cells(int n, int across, ulong seed, float[] warp)
        {
            var result = new float[n * n];
            var px = new float[across * across];
            var pz = new float[across * across];
            for (int i = 0; i < px.Length; i++) { px[i] = Rules.Unit(seed, (ulong)i * 2); pz[i] = Rules.Unit(seed, (ulong)i * 2 + 1); }
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                float push = warp[z * n + x] * .55f;
                float u = (x + .5f) * across / n + push, v = (z + .5f) * across / n - push * .7f;
                int cx = (int)MathF.Floor(u), cz = (int)MathF.Floor(v);
                float a = 9, b = 9;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                {
                    int ix = ((cx + i) % across + across) % across, iz = ((cz + j) % across + across) % across, k = iz * across + ix;
                    float dx = cx + i + px[k] - u, dz = cz + j + pz[k] - v, d = dx * dx + dz * dz;
                    if (d < a) { b = a; a = d; }
                    else if (d < b) b = d;
                }
                result[z * n + x] = MathF.Sqrt(b) - MathF.Sqrt(a);
            }
            return result;
        }

        // Billows for the clouds: soft shapes in red, curls in green.
        public const int Billow = 64;

        public static byte[] Billows()
        {
            const int n = Billow;
            var soft = new float[n * n * n];
            float all = 0;
            float weight = .55f;
            for (int octave = 0; octave < 4; octave++, weight *= .52f)
            {
                Smooth(soft, n, 4 << octave, (ulong)(31 + octave), weight);
                all += weight;
            }
            var curls = new float[n * n * n];
            Round(curls, n, 6, 5, .6f);
            Round(curls, n, 12, 6, .28f);
            Round(curls, n, 23, 7, .12f);
            var rgba = new byte[n * n * n * 4];
            for (int i = 0; i < soft.Length; i++)
            {
                float s = soft[i] / all, c = curls[i];
                rgba[4 * i] = Channel(.5f + (s * .72f + c * .28f - .5f) * 1.75f);
                rgba[4 * i + 1] = Channel(c);
                rgba[4 * i + 3] = 255;
            }
            return rgba;
        }

        // The packaged billows lie flat, eight layers to a row of a 512 page.
        public static byte[] Stack(byte[] flat)
        {
            const int n = Billow, across = 512 / n;
            var solid = new byte[4 * n * n * n];
            for (int z = 0; z < n; z++)
                for (int y = 0; y < n; y++)
                    Array.Copy(flat, 4 * ((z / across * n + y) * 512 + z % across * n), solid, 4 * ((z * n + y) * n), 4 * n);
            return solid;
        }

        static void Smooth(float[] field, int n, int cells, ulong seed, float weight)
        {
            float At(int x, int y, int z) => Rules.Unit(seed, (ulong)(((z % cells) * cells + y % cells) * cells + x % cells));
            var lattice = new float[(cells + 1) * (cells + 1) * (cells + 1)];
            int side = cells + 1;
            for (int z = 0; z < side; z++) for (int y = 0; y < side; y++) for (int x = 0; x < side; x++)
                lattice[(z * side + y) * side + x] = At(x, y, z);
            for (int z = 0; z < n; z++) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = x * cells / (float)n, v = y * cells / (float)n, w = z * cells / (float)n;
                int a = (int)u, b = (int)v, c = (int)w, i = (c * side + b) * side + a;
                u = Rules.Ease(u - a); v = Rules.Ease(v - b); w = Rules.Ease(w - c);
                float Row(int k) => lattice[k] * (1 - u) + lattice[k + 1] * u;
                float Face(int k) => Row(k) * (1 - v) + Row(k + side) * v;
                field[(z * n + y) * n + x] += weight * (Face(i) * (1 - w) + Face(i + side * side) * w);
            }
        }

        static void Round(float[] field, int n, int cells, ulong seed, float weight)
        {
            var points = new float[cells * cells * cells * 3];
            for (int i = 0; i < points.Length; i++) points[i] = Rules.Unit(seed, (ulong)i);
            for (int z = 0; z < n; z++) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = x * cells / (float)n, v = y * cells / (float)n, w = z * cells / (float)n, near = 4;
                int a = (int)u, b = (int)v, c = (int)w;
                for (int k = -1; k <= 1; k++) for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                {
                    int p = 3 * ((((c + k + cells) % cells) * cells + (b + j + cells) % cells) * cells + (a + i + cells) % cells);
                    float dx = a + i + points[p] - u, dy = b + j + points[p + 1] - v, dz = c + k + points[p + 2] - w;
                    near = MathF.Min(near, dx * dx + dy * dy + dz * dz);
                }
                field[(z * n + y) * n + x] += weight * MathF.Max(0, 1 - MathF.Sqrt(near));
            }
        }
    }

    // The grid the sea is drawn on: fine by the eye, doubling outwards. x and
    // z in metres from the eye, y the size of the cell.
    internal static class SeaGrid
    {
        public const int Cells = 112, Levels = 9;
        public const float Fine = .36f;

        public static void Build(out System.Numerics.Vector3[] points, out int[] faces)
        {
            var p = new System.Collections.Generic.List<System.Numerics.Vector3>();
            var f = new System.Collections.Generic.List<int>();
            const int half = Cells / 2, inner = Cells / 4;
            for (int level = 0; level < Levels; level++)
            {
                float cell = Fine * (1 << level);
                var index = new int[(Cells + 1) * (Cells + 1)];
                Array.Fill(index, -1);
                int Corner(int x, int z)
                {
                    // The last row meets the next level, which has half as
                    // many corners. Fold the odd ones onto their neighbours.
                    bool rim = x == -half || x == half || z == -half || z == half;
                    if (rim && level + 1 < Levels)
                    {
                        if ((x == -half || x == half) && (z & 1) != 0) z--;
                        else if ((z == -half || z == half) && (x & 1) != 0) x--;
                    }
                    ref int slot = ref index[(z + half) * (Cells + 1) + x + half];
                    if (slot >= 0) return slot;
                    slot = p.Count;
                    p.Add(new System.Numerics.Vector3(x * cell, rim && level + 1 < Levels ? cell * 2 : cell, z * cell));
                    return slot;
                }
                void Face(int a, int b, int c) { if (a != b && b != c && c != a) { f.Add(a); f.Add(b); f.Add(c); } }
                for (int z = -half; z < half; z++) for (int x = -half; x < half; x++)
                {
                    if (level > 0 && x >= -inner && x < inner && z >= -inner && z < inner) continue;
                    int a = Corner(x, z), b = Corner(x, z + 1), c = Corner(x + 1, z + 1), d = Corner(x + 1, z);
                    if (((x ^ z) & 1) == 0) { Face(a, b, c); Face(a, c, d); }
                    else { Face(a, b, d); Face(b, c, d); }
                }
            }
            points = p.ToArray();
            faces = f.ToArray();
        }
    }
}
