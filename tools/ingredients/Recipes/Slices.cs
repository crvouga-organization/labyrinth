using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Baking
{
    // The scanned materials and leaf pages, already reduced and coded by
    // tools/ingredients/Materials. A bake only checks and collects them, so it
    // needs neither the scans nor a picture decoder.
    internal static class Slices
    {
        internal static IngredientFamily Surfaces() => new IngredientFamily(surfaces: Enumerable
            .Range(0, Contracts.Surfaces.Count)
            .Select(i => Read("Materials/", Contracts.Surfaces.Name((Ground)i), Contracts.Surfaces.Metres((Ground)i))).ToArray());

        internal static IngredientFamily Foliage() => new IngredientFamily(surfaces: Leaves.Pages
            .Select(name => Read("Foliage/", name, 0)).ToArray());

        static IngredientSurface Read(string folder, string name, float metres)
        {
            using var input = typeof(Slices).Assembly.GetManifestResourceStream(folder + name + ".surface")
                ?? throw new InvalidDataException("Missing coded slice " + name);
            using var file = new BinaryReader(input);
            if (file.ReadSingle() != metres) throw new InvalidDataException("Another scale for " + name);
            var mean = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
            int colour = file.ReadInt32(), relief = file.ReadInt32();
            var result = new IngredientSurface(name, metres, mean, file.ReadBytes(colour), file.ReadBytes(relief));
            if (result.Colour.Length != colour || result.Relief.Length != relief || input.Position != input.Length)
                throw new InvalidDataException("Damaged slice " + name);
            return result;
        }
    }
}
