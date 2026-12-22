using System;
using System.Collections.Generic;
using System.IO;

namespace Labyrinth.Art
{
    // Turns one coded picture of four channels back into its mip levels, from
    // the coarsest to the finest, in small steps a browser can fit in a frame.
    // Integer arithmetic only, so every host reads the same texels.
    //
    // A 2/6 wavelet (see Calderbank, Daubechies, Sweldens and Yeo, "Wavelet
    // Transforms That Map Integers to Integers", 1998) keeps the mean of each
    // 2 x 2 group as the next coarser level, so a level is an ordinary box
    // filtered mip before its fitted correction. The differences are quantized
    // and coded with range asymmetric numeral systems (Duda, 2013) in a context
    // of the neighbours already known.
    public sealed class SurfaceStream
    {
        internal const int Contexts = 14, Symbols = 16, TableBits = 11, Fraction = 3, Bands = 3;
        const uint Floor = 1u << 16;
        static readonly byte[] ContextOf = MakeContexts();
        static readonly short[] Grain = MakeGrain();

        readonly byte[] data;
        readonly int start;
        readonly uint[] table = new uint[Contexts << TableBits];
        readonly short[][] low = new short[4][], next = new short[4][], band = new short[Bands][];
        readonly byte[][] size = new byte[12][], parent = new byte[12][];
        readonly short[] top0, top1, side0, side1;
        int at, rawAt, rawEnd, codeEnd;
        uint state;
        ulong pool;
        int pooled;

        public readonly int Size, Levels;
        // The level now ready in Texels. Size >> Level texels wide.
        public int Level { get; private set; }
        public readonly byte[] Texels;

        static byte[] MakeContexts()
        {
            var map = new byte[256];
            int[] ends = { 0, 1, 2, 3, 4, 6, 8, 11, 15, 21, 30, 44, 70, 255 };
            for (int i = 0, c = 0; i < 256; i++)
            {
                if (i > ends[c]) c++;
                map[i] = (byte)c;
            }
            return map;
        }

        static short[] MakeGrain()
        {
            // Triangular noise, zero mean, about unit variance at 64.
            var grain = new short[4096];
            uint seed = 0x9e3779b9;
            for (int i = 0; i < grain.Length; i++)
            {
                int sum = 0;
                for (int k = 0; k < 2; k++)
                {
                    seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                    sum += (int)(seed >> 24) - 128;
                }
                grain[i] = (short)(sum * 5 / 8);
            }
            return grain;
        }

        internal static int Context(int sum) => ContextOf[sum > 255 ? 255 : sum];
        internal static int Noise(int index) => Grain[index & 4095];

        // The stream begins at an offset in a verified family. limit stops at a
        // coarser level when the browser cannot use the finest one.
        public SurfaceStream(byte[] data, int start, int limit = int.MaxValue)
        {
            this.data = data;
            this.start = at = start;
            Need(at + 4 <= data.Length);
            Levels = data[at++];
            Need(Levels >= 2 && Levels <= 13);
            Size = 1 << (Levels - 1);
            Finest = 0;
            while (Size >> Finest > limit) Finest++;
            int full = Size >> Finest;
            for (int p = 0; p < 4; p++) { low[p] = new short[full * full]; next[p] = new short[full * full]; }
            for (int b = 0; b < Bands; b++) band[b] = new short[full * full / 4];
            for (int i = 0; i < 12; i++) { size[i] = new byte[full * full / 4]; parent[i] = new byte[full * full / 4]; }
            top0 = new short[full]; top1 = new short[full]; side0 = new short[full]; side1 = new short[full];
            Texels = new byte[full * full * 4];
            Level = Levels;
        }

        public readonly int Finest;

        static void Need(bool condition)
        {
            if (!condition) throw new InvalidDataException("Damaged surface.");
        }

        int U16()
        {
            Need(at + 2 <= data.Length);
            int v = data[at] | data[at + 1] << 8;
            at += 2;
            return v;
        }

        int S16() => (short)U16();

        int Bits(int count)
        {
            while (pooled < count)
            {
                Need(rawAt < rawEnd);
                pool |= (ulong)data[rawAt++] << pooled;
                pooled += 8;
            }
            int v = (int)(pool & ((1u << count) - 1));
            pool >>= count;
            pooled -= count;
            return v;
        }

