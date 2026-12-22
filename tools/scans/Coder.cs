using System.IO;
using Labyrinth.Art;

namespace Labyrinth.Scanning
{
    // The other half of the game's ScanCoder.
    sealed class Coder
    {
        readonly MemoryStream output = new();
        readonly ushort[] odds = new ushort[ScanCoder.Kinds * ScanCoder.Stride];
        ulong low; uint range = uint.MaxValue; byte held; long waiting = 1;

        internal Coder() => System.Array.Fill(odds, (ushort)ScanCoder.Half);

        void Shift()
        {
            if ((uint)low < 0xff000000u || low >> 32 != 0)
            {
                for (byte carry = (byte)(low >> 32); waiting > 0; waiting--, held = 0xff) output.WriteByte((byte)(held + carry));
                held = (byte)(low >> 24);
            }
            waiting++;
            low = (low & 0x00ffffff) << 8;
        }

        void Bit(int slot, int bit)
        {
            uint odd = odds[slot], bound = (range >> 11) * odd;
            if (bit == 0) { range = bound; odds[slot] = (ushort)(odd + (2048 - odd >> ScanCoder.Rate)); }
            else { low += bound; range -= bound; odds[slot] = (ushort)(odd - (odd >> ScanCoder.Rate)); }
            if (range < 1 << 24) { range <<= 8; Shift(); }
        }

        void Plain(int bit)
        {
            range >>= 1;
            if (bit != 0) low += range;
            if (range < 1 << 24) { range <<= 8; Shift(); }
        }

        internal void Number(int kind, int value)
        {
            int first = kind * ScanCoder.Stride, length = 0;
            while (value >> length != 0) length++;
            for (int i = 4, node = 1; i >= 0; i--) { int bit = length >> i & 1; Bit(first + node, bit); node = node << 1 | bit; }
            for (int i = length - 2, seen = 1; i >= 0; i--)
            {
                int bit = value >> i & 1;
                if (seen >= ScanCoder.Digits) { Plain(bit); continue; }
                Bit(first + ScanCoder.Lengths + length * ScanCoder.Digits + seen, bit);
                seen = seen << 1 | bit;
            }
        }

        // The change, taken the short way round within the field's bits.
        internal void Signed(int kind, int step, int bits)
        {
            step = step << 32 - bits >> 32 - bits;
            Number(kind, step < 0 ? ~step << 1 | 1 : step << 1);
        }

        // The reader takes five bytes to begin with and then one for each of
        // these shifts, so it ends exactly on the last byte.
        internal byte[] Close()
        {
            for (int i = 0; i < 5; i++) Shift();
            return output.ToArray();
        }
    }
}
