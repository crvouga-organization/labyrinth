using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Labyrinth.Art;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Baking
{
    internal static class Package
    {
        internal const string IndexFile = "ingredients.index";
        internal const string Extension = ".ingredient";
        internal static string Platform => System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;

        internal static string Absolute(string path)
        {
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Use an absolute directory.");
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }

        static void Plain(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Ingredient directories and objects cannot be links.");
        }

        static byte[] Bytes(string path, int maximum)
        {
            Plain(path);
            using var input = File.OpenRead(path);
            Check(input.Length > 0 && input.Length <= maximum);
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            Check(input.ReadByte() == -1);
            return bytes;
        }

        static (IngredientInfo entry, byte[] bytes) Cached(string directory, Recipe recipe)
        {
            Plain(directory);
            var files = Directory.EnumerateFileSystemEntries(directory).Take(2).ToList();
            Check(files.Count == 1);
            string name = Path.GetFileName(files[0]);
            Check(name.Length == 64 + Extension.Length && name.EndsWith(Extension, StringComparison.Ordinal));
            byte[] raw = Bytes(files[0], FamilyLimit);
            var entry = new IngredientInfo(recipe.Family, recipe.Key, name.Substring(0, 64), raw.Length);
            Inspection.CheckFamily(recipe, Decode(entry, raw));
            return (entry, raw);
        }

        static (IngredientInfo entry, byte[] bytes, bool hit) Bake(string cache, Recipe recipe)
        {
            string directory = Path.Combine(cache, recipe.Key);
            if (Directory.Exists(directory))
            {
                var hit = Cached(directory, recipe);
                return (hit.entry, hit.bytes, true);
            }
            byte[] bytes = Encode.Family(recipe.Family, recipe.Key, recipe.Make());
            string hash = Digest(bytes);
            string pending = Path.Combine(cache, ".pending-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(pending);
            try
            {
                File.WriteAllBytes(Path.Combine(pending, hash + Extension), bytes);
                var fresh = Cached(pending, recipe);
                try { Directory.Move(pending, directory); }
                catch (IOException) when (Directory.Exists(directory))
                {
                    // A concurrent bake may win the race only with identical output.
                    var existing = Cached(directory, recipe);
                    Check(existing.entry.Sha256 == hash);
                }
                return (fresh.entry, fresh.bytes, false);
            }
            finally
            {
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
            }
        }

        internal sealed class Result
        {
            internal readonly string Digest;
            internal readonly IngredientLibrary Library;
            internal readonly object Receipt;
            internal readonly int Hits;
            internal Result(string digest, IngredientLibrary library, object receipt, int hits)
            {
                Digest = digest; Library = library; Receipt = receipt; Hits = hits;
            }
        }

        internal static Result Stage(string root, string cache, Recipe[] recipes)
        {
            root = Absolute(root);
            cache = Absolute(cache);
            if (root.Equals(cache, StringComparison.OrdinalIgnoreCase) ||
                cache.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Keep the cache outside StreamingAssets.");
            string target = Path.Combine(root, "Ingredients");
            if (Path.Exists(target)) throw new IOException("The Ingredients destination is already occupied.");
            Directory.CreateDirectory(root);
            Plain(root);
            Directory.CreateDirectory(cache);
            Plain(cache);
            cache = Path.Combine(cache, Platform);
            Directory.CreateDirectory(cache);
            Plain(cache);
            string pending = Path.Combine(root, ".pending-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(pending);
            try
            {
                var records = new List<IngredientInfo>();
                var timings = new Dictionary<string, (bool hit, double ms)>();
                foreach (var recipe in recipes)
                {
                    var clock = Stopwatch.StartNew();
                    try
                    {
                        var item = Bake(cache, recipe);
                        File.WriteAllBytes(Path.Combine(pending, item.entry.Sha256 + Extension), item.bytes);
                        records.Add(item.entry);
                        timings.Add(recipe.Family, (item.hit, clock.Elapsed.TotalMilliseconds));
                    }
                    catch (Exception error)
                    {
                        // Name the rule that refused it, not only that one did.
                        var cause = error.GetBaseException();
                        string where = (cause.StackTrace ?? "").Split('\n').FirstOrDefault(l => l.Contains("Labyrinth.") && !l.Contains(".Check("))?.Trim();
                        throw new InvalidDataException("Cannot bake " + recipe.Family + ". " + cause.Message + " " + where, error);
                    }
                }
                byte[] index = Encode.Index(records);
                File.WriteAllBytes(Path.Combine(pending, IndexFile), index);
                var result = Inspect(pending, Digest(index), recipes, timings);
                Directory.Move(pending, target);
                return result;
            }
            finally
            {
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
            }
        }

        internal static Result Verify(string root, string digest, Recipe[] recipes) =>
            Inspect(Path.Combine(Absolute(root), "Ingredients"), digest, recipes, null);

        static Result Inspect(string path, string digest, Recipe[] recipes,
                              Dictionary<string, (bool hit, double ms)> timings)
        {
            Plain(path);
            byte[] Read(string relative) => Bytes(Path.Combine(path, Path.GetFileName(relative)),
                relative == IndexPath ? IndexLimit : FamilyLimit);
            var library = Open(Read, digest);
            Check(library.Entries.Count == recipes.Length);
            var files = new HashSet<string>(StringComparer.Ordinal) { IndexFile };
            var entries = new List<object>();
            int hits = 0;
            for (int i = 0; i < recipes.Length; i++)
            {
                var recipe = recipes[i];
                var entry = library.Entries[i];
                Check(entry.Family == recipe.Family && entry.Recipe == recipe.Key);
                Check(files.Add(Path.GetFileName(entry.Path)));
                var family = library.Load(entry.Family);
                Inspection.CheckFamily(recipe, family);
                var time = timings == null ? default : timings[entry.Family];
                if (time.hit) hits++;
                entries.Add(new {
                    family = entry.Family, sha256 = entry.Sha256, bytes = entry.Bytes,
                    recipe = entry.Recipe, cacheHit = time.hit, elapsedMs = Math.Round(time.ms, 3),
                    inputs = recipe.Inputs, dependencies = recipe.Dependencies, measurements = Inspection.Measure(family)
                });
            }
            foreach (var file in Directory.EnumerateFileSystemEntries(path)) Check(files.Remove(Path.GetFileName(file)));
            Check(files.Count == 0);
            using var process = Process.GetCurrentProcess();
            var trees = recipes.Single(r => r.Family == "bower").Inputs;
            var receipt = new {
                format = 1, index = IndexPath, sha256 = digest, entries, tool = Recipe.Version,
                source = Recipe.Source, rights = Recipe.Rights, hashes = Recipe.Sources,
                host = Platform, peakWorkingSetBytes = process.PeakWorkingSet64, cacheHits = hits,
                packageBytes = new FileInfo(Path.Combine(path, IndexFile)).Length + library.Entries.Sum(e => e.Bytes),
                budgets = new { indexBytes = IndexLimit, familyBytes = FamilyLimit, totalBytes = 96 << 20,
                    trianglesPerFamily = Inspection.TriangleBudget, tileSide = 512, secondsPerClip = 8 },
                reproduce = "dotnet run --project tools/ingredients -c Release -- bake \"$(mktemp -d)\"" +
                            " --seed " + trees["seed"] + " --variants " + trees["variants"]
            };
            return new Result(digest, library, receipt, hits);
        }
    }
}