        void ReadTables()
        {
            for (int c = 0; c < Contexts; c++)
            {
                int sum = 0, used = U16();
                for (int s = 0; s < Symbols; s++)
                {
                    int share = (used >> s & 1) != 0 ? U16() : 0;
                    Need(share <= 1 << TableBits && sum + share <= 1 << TableBits);
                    for (int k = 0; k < share; k++)
                        table[(c << TableBits) + sum + k] = (uint)(s | share << 4 | k << 16);
                    sum += share;
                }
                Need(sum == 1 << TableBits);
            }
        }

        // Yields between slices of work. Each time Ready is true the mip in
        // Texels is complete. The caller must take it before moving on.
        public IEnumerable<bool> Decode()
        {
            var shift = new int[4];
            bool luma = data[at++] == 1;
            ReadTables();
            for (int p = 0; p < 4; p++) low[p][0] = (short)S16();
            for (int level = Levels - 1; ; level--)
            {
                int wide = Size >> level;
                var gain = new int[4]; var lift = new int[4];
                for (int c = 0; c < 4; c++) { gain[c] = U16(); lift[c] = S16(); }
                for (int y = 0; y < wide; y += 64)
                {
                    Show(wide, y, Math.Min(wide, y + 64), gain, lift, luma);
                    if (y + 64 < wide) yield return false;
                }
                Level = level;
                yield return true;
                if (level == Finest) yield break;

                // One stream per level holds the three bands of all channels.
                int code = U16() | U16() << 16, raw = U16() | U16() << 16;
                var step = new int[12]; var fill = new int[12];
                for (int i = 0; i < 12; i++) { step[i] = U16(); fill[i] = U16(); }
                Need(code >= 4 && raw >= 0 && code <= data.Length - at && raw <= data.Length - at - code);
                codeEnd = at + code; rawAt = codeEnd; rawEnd = rawAt + raw;
                state = (uint)(U16() | U16() << 16);
                pool = 0; pooled = 0;
                for (int p = 0; p < 4; p++)
                {
                    for (int b = 0; b < Bands; b++)
                    {
                        int i = 3 * p + b;
                        for (int y = 0; y < wide; y += 32)
                        {
                            Coefficients(i, b, wide, y, Math.Min(wide, y + 32), step[i], fill[i]);
                            if (wide > 64) yield return false;
                        }
                    }
                    for (int y = 0; y < wide; y += 32)
                    {
                        Join(p, wide, y, Math.Min(wide, y + 32));
                        if (wide > 64) yield return false;
                    }
                }
                Need(at == codeEnd && state == Floor);
                at = rawEnd;
                for (int p = 0; p < 4; p++) (low[p], next[p]) = (next[p], low[p]);
                for (int i = 0; i < 12; i++) (size[i], parent[i]) = (parent[i], size[i]);
            }
        }

        void Coefficients(int i, int b, int wide, int from, int to, int step, int fill)
        {
            var into = band[b];
            var sizes = size[i];
            var above = parent[i];
            var beside = i >= 3 ? size[b] : null;
            bool rooted = wide > 1;
            int half = wide >> 1;
            if (step == 0)
            {
                // Nothing of this band was kept. Only the grain it had.
                for (int y = from; y < to; y++)
                    for (int x = 0; x < wide; x++)
                    {
                        sizes[y * wide + x] = 0;
                        into[y * wide + x] = fill == 0 ? (short)0 : (short)(fill * Grain[(y * 709 + x + i * 977) & 4095] >> 6);
                    }
                return;
            }
            uint x32 = state;
            int read = at;
            for (int y = from; y < to; y++)
            {
                int row = y * wide, up = row - wide, west = 0, northwest = 0;
                int north = y > 0 ? sizes[up] : 0;
                for (int x = 0; x < wide; x++)
                {
                    int northeast = y > 0 && x + 1 < wide ? sizes[up + x + 1] : 0;
                    int sum = 2 * (west + north) + northwest + northeast;
                    if (rooted) sum += 2 * above[(y >> 1) * half + (x >> 1)];
                    if (beside != null) sum += beside[row + x];
                    uint slot = x32 & ((1u << TableBits) - 1);
                    uint entry = table[(ContextOf[sum > 255 ? 255 : sum] << TableBits) + (int)slot];
                    x32 = (entry >> 4 & 4095) * (x32 >> TableBits) + (entry >> 16);
                    if (x32 < Floor)
                    {
                        Need(read + 2 <= codeEnd);
                        x32 = x32 << 16 | (uint)(data[read] | data[read + 1] << 8);
                        read += 2;
                    }
                    int v = (int)(entry & 15);
                    if (v == 0)
                    {
                        sizes[row + x] = 0;
                        into[row + x] = fill == 0 ? (short)0 : (short)(fill * Grain[(y * 709 + x + i * 977) & 4095] >> 6);
                        west = 0;
                    }
                    else
                    {
                        if (v == 15)
                        {
                            int width = Bits(4);
                            v += Bits(width) + (1 << width) - 1;
                        }
                        west = v > 40 ? 40 : v;
                        sizes[row + x] = (byte)west;
                        int value = v * step >> 2;
                        into[row + x] = (short)(Bits(1) != 0 ? -value : value);
                    }
                    northwest = north;
                    north = northeast;
                }
            }
            state = x32;
            at = read;
        }

