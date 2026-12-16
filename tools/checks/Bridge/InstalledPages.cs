using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Persistence;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Present the same verified pages to both the installed and room readers.
        // Only the two-entry directory and its envelope are assembled here.
        internal static string PairFromPages(string root, string directory, ulong seed)
        {
            string source = Path.GetFullPath(Path.Combine(directory, "islands.index"));
            string output = Directory.CreateDirectory(Path.Combine(root, "pair")).FullName;
            var index = new IslandIndex.Builder(seed);
            var pages = new Dictionary<ulong, byte[]>();
            ulong next = Rules.Successor(seed);
            ReadPages(source, id => id == seed || id == next, (island, bytes) =>
            {
                index.Add(bytes, island.Seed, (ISettlement)island);
                pages.Add(island.Seed, bytes);
                File.WriteAllBytes(Path.Combine(output, $"{island.Seed}.island"), bytes);
            });
            foreach (ulong id in new[] { seed, next })
                Require(pages.ContainsKey(id), $"Missing island {id} in the selected collection");
            byte[] catalogue = index.Write();
            File.WriteAllBytes(Path.Combine(output, "islands.index"), catalogue);
            string pair = Path.Combine(output, "room.chart");
            File.WriteAllBytes(pair, ArchivePair.Write(catalogue, id => pages[id]));
            return pair;
        }
    }
}
