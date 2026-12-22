using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Labyrinth.Art;

namespace Labyrinth.Baking
{
    internal sealed class Recipe
    {
        internal const string Version = "Labyrinth.Ingredients/1";
        // Bytes are proven identical across servicing patches (10.0.14, 10.0.15, 10.0.16), so the
        // key names only the runtime feature band. A patch must never change the shipped content
        // identity, or the hosted reservation and the trusted native host would disagree.
        static string Runtime => Environment.Version.Major + "." + Environment.Version.Minor;
        internal const string Source = "https://github.com/crvouga-organization/labyrinth";
        internal const string Rights = "Labyrinth original work with CC0 1.0 inputs by ambientCG " +
            "(https://docs.ambientcg.com/license/), Poly Haven (https://polyhaven.com/license), 3DTextures (https://3dtextures.me/about/) and " +
            "MakeHuman 1.2.0 base.obj (https://github.com/makehumancommunity/makehuman/blob/v1.2.0/LICENSE.md). " +
            "See tools/ingredients/Swatches/README.md, tools/ingredients/Materials/README.md, tools/scans/README.md and tools/ingredients/References/fit_faces.py.";
        internal readonly string Family, Key;
        internal readonly SortedDictionary<string, string> Inputs;
        internal readonly string[] Dependencies;
        internal readonly Func<IngredientFamily> Make;
        internal static readonly SortedDictionary<string, string> Sources = Fingerprint();

        // Only embedded inputs participate in a recipe. A previously built tool
        // must never read hashes from a newer checkout and claim its identity.
        static SortedDictionary<string, string> Fingerprint()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in assembly.GetManifestResourceNames())
            {
                using var source = assembly.GetManifestResourceStream(name);
                using var buffer = new MemoryStream();
                source.CopyTo(buffer);
                result.Add(name, IngredientLibrary.Digest(buffer.ToArray()));
            }
            return result;
        }

        Recipe(string family, Func<IngredientFamily> make, ulong? seed, int? variants, int? grain,
               params string[] dependencies)
        {
            Family = family;
            Make = make;
            Inputs = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                // "desktop-shared" is a historical key. Renaming it would change every
                // ingredient's identity and the shipped content digest.
                ["tool"] = Version, ["runtime"] = Runtime,
                ["target"] = "desktop-shared", ["format"] = IngredientLibrary.FamilyTag, ["family"] = family
            };
            if (seed.HasValue) Inputs["seed"] = seed.Value.ToString();
            if (variants.HasValue) Inputs["variants"] = variants.Value.ToString();
            if (grain.HasValue) Inputs["grain"] = grain.Value.ToString();
            var files = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string prefix in dependencies.Concat(new[] {
                "Recipes/Ingredients.csproj", "Recipes/Recipe.cs", "Recipes/Encoding.cs", "Recipes/Packing.cs", "Recipes/Slices.cs", "Recipes/SurfaceWriter.cs",
                "Game/Contracts/", "Game/Art/District.cs", "Game/Art/Ingredients/"
            }))
            {
                if (prefix.EndsWith("/", StringComparison.Ordinal))
                {
                    var matches = Sources.Keys.Where(s => s.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
                    if (matches.Length == 0) throw new InvalidDataException("Missing source " + prefix);
                    files.UnionWith(matches);
                }
                else if (Sources.ContainsKey(prefix)) files.Add(prefix);
                else throw new InvalidDataException("Missing source " + prefix);
            }
            Dependencies = files.ToArray();
            Key = KeyFor(Sources);
        }

        internal string KeyFor(IReadOnlyDictionary<string, string> sources)
        {
            var descriptor = new StringBuilder();
            foreach (var input in Inputs) descriptor.Append(input.Key).Append('=').Append(input.Value).Append('\n');
            foreach (var file in Dependencies) descriptor.Append(file).Append('=').Append(sources[file]).Append('\n');
            return IngredientLibrary.Digest(Encoding.UTF8.GetBytes(descriptor.ToString()));
        }

        internal static Recipe[] All(ulong seed = 0, int variants = 4, int grain = 12)
        {
            if (variants < 1 || variants > 8 || grain < 4 || grain > 32)
                throw new ArgumentException("Expected 1–8 variants and 4–32 grain cycles.");
            const string joinery = "Recipes/Joinery.cs", masonry = "Recipes/Masonry.cs";
            const string canopy = "Recipes/Canopy.cs", surface = "Recipes/Surfaces.cs";
            const string slices = "Recipes/Slices.cs";
            return new[] {
                new Recipe("ashlar", () => new Workshop().Ashlar(seed, variants), seed, variants, null, joinery, masonry),
                new Recipe("bower", () => new Workshop().Canopy(seed, variants), seed, variants, null,
                           joinery, canopy, "Game/Art/Hillside.cs"),
                new Recipe("flagship", () => new Workshop().Ships(), null, null, null,
                           joinery, "Game/Art/Shipwright.cs", "Game/Art/Rigging.cs"),
                new Recipe("foliage", Slices.Foliage, null, null, null, slices, "Foliage/"),
                new Recipe("glazes", () => Workshop.Glazes(seed, grain), seed, null, grain, surface, "Swatches/"),
                new Recipe("houses", () => new Workshop().Joinery(), null, null, null,
                           joinery, "Recipes/Produce.cs", "Game/Art/Village.cs", "Game/Art/StreetFronts.cs"),
                new Recipe("leafage", () => new Workshop().Leafage(seed, variants), seed, variants, null,
                           joinery, canopy),
                new Recipe("pigments", Workshop.Pigments, null, null, null, surface),
                new Recipe("scans", Slices.Scans, null, null, null, slices, "Scans/", "Game/Art/Scans/"),
                new Recipe("skerries", () => new Workshop().Skerries(seed, variants), seed, variants, null,
                           joinery, masonry),
                new Recipe("surfaces", Slices.Surfaces, null, null, null, slices, "Materials/"),
                new Recipe("timbres", () => Timbres.Contacts(seed), seed, null, null,
                           "Recipes/Timbres.cs", "Game/Audio/"),
                new Recipe("trees", TreeNursery.Grow, null, null, null, slices, "Trees/", "Foliage/", "Game/Trees/"),
                new Recipe("weather", Slices.Weather, null, null, null, slices, "Recipes/Macro.cs", "Game/Rendering/")
            };
        }
    }
}
