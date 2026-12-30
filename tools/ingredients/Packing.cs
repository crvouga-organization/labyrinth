using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Labyrinth.Art;

namespace Labyrinth.Baking
{
    // The other half of PackedRun. Tries every guess and keeps the shortest.
    internal static class Packing
    {
        internal static void Write(BinaryWriter output, int[] values)
        {
            byte[] best = null;
            for (int kind = 0; kind < PackedRun.Guesses; kind++)
                foreach (int contexts in new[] { 1, PackedRun.Contexts })
                {
                    var bytes = Pack(values, kind, contexts);
                    if (best == null || bytes.Length < best.Length) best = bytes;
                }
            output.Write(best);
        }

        // A family of runs, the way IngredientRuns finds them again.
        internal static byte[] Runs(IReadOnlyList<int[]> runs)
        {
            var packed = new byte[runs.Count][];
            Parallel.For(0, packed.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                using var one = new MemoryStream();
                using var into = new BinaryWriter(one);
                if (runs[i].Length > 0) Write(into, runs[i]);
                packed[i] = one.ToArray();
            });
            using var buffer = new MemoryStream();
            using var output = new BinaryWriter(buffer);
            output.Write(runs.Count);
            for (int i = 0; i < packed.Length; i++) { output.Write(runs[i].Length); output.Write(packed[i].Length); }
            foreach (var bytes in packed) output.Write(bytes);
            return buffer.ToArray();
        }

        static byte[] Pack(int[] values, int kind, int contexts)
        {
            const int whole = 1 << PackedRun.TableBits;
            var classes = new int[values.Length]; var company = new int[values.Length];
            var counts = new long[contexts, PackedRun.Classes];
            var plain = new List<byte>();
            ulong pool = 0;
            int pooled = 0;
            for (int i = 0; i < values.Length; i++)
            {
                int off = unchecked(values[i] - PackedRun.Guess(kind, values, i));
                uint far = unchecked((uint)(off << 1 ^ off >> 31));
                int bits = 0;
                while (bits < 32 && far >> bits != 0) bits++;
                classes[i] = bits;
                company[i] = PackedRun.Context(contexts, i > 0 ? classes[i - 1] : 0, i > 1 ? classes[i - 2] : 0);
                counts[company[i], bits]++;
                if (bits < 2) continue;
                pool |= (ulong)(far & (1u << (bits - 1)) - 1) << pooled;
                pooled += bits - 1;
                while (pooled >= 8) { plain.Add((byte)pool); pool >>= 8; pooled -= 8; }
            }
            if (pooled > 0) plain.Add((byte)pool);

            using var buffer = new MemoryStream();
            using var output = new BinaryWriter(buffer);
            output.Write((byte)kind); output.Write((byte)contexts);
            var share = new int[contexts, PackedRun.Classes]; var start = new int[contexts, PackedRun.Classes];
            for (int c = 0; c < contexts; c++)
            {
                long total = 0;
                int used = 0, sum = 0, most = 0;
                for (int s = 0; s < PackedRun.Classes; s++) { total += counts[c, s]; if (counts[c, s] > 0) used++; }
                output.Write((byte)used);
                if (used == 0) continue;
                for (int s = 0; s < PackedRun.Classes; s++)
                {
                    if (counts[c, s] == 0) continue;
                    sum += share[c, s] = (int)Math.Max(1, counts[c, s] * whole / total);
                    if (share[c, s] > share[c, most]) most = s;
                }
                share[c, most] += whole - sum;
                for (int s = 0, at = 0; s < PackedRun.Classes; s++)
                {
                    if (share[c, s] == 0) continue;
                    output.Write((byte)s); output.Write((ushort)share[c, s]);
                    start[c, s] = at;
                    at += share[c, s];
                }
            }
            var words = new List<ushort>();
            uint state = PackedRun.Floor;
            for (int i = values.Length - 1; i >= 0; i--)
            {
                uint part = (uint)share[company[i], classes[i]];
                if (state >= (ulong)part << (32 - PackedRun.TableBits)) { words.Add((ushort)state); state >>= 16; }
                state = (state / part << PackedRun.TableBits) + state % part + (uint)start[company[i], classes[i]];
            }
            words.Add((ushort)(state >> 16)); words.Add((ushort)state);
            output.Write(2 * words.Count); output.Write(plain.Count);
            for (int i = words.Count - 1; i >= 0; i--) output.Write(words[i]);
            output.Write(plain.ToArray());
            return buffer.ToArray();
        }
    }
}
