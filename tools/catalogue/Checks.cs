using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Persistence;

namespace Labyrinth.Catalogue
{
    internal static partial class Program
    {
        static void Reject(Action command)
        {
            try { command(); }
            catch (Exception error) when (error is InvalidDataException || error is FileNotFoundException) { return; }
            throw new InvalidOperationException("An invalid catalogue was accepted.");
        }

        static void Test(string data, string id)
        {
            string scratch = Directory.CreateTempSubdirectory("labyrinth-catalogue-").FullName;
            try
            {
                string root = Path.Combine(scratch, "StreamingAssets");
                Stage(data, id, root);
                string installed = Path.Combine(root, "Labyrinth");
                byte[] header = Read(Path.Combine(installed, IndexName), IslandIndex.Limit);
                Require(Digest(header) == id, "Unexpected staged index.");
                var index = IslandIndex.Read(header);
                Require(Directory.GetFileSystemEntries(root).Length == 1 &&
                    Directory.GetFileSystemEntries(installed).Length == index.Seeds.Count + 1,
                    "Unexpected files in the output.");
                Reject(() => Stage(data, id, root));
                Reject(() => Stage(data, id, "relative"));
                Reject(() => Pin("../" + id));
                Reject(() => Pin(id.ToUpperInvariant()));
                string Name(ulong seed) => seed.ToString(CultureInfo.InvariantCulture) + ".island";
                foreach (ulong seed in index.Seeds)
                {
                    byte[] bytes = Read(Path.Combine(installed, Name(seed)), index.PageSize(seed));
                    var island = (ISettlement)index.Mount(bytes, seed);
                    Require(island is IStonework && island.FittedWalls().SequenceEqual(Stonework.Fit(island)) &&
                        IslandArchive.Write(island).SequenceEqual(bytes), $"Wall fit changed the chart at {seed}.");
                    Require(island.Homes.Count == 12 && island.Homes.Select(h => h.Plot).Distinct().Count() == 12 &&
                        island.Grazing.Count == 6 && island.Drive.Center.Equals(island.Port.Wheel),
                        $"Incomplete working settlement for island {seed}.");
                    Require(island.Homes.All(h => island.Plots[h.Plot].Walls.Contains(h.Bed) &&
                        h.Floor > h.Sill && h.Residents > 0), $"Unusable home at {seed}.");
                }
                Require(index.Next(7, 0) == 12, "Incorrect voyage order.");

                string broken = Path.Combine(scratch, "broken");
                Directory.CreateDirectory(broken);
                string attempt = Path.Combine(scratch, "attempt");
                string receipt = Path.Combine(broken, IndexName);
                WriteNew(receipt, header);
                var a = index.Seeds[0];
                var b = index.Seeds[1];
                string first = Name(a) + ".br", second = Name(b) + ".br";
                byte[] compressed = Read(Path.Combine(data, first), IslandArchive.PageLimit);
                Reject(() => Expand(compressed[..^1], index.PageSize(a)));
                Reject(() => Expand(compressed.Append((byte)0).ToArray(), index.PageSize(a)));
                Reject(() => Expand(compressed, index.PageSize(a) - 1));
                Reject(() => Expand(compressed, IslandArchive.PageLimit + 1));
                WriteNew(Path.Combine(broken, first), compressed);
                void Incomplete()
                {
                    Reject(() => Stage(broken, id, attempt));
                    Require(!Directory.EnumerateFileSystemEntries(attempt).Any(), "Partial staging escaped.");
                }
                // Failure after handling the first verified page must leave no visible collection.
                Incomplete();
                WriteNew(Path.Combine(broken, second), compressed);
                Incomplete();
                header[0] ^= 1;
                File.WriteAllBytes(receipt, header);
                Incomplete();

                // A plausible page for the same seed and with its own valid checksum
                // still cannot replace a page bound to the selected catalogue.
                byte[] alternate = Read(Path.Combine(installed, Name(a)), index.PageSize(a));
                alternate[20] ^= 1;
                SHA256.HashData(alternate.AsSpan(0, alternate.Length - 32)).CopyTo(alternate.AsSpan(alternate.Length - 32));
                Require(IslandArchive.Read(alternate, a).Seed == a, "Same-ID control is malformed.");
                Reject(() => index.Mount(alternate, a));
                Require(Digest(Read(Path.Combine(installed, IndexName), IslandIndex.Limit)) == id,
                    "A failed attempt changed the existing catalogue.");
                Console.WriteLine("Verified exact staged file set, occupied destination protection, interrupted staging, " +
                    "compressed bounds, trusted identity and same-ID substitution rejection.");
            }
            finally
            {
                Directory.Delete(scratch, true);
            }
        }
    }
}
