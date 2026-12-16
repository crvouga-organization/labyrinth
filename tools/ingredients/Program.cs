using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Labyrinth.Baking
{
    internal static class Program
    {
        const string Usage = "Expected stage ROOT [--cache DIR], bake ROOT [--cache DIR] [--seed ID] " +
                             "[--variants COUNT] [--grain CYCLES], batch NEW_DIR ID,ID [--cache DIR] " +
                             "[--variants COUNT] [--grain CYCLES], verify ROOT SHA256 or test.";

        internal static object Batch(string target, string ids, string cache, int variants, int grain)
        {
            target = Package.Absolute(target);
            if (Path.Exists(target)) throw new IOException("Choose a new gallery directory.");
            var seeds = ids.Split(',').Select(s => ulong.Parse(s, NumberStyles.None)).ToArray();
            if (seeds.Length > 8 || seeds.Distinct().Count() != seeds.Length)
                throw new ArgumentException("Choose one to eight distinct unsigned seeds.");
            if (cache.Equals(target, StringComparison.OrdinalIgnoreCase) ||
                cache.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Keep the cache outside the gallery.");
            string pending = target + ".pending-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(pending);
            try
            {
                var records = new List<object>();
                foreach (ulong seed in seeds)
                {
                    string id = seed.ToString();
                    string root = Path.Combine(pending, id);
                    var baked = Package.Stage(root, cache, Recipe.All(seed, variants, grain));
                    string gallery = Path.Combine(root, "gallery.html");
                    Gallery.Write(gallery, baked.Library, seed);
                    File.WriteAllText(Path.Combine(root, "receipt.json"), JsonSerializer.Serialize(baked.Receipt));
                    records.Add(new { seed = id, sha256 = baked.Digest, gallery = id + "/gallery.html",
                        receipt = id + "/receipt.json", cacheHits = baked.Hits });
                }
                Directory.Move(pending, target);
                return new { format = 1, records };
            }
            finally
            {
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
            }
        }

        static object Execute(string[] args)
        {
            if (args.Length == 1 && args[0] == "test") return Tests.Run();
            if (args.Length == 3 && args[0] == "verify")
                return Package.Verify(args[1], args[2], Recipe.All()).Receipt;
            bool batch = args.Length > 0 && args[0] == "batch";
            int start = batch ? 3 : 2;
            if (args.Length < start || (args.Length - start) % 2 != 0 ||
                args[0] != "stage" && args[0] != "--stage" && args[0] != "bake" && !batch)
                throw new ArgumentException(Usage);
            string cache = Path.GetFullPath(Path.Combine(".local", "ingredients"));
            ulong seed = 0;
            int variants = 4, grain = 12;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = start; i < args.Length; i += 2)
            {
                if (!seen.Add(args[i])) throw new ArgumentException(Usage);
                string value = args[i + 1];
                switch (args[i])
                {
                    case "--cache": cache = Package.Absolute(value); break;
                    case "--seed" when args[0] == "bake": seed = ulong.Parse(value, NumberStyles.None); break;
                    case "--variants" when args[0] == "bake" || batch: variants = int.Parse(value, NumberStyles.None); break;
                    case "--grain" when args[0] == "bake" || batch: grain = int.Parse(value, NumberStyles.None); break;
                    default: throw new ArgumentException(Usage);
                }
            }
            return batch ? Batch(args[1], args[2], cache, variants, grain) :
                           Package.Stage(args[1], cache, Recipe.All(seed, variants, grain)).Receipt;
        }

        public static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try
            {
                Console.WriteLine(JsonSerializer.Serialize(Execute(args)));
                return 0;
            }
            catch (Exception failure)
            {
                Console.Error.WriteLine(failure.Message);
                return 1;
            }
        }
    }
}
