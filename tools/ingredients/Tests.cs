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

        // Byte fixtures from the serial bit writer. Cross both words in
        // every mode, including both choices of index order in mode 4.
        static void BlockHeaders()
        {
            var packer = new SurfaceBlocks(.6f, 1, .4f, .45f);
            var rgba = new byte[64];
            var row = new[] { 0, 16, 32, 48 };
            var block = new byte[18];
            Array.Fill(block, (byte)0xA5);
            void CheckBlock(int n, bool quiet, string expected)
            {
                for (int i = 0; i < 16; ++i)
                for (int c = 0; c < 4; ++c)
                {
                    int v = i * (n + 1) * (c + 1) + 23 * c + ((n & 7) == c ? 67 * i : 0);
                    rgba[4 * i + c] = (byte)(quiet ? 80 + (v & 7) : v & 255);
                }
                packer.Pack(rgba, row, block, 1);
                Check(block[0] == 0xA5 && block[17] == 0xA5 &&
                    block.AsSpan(1, 16).SequenceEqual(Convert.FromHexString(expected)));
            }
            CheckBlock(0, false, "30E90D6356D083AA54FF110DD1599FF5");
            CheckBlock(2, false, "F0A00C977CA14BF29C2441226D646BFF");
            CheckBlock(0, true, "A028950A95525D45999999996D6C6C6C");
            CheckBlock(2, true, "60AAD40AB54A415DC9C9C9C9359E349E");
            CheckBlock(127, false, "40C06FB1B85845A2F1F0F0F0F0F0F0F0");
        }

        static object Exercise(string work)
        {
            BlockHeaders();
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
            edits["Recipes/Produce.cs"] = new string('2', 64);
            foreach (var recipe in recipes)
                Check((recipe.KeyFor(edits) != recipe.Key) == (recipe.Family == "houses"));
            foreach (var (file, family) in new[] { ("Materials/sand.surface", "surfaces"), ("Foliage/oak.surface", "foliage"),
                ("Scans/scans.pack", "scans") })
            {
                edits = new System.Collections.Generic.Dictionary<string, string>(Recipe.Sources);
                edits[file] = new string('3', 64);
                foreach (var recipe in recipes)
                    Check((recipe.KeyFor(edits) != recipe.Key) == (recipe.Family == family || family == "foliage" && recipe.Family == "trees"));
            }
            // Whatever a body is made from bakes the foes again, and nothing else.
            foreach (string file in Recipe.Sources.Keys.Where(s => s.StartsWith("Foes/", StringComparison.Ordinal) || s.StartsWith("Game/Foes/", StringComparison.Ordinal)))
            {
                edits = new System.Collections.Generic.Dictionary<string, string>(Recipe.Sources);
                edits[file] = new string('4', 64);
                foreach (var recipe in recipes) Check((recipe.KeyFor(edits) != recipe.Key) == (recipe.Family == "foes"));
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
            Reject(() => Recipe.All(variants: 9));
            Reject(() => Program.Batch(At("duplicates"), "7,7", cache, 4));
            Reject(() => Program.Batch(At("too-many"), "0,1,2,3,4,5,6,7,8", cache, 4));
            Check(!Directory.Exists(At("duplicates")) && !Directory.Exists(At("too-many")));

            // More kinds of crown and stone leave the scans and the ships alone.
            // Restore the first profile exclusively from its verified cache
            // and compare all bytes.
            string[] varied = { "ashlar", "bower", "skerries" };
            var variant = Package.Stage(At("study"), cache, Recipe.All(variants: 5));
            Check(variant.Hits == recipes.Length - varied.Length && variant.Digest != cold.Digest);
            foreach (var item in cold.Library.Entries)
            {
                var revised = variant.Library.Entries.Single(e => e.Family == item.Family);
                Check((item.Sha256 != revised.Sha256) == varied.Contains(item.Family));
                Check((item.Recipe != revised.Recipe) == varied.Contains(item.Family));
            }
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
            InvalidAsset(Encode.Family(first.Family, first.Recipe, new IngredientFamily()));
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
            // The player can skip clearing a new array only if every
            // slice supplies a complete chain, including sub-block sizes.
            foreach (bool blocks in new[] { false, true })
            {
                var mips = new SurfaceMips(blocks);
                foreach (bool relief in new[] { false, true })
                {
                    int width = 1;
                    foreach (bool ready in mips.Run(sand, relief, 512))
                    {
                        if (!ready) continue;
                        Check(512 >> mips.Level == width);
                        Check(mips.Length == (blocks ? Math.Max(16, width * width) : 4 * width * width));
                        width *= 2;
                    }
                    Check(width == 1024);
                }
            }
            // Nor does it matter what was unpacked in the same arrays before.
            var used = new SurfaceMips(true);
            foreach (bool _ in used.Run(sand, true, 256)) { }
            using (var steps = used.Run(sand, false, 128).GetEnumerator())
            {
                var fresh = new SurfaceMips(true);
                foreach (bool ready in fresh.Run(sand, false, 128))
                {
                    if (!ready) continue;
                    while (steps.MoveNext() && !steps.Current) { }
                    Check(used.Level == fresh.Level && used.Length == fresh.Length &&
                        used.Bytes.AsSpan(0, used.Length).SequenceEqual(fresh.Bytes.AsSpan(0, fresh.Length)));
                }
                while (steps.MoveNext()) Check(!steps.Current);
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
