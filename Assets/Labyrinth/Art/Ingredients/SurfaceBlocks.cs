using System;
using System.Buffers.Binary;

namespace Labyrinth.Art
{
    // Fits 4 x 4 texels of four byte channels into one 16-byte BC7 block.
    // Follows the block layout in the Khronos Data Format Specification 1.3,
    // section 20 (BPTC). Only the modes that suit four busy channels are
    // written: 6 holds all four on one line of sixteen steps, 5 and 4 give one
    // channel its own steps. The choice comes from the ten covariances of the
    // block. The browser packs millions of these on one thread before play.
    public sealed class SurfaceBlocks
    {
        readonly float wx, wy, wz, ww;
        // Convert the bytes once for the two projections in Steps.
        readonly float[] texel = new float[64];
        readonly float[] cov = new float[16], axis = new float[4], best = new float[4];
        readonly float[] weight = new float[4], mean = new float[4];
        readonly int[] low = new int[4], high = new int[4];
        ulong bits0, bits1;

        public SurfaceBlocks(float r, float g, float b, float a)
        {
            weight[0] = wx = r; weight[1] = wy = g; weight[2] = wz = b; weight[3] = ww = a;
        }

        void TakeAxis()
        {
            best[0] = axis[0]; best[1] = axis[1]; best[2] = axis[2]; best[3] = axis[3];
        }

        // Principal line of the weighted covariance without channel skip.
        // Returns the energy along it.
        float Along(int skip)
        {
            int top = -1;
            float most = -1;
            for (int c = 0; c < 4; c++)
                if (c != skip && cov[5 * c] > most) { most = cov[5 * c]; top = c; }
            if (most <= 0) { axis[0] = axis[1] = axis[2] = axis[3] = 0; axis[top] = 1; return 0; }
            float a = cov[4 * top], b = cov[4 * top + 1], c2 = cov[4 * top + 2], d = cov[4 * top + 3];
            if (skip == 0) a = 0; else if (skip == 1) b = 0; else if (skip == 2) c2 = 0; else if (skip == 3) d = 0;
            float value = most;
            for (int k = 0; k < 2; k++)
            {
                float p = a * cov[0] + b * cov[1] + c2 * cov[2] + d * cov[3];
                float q = a * cov[4] + b * cov[5] + c2 * cov[6] + d * cov[7];
                float r = a * cov[8] + b * cov[9] + c2 * cov[10] + d * cov[11];
                float s = a * cov[12] + b * cov[13] + c2 * cov[14] + d * cov[15];
                if (skip == 0) p = 0; else if (skip == 1) q = 0; else if (skip == 2) r = 0; else if (skip == 3) s = 0;
                float norm = a * a + b * b + c2 * c2 + d * d;
                value = (a * p + b * q + c2 * r + d * s) / norm;
                float scale = 1 / (value + 1e-9f);
                a = p * scale; b = q * scale; c2 = r * scale; d = s * scale;
            }
            axis[0] = a; axis[1] = b; axis[2] = c2; axis[3] = d;
            return value;
        }

        static int Clamp(float value, int top) => value <= 0 ? 0 : value >= top ? top : (int)(value + .5f);

