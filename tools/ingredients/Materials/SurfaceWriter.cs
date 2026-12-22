using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Art;

namespace Labyrinth.Materials
{
    // How finely one channel is kept. Step is in byte codes at the finest
    // level. Chroma and cavity can leave the finest level out.
    internal struct SurfaceGrade
    {
        public float Step, Finest;
        public bool Skip;
        public float Grain;
        public float Fall;
        public SurfaceGrade(float step, float finest = 1.5f, bool skip = false, float grain = .7f, float fall = 1.4f)
        {
            Step = step; Finest = finest; Skip = skip; Grain = grain; Fall = fall;
        }
    }

    // The other half of SurfaceStream. Runs in the workshop only.
    internal static class SurfaceWriter
    {
        const int Contexts = SurfaceStream.Contexts, Symbols = SurfaceStream.Symbols, Bits = SurfaceStream.TableBits;

        sealed class Raw
        {
            readonly List<byte> bytes = new List<byte>();
            ulong pool; int pooled;
            public void Put(int value, int count)
            {
                pool |= (ulong)value << pooled;
                pooled += count;
                while (pooled >= 8) { bytes.Add((byte)pool); pool >>= 8; pooled -= 8; }
            }
            public byte[] Close()
            {
                if (pooled > 0) { bytes.Add((byte)pool); pool = 0; pooled = 0; }
                return bytes.ToArray();
            }
        }

