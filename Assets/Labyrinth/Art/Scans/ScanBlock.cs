using System;
using System.IO;

namespace Labyrinth.Art
{
    // Opens the three BC7 block modes the workshop writes, after the Khronos
    // Data Format Specification 1.3, section 20.
    public static class ScanBlock
    {
        static readonly int[] Four = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };
        static readonly int[] Three = { 0, 9, 18, 27, 37, 46, 55, 64 };
        static readonly int[] Two = { 0, 21, 43, 64 };

        struct Bits
        {
            internal ulong Low, High;
            internal int Take(int count)
            {
                int value = (int)(Low & ((1UL << count) - 1));
                Low = Low >> count | High << (64 - count);
                High >>= count;
                return value;
            }
        }

        static int Expand(int v, int bits) { v <<= 8 - bits; return v | v >> bits; }
        static byte Mix(int a, int b, int w) => (byte)(((64 - w) * a + w * b + 32) >> 6);

        public static void Read(byte[] from, int at, byte[] rgba)
        {
            var bits = new Bits { Low = BitConverter.ToUInt64(from, at), High = BitConverter.ToUInt64(from, at + 8) };
            int mode = 0;
            while (bits.Take(1) == 0) if (++mode > 7) throw new InvalidDataException("Unused block mode.");
            Span<int> lo = stackalloc int[4], hi = stackalloc int[4], first = stackalloc int[16], second = stackalloc int[16];
            if (mode == 6)
            {
                for (int c = 0; c < 4; c++) { lo[c] = bits.Take(7) << 1; hi[c] = bits.Take(7) << 1; }
                int p = bits.Take(1), q = bits.Take(1);
                for (int c = 0; c < 4; c++) { lo[c] |= p; hi[c] |= q; }
                for (int i = 0; i < 16; i++)
                {
                    int w = Four[bits.Take(i == 0 ? 3 : 4)];
                    for (int c = 0; c < 4; c++) rgba[4 * i + c] = Mix(lo[c], hi[c], w);
                }
                return;
            }
            if (mode != 4 && mode != 5) throw new InvalidDataException("Unexpected block mode.");
            bool wide = mode == 5;
            int turn = bits.Take(2);
            bool swap = !wide && bits.Take(1) == 1;
            int colour = wide ? 7 : 5, own = wide ? 8 : 6, deep = wide ? 2 : 3;
            for (int c = 0; c < 3; c++) { lo[c] = Expand(bits.Take(colour), colour); hi[c] = Expand(bits.Take(colour), colour); }
            lo[3] = Expand(bits.Take(own), own); hi[3] = Expand(bits.Take(own), own);
            for (int i = 0; i < 16; i++) first[i] = bits.Take(i == 0 ? 1 : 2);
            for (int i = 0; i < 16; i++) second[i] = bits.Take(i == 0 ? deep - 1 : deep);
            for (int i = 0; i < 16; i++)
            {
                int a = Two[first[i]], b = wide ? Two[second[i]] : Three[second[i]];
                if (swap) (a, b) = (b, a);
                for (int c = 0; c < 3; c++) rgba[4 * i + c] = Mix(lo[c], hi[c], a);
                rgba[4 * i + 3] = Mix(lo[3], hi[3], b);
                if (turn == 0) continue;
                (rgba[4 * i + turn - 1], rgba[4 * i + 3]) = (rgba[4 * i + 3], rgba[4 * i + turn - 1]);
            }
        }
    }
}
