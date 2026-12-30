using System;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Art
{
    // A run of whole numbers, kept exactly and packed small: the corners of a
    // model by column, its triangles, a sound. Each number is stored as its
    // distance from a guess made from the numbers before it. How many bits the
    // distance needs is coded with range asymmetric numeral systems (Duda,
    // 2013) in the company of the two before it, the bits themselves are plain.
    internal static class PackedRun
    {
        internal const int TableBits = 11, Classes = 33, Contexts = 12, Guesses = 8;
        internal const uint Floor = 1u << 16;
        [ThreadStatic] static uint[] table;

        // Numbers that lie near each other as reals lie near each other here.
        internal static int Order(int bits) => bits < 0 ? bits ^ 0x7fffffff : bits;

        // 0 to 5 look back that far, 6 and 7 carry on along a line or a curve.
        internal static int Guess(int kind, int[] v, int i)
        {
            unchecked
            {
                switch (kind)
                {
                    case 0: return 0;
                    case 6: return i > 1 ? 2 * v[i - 1] - v[i - 2] : 0;
                    case 7: return i > 2 ? 3 * v[i - 1] - 3 * v[i - 2] + v[i - 3] : 0;
                    default: return i >= kind ? v[i - kind] : 0;
                }
            }
        }

        internal static int Context(int contexts, int last, int before) =>
            contexts == 1 ? 0 : (last + before + 1) / 6;

        // Moves at past the run. The bytes were verified, but a damaged file
        // must end in an error and never in a loop or a wild read.
        // With scratch space, only the first count entries are valid.
        internal static int[] Read(byte[] data, ref int at, int count, int[] scratch = null)
        {
            int Byte(ref int p) { Check(p < data.Length); return data[p++]; }
            int Short(ref int p) => Byte(ref p) | Byte(ref p) << 8;
            int kind = Byte(ref at), contexts = Byte(ref at);
            Check(kind < Guesses && (contexts == 1 || contexts == Contexts));
            table ??= new uint[Contexts << TableBits];
            for (int c = 0; c < contexts; c++)
            {
                int used = Byte(ref at), sum = 0;
                for (int k = 0; k < used; k++)
                {
                    int bits = Byte(ref at), share = Short(ref at);
                    Check(bits < Classes && share > 0 && sum + share <= 1 << TableBits);
                    for (int j = 0; j < share; j++)
                        table[(c << TableBits) + sum + j] = (uint)(bits | share << 6 | j << 18);
                    sum += share;
                }
                Check(used == 0 || sum == 1 << TableBits);
                // A company that never occurs leads nowhere.
                if (used == 0) Array.Clear(table, c << TableBits, 1 << TableBits);
            }
            int code = Short(ref at) | Short(ref at) << 16, plain = Short(ref at) | Short(ref at) << 16;
            Check(code >= 4 && plain >= 0 && code <= data.Length - at && plain <= data.Length - at - code);
            int codeEnd = at + code, from = codeEnd, end = from + plain;
            uint state = (uint)(Short(ref at) | Short(ref at) << 16);
            ulong pool = 0;
            int pooled = 0, last = 0, before = 0;
            var result = scratch != null && scratch.Length >= count ? scratch : new int[count];
            for (int i = 0; i < count; i++)
            {
                uint entry = table[(Context(contexts, last, before) << TableBits) + (int)(state & ((1u << TableBits) - 1))];
                uint share = entry >> 6 & 4095;
                Check(share != 0);
                state = share * (state >> TableBits) + (entry >> 18);
                if (state < Floor)
                {
                    Check(at + 2 <= codeEnd);
                    state = state << 16 | (uint)(data[at] | data[at + 1] << 8);
                    at += 2;
                }
                before = last;
                last = (int)(entry & 63);
                uint far = 0;
                if (last > 0)
                {
                    int need = last - 1;
                    while (pooled < need) { Check(from < end); pool |= (ulong)data[from++] << pooled; pooled += 8; }
                    far = 1u << need | (uint)(pool & ((1ul << need) - 1));
                    pool >>= need;
                    pooled -= need;
                }
                result[i] = unchecked(Guess(kind, result, i) + ((int)(far >> 1) ^ -(int)(far & 1)));
            }
            Check(at == codeEnd && from == end && state == Floor);
            at = end;
            return result;
        }
    }
}
