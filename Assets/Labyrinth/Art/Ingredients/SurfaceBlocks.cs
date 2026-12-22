using System;

namespace Labyrinth.Art
{
    // Fits 4 x 4 texels of four byte channels into one 16-byte BC7 block.
    // Follows the block layout in the Khronos Data Format Specification 1.3,
    // section 20 (BPTC). Only the three modes that suit four busy channels are
    // written: 6 holds all four on one line of sixteen steps, 5 and 4 give one
    // channel its own steps. Plain integer and float arithmetic, no tables to
    // load, so the same packer serves the workshop and a joining browser.
    public sealed class SurfaceBlocks
    {
        static readonly int[] Four = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };
        static readonly int[] Three = { 0, 9, 18, 27, 37, 46, 55, 64 };
        static readonly int[] Two = { 0, 21, 43, 64 };

        readonly float[] weight = new float[4];
        readonly bool thorough;
        // Scratch for one candidate and the best so far. One packer per thread.
        readonly int[] low = new int[4], high = new int[4], lowBest = new int[4], highBest = new int[4];
        readonly byte[] steps = new byte[16], stepsBest = new byte[16], lone = new byte[16], loneBest = new byte[16];
        readonly float[] mean = new float[4], axis = new float[4], line = new float[4];
        readonly float[] first = new float[4], last = new float[4];
        readonly float[] texel = new float[64];
        ulong bits0, bits1;
        int cursor;

        public SurfaceBlocks(float r, float g, float b, float a, bool thorough)
        {
            weight[0] = r; weight[1] = g; weight[2] = b; weight[3] = a;
            this.thorough = thorough;
        }

        void Put(int value, int count)
        {
            ulong v = (ulong)value;
            if (cursor < 64)
            {
                bits0 |= v << cursor;
                if (cursor + count > 64) bits1 |= v >> (64 - cursor);
            }
            else bits1 |= v << (cursor - 64);
            cursor += count;
        }

        // Principal line of the channels in the mask. Returns its end points.
        void Line(int mask)
        {
            Array.Clear(mean, 0, 4);
            for (int i = 0; i < 16; i++) for (int c = 0; c < 4; c++) mean[c] += texel[4 * i + c];
            for (int c = 0; c < 4; c++) mean[c] /= 16;
            float xx = 0, xy = 0, xz = 0, xw = 0, yy = 0, yz = 0, yw = 0, zz = 0, zw = 0, ww = 0;
            float wx = (mask & 1) != 0 ? weight[0] : 0, wy = (mask & 2) != 0 ? weight[1] : 0;
            float wz = (mask & 4) != 0 ? weight[2] : 0, wa = (mask & 8) != 0 ? weight[3] : 0;
            for (int i = 0; i < 16; i++)
            {
                float x = (texel[4 * i] - mean[0]) * wx, y = (texel[4 * i + 1] - mean[1]) * wy;
                float z = (texel[4 * i + 2] - mean[2]) * wz, w = (texel[4 * i + 3] - mean[3]) * wa;
                xx += x * x; xy += x * y; xz += x * z; xw += x * w; yy += y * y;
                yz += y * z; yw += y * w; zz += z * z; zw += z * w; ww += w * w;
            }
            // Start from the busiest row, so the iteration never starts across the line.
            float a = xx, b = xy, d = xz, e = xw, most = xx;
            if (yy > most) { most = yy; a = xy; b = yy; d = yz; e = yw; }
            if (zz > most) { most = zz; a = xz; b = yz; d = zz; e = zw; }
            if (ww > most) { most = ww; a = xw; b = yw; d = zw; e = ww; }
            int rounds = thorough ? 8 : 3;
            for (int k = 0; k < rounds; k++)
            {
                float p = a * xx + b * xy + d * xz + e * xw, q = a * xy + b * yy + d * yz + e * yw;
                float r = a * xz + b * yz + d * zz + e * zw, s = a * xw + b * yw + d * zw + e * ww;
                float peak = Math.Max(Math.Max(Math.Abs(p), Math.Abs(q)), Math.Max(Math.Abs(r), Math.Abs(s)));
                if (peak < 1e-6f) break;
                peak = 1 / peak;
                a = p * peak; b = q * peak; d = r * peak; e = s * peak;
            }
            float length = a * a + b * b + d * d + e * e;
            length = length > 1e-12f ? 1 / (float)Math.Sqrt(length) : 0;
            axis[0] = a * length; axis[1] = b * length; axis[2] = d * length; axis[3] = e * length;
            float least = 0, greatest = 0;
            for (int i = 0; i < 16; i++)
            {
                float t = (texel[4 * i] - mean[0]) * wx * axis[0] + (texel[4 * i + 1] - mean[1]) * wy * axis[1] +
                          (texel[4 * i + 2] - mean[2]) * wz * axis[2] + (texel[4 * i + 3] - mean[3]) * wa * axis[3];
                if (t < least) least = t;
                if (t > greatest) greatest = t;
            }
            for (int c = 0; c < 4; c++)
            {
                float w = (mask >> c & 1) != 0 && weight[c] > 0 ? axis[c] / weight[c] : 0;
                first[c] = mean[c] + least * w;
                last[c] = mean[c] + greatest * w;
            }
        }

