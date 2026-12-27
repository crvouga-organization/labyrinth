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
    // of the neighbours already known. All differences of a level are read
    // first, then it is put together in strips from the lowest row up.
    public sealed class SurfaceStream
    {
        internal const int Contexts = 14, Symbols = 16, TableBits = 11, Fraction = 3, Bands = 3;
        const uint Floor = 1u << 16;
        static readonly byte[] ContextOf = MakeContexts(), SizeOf = MakeSizes();
        static readonly short[] Grain = MakeGrain();

        readonly byte[] data;
        readonly SurfaceRoom room;
        readonly uint[] table;
        readonly bool strips;
        readonly int[] step = new int[12], fill = new int[12];
        readonly int[] gain = new int[4], lift = new int[4];
        int at, rawAt, rawEnd, codeEnd;
        uint state;
        // An escape reads at most 15 bits with at most 7 left over.
        uint pool;
        int pooled;

        public readonly int Size, Levels;
        // The level now ready in Texels. Size >> Level texels wide. In strips
        // only these rows of it are there, the first of them at the start.
        public int Level { get; private set; }
        internal int From { get; private set; }
        internal int To { get; private set; }
        public byte[] Texels => room.Texels;
        public readonly int Finest;

        static byte[] MakeContexts()
        {
            // The neighbours in Coefficients have total weight nine. Pad
            // the final context to their largest possible sum, so a coded
            // difference needs only the lookup even in very busy patches.
            var map = new byte[9 * SizeLimit + 1];
            int[] ends = { 0, 1, 2, 3, 4, 6, 8, 11, 15, 21, 30, 44, 70, map.Length - 1 };
            for (int i = 0, c = 0; i < map.Length; i++)
            {
                if (i > ends[c]) c++;
                map[i] = (byte)c;
            }
            return map;
        }

        // The sizes that neighbours are judged by, from a stored difference.
        const int SizeLimit = 40;
        static byte[] MakeSizes()
        {
            var map = new byte[256];
            for (int i = 0; i < 256; i++) map[i] = (byte)Math.Min(SizeLimit, i >> 1);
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
        // coarser level when the browser cannot use the finest one. A room may
        // serve one stream after another, never two at once.
        public SurfaceStream(byte[] data, int start, int limit = int.MaxValue, SurfaceRoom room = null, bool strips = false)
        {
            this.data = data;
            this.strips = strips;
            at = start;
            Need(at + 4 <= data.Length);
            Levels = data[at++];
            Need(Levels >= 2 && Levels <= 13);
            Size = 1 << (Levels - 1);
            while (Size >> Finest > limit) Finest++;
            this.room = room ?? new SurfaceRoom();
            this.room.Fit(Size >> Finest, strips);
            table = this.room.Table;
            Level = Levels;
        }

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
                pool |= (uint)data[rawAt++] << pooled;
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

        // Yields between slices of work, and true when the mip in Texels is
        // complete, or a strip of it. Take it before moving on.
        public IEnumerable<bool> Decode()
        {
            bool luma = data[at++] == 1;
            ReadTables();
            var low = Means(Levels - 1);
            for (int p = 0; p < 4; p++) low[p][0] = (short)S16();
            ReadGains();
            Show(low, 0, 1, 0, 1, 0, luma);
            Level = Levels - 1; From = 0; To = 1;
            yield return true;
            for (int level = Levels - 2; level >= Finest; level--)
            {
                // One stream per level holds the three bands of all channels.
                int half = Size >> level + 1, wide = 2 * half;
                int code = U16() | U16() << 16, raw = U16() | U16() << 16;
                for (int i = 0; i < 12; i++) { step[i] = U16(); fill[i] = U16(); }
                Need(code >= 4 && raw >= 0 && code <= data.Length - at && raw <= data.Length - at - code);
                codeEnd = at + code; rawAt = codeEnd; rawEnd = rawAt + raw;
                state = (uint)(U16() | U16() << 16);
                pool = 0; pooled = 0;
                room.FarAt.Clear(); room.Far.Clear();
                byte[][] sizes = room.Bands[level - Finest & 1], above = room.Bands[level - Finest + 1 & 1];
                for (int i = 0; i < 12; i++)
                    for (int y = 0; y < half; y += 32)
                    {
                        Coefficients(i, sizes, above[i], half, y, Math.Min(half, y + 32));
                        if (half > 64) yield return false;
                    }
                Need(at == codeEnd && state == Floor);
                at = rawEnd;
                ReadGains();
                // The finest level is shown and forgotten. Any other is kept
                // whole, for the next one to start from.
                bool kept = level > Finest;
                var into = kept ? Means(level) : room.Rows;
                low = Means(level + 1);
                const int strip = SurfaceRoom.Strip;
                for (int y = 0; y < wide; y += strip)
                {
                    int end = Math.Min(wide, y + strip), first = kept ? y : 0;
                    for (int p = 0; p < 4; p++) Join(p, low[p], sizes, half, y / 2, end / 2, into[p], first * wide);
                    Show(into, first * wide, wide, y, end, strips ? 0 : 4 * y * wide, luma);
                    From = y; To = end;
                    if (strips || end == wide) { Level = level; yield return true; }
                    else yield return false;
                }
            }
        }

        // The planes a level is kept in until the next one is done.
        short[][] Means(int level) => room.Means[level - Finest + 1 & 1];

        void ReadGains()
        {
            for (int c = 0; c < 4; c++) { gain[c] = U16(); lift[c] = S16(); }
        }

        void Coefficients(int i, byte[][] bands, byte[] above, int wide, int from, int to)
        {
            var into = bands[i];
            if (step[i] == 0)
            {
                // Nothing of this band was kept. Only the grain it had.
                Array.Clear(into, from * wide, (to - from) * wide);
                return;
            }
            var beside = i >= 3 ? bands[i % Bands] : null;
            var sizeOf = SizeOf;
            bool rooted = wide > 1;
            int half = wide >> 1;
            var probability = table;
            var context = ContextOf;
            uint x32 = state;
            int read = at;
            for (int y = from; y < to; y++)
            {
                int row = y * wide, up = row - wide, west = 0, northwest = 0;
                int parent = (y >> 1) * half;
                int north = y > 0 ? sizeOf[into[up]] : 0;
                for (int x = 0; x < wide; x++)
                {
                    int northeast = y > 0 && x + 1 < wide ? sizeOf[into[up + x + 1]] : 0;
                    int sum = 2 * (west + north) + northwest + northeast;
                    if (rooted) sum += 2 * sizeOf[above[parent + (x >> 1)]];
                    if (beside != null) sum += sizeOf[beside[row + x]];
                    uint slot = x32 & ((1u << TableBits) - 1);
                    uint entry = probability[(context[sum] << TableBits) + (int)slot];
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
                        into[row + x] = 0;
                        west = 0;
                    }
                    else
                    {
                        if (v == 15)
                        {
                            int width = Bits(4);
                            v += Bits(width) + (1 << width) - 1;
                        }
                        west = v > SizeLimit ? SizeLimit : v;
                        // An ordinary nonzero symbol needs just its sign.
                        if (pooled == 0)
                        {
                            Need(rawAt < rawEnd);
                            pool = data[rawAt++];
                            pooled = 8;
                        }
                        int below = (int)(pool & 1);
                        pool >>= 1;
                        pooled--;
                        if (v > 126) { room.FarAt.Add(i << 22 | row + x); room.Far.Add(v); v = 127; }
                        into[row + x] = (byte)(v << 1 | below);
                    }
                    northwest = north;
                    north = northeast;
                }
            }
            state = x32;
            at = read;
        }

        // One row of differences as they were before they were coded.
        void Open(int i, byte[] band, int wide, int y, short[] into, int to)
        {
            int row = y * wide, scale = step[i], noise = fill[i], grain = y * 709 + i * 977;
            // A dropped band is entirely grain, sometimes quiet too.
            if (scale == 0)
            {
                if (noise == 0) Array.Clear(into, to, wide);
                else for (int x = 0; x < wide; x++) into[to + x] = (short)(noise * Grain[(grain + x) & 4095] >> 6);
                return;
            }
            for (int x = 0; x < wide; x++)
            {
                int v = band[row + x];
                if (v == 0)
                {
                    into[to + x] = noise == 0 ? (short)0 : (short)(noise * Grain[(grain + x) & 4095] >> 6);
                    continue;
                }
                int size = v >> 1;
                if (size == 127) size = room.Far[room.FarAt.BinarySearch(i << 22 | row + x)];
                // Sign extends to zero or all ones. Negate without branching
                // on which way the surface tilts from one texel to the next.
                int value = size * scale >> 2, sign = -(v & 1);
                into[to + x] = (short)((value ^ sign) - sign);
            }
        }

        // Inverse of the 2/6 split, first down the columns, then along the rows.
        void Join(int p, short[] mean, byte[][] bands, int wide, int from, int to, short[] result, int start)
        {
            short[] over = room.Over[p], under = room.Under, cross = room.Cross;
            short[] top0 = room.Top0, top1 = room.Top1, side0 = room.Side0, side1 = room.Side1;
            int mask = wide - 1, full = 2 * wide, i = 3 * p;
            // Three rows of the first band are open at a time, and stay so from
            // one strip to the next.
            if (from == 0)
            {
                Open(i, bands[i], wide, mask, over, 2 * wide);
                Open(i, bands[i], wide, 0, over, 0);
            }
            for (int y = from; y < to; y++)
            {
                int row = y * wide, before = ((y - 1) & mask) * wide, after = ((y + 1) & mask) * wide;
                int here = y % 3 * wide, last = (y + 2) % 3 * wide, coming = (y + 1) % 3 * wide;
                Open(i, bands[i], wide, (y + 1) & mask, over, coming);
                Open(i + 1, bands[i + 1], wide, y, under, 0);
                Open(i + 2, bands[i + 2], wide, y, cross, 0);
                for (int x = 0; x < wide; x++)
                {
                    int d = under[x] + ((mean[before + x] - mean[after + x] + 2) >> 2);
                    int a = mean[row + x] + ((d + 1) >> 1);
                    top0[x] = (short)a; top1[x] = (short)(a - d);
                    d = cross[x] + ((over[last + x] - over[coming + x] + 2) >> 2);
                    a = over[here + x] + ((d + 1) >> 1);
                    side0[x] = (short)a; side1[x] = (short)(a - d);
                }
                Row(top0, side0, wide, result, start + 2 * (y - from) * full);
                Row(top1, side1, wide, result, start + (2 * (y - from) + 1) * full);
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
        void Show(short[][] planes, int first, int wide, int from, int to, int o, bool luma)
        {
            short[] p0 = planes[0], p1 = planes[1], p2 = planes[2], p3 = planes[3];
            var texels = room.Texels;
            int g0 = gain[0], g1 = gain[1], g2 = gain[2], g3 = gain[3];
            const int down = 12 + Fraction;
            int l0 = (lift[0] << 8) + (1 << (down - 1)), l1 = (lift[1] << 8) + (1 << (down - 1));
            int l2 = (lift[2] << 8) + (1 << (down - 1)), l3 = (lift[3] << 8) + (1 << (down - 1));
            for (int i = first, end = first + (to - from) * wide; i < end; i++, o += 4)
            {
                int a = p0[i], b = p1[i], c = p2[i];
                if (luma)
                {
                    // Lightness, orange-blue and green-purple differences.
                    int t = a - (c >> 1), green = c + t, blue = t - (b >> 1);
                    a = blue + b; b = green; c = blue;
                }
                texels[o] = Byte((a * g0 + l0) >> down);
                texels[o + 1] = Byte((b * g1 + l1) >> down);
                texels[o + 2] = Byte((c * g2 + l2) >> down);
                texels[o + 3] = Byte((p3[i] * g3 + l3) >> down);
            }
        }
    }
}