        // rgba is read at the four row starts, sixteen bytes are written to block.
        public void Pack(byte[] rgba, int[] rows, byte[] block, int to)
        {
            var t = texel;
            int s0 = 0, s1 = 0, s2 = 0, s3 = 0;
            // Accumulate the integer products while all four channels
            // are in hand. Keep the exact order of the mode comparisons.
            int xx = 0, xy = 0, xz = 0, xw = 0, yy = 0, yz = 0, yw = 0, zz = 0, zw = 0, vv = 0;
            for (int y = 0, i = 0; y < 4; y++)
            {
                int p = rows[y];
                for (int x = 0; x < 4; x++, p += 4, i += 4)
                {
                    int r = rgba[p], g = rgba[p + 1], b = rgba[p + 2], a = rgba[p + 3];
                    t[i] = r; t[i + 1] = g; t[i + 2] = b; t[i + 3] = a;
                    s0 += r; s1 += g; s2 += b; s3 += a;
                    xx += r * r; xy += r * g; xz += r * b; xw += r * a; yy += g * g;
                    yz += g * b; yw += g * a; zz += b * b; zw += b * a; vv += a * a;
                }
            }
            const float n = 1 / 16f;
            var m = cov;
            m[0] = (xx - s0 * n * s0) * wx * wx; m[5] = (yy - s1 * n * s1) * wy * wy;
            m[10] = (zz - s2 * n * s2) * wz * wz; m[15] = (vv - s3 * n * s3) * ww * ww;
            m[1] = m[4] = (xy - s0 * n * s1) * wx * wy; m[2] = m[8] = (xz - s0 * n * s2) * wx * wz;
            m[3] = m[12] = (xw - s0 * n * s3) * wx * ww; m[6] = m[9] = (yz - s1 * n * s2) * wy * wz;
            m[7] = m[13] = (yw - s1 * n * s3) * wy * ww; m[11] = m[14] = (zw - s2 * n * s3) * wz * ww;
            mean[0] = s0 * n; mean[1] = s1 * n; mean[2] = s2 * n; mean[3] = s3 * n;
            float all = m[0] + m[5] + m[10] + m[15];

            float along = Along(-1);
            float least = all - along + along * Fine;
            int mode = 6, turn = -1;
            TakeAxis();
            if (least > Quiet)
            {
                for (int c = 0; c < 4; c++)
                {
                    float own = m[5 * c];
                    // Even a perfect line for the rest cannot win.
                    if ((all - own) * Coarse + own * Middle > least) continue;
                    along = Along(c);
                    float off = all - own - along;
                    float five = off + (along + own) * Coarse;
                    float four = off + along * Coarse + own * Middle + Shallow;
                    float swap = off + along * Middle + own * Coarse + Shallow;
                    float previous = least;
                    if (five < least) { least = five; mode = 5; }
                    if (four < least) { least = four; mode = 4; }
                    if (swap < least) { least = swap; mode = 3; }
                    if (least < previous) { turn = c; TakeAxis(); }
                }
            }
            if (mode == 6) Six(); else Turned(mode, turn);
            BinaryPrimitives.WriteUInt64LittleEndian(block.AsSpan(to), bits0);
            BinaryPrimitives.WriteUInt64LittleEndian(block.AsSpan(to + 8), bits1);
        }

        // Expected share of the energy left by 16, 8 and 4 steps, and the cost
        // of five-bit colour. Fitted on the material library.
        internal static float Fine = .008f, Middle = .034f, Coarse = .15f, Shallow = 30, Quiet = 24;

        // Ends of the line over the block, and the step of each texel in place.
        ulong Steps(int bits, out float from, out float to)
        {
            var t = texel;
            float a = best[0] * wx, b = best[1] * wy, c = best[2] * wz, d = best[3] * ww;
            float bias = a * mean[0] + b * mean[1] + c * mean[2] + d * mean[3];
            float least = 0, most = 0;
            for (int i = 0; i < 64; i += 4)
            {
                float v = a * t[i] + b * t[i + 1] + c * t[i + 2] + d * t[i + 3] - bias;
                if (v < least) least = v;
                if (v > most) most = v;
            }
            float inset = (most - least) * (bits == 2 ? .05f : bits == 3 ? .02f : .008f);
            least += inset; most -= inset;
            from = least; to = most;
            int top = (1 << bits) - 1;
            float scale = most > least ? top / (most - least) : 0;
            float shift = .5f - (bias + least) * scale;
            a *= scale; b *= scale; c *= scale; d *= scale;
            ulong steps = 0;
            for (int i = 0, at = 0; i < 64; i += 4, at += bits)
            {
                int step = (int)(a * t[i] + b * t[i + 1] + c * t[i + 2] + d * t[i + 3] + shift);
                if (step < 0) step = 0; else if (step > top) step = top;
                steps |= (ulong)step << at;
            }
            return steps;
        }

        // The first texel's top bit is implied.
        static ulong Trim(ulong steps, int bits) => steps & ((1ul << (bits - 1)) - 1) | steps >> bits << (bits - 1);

        void Six()
        {
            ulong steps = Steps(4, out float from, out float to);
            float norm = best[0] * best[0] + best[1] * best[1] + best[2] * best[2] + best[3] * best[3];
            norm = 1 / norm;
            int p0 = End(from * norm, low), p1 = End(to * norm, high);
            int[] a = low, b = high;
            if ((steps & 8) != 0)
            {
                steps = ~steps;
                a = high; b = low;
                int p = p0; p0 = p1; p1 = p;
            }
            // Mode 6 has 56 endpoint bits after its seven-bit tag.
            // The two shared low bits straddle the two output words.
            bits0 = 1ul << 6;
            for (int c = 0; c < 4; c++)
            {
                uint pair = (uint)(a[c] >> 1) | (uint)(b[c] >> 1) << 7;
                bits0 |= (ulong)pair << (7 + 14 * c);
            }
            bits0 |= (ulong)p0 << 63;
            bits1 = (uint)p1 | Trim(steps, 4) << 1;
        }