        static void Split(int[] from, int size, int[] mean, int[][] bands)
        {
            int half = size / 2, mask = half - 1;
            var lows = new int[size * half]; var highs = new int[size * half];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < half; x++) lows[y * half + x] = (from[y * size + 2 * x] + from[y * size + 2 * x + 1]) >> 1;
                for (int x = 0; x < half; x++)
                    highs[y * half + x] = from[y * size + 2 * x] - from[y * size + 2 * x + 1] -
                        ((lows[y * half + ((x - 1) & mask)] - lows[y * half + ((x + 1) & mask)] + 2) >> 2);
            }
            void Columns(int[] source, int[] low, int[] high)
            {
                for (int y = 0; y < half; y++)
                    for (int x = 0; x < half; x++) low[y * half + x] = (source[2 * y * half + x] + source[(2 * y + 1) * half + x]) >> 1;
                for (int y = 0; y < half; y++)
                    for (int x = 0; x < half; x++)
                        high[y * half + x] = source[2 * y * half + x] - source[(2 * y + 1) * half + x] -
                            ((low[((y - 1) & mask) * half + x] - low[((y + 1) & mask) * half + x] + 2) >> 2);
            }
            Columns(lows, mean, bands[1]);
            Columns(highs, bands[0], bands[2]);
        }

        // levels[k] holds the wanted bytes of mip k. Only level 0 is coded, the
        // others fix the correction of each level.
        internal static byte[] Write(byte[][] levels, int size, bool luma, SurfaceGrade[] grades, float scale, byte[][] cover = null)
        {
            int depth = 1;
            while (1 << (depth - 1) < size) depth++;
            var finest = levels[0];
            int n = size * size;
            var planes = new int[4][];
            for (int p = 0; p < 4; p++) planes[p] = new int[n];
            for (int i = 0; i < n; i++)
            {
                int r = finest[4 * i] << SurfaceStream.Fraction, g = finest[4 * i + 1] << SurfaceStream.Fraction;
                int b = finest[4 * i + 2] << SurfaceStream.Fraction;
                if (luma)
                {
                    int orange = r - b, t = b + (orange >> 1), green = g - t;
                    planes[0][i] = t + (green >> 1); planes[1][i] = orange; planes[2][i] = green;
                }
                else { planes[0][i] = r; planes[1][i] = g; planes[2][i] = b; }
                planes[3][i] = finest[4 * i + 3] << SurfaceStream.Fraction;
            }

            // Split all the way to one texel. coded[level][3 * p + b]
            var coded = new int[depth][][];
            var steps = new int[depth][]; var fills = new int[depth][];
            var roots = new int[4];
            for (int level = 1; level < depth; level++)
            {
                coded[level] = new int[12][]; steps[level] = new int[12]; fills[level] = new int[12];
            }
            for (int p = 0; p < 4; p++)
            {
                var from = planes[p];
                for (int level = 1; level < depth; level++)
                {
                    int wide = size >> level;
                    var mean = new int[wide * wide];
                    var bands = new[] { new int[wide * wide], new int[wide * wide], new int[wide * wide] };
                    Split(from, 2 * wide, mean, bands);
                    for (int b = 0; b < 3; b++)
                    {
                        // Equal error in the finest picture asks for half the
                        // step each level down, equal error in each mip for the
                        // same step. Keep between. Diagonals carry half as much.
                        float step = grades[p].Step * scale * (b == 2 ? 2 : 1) / MathF.Pow(grades[p].Fall, level - 1);
                        if (level == 1) step *= grades[p].Finest;
                        bool gone = level == 1 && grades[p].Skip;
                        int quarter = Math.Clamp((int)(step * (4 << SurfaceStream.Fraction) + .5f), 4, 65535);
                        Quantize(bands[b], quarter, gone, level <= 2 ? grades[p].Grain : 0, out steps[level][3 * p + b], out fills[level][3 * p + b]);
                        coded[level][3 * p + b] = bands[b];
                    }
                    from = mean;
                }
                roots[p] = from[0];
            }

            // One set of tables serves the whole picture.
            var counts = new long[Contexts][];
            for (int c = 0; c < Contexts; c++) counts[c] = new long[Symbols];
            for (int level = depth - 1; level >= 1; level--)
                Visit(coded, steps, level, size >> level, (c, s) => counts[c][s]++, null);
            var shares = new int[Contexts][];
            for (int c = 0; c < Contexts; c++) shares[c] = Shares(counts[c]);

            using var buffer = new MemoryStream();
            using var output = new BinaryWriter(buffer);
            output.Write((byte)depth);
            output.Write((byte)(luma ? 1 : 0));
            for (int c = 0; c < Contexts; c++)
            {
                int used = 0;
                for (int s = 0; s < Symbols; s++) if (shares[c][s] > 0) used |= 1 << s;
                output.Write((ushort)used);
                foreach (int share in shares[c]) if (share > 0) output.Write((ushort)share);
            }
            foreach (int root in roots) output.Write((short)root);
            long corrections = buffer.Position;
            var places = new long[depth];
            for (int level = depth - 1; level >= 0; level--)
            {
                places[level] = buffer.Position;
                for (int c = 0; c < 4; c++) { output.Write((ushort)4096); output.Write((short)0); }
                if (level == 0) break;
                var symbols = new List<(int c, int s)>();
                var raw = new Raw();
                Visit(coded, steps, level, size >> level, (c, s) => symbols.Add((c, s)), raw);
                var code = Entropy(symbols, shares);
                var bits = raw.Close();
                lock (LevelBytes)
                {
                    if (level == depth - 1) LevelBytes.Clear();
                    LevelBytes.Insert(0, code.Length + bits.Length);
                }
                output.Write(code.Length); output.Write(bits.Length);
                for (int i = 0; i < 12; i++) { output.Write((ushort)steps[level][i]); output.Write((ushort)fills[level][i]); }
                output.Write(code); output.Write(bits);
            }
            var stream = buffer.ToArray();
            Correct(stream, places, levels, cover);
            return stream;
        }

        // Study only: bytes of the last picture by level, finest first.
        internal static readonly List<int> LevelBytes = new List<int>();

        internal static long Round = 38;

        static void Quantize(int[] values, int quarter, bool gone, float grain, out int step, out int fill)
        {
            step = quarter;
            double lost = 0; long zeros = 0; bool any = false;
            for (int i = 0; i < values.Length; i++)
            {
                int v = values[i], size = Math.Abs(v);
                int q = gone ? 0 : (int)((size * 4L + quarter * Round / 100) / quarter);
                if (q > 30000) q = 30000;
                if (q == 0) { lost += (double)v * v; zeros++; } else any = true;
                values[i] = v < 0 ? -q : q;
            }
            if (!any) step = 0;
            // Give flat patches back the fine grain they lost, a little weaker.
            double rms = zeros > 0 ? Math.Sqrt(lost / zeros) : 0;
            fill = Math.Clamp((int)(rms * grain + .5), 0, 4095);
        }

        static void Visit(int[][][] coded, int[][] steps, int level, int wide, Action<int, int> symbol, Raw raw)
        {
            for (int i = 0; i < 12; i++)
            {
                if (steps[level][i] == 0) continue;
                var values = coded[level][i];
                var above = wide > 1 ? coded[level + 1][i] : null;
                var beside = i >= 3 ? coded[level][i % 3] : null;
                int Size(int x, int y) => Math.Min(40, Math.Abs(values[y * wide + x]));
                for (int y = 0; y < wide; y++)
                    for (int x = 0; x < wide; x++)
                    {
                        int sum = 0;
                        if (x > 0) sum += 2 * Size(x - 1, y);
                        if (y > 0)
                        {
                            sum += 2 * Size(x, y - 1);
                            if (x > 0) sum += Size(x - 1, y - 1);
                            if (x + 1 < wide) sum += Size(x + 1, y - 1);
                        }
                        if (above != null) sum += 2 * Math.Min(40, Math.Abs(above[(y >> 1) * (wide >> 1) + (x >> 1)]));
                        if (beside != null) sum += Math.Min(40, Math.Abs(beside[y * wide + x]));
                        int v = values[y * wide + x], size = Math.Abs(v);
                        symbol(SurfaceStream.Context(sum), Math.Min(15, size));
                        if (raw == null || size == 0) continue;
                        if (size >= 15)
                        {
                            int rest = size - 15, width = 0;
                            while (rest >= (2 << width) - 1) width++;
                            raw.Put(width, 4);
                            raw.Put(rest - ((1 << width) - 1), width);
                        }
                        raw.Put(v < 0 ? 1 : 0, 1);
                    }
            }
        }

        static int[] Shares(long[] counts)
        {
            const int whole = 1 << Bits;
            long total = 0;
            foreach (long c in counts) total += c;
            var shares = new int[Symbols];
            if (total == 0) { shares[0] = whole; return shares; }
            int sum = 0, most = 0;
            for (int s = 0; s < Symbols; s++)
            {
                if (counts[s] == 0) continue;
                shares[s] = Math.Max(1, (int)(counts[s] * whole / total));
                sum += shares[s];
                if (shares[s] > shares[most]) most = s;
            }
            shares[most] += whole - sum;
            return shares;
        }

        static byte[] Entropy(List<(int c, int s)> symbols, int[][] shares)
        {
            var starts = new int[Contexts][];
            for (int c = 0; c < Contexts; c++)
            {
                starts[c] = new int[Symbols];
                for (int s = 1; s < Symbols; s++) starts[c][s] = starts[c][s - 1] + shares[c][s - 1];
            }
            var words = new List<ushort>();
            uint x = 1u << 16;
            for (int i = symbols.Count - 1; i >= 0; i--)
            {
                var (c, s) = symbols[i];
                uint share = (uint)shares[c][s];
                if (x >= (ulong)share << (32 - Bits)) { words.Add((ushort)x); x >>= 16; }
                x = (x / share << Bits) + x % share + (uint)starts[c][s];
            }
            words.Add((ushort)(x >> 16)); words.Add((ushort)x);
            var bytes = new byte[2 * words.Count];
            for (int i = 0; i < words.Count; i++)
            {
                ushort w = words[words.Count - 1 - i];
                bytes[2 * i] = (byte)w; bytes[2 * i + 1] = (byte)(w >> 8);
            }
            return bytes;
        }

        static double Hide(byte[] texels, byte[] want, int count)
        {
            var values = new byte[count];
            int hidden = 0;
            for (int i = 0; i < count; i++) { values[i] = texels[4 * i + 3]; if (want[4 * i + 3] >= 128) hidden++; }
            Array.Sort(values);
            if (hidden == 0) return 1;
            return Math.Clamp(127.6 / Math.Max(1, (int)values[count - hidden]), .8, 12);
        }

        // Fit gain and lift per channel and level against the wanted mips. The
        // empty part of a cutout does not count, and its coverage has to hide
        // the wanted share of the level.
        static void Correct(byte[] stream, long[] places, byte[][] levels, byte[][] cover)
        {
            var reader = new SurfaceStream(stream, 0);
            foreach (bool ready in reader.Decode())
            {
                if (!ready) continue;
                int level = reader.Level, count = levels[level].Length / 4;
                var want = levels[level];
                for (int c = 0; c < 4; c++)
                {
                    double sx = 0, sy = 0, sxx = 0, sxy = 0, sum = 1e-6;
                    for (int i = 0; i < count; i++)
                    {
                        double x = reader.Texels[4 * i + c], y = want[4 * i + c], w = cover == null ? 1 : cover[level][4 * i + 3] / 255.0;
                        sx += w * x; sy += w * y; sxx += w * x * x; sxy += w * x * y; sum += w;
                    }
                    double spread = sxx - sx * sx / sum, gain = spread > sum * .5 ? (sxy - sx * sy / sum) / spread : 1;
                    // Quantizing lowers contrast. Never lower it any further.
                    gain = Math.Clamp(gain, .98, 2);
                    double lift = (sy - gain * sx) / sum;
                    if (c == 3 && cover == levels) { gain = Hide(reader.Texels, want, count); lift = 0; }
                    int g = (int)Math.Round(gain * 4096), l = (int)Math.Clamp(Math.Round(lift * 128), short.MinValue, short.MaxValue);
                    long at = places[level] + 4 * c;
                    stream[at] = (byte)g; stream[at + 1] = (byte)(g >> 8);
                    stream[at + 2] = (byte)l; stream[at + 3] = (byte)(l >> 8);
                }
            }
        }
    }
}