        static int Clamp(float value, int top) => value <= 0 ? 0 : value >= top ? top : (int)(value + .5f);

        // Seven bits and one shared low bit for each end.
        int EndSix(float[] from, int[] to)
        {
            int best = 0;
            float bestError = float.MaxValue;
            for (int p = 0; p < 2; p++)
            {
                float error = 0;
                for (int c = 0; c < 4; c++)
                {
                    int v = Clamp((from[c] - p) * .5f, 127);
                    float d = (v * 2 + p - from[c]) * weight[c];
                    error += d * d;
                }
                if (error >= bestError) continue;
                bestError = error; best = p;
            }
            for (int c = 0; c < 4; c++) to[c] = Clamp((from[c] - best) * .5f, 127) * 2 + best;
            return best;
        }

        // Step of every texel along the coded line, and the weighted error.
        float Steps(int mask, int top, int[] table, byte[] into)
        {
            float length = 0;
            for (int c = 0; c < 4; c++)
            {
                line[c] = (mask >> c & 1) != 0 ? (high[c] - low[c]) * weight[c] * weight[c] : 0;
                length += line[c] * (high[c] - low[c]);
            }
            float scale = length > 0 ? top / length : 0, error = 0;
            for (int i = 0; i < 16; i++)
            {
                float t = 0;
                for (int c = 0; c < 4; c++) t += (texel[4 * i + c] - low[c]) * line[c];
                int step = Clamp(t * scale, top);
                into[i] = (byte)step;
                int w = table[step];
                for (int c = 0; c < 4; c++)
                {
                    if ((mask >> c & 1) == 0) continue;
                    int v = ((64 - w) * low[c] + w * high[c] + 32) >> 6;
                    float d = (v - texel[4 * i + c]) * weight[c];
                    error += d * d;
                }
            }
            return error;
        }

        // Least squares ends for the chosen steps.
        bool Refit(int mask, int[] table, byte[] from)
        {
            float aa = 0, ab = 0, bb = 0;
            for (int i = 0; i < 16; i++)
            {
                float w = table[from[i]] / 64f, u = 1 - w;
                aa += u * u; ab += u * w; bb += w * w;
            }
            float det = aa * bb - ab * ab;
            if (Math.Abs(det) < 1e-4f) return false;
            det = 1 / det;
            for (int c = 0; c < 4; c++)
            {
                if ((mask >> c & 1) == 0) continue;
                float p = 0, q = 0;
                for (int i = 0; i < 16; i++)
                {
                    float w = table[from[i]] / 64f;
                    p += (1 - w) * texel[4 * i + c];
                    q += w * texel[4 * i + c];
                }
                first[c] = (p * bb - q * ab) * det;
                last[c] = (q * aa - p * ab) * det;
            }
            return true;
        }

        int Expand(int value, int bits)
        {
            value <<= 8 - bits;
            return value | value >> bits;
        }

