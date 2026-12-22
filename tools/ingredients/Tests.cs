using System;
using System.IO;
using System.Linq;
using Labyrinth.Art;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Baking
{
    internal static class Tests
    {
        internal static object Run()
        {
            string work = Directory.CreateTempSubdirectory("ingredients-").FullName;
            try { return Exercise(work); }
            finally { Directory.Delete(work, true); }
        }

        // A thin stalk can vanish before the head as the cutout
        // shrinks. Inspect the supported area at the two clip levels
        // after each reduction to a 32 px spray.
        static void CheckMeadow(IngredientTile tile, int layer)
        {
            int size = tile.Width, cutoff = layer == 1 ? 95 : 87;
            var alpha = new byte[size * size];
            for (int i = 0; i < alpha.Length; ++i) alpha[i] = tile.Rgba[4 * i + layer];
            var queue = new int[alpha.Length];
            while (size >= 32)
            {
                int count = 0, visible = 0, high = 0;
                var seen = new bool[size * size];
                void Add(int i)
                {
                    if (!seen[i] && alpha[i] >= cutoff)
                    {
                        seen[i] = true;
                        queue[count++] = i;
                    }
                }
                for (int x = 0; x < size; ++x) Add(x);
                if (size == tile.Width) Check(count > 12 && count < size * 2 / 3);
                for (int i = 0; i < seen.Length; ++i)
                {
                    if (alpha[i] < cutoff) continue;
                    if (size == tile.Width)
                        Check(i % size > 0 && i % size < size - 1 && i < seen.Length - size);
                    ++visible;
                    if (i >= 3 * seen.Length / 4) ++high;
                }
                for (int j = 0; j < count; ++j)
                {
                    int i = queue[j], x = i % size, y = i / size;
                    for (int v = Math.Max(0, y - 1); v <= Math.Min(size - 1, y + 1); ++v)
                        for (int u = Math.Max(0, x - 1); u <= Math.Min(size - 1, x + 1); ++u)
                            Add(v * size + u);
                }
                if (size == tile.Width) Check(high > 500 && visible == count);
                else Check(high > 0 && 100 * count >= 97 * visible);

                // Approximate the bilinear mip chain in linear UNorm8.
                int next = size / 2;
                for (int j = 0; j < next; ++j)
                for (int i = 0; i < next; ++i)
                {
                    int p = 2 * (size * j + i);
                    alpha[next * j + i] =
                        (byte)((alpha[p] + alpha[p + 1] + alpha[p + size] + alpha[p + size + 1] + 2) / 4);
                }
                size = next;
            }
        }

        static object Exercise(string work)
        {
            int refused = 0;
            void Reject(Action action)
            {
                try { action(); }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is ArgumentException)
                {
                    refused++;
                    return;
                }
                throw new InvalidOperationException("An invalid package was accepted.");
            }
            string At(string name) => Path.Combine(work, name);
            var recipes = Recipe.All();
            var edits = new System.Collections.Generic.Dictionary<string, string>(Recipe.Sources);
            edits["Game/Motion/BodyMotion.cs"] = new string('0', 64);
            foreach (var recipe in recipes)
                Check((recipe.KeyFor(edits) != recipe.Key) == (recipe.Family == "people"));
            edits = new System.Collections.Generic.Dictionary<string, string>(Recipe.Sources);
            edits["Recipes/Produce.cs"] = new string('2', 64);
            foreach (var recipe in recipes)
                Check((recipe.KeyFor(edits) != recipe.Key) == (recipe.Family == "houses"));
            edits = new System.Collections.Generic.Dictionary<string, string>(Recipe.Sources);
            edits["Swatches/Grass001.swatch"] = new string('1', 64);
            foreach (var recipe in recipes)
                Check((recipe.KeyFor(edits) != recipe.Key) == (recipe.Family == "glazes"));
            foreach (var (file, family) in new[] { ("Materials/sand.surface", "surfaces"), ("Foliage/oak.surface", "foliage"),
                ("Scans/scans.pack", "scans") })
            {
                edits = new System.Collections.Generic.Dictionary<string, string>(Recipe.Sources);
                edits[file] = new string('3', 64);
                foreach (var recipe in recipes)
                    Check((recipe.KeyFor(edits) != recipe.Key) == (recipe.Family == family));
            }
            edits = new System.Collections.Generic.Dictionary<string, string>(Recipe.Sources);
            edits["Game/Contracts/Harbor.cs"] = new string('1', 64);
            var flagship = recipes.Single(r => r.Family == "flagship");
            Check(flagship.KeyFor(edits) != flagship.Key);
            string cache = At("cache");
            var cold = Package.Stage(At("cold"), cache, recipes);
            var warm = Package.Stage(At("warm"), cache, recipes);
            var independent = Package.Stage(At("independent"), At("other-cache"), Recipe.All());
            Check(cold.Hits == 0 && warm.Hits == recipes.Length && independent.Hits == 0);
            Check(cold.Digest == warm.Digest && cold.Digest == independent.Digest);
            Check(Package.Verify(At("cold"), cold.Digest, recipes).Digest == cold.Digest);
            Reject(() => Package.Stage(At("cold"), cache, recipes));
            Reject(() => Package.Verify(At("cold"), new string('0', 64), recipes));
            Reject(() => Package.Stage(At("nested"), At("nested/cache"), recipes));
            Reject(() => Recipe.All(variants: 0));
            Reject(() => Recipe.All(grain: 33));
            Reject(() => Program.Batch(At("duplicates"), "7,7", cache, 4, 12));
            Reject(() => Program.Batch(At("too-many"), "0,1,2,3,4,5,6,7,8", cache, 4, 12));
            Check(!Directory.Exists(At("duplicates")) && !Directory.Exists(At("too-many")));

            // Changing timber grain invalidates one family. Restore the first
            // profile exclusively from its verified cache and compare all bytes.
            var variant = Package.Stage(At("study"), cache, Recipe.All(grain: 18));
            Check(variant.Hits == recipes.Length - 1 && variant.Digest != cold.Digest);
            foreach (var item in cold.Library.Entries)
            {
                var revised = variant.Library.Entries.Single(e => e.Family == item.Family);
                Check((item.Sha256 != revised.Sha256) == (item.Family == "glazes"));
                Check((item.Recipe != revised.Recipe) == (item.Family == "glazes"));
            }
            // Changing fine pigmentation leaves the folds and their scattering intact.
            var skin = Workshop.Skin(1).Rgba;
            var other = Workshop.Skin(2).Rgba;
            int pigmentation = 0;
            for (int i = 0; i < skin.Length; ++i)
            {
                if (skin[i] == other[i]) continue;
                Check(i % 4 == 2);
                ++pigmentation;
            }
            Check(pigmentation > 32000);
            foreach (var tile in new[] { cold.Library.Load("leafage").Tile("cutouts"),
                                         new Workshop().Leafage(7, 1).Tile("cutouts"),
                                         new Workshop().Leafage(ulong.MaxValue, 1).Tile("cutouts") })
            {
                CheckMeadow(tile, 1);
                CheckMeadow(tile, 2);
            }
            var original = cold.Library.Load("glazes");
            var changed = variant.Library.Load("glazes");
            Check(!original.Tile("timber").Rgba.SequenceEqual(changed.Tile("timber").Rgba));
            Check(!original.Tile("timber-dye").Rgba.SequenceEqual(changed.Tile("timber-dye").Rgba));
            foreach (var tile in original.Tiles)
                if (!tile.Name.StartsWith("timber", StringComparison.Ordinal))
                    Check(tile.Rgba.SequenceEqual(changed.Tile(tile.Name).Rgba));
            Reject(() => Package.Verify(At("study"), variant.Digest, recipes));
            var restored = Package.Stage(At("restored"), cache, recipes);
            Check(restored.Hits == recipes.Length && restored.Digest == cold.Digest);
            Reject(() => Package.Verify(At("restored"), variant.Digest, recipes));

            // Authenticate deliberately broken envelopes again to exercise the
            // format checks independently from the outer digest mismatch.
            byte[] index = File.ReadAllBytes(Path.Combine(At("warm"), IndexPath));
            void InvalidIndex(byte[] data) => Reject(() => Open(_ => data, Digest(data)));
            index[7] = (byte)'9';
            InvalidIndex(index);
            InvalidIndex(Encode.Index(cold.Library.Entries.Reverse().ToArray()));
            var first = cold.Library.Entries[0];
            InvalidIndex(Encode.Index(new[] { first, first }));
            InvalidIndex(Encode.Index(new[] { new IngredientInfo("ashlar", first.Recipe, first.Sha256, FamilyLimit + 1) }));
            InvalidIndex(Encode.Index(new[] { new IngredientInfo("../tree", first.Recipe, first.Sha256, 10) }));
            byte[] asset = File.ReadAllBytes(Path.Combine(At("warm"), first.Path));
            void InvalidAsset(byte[] data) => Reject(() => Decode(
                new IngredientInfo(first.Family, first.Recipe, Digest(data), data.Length), data));
            InvalidAsset(asset.Take(asset.Length - 1).ToArray());
            InvalidAsset(asset.Concat(new byte[] { 0 }).ToArray());
            var stale = (byte[])asset.Clone();
            stale[7] = (byte)'0';
            InvalidAsset(stale);
            stale = (byte[])asset.Clone();
            stale[9 + first.Family.Length] ^= 1;
            InvalidAsset(stale);
            var block = cold.Library.Load("ashlar").Model("block-0");
            InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(new[] { block, block })));
            var mesh = block.Geometry;
            var invalid = new IngredientModel("bad", 0, new Chunk(0, mesh.Vertices, new[] { 0, 1, int.MaxValue }));
            InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(new[] { invalid })));
            var zero = new IngredientModel("flat", 0, new Chunk(0, mesh.Vertices, new[] { 0, 0, 1 }));
            InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(new[] { zero })));
            var invalidVertices = (Vertex[])mesh.Vertices.Clone();
            invalidVertices[0] = new Vertex(new System.Numerics.Vector3(float.NaN),
                                            System.Numerics.Vector3.UnitY, 0, 0);
            var nonFinite = new IngredientModel("bad", 0, new Chunk(0, invalidVertices, mesh.Indices));
            InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(new[] { nonFinite })));
            invalidVertices[0] = new Vertex(default, default, 0, 0);
            InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(new[] { nonFinite })));
            var joints = new byte[mesh.Vertices.Length];
            joints[0] = 1;
            var brokenRig = new IngredientModel("bad", 0, mesh, joints, 1, 1.7f);
            InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(new[] { brokenRig })));
            foreach (short sample in new short[] { 0, short.MinValue, short.MaxValue })
            {
                var clip = new IngredientSound("bell", 48000, new[] { sample });
                InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(sounds: new[] { clip })));
            }
            var sand = cold.Library.Load("surfaces").Surfaces[0];
            void InvalidSlice(IngredientSurface slice) =>
                InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily(surfaces: new[] { slice })));
            InvalidSlice(new IngredientSurface("sand", -1, sand.Mean, sand.Colour, sand.Relief));
            InvalidSlice(new IngredientSurface("sand", sand.Metres, System.Numerics.Vector3.Zero, sand.Colour, sand.Relief));
            InvalidSlice(new IngredientSurface("sand", sand.Metres, sand.Mean, new byte[8], sand.Relief));
            // The decoder must stop at damage it can meet, never run past it.
            void InvalidStream(byte[] coded) => Reject(() =>
            {
                foreach (bool _ in new SurfaceStream(coded, 0).Decode()) { }
            });
            InvalidStream(sand.Colour.Take(sand.Colour.Length - 1).ToArray());
            InvalidStream(sand.Colour.Take(40).ToArray());
            var torn = (byte[])sand.Colour.Clone();
            torn[torn.Length / 2] ^= 64;
            InvalidStream(torn);
            torn = (byte[])sand.Colour.Clone();
            torn[0] = 40;
            InvalidStream(torn);
            byte[] parts = cold.Library.Load("scans").Scans;
            void InvalidParts(byte[] data) => Reject(() =>
            {
                var pack = new ScanPack(data);
                for (int i = 0; i < pack.Count; i++) pack.Part(i);
            });
            InvalidParts(parts.Take(parts.Length - 1).ToArray());
            foreach (int at in new[] { 0, 12, 20 })
            {
                torn = (byte[])parts.Clone();
                torn[at] ^= 1;
                InvalidParts(torn);
            }
            // A smaller limit reads the very same coarse levels.
            var whole = new SurfaceStream(sand.Colour, 0);
            var half = new SurfaceStream(sand.Colour, 0, 512);
            using (var steps = half.Decode().GetEnumerator())
            {
                foreach (bool ready in whole.Decode())
                {
                    if (!ready || whole.Level == 0) continue;
                    while (steps.MoveNext() && !steps.Current) { }
                    int count = 4 << (20 - 2 * whole.Level);
                    Check(half.Level == whole.Level && half.Texels.AsSpan(0, count).SequenceEqual(whole.Texels.AsSpan(0, count)));
                }
                Check(!steps.MoveNext());
            }
            // Packed numbers come back exactly, whatever they are, and the next
            // run begins where the last one ended. Damage ends in an error.
            var dice = new Random(7);
            var runs = new[]
            {
                Enumerable.Range(0, 5000).ToArray(), new[] { 5 }, new int[300],
                Enumerable.Range(0, 4000).Select(i => (int)(9000 * Math.Sin(i * .03))).ToArray(),
                Enumerable.Range(0, 3000).Select(_ => dice.Next(int.MinValue, int.MaxValue)).ToArray(),
                new[] { int.MinValue, int.MaxValue, 0, -1, int.MinValue, int.MinValue, 1, int.MaxValue }
            };
            using (var memory = new MemoryStream())
            {
                using var output = new BinaryWriter(memory);
                foreach (var run in runs) Packing.Write(output, run);
                byte[] packed = memory.ToArray();
                int at = 0;
                foreach (var run in runs) Check(PackedRun.Read(packed, ref at, run.Length).SequenceEqual(run));
                Check(at == packed.Length);
                void InvalidRun(byte[] data, int count) => Reject(() => { int from = 0; PackedRun.Read(data, ref from, count); });
                InvalidRun(packed, runs[0].Length - 1);
                InvalidRun(packed, runs[0].Length + 1);
                InvalidRun(packed.Take(12).ToArray(), runs[0].Length);
                var spoilt = (byte[])packed.Clone();
                spoilt[0] = PackedRun.Guesses;
                InvalidRun(spoilt, runs[0].Length);
                foreach (float real in new[] { 0f, -0f, 1.5f, -1.5f, float.Epsilon, -float.Epsilon })
                {
                    int bits = BitConverter.SingleToInt32Bits(real);
                    Check(PackedRun.Order(PackedRun.Order(bits)) == bits);
                }
                Check(PackedRun.Order(BitConverter.SingleToInt32Bits(-1.5f)) < PackedRun.Order(BitConverter.SingleToInt32Bits(-1f)));
            }
            // A bake loses nothing of a model or a sound.
            foreach (var recipe in recipes)
            {
                if (recipe.Family is not ("houses" or "timbres")) continue;
                var made = recipe.Make();
                var read = cold.Library.Load(recipe.Family);
                for (int i = 0; i < made.Models.Count; i++)
                {
                    Check(made.Models[i].Geometry.Vertices.SequenceEqual(read.Models[i].Geometry.Vertices));
                    Check(made.Models[i].Geometry.Indices.SequenceEqual(read.Models[i].Geometry.Indices));
                }
                for (int i = 0; i < made.Sounds.Count; i++) Check(made.Sounds[i].Mono.SequenceEqual(read.Sounds[i].Mono));
            }
            string missing = Path.Combine(At("independent"), first.Path);
            File.Delete(missing);
            Reject(() => Package.Verify(At("independent"), independent.Digest, recipes));
            File.WriteAllText(At("warm/Ingredients/extra"), "extra");
            Reject(() => Package.Verify(At("warm"), warm.Digest, recipes));
            string objectPath = Path.Combine(cache, Package.Platform, first.Recipe, first.Sha256 + Package.Extension);
            File.WriteAllBytes(objectPath, stale);
            Reject(() => Package.Stage(At("bad"), cache, recipes));
            Check(File.ReadAllBytes(objectPath).SequenceEqual(stale));
            Check(!Directory.EnumerateFileSystemEntries(At("bad")).Any());
            Check(Package.Verify(At("cold"), cold.Digest, recipes).Digest == cold.Digest);
            return new { format = 1, sha256 = cold.Digest, families = recipes.Length,
                bytes = cold.Library.Entries.Sum(e => e.Bytes), coldHits = cold.Hits, warmHits = warm.Hits,
                changedHits = variant.Hits, restoredHits = restored.Hits, rejected = refused };
        }
    }
}