        // Inverse of the 2/6 split, first down the columns, then along the rows.
        void Join(int p, int wide, int from, int to)
        {
            short[] mean = low[p], over = band[0], under = band[1], cross = band[2], result = next[p];
            int mask = wide - 1, full = 2 * wide;
            for (int y = from; y < to; y++)
            {
                int row = y * wide, before = ((y - 1) & mask) * wide, after = ((y + 1) & mask) * wide;
                for (int x = 0; x < wide; x++)
                {
                    int d = under[row + x] + ((mean[before + x] - mean[after + x] + 2) >> 2);
                    int a = mean[row + x] + ((d + 1) >> 1);
                    top0[x] = (short)a; top1[x] = (short)(a - d);
                    d = cross[row + x] + ((over[before + x] - over[after + x] + 2) >> 2);
                    a = over[row + x] + ((d + 1) >> 1);
                    side0[x] = (short)a; side1[x] = (short)(a - d);
                }
                Row(top0, side0, wide, result, 2 * y * full);
                Row(top1, side1, wide, result, (2 * y + 1) * full);
            }
        }

        static void Row(short[] mean, short[] side, int wide, short[] into, int to)
        {
            int mask = wide - 1;
            for (int x = 0; x < wide; x++)
            {
                int d = side[x] + ((mean[(x - 1) & mask] - mean[(x + 1) & mask] + 2) >> 2);
                int a = mean[x] + ((d + 1) >> 1);
                into[to + 2 * x] = (short)a;
                into[to + 2 * x + 1] = (short)(a - d);
            }
        }

        static byte Byte(int v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v);

        // Bytes with the correction that makes a plain mean the right mip:
        // light averaged as light, slopes at unit length, roughness raised.
        void Show(int wide, int from, int to, int[] gain, int[] lift, bool luma)
        {
            short[] p0 = low[0], p1 = low[1], p2 = low[2], p3 = low[3];
            int g0 = gain[0], g1 = gain[1], g2 = gain[2], g3 = gain[3];
            const int down = 12 + Fraction;
            int l0 = (lift[0] << 8) + (1 << (down - 1)), l1 = (lift[1] << 8) + (1 << (down - 1));
            int l2 = (lift[2] << 8) + (1 << (down - 1)), l3 = (lift[3] << 8) + (1 << (down - 1));
            for (int i = from * wide, end = to * wide, o = 4 * i; i < end; i++, o += 4)
            {
                int a = p0[i], b = p1[i], c = p2[i];
                if (luma)
                {
                    // Lightness, orange-blue and green-purple differences.
                    int t = a - (c >> 1), green = c + t, blue = t - (b >> 1);
                    a = blue + b; b = green; c = blue;
                }
                Texels[o] = Byte((a * g0 + l0) >> down);
                Texels[o + 1] = Byte((b * g1 + l1) >> down);
                Texels[o + 2] = Byte((c * g2 + l2) >> down);
                Texels[o + 3] = Byte((p3[i] * g3 + l3) >> down);
            }
        }
    }
}
