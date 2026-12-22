using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using V2 = System.Numerics.Vector2;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Two pictures side by side. Light: colour and cover. Lie: tilt along u and
    // v, how much light goes through, open sky. The painted leaf pages, the
    // boughs made of them and the far trees made of those all read this way.
    internal sealed class LeafSheet
    {
        public readonly int Size;
        public readonly byte[] Light, Lie;
        public LeafSheet(int size) { Size = size; Light = new byte[size * size * 4]; Lie = new byte[size * size * 4]; }

        // A painted page, no larger than a bough needs it.
        public static LeafSheet Read(byte[] light, byte[] lie, int size)
        {
            var page = new LeafSheet(size);
            Take(light, page.Light); Take(lie, page.Lie);
            return page;
            void Take(byte[] coded, byte[] to)
            {
                var stream = new SurfaceStream(coded, 0);
                foreach (bool ready in stream.Decode())
                    if (ready && stream.Size >> stream.Level == size) { Array.Copy(stream.Texels, to, to.Length); return; }
                throw new ArgumentOutOfRangeException(nameof(size));
            }
        }

        static byte Byte(float v) => (byte)(Rules.Clamp(v, 0, 1) * 255 + .5f);
        public void Store(int i, V color, float cover, V2 tilt, float thin, float sky)
        {
            Light[4 * i] = Byte(color.X); Light[4 * i + 1] = Byte(color.Y); Light[4 * i + 2] = Byte(color.Z); Light[4 * i + 3] = Byte(cover);
            Lie[4 * i] = Byte(.5f + .5f * tilt.X); Lie[4 * i + 1] = Byte(.5f + .5f * tilt.Y); Lie[4 * i + 2] = Byte(thin); Lie[4 * i + 3] = Byte(sky);
        }

        // Empty texels take the colour of the leaves near them, so that the
        // smaller copies never fade to black at the edges.
        public void Bleed()
        {
            int n = Size;
            var from = new int[n * n];
            var queue = new int[n * n];
            int tail = 0;
            Array.Fill(from, -1);
            for (int i = 0; i < n * n; i++) if (Light[4 * i + 3] > 40) { from[i] = i; queue[tail++] = i; }
            if (tail == 0) return;
            for (int head = 0; head < tail; head++)
            {
                int i = queue[head], x = i % n, y = i / n;
                for (int k = 0; k < 4; k++)
                {
                    int u = x + (k == 0 ? 1 : k == 1 ? -1 : 0), v = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (u < 0 || v < 0 || u >= n || v >= n) continue;
                    int j = v * n + u;
                    if (from[j] >= 0) continue;
                    from[j] = from[i]; queue[tail++] = j;
                }
            }
            for (int i = 0; i < n * n; i++)
            {
                int j = from[i];
                if (j == i) continue;
                for (int c = 0; c < 3; c++) Light[4 * i + c] = Light[4 * j + c];
                for (int c = 0; c < 4; c++) Lie[4 * i + c] = Lie[4 * j + c];
            }
        }

        // Smaller copies that keep as much leaf as the first has.
        static byte[] Shrink(byte[] from, int n, bool cover, float keep, int cell = 0)
        {
            int m = n / 2;
            var to = new byte[m * m * 4];
            for (int y = 0; y < m; y++)
                for (int x = 0; x < m; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int sum = 0, weight = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            int i = ((2 * y + k / 2) * n + 2 * x + k % 2) * 4, w = cover && c < 3 ? from[i + 3] + 1 : 1;
                            sum += from[i + c] * w; weight += w;
                        }
                        to[(y * m + x) * 4 + c] = (byte)((sum + weight / 2) / weight);
                    }
            if (!cover) return to;
            // Castano, "Computing Alpha Mipmaps", by cell for a sheet of many.
            if (cell == 0) cell = m;
            var most = new int[256];
            for (int cy = 0; cy < m; cy += cell)
                for (int cx = 0; cx < m; cx += cell)
                {
                    int want = 0;
                    for (int y = 0; y < 2 * cell; y++) for (int x = 0; x < 2 * cell; x++) if (from[((2 * cy + y) * n + 2 * cx + x) * 4 + 3] >= 128) want++;
                    want = (want + 2) / 4;
                    if (want == 0) continue;
                    Array.Clear(most, 0, 256);
                    for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++) most[to[((cy + y) * m + cx + x) * 4 + 3]]++;
                    // The cover that as many texels reach as did before.
                    int level = 255, have = 0;
                    for (; level > 43 && (have += most[level]) < want; level--) { }
                    float scale = 1 + (128f / level - 1) * keep;
                    for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++) { int i = ((cy + y) * m + cx + x) * 4 + 3; to[i] = (byte)MathF.Min(255, to[i] * scale); }
                }
            return to;
        }

        // The sheet with its small copies, one level after another. Cells keep
        // their own share of leaf.
        public (byte[], byte[]) Levelled(int levels, int cell)
        {
            int bytes = 0;
            for (int m = 0; m < levels; m++) bytes += (Size >> m) * (Size >> m) * 4;
            byte[] light = new byte[bytes], lie = new byte[bytes], a = Light, b = Lie;
            for (int m = 0, n = Size, at = 0; ; n /= 2)
            {
                Array.Copy(a, 0, light, at, a.Length); Array.Copy(b, 0, lie, at, b.Length);
                at += a.Length;
                if (++m == levels) return (light, lie);
                a = Shrink(a, n, true, .9f, Math.Max(1, cell >> m)); b = Shrink(b, n, false, 0);
            }
        }
    }
}