        // Seven bits and one low bit shared by the four channels of an end.
        int End(float at, int[] end)
        {
            float odd = 0, all = 0;
            for (int c = 0; c < 4; c++)
            {
                float w = weight[c];
                int v = w > 0 ? Clamp(mean[c] + at * best[c] / w, 255) : 0;
                end[c] = v;
                all += w;
                if ((v & 1) != 0) odd += w;
            }
            int p = 2 * odd > all ? 1 : 0;
            for (int c = 0; c < 4; c++)
                if ((end[c] & 1) != p) end[c] += end[c] >= mean[c] && end[c] > 0 || end[c] == 255 ? -1 : 1;
            return p;
        }

        void Turned(int mode, int turn)
        {
            var t = texel;
            bool wide = mode == 5;
            int colourBits = mode == 3 ? 3 : 2, loneBits = mode == 4 ? 3 : 2;
            ulong steps = Steps(colourBits, out float from, out float to);
            float norm = best[0] * best[0] + best[1] * best[1] + best[2] * best[2] + best[3] * best[3];
            from /= norm; to /= norm;
            bool flip = (steps & (colourBits == 3 ? 4u : 2u)) != 0;
            if (flip) { steps = ~steps & (colourBits == 3 ? 0xFFFF_FFFF_FFFFul : 0xFFFF_FFFFul); float s = from; from = to; to = s; }

            float least = 255, most = 0;
            for (int i = turn; i < 64; i += 4)
            {
                float v = t[i];
                if (v < least) least = v;
                if (v > most) most = v;
            }
            float inset = (most - least) * (loneBits == 2 ? .05f : .02f);
            int width = wide ? 8 : 6, limit = (1 << width) - 1, top = (1 << loneBits) - 1;
            int l0 = Clamp((least + inset) * limit / 255, limit), l1 = Clamp((most - inset) * limit / 255, limit);
            float e0 = l0 * 255f / limit, e1 = l1 * 255f / limit;
            float scale = l1 > l0 ? top / (e1 - e0) : 0, shift = .5f - e0 * scale;
            ulong lone = 0;
            for (int i = turn, at = 0; i < 64; i += 4, at += loneBits)
            {
                int step = (int)(t[i] * scale + shift);
                if (step < 0) step = 0; else if (step > top) step = top;
                lone |= (ulong)step << at;
            }
            if ((lone >> (loneBits - 1) & 1) != 0)
            {
                lone = ~lone & (loneBits == 3 ? 0xFFFF_FFFF_FFFFul : 0xFFFF_FFFFul);
                int s = l0; l0 = l1; l1 = s;
            }

            // Rotation 1 to 3 swaps alpha with red, green or blue after decoding.
            // Modes 4 and 5 both start their paired RGB endpoints at bit 8.
            uint tag = wide ? 1u << 5 : 1u << 4;
            if (mode == 3) tag |= 1u << 7; // Mode 4 with the index sets exchanged.
            bits0 = tag | (uint)((turn + 1) & 3) << (wide ? 6 : 5);
            int bits = wide ? 7 : 5, full = (1 << bits) - 1;
            for (int c = 0; c < 3; c++)
            {
                // The slot freed by the lone channel carries alpha.
                int k = c == turn ? 3 : c;
                float slope = weight[k] > 0 ? best[k] / weight[k] : 0;
                uint lo = (uint)Clamp((mean[k] + from * slope) * full / 255, full);
                uint hi = (uint)Clamp((mean[k] + to * slope) * full / 255, full);
                bits0 |= (ulong)(lo | hi << bits) << (8 + 2 * bits * c);
            }
            ulong narrow = Trim(mode == 3 ? lone : steps, 2);
            ulong broad = Trim(mode == 3 ? steps : lone, wide ? 2 : 3);
            if (wide)
            {
                // The eighth endpoint crosses bit 64, before two 31-bit index sets.
                bits0 |= (ulong)l0 << 50 | (ulong)l1 << 58;
                bits1 = (uint)l1 >> 6 | narrow << 2 | broad << 33;
            }
            else
            {
                // Two six-bit endpoints, then 31 and 47 bits of indices.
                bits0 |= (ulong)l0 << 38 | (ulong)l1 << 44 | narrow << 50;
                bits1 = narrow >> 14 | broad << 17;
            }
        }
    }
}