        // One channel on its own, for modes 4 and 5.
        float Single(int c, int bits, int top, int[] table, byte[] into, out int from, out int to)
        {
            float least = 255, greatest = 0;
            for (int i = 0; i < 16; i++)
            {
                float v = texel[4 * i + c];
                if (v < least) least = v;
                if (v > greatest) greatest = v;
            }
            // Pull the ends in a little. The extremes are single texels.
            float inset = (greatest - least) * (top == 3 ? .06f : .03f);
            int limit = (1 << bits) - 1;
            from = Clamp((least + inset) * limit / 255, limit);
            to = Clamp((greatest - inset) * limit / 255, limit);
            int a = Expand(from, bits), b = Expand(to, bits);
            float scale = b != a ? top / (float)(b - a) : 0, error = 0;
            for (int i = 0; i < 16; i++)
            {
                float v = texel[4 * i + c];
                int step = Clamp((v - a) * scale, top);
                into[i] = (byte)step;
                int w = table[step];
                float d = (((64 - w) * a + w * b + 32) >> 6) - v;
                error += d * d;
            }
            return error * weight[c] * weight[c];
        }

        // rgba holds 64 bytes from at, sixteen bytes are written to block.
        public float Pack(byte[] rgba, int[] rows, byte[] block, int to)
        {
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 16; x++) texel[16 * y + x] = rgba[rows[y] + x];

