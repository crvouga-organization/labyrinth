using System;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Art
{
    // Runs of whole numbers that only their reader understands: what the trees
    // are made of. Each is unpacked when somebody asks for it, so an island
    // pays for the trees that stand on it.
    public sealed class IngredientRuns
    {
        internal const int Most = 8192, Longest = 1 << 20;
        internal readonly byte[] Bytes;
        readonly int[] counts, starts;
        public int Count => counts.Length;

        // How many runs there are, then for each how many numbers and bytes it
        // has, then the bytes of them all.
        internal IngredientRuns(byte[] bytes)
        {
            Bytes = bytes;
            int Whole(int at) => bytes[at] | bytes[at + 1] << 8 | bytes[at + 2] << 16 | bytes[at + 3] << 24;
            if (bytes.Length == 0) { counts = starts = Array.Empty<int>(); return; }
            Check(bytes.Length >= 4);
            int many = Whole(0), next = 4 + 8 * many;
            Check(many > 0 && many <= Most && next <= bytes.Length);
            counts = new int[many]; starts = new int[many];
            for (int i = 0; i < many; i++)
            {
                int length = Whole(8 + 8 * i);
                counts[i] = Whole(4 + 8 * i); starts[i] = next;
                Check(counts[i] >= 0 && counts[i] <= Longest && length >= 0 && length <= bytes.Length - next);
                next += length;
            }
            Check(next == bytes.Length);
        }

        public int[] this[int run]
        {
            get
            {
                if (counts[run] == 0) return Array.Empty<int>();
                int at = starts[run];
                var values = PackedRun.Read(Bytes, ref at, counts[run]);
                Check(at == (run + 1 < starts.Length ? starts[run + 1] : Bytes.Length));
                return values;
            }
        }
    }
}
