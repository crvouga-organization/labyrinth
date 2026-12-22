using System;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Textures that are cheaper to work out than to download. The same bytes
    // on every machine. Bake them with the art, never inside a frame.
    internal static class NatureTiles
    {
        // Foam and caustics. See WaterTiles.
        public const int Ripple = WaterTiles.Foam;
        public static byte[] Ripples() => WaterTiles.Lace();

        internal static byte Channel(float x) => (byte)(Rules.Clamp(x, 0, 1) * 255 + .5f);

        // How far each texel lies from the wall between its two nearest seeds,
        // in cells. The seeds repeat with the tile.
        internal static float[] Cells(int n, int across, ulong seed, float[] warp)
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
        // Rings one round the other: the size of a cell, and how many lie
        // between the middle and the rim. Breakers show their shape within
        // some 40 m. Further off the rows of a finer grid would lie closer
        // than those of the picture, and work out the same pixel twice.
        static readonly (float Cell, int Half)[] Rings =
        {
            (.18f, 80), (.36f, 80), (.72f, 60), (1.44f, 60), (5.76f, 30), (11.52f, 30), (23.04f, 30), (46.08f, 30), (92.16f, 30), (184.32f, 30), (368.64f, 30)
        };
        // The faces lie in the order of the compass, so that a view draws only
        // the water before it. The first part is the patch around the feet.
        public const int Sectors = 16, Parts = Sectors + 1;
        const float Core = 48;

        // Whether a view looks at any water in this part. Angles from +z
        // towards +x, looking up is a positive pitch.
        public static bool Seen(int part, float yaw, float pitch, float tanWide, float tanHigh)
        {
            if (part == 0) return true;
            // The widest azimuth among the corners of the picture.
            float ahead = MathF.Cos(pitch) - MathF.Abs(MathF.Sin(pitch)) * tanHigh;
            if (ahead < .15f) return true;
            const float step = 2 * MathF.PI / Sectors;
            float wide = MathF.Atan2(tanWide, ahead) + .12f, off = (part - .5f) * step - yaw;
            return MathF.Abs(MathF.Atan2(MathF.Sin(off), MathF.Cos(off))) <= wide + step / 2;
        }

        public static void Build(out System.Numerics.Vector3[] points, out int[] faces) => Build(out points, out faces, out _);

        // starts has one entry more than there are parts.
        public static void Build(out System.Numerics.Vector3[] points, out int[] faces, out int[] starts)
        {
            var parts = new System.Collections.Generic.List<int>[Parts];
            for (int i = 0; i < Parts; i++) parts[i] = new System.Collections.Generic.List<int>();
            var p = new System.Collections.Generic.List<System.Numerics.Vector3>();
            for (int level = 0; level < Rings.Length; level++)
            {
                var (cell, half) = Rings[level];
                bool last = level + 1 == Rings.Length;
                int side = 2 * half + 1, fold = last ? 1 : (int)MathF.Round(Rings[level + 1].Cell / cell);
                int inner = level == 0 ? 0 : (int)MathF.Round(Rings[level - 1].Cell * Rings[level - 1].Half / cell);
                var index = new int[side * side];
                Array.Fill(index, -1);
                int Corner(int x, int z)
                {
                    // The last row meets the next ring, which has half as many
                    // corners or fewer. Fold the others onto their neighbours.
                    bool rim = !last && (x == -half || x == half || z == -half || z == half);
                    if (rim)
                    {
                        if (x == -half || x == half) z = (z + half) / fold * fold - half;
                        else x = (x + half) / fold * fold - half;
                    }
                    ref int slot = ref index[(z + half) * side + x + half];
                    if (slot >= 0) return slot;
                    slot = p.Count;
                    p.Add(new System.Numerics.Vector3(x * cell, rim ? cell * fold : cell, z * cell));
                    return slot;
                }
                void Face(System.Collections.Generic.List<int> f, int a, int b, int c) { if (a != b && b != c && c != a) { f.Add(a); f.Add(b); f.Add(c); } }
                for (int z = -half; z < half; z++) for (int x = -half; x < half; x++)
                {
                    if (x >= -inner && x < inner && z >= -inner && z < inner) continue;
                    float u = x + .5f, v = z + .5f, turn = MathF.Atan2(u, v) / (2 * MathF.PI);
                    var f = level == 0 && u * u + v * v < Core * Core ? parts[0] : parts[1 + Math.Min(Sectors - 1, (int)((turn < 0 ? turn + 1 : turn) * Sectors))];
                    int a = Corner(x, z), b = Corner(x, z + 1), c = Corner(x + 1, z + 1), d = Corner(x + 1, z);
                    if (((x ^ z) & 1) == 0) { Face(f, a, b, c); Face(f, a, c, d); }
                    else { Face(f, a, b, d); Face(f, b, c, d); }
                }
            }
            points = p.ToArray();
            starts = new int[Parts + 1];
            for (int i = 0; i < Parts; i++) starts[i + 1] = starts[i] + parts[i].Count;
            faces = new int[starts[Parts]];
            for (int i = 0; i < Parts; i++) parts[i].CopyTo(faces, starts[i]);
        }
    }
}
