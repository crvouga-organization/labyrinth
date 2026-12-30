using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Labyrinth.Art;

namespace Labyrinth.Checks
{
    // In a page the painted surfaces are unpacked by SurfaceWeb.jslib and not
    // by SurfaceMips. Both are held to Presentation/surfaces.txt, this one here
    // and the other in surface-web.test.mjs, so neither can change alone.
    internal static class Unpacking
    {
        static readonly (bool Blocks, int Widest)[] Forms = { (true, 1024), (true, 512), (false, 512), (true, 256) };

        internal static void Run(IngredientLibrary library)
        {
            var pictures = new List<(string Name, IngredientSurface Slice, bool Second)>();
            void Add(string family, IEnumerable<IngredientSurface> slices)
            {
                foreach (var slice in slices)
                {
                    pictures.Add(($"{family}/{slice.Name} colour", slice, false));
                    pictures.Add(($"{family}/{slice.Name} relief", slice, true));
                }
            }
            Add("surfaces", library.Load("surfaces").Surfaces);
            Add("foliage", library.Load("foliage").Surfaces);
            Add("scans", new ScanPack(library.Load("scans").Scans).Pages);
            var found = new string[pictures.Count];
            Parallel.For(0, found.Length, i => found[i] = pictures[i].Name + " " + string.Join(" ",
                Forms.Select(f => Digest(pictures[i].Slice, pictures[i].Second, f.Blocks, f.Widest))));
            using var text = new StreamReader(typeof(Unpacking).Assembly.GetManifestResourceStream("Surfaces"));
            var known = text.ReadToEnd().Split('\n').Where(l => l.Length > 0 && l[0] != '#').ToHashSet();
            var other = found.Where(l => !known.Remove(l)).ToArray();
            if (other.Length > 0 || known.Count > 0)
                throw new InvalidDataException("Presentation/surfaces.txt is not what the game unpacks. It should say\n" +
                    string.Join("\n", other) + "\nand not\n" + string.Join("\n", known));
            Console.WriteLine($"{found.Length} painted pictures unpack to the bytes the page is held to");
        }

        // All levels, the largest first.
        static string Digest(IngredientSurface slice, bool second, bool blocks, int widest)
        {
            var mips = new SurfaceMips(blocks);
            var levels = new Stack<byte[]>();
            foreach (bool ready in mips.Run(slice, second, widest))
                if (ready) levels.Push(mips.Bytes.AsSpan(0, mips.Length).ToArray());
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var level in levels) hash.AppendData(level);
            return Convert.ToHexString(hash.GetHashAndReset(), 0, 8).ToLowerInvariant();
        }
    }
}