            Line(15);
            int p0 = EndSix(first, low), p1 = EndSix(last, high);
            float best = Steps(15, 15, Four, steps);
            int bestP0 = p0, bestP1 = p1, mode = 6, turn = 0, single0 = 0, single1 = 0;
            Keep(steps, stepsBest);
            for (int k = 0; k < (thorough ? 3 : 1); k++)
            {
                if (!Refit(15, Four, steps)) break;
                p0 = EndSix(first, low); p1 = EndSix(last, high);
                float error = Steps(15, 15, Four, steps);
                if (error >= best) break;
                best = error; bestP0 = p0; bestP1 = p1;
                Keep(steps, stepsBest);
            }
            // Leave a block that already sits on one line alone.
            if (best > (thorough ? 24 : 160))
            {
                // The loneliest channel is the one the common line explains worst.
                for (int c = thorough ? 0 : Loneliest(); c < 4; c++)
                {
                    int mask = 15 & ~(1 << c);
                    float own = Single(c, 8, 3, Two, lone, out int s0, out int s1);
                    if (own < best)
                    {
                        Line(mask);
                        for (int k = 0; k < (thorough ? 3 : 2); k++)
                        {
                            for (int j = 0; j < 4; j++)
                            {
                                low[j] = Expand(Clamp(first[j] * 127 / 255, 127), 7);
                                high[j] = Expand(Clamp(last[j] * 127 / 255, 127), 7);
                            }
                            float error = own + Steps(mask, 3, Two, steps);
                            if (error < best)
                            {
                                best = error; mode = 5; turn = c; single0 = s0; single1 = s1;
                                Keep(steps, stepsBest);
                                Array.Copy(lone, loneBest, 16);
                            }
                            if (!Refit(mask, Two, steps)) break;
                        }
                    }
                    if (thorough)
                    {
                        // Mode 4 trades colour depth for eight steps on one side.
                        for (int swap = 0; swap < 2; swap++)
                        {
                            own = Single(c, 6, swap == 0 ? 7 : 3, swap == 0 ? Three : Two, lone, out s0, out s1);
                            if (own >= best) continue;
                            Line(mask);
                            for (int k = 0; k < 3; k++)
                            {
                                for (int j = 0; j < 4; j++)
                                {
                                    low[j] = Expand(Clamp(first[j] * 31 / 255, 31), 5);
                                    high[j] = Expand(Clamp(last[j] * 31 / 255, 31), 5);
                                }
                                int[] table = swap == 0 ? Two : Three;
                                float error = own + Steps(mask, swap == 0 ? 3 : 7, table, steps);
                                if (error < best)
                                {
                                    best = error; mode = swap == 0 ? 4 : 3; turn = c; single0 = s0; single1 = s1;
                                    Keep(steps, stepsBest);
                                    Array.Copy(lone, loneBest, 16);
                                }
                                if (!Refit(mask, table, steps)) break;
                            }
                        }
                    }
                    if (!thorough) break;
                }
            }
            bits0 = bits1 = 0; cursor = 0;
            if (mode == 6) WriteSix(bestP0, bestP1);
            else WriteTurned(mode, turn, single0, single1);
            for (int i = 0; i < 8; i++)
            {
                block[to + i] = (byte)(bits0 >> (8 * i));
                block[to + 8 + i] = (byte)(bits1 >> (8 * i));
            }
            return best;
        }

        void Keep(byte[] from, byte[] into)
        {
            Array.Copy(from, into, 16);
            Array.Copy(low, lowBest, 4);
            Array.Copy(high, highBest, 4);
        }

        int Loneliest()
        {
            int worst = 0;
            float most = -1;
            for (int c = 0; c < 4; c++)
            {
                float spread = 0;
                for (int i = 0; i < 16; i++)
                {
                    int w = Four[stepsBest[i]];
                    float d = ((((64 - w) * lowBest[c] + w * highBest[c] + 32) >> 6) - texel[4 * i + c]) * weight[c];
                    spread += d * d;
                }
                if (spread <= most) continue;
                most = spread; worst = c;
            }
            return worst;
        }

        void WriteSix(int p0, int p1)
        {
            // The first texel's top bit is implied. Exchange the ends if it is set.
            bool flip = stepsBest[0] > 7;
            Put(1 << 6, 7);
            for (int c = 0; c < 4; c++)
            {
                Put((flip ? highBest[c] : lowBest[c]) >> 1, 7);
                Put((flip ? lowBest[c] : highBest[c]) >> 1, 7);
            }
            Put(flip ? p1 : p0, 1);
            Put(flip ? p0 : p1, 1);
            for (int i = 0; i < 16; i++) Put(flip ? 15 - stepsBest[i] : stepsBest[i], i == 0 ? 3 : 4);
        }

        void WriteTurned(int mode, int turn, int single0, int single1)
        {
            // Rotation 1 to 3 swaps alpha with red, green or blue after decoding.
            int rotation = turn == 3 ? 0 : turn + 1;
            bool wide = mode == 5;
            int bits = wide ? 7 : 5;
            // mode 4: colour in two bits, the lone channel in three. 3 stands
            // for the same mode with the two index sets exchanged.
            int colourTop = mode == 3 ? 7 : 3, loneTop = mode == 4 ? 7 : 3;
            Put(wide ? 1 << 5 : 1 << 4, wide ? 6 : 5);
            Put(rotation, 2);
            if (!wide) Put(mode == 3 ? 1 : 0, 1);
            bool flip = stepsBest[0] > colourTop / 2, flipLone = loneBest[0] > loneTop / 2;
            for (int c = 0; c < 3; c++)
            {
                // The slot freed by the lone channel carries alpha.
                int from = c == turn ? 3 : c;
                Put((flip ? highBest[from] : lowBest[from]) >> (8 - bits), bits);
                Put((flip ? lowBest[from] : highBest[from]) >> (8 - bits), bits);
            }
            int width = wide ? 8 : 6;
            Put(flipLone ? single1 : single0, width);
            Put(flipLone ? single0 : single1, width);
            byte[] narrow = mode == 3 ? loneBest : stepsBest, broad = mode == 3 ? stepsBest : loneBest;
            bool flipNarrow = mode == 3 ? flipLone : flip, flipBroad = mode == 3 ? flip : flipLone;
            for (int i = 0; i < 16; i++) Put(flipNarrow ? 3 - narrow[i] : narrow[i], i == 0 ? 1 : 2);
            int top = wide ? 3 : 7, count = wide ? 2 : 3;
            for (int i = 0; i < 16; i++) Put(flipBroad ? top - broad[i] : broad[i], i == 0 ? count - 1 : count);
        }
    }
}
