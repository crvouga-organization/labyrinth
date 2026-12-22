using System;
using System.Collections.Generic;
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
        public static IEnumerable<bool> Read(byte[] light, byte[] lie, LeafSheet page)
        {
            for (int map = 0; map < 2; map++)
            {
                var stream = new SurfaceStream(map == 0 ? light : lie, 0, page.Size);
                bool found = false;
                foreach (bool ready in stream.Decode())
                {
                    found = ready && stream.Size >> stream.Level == page.Size;
                    if (found) { Array.Copy(stream.Texels, map == 0 ? page.Light : page.Lie, page.Light.Length); break; }
                    yield return false;
                }
                if (!found) throw new ArgumentOutOfRangeException(nameof(page));
            }
        }

        static byte Byte(float v) => (byte)(Rules.Clamp(v, 0, 1) * 255 + .5f);
        public void Store(int i, V color, float cover, V2 tilt, float thin, float sky)
        {
            Light[4 * i] = Byte(color.X); Light[4 * i + 1] = Byte(color.Y); Light[4 * i + 2] = Byte(color.Z); Light[4 * i + 3] = Byte(cover);
            Lie[4 * i] = Byte(.5f + .5f * tilt.X); Lie[4 * i + 1] = Byte(.5f + .5f * tilt.Y); Lie[4 * i + 2] = Byte(thin); Lie[4 * i + 3] = Byte(sky);
        }

        // Empty texels of a cell take the colour of the leaves near them, so
        // that the smaller copies never fade to black at the edges.
        public void Bleed(int left, int low, int side)
        {
            var from = new int[side * side];
            var queue = new int[side * side];
            int tail = 0;
            for (int i = 0; i < from.Length; i++)
            {
                bool leaf = Light[4 * ((low + i / side) * Size + left + i % side) + 3] > 40;
                from[i] = leaf ? i : -1;
                if (leaf) queue[tail++] = i;
            }
            for (int head = 0; head < tail; head++)
            {
                int i = queue[head], x = i % side, y = i / side;
                for (int k = 0; k < 4; k++)
                {
                    int u = x + (k == 0 ? 1 : k == 1 ? -1 : 0), v = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (u < 0 || v < 0 || u >= side || v >= side) continue;
                    int j = v * side + u;
                    if (from[j] >= 0) continue;
                    from[j] = from[i]; queue[tail++] = j;
                }
            }
            for (int i = 0; i < from.Length; i++)
            {
                int j = from[i];
                if (j == i || j < 0) continue;
                int to = 4 * ((low + i / side) * Size + left + i % side), of = 4 * ((low + j / side) * Size + left + j % side);
                for (int c = 0; c < 3; c++) Light[to + c] = Light[of + c];
                for (int c = 0; c < 4; c++) Lie[to + c] = Lie[of + c];
            }
        }

        // Smaller copies that keep as much leaf as the first has, one array a
        // level. Cells keep their own share of leaf.
        public IEnumerable<bool> Shrink(int levels, int cell, byte[][] light, byte[][] lie)
        {
            light[0] = Light; lie[0] = Lie;
            for (int m = 1, n = Size / 2; m < levels; m++, n /= 2)
            {
                light[m] = new byte[n * n * 4]; lie[m] = new byte[n * n * 4];
                int rows = Math.Max(4, 65536 / n), step = Math.Max(1, cell >> m), bed = 0;
                for (int y = 0; y < n; y += rows)
                {
                    Halve(light[m - 1], light[m], n, y, Math.Min(n, y + rows), true);
                    Halve(lie[m - 1], lie[m], n, y, Math.Min(n, y + rows), false);
                    yield return false;
                }
                for (int y = 0; y < n; y += step)
                    for (int x = 0; x < n; x += step)
                    {
                        Cover(light[m - 1], light[m], n, x, y, step);
                        if ((bed += step * step) < 65536) continue;
                        bed = 0;
                        yield return false;
                    }
            }
        }

        static void Halve(byte[] from, byte[] to, int m, int first, int end, bool cover)
        {
            for (int y = first; y < end; y++)
                for (int x = 0; x < m; x++)
                {
                    int a = (2 * y * 2 * m + 2 * x) * 4, b = a + 4, c = a + 8 * m, d = c + 4, o = (y * m + x) * 4;
                    if (cover)
                    {
                        int wa = from[a + 3] + 1, wb = from[b + 3] + 1, wc = from[c + 3] + 1, wd = from[d + 3] + 1, all = wa + wb + wc + wd;
                        for (int k = 0; k < 3; k++) to[o + k] = (byte)((from[a + k] * wa + from[b + k] * wb + from[c + k] * wc + from[d + k] * wd + all / 2) / all);
                        to[o + 3] = (byte)((all - 2) / 4);
                    }
                    else for (int k = 0; k < 4; k++) to[o + k] = (byte)((from[a + k] + from[b + k] + from[c + k] + from[d + k] + 2) / 4);
                }
        }

        // Castano, "Computing Alpha Mipmaps", by cell for a sheet of many.
        static void Cover(byte[] from, byte[] to, int m, int cx, int cy, int cell)
        {
            int want = 0, level = 255, have = 0;
            for (int y = 0; y < 2 * cell; y++) for (int x = 0; x < 2 * cell; x++) if (from[((2 * cy + y) * 2 * m + 2 * cx + x) * 4 + 3] >= 128) want++;
            want = (want + 2) / 4;
            if (want == 0) return;
            Span<int> most = stackalloc int[256];
            most.Clear();
            for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++) most[to[((cy + y) * m + cx + x) * 4 + 3]]++;
            // The cover that as many texels reach as did before.
            for (; level > 43 && (have += most[level]) < want; level--) { }
            float scale = 1 + (128f / level - 1) * .9f;
            for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++) { int i = ((cy + y) * m + cx + x) * 4 + 3; to[i] = (byte)MathF.Min(255, to[i] * scale); }
        }

        // Where the leaves of a cell lie, as the narrowest card that holds
        // them all: rows from the foot to the tip, each with a left and right.
        public (float From, float To, float[] Left, float[] Right) Outline(float u0, float v0, float u1, float v1, int cuts)
        {
            int x0 = (int)(u0 * Size + .5f), y0 = (int)(v0 * Size + .5f), wide = (int)(u1 * Size + .5f) - x0, tall = (int)(v1 * Size + .5f) - y0;
            var low = new float[tall]; var high = new float[tall];
            int foot = tall, tip = -1;
            for (int y = 0; y < tall; y++)
            {
                int a = wide, b = -1;
                for (int x = 0; x < wide; x++) if (Light[4 * ((y0 + y) * Size + x0 + x) + 3] >= 90) { a = Math.Min(a, x); b = x; }
                low[y] = a > b ? 2 : (a - 1f) / wide * 2 - 1; high[y] = a > b ? -2 : (b + 2f) / wide * 2 - 1;
                if (a <= b) { foot = Math.Min(foot, y); tip = y; }
            }
            var left = new float[cuts + 1]; var right = new float[cuts + 1];
            if (tip < 0) { Array.Fill(left, -1f); Array.Fill(right, 1f); return (0, 1, left, right); }
            float from = MathF.Max(0, (foot - 1f) / tall), to = MathF.Min(1, (tip + 2f) / tall);
            for (int side = 0; side < 2; side++)
            {
                // Both sides as a left one. Start outside everything and draw
                // in one corner after another as far as its neighbours allow.
                var edge = side == 0 ? left : right;
                float Bound(int y) => side == 0 ? low[y] : -high[y];
                float most = 2;
                for (int y = foot; y <= tip; y++) most = MathF.Min(most, Bound(y));
                Array.Fill(edge, MathF.Max(-1, most));
                for (int pass = 0; pass < 3; pass++)
                    for (int k = 0; k <= cuts; k++)
                    {
                        float most_ = 1;
                        for (int y = foot; y <= tip; y++)
                        {
                            float at = Rules.Clamp(((y + .5f) / tall - from) / (to - from) * cuts, 0, cuts), w = 1 - MathF.Abs(at - k);
                            if (w <= .04f) continue;
                            int other = Math.Clamp(at > k ? k + 1 : k - 1, 0, cuts);
                            most_ = MathF.Min(most_, (Bound(y) - (1 - w) * edge[other]) / w);
                        }
                        edge[k] = MathF.Max(edge[k], MathF.Max(-1, most_));
                    }
                if (side == 1) for (int k = 0; k <= cuts; k++) edge[k] = -edge[k];
            }
            for (int k = 0; k <= cuts; k++) if (right[k] - left[k] < .02f) { float mid = (left[k] + right[k]) * .5f; left[k] = mid - .01f; right[k] = mid + .01f; }
            return (from, to, left, right);
        }
    }
}
