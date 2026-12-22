using System.IO;

namespace Labyrinth.Art
{
    // Reads numbers from an adaptive binary range coder with the arithmetic of
    // LZMA (Pavlov, public domain). A number is its length in bits and then its
    // digits. Each kind learns its own lengths and first two digits. Integers
    // only, so every host reads the same.
    internal sealed class ScanCoder
    {
        internal const int Kinds = 14, Lengths = 32, Digits = 4, Stride = Lengths + 17 * Digits, Half = 1024, Rate = 5;
        readonly byte[] data;
        readonly int end;
        readonly ushort[] odds = new ushort[Kinds * Stride];
        uint range = uint.MaxValue, code;
        int at;

        internal ScanCoder(byte[] data, int start, int end)
        {
            this.data = data; this.end = end; at = start;
            for (int i = 0; i < odds.Length; i++) odds[i] = Half;
            for (int i = 0; i < 5; i++) code = code << 8 | Next();
        }

        internal bool Finished => at == end;

        byte Next()
        {
            if (at >= end) throw new InvalidDataException("Invalid or damaged scan pack.");
            return data[at++];
        }

        int Bit(int slot)
        {
            uint odd = odds[slot], bound = (range >> 11) * odd;
            int bit;
            if (code < bound) { range = bound; odds[slot] = (ushort)(odd + (2048 - odd >> Rate)); bit = 0; }
            else { range -= bound; code -= bound; odds[slot] = (ushort)(odd - (odd >> Rate)); bit = 1; }
            if (range < 1 << 24) { range <<= 8; code = code << 8 | Next(); }
            return bit;
        }

        int Plain()
        {
            range >>= 1;
            int bit = 0;
            if (code >= range) { code -= range; bit = 1; }
            if (range < 1 << 24) { range <<= 8; code = code << 8 | Next(); }
            return bit;
        }

        internal int Number(int kind)
        {
            int first = kind * Stride, length = 1;
            while (length < Lengths) length = length << 1 | Bit(first + length);
            length -= Lengths;
            if (length < 2) return length;
            if (length > 16) throw new InvalidDataException("Invalid or damaged scan pack.");
            int value = 1, seen = 1;
            for (int left = length - 1; left > 0; left--)
            {
                int bit = seen < Digits ? Bit(first + Lengths + length * Digits + seen) : Plain();
                if (seen < Digits) seen = seen << 1 | bit;
                value = value << 1 | bit;
            }
            return value;
        }

        internal int Signed(int kind)
        {
            int v = Number(kind);
            return v >> 1 ^ -(v & 1);
        }
    }
}
