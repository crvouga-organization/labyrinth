using System.IO;

namespace Labyrinth.Art
{
    // Resolve by recipe name once. No name construction, library reads or
    // mutable model state in the per-stem and per-course loops.
    internal sealed class DistrictParts
    {
        internal readonly IngredientModel[] Blocks, Near, Far, Fronds, Outcrops, Produce;
        internal readonly IngredientModel Casement, Shutter, LeftLeaf, RightLeaf, Loft, Awning, Fishmonger, Inn;

        internal DistrictParts(IngredientLibrary library)
        {
            Blocks = Series(library.Load("ashlar"), "block-");
            var bower = library.Load("bower");
            Near = Series(bower, "near-", 2);
            Far = Series(bower, "far-", 2);
            for (int i = 0; i < Near.Length; i++)
                if (Near[i].Identity != Far[i].Identity || Near[i].Min.Y != Far[i].Min.Y ||
                    Near[i].Max.Y != Far[i].Max.Y)
                    throw new InvalidDataException("Unpaired crown tiers.");

            Fronds = Series(library.Load("leafage"), "frond-");
            Outcrops = Series(library.Load("skerries"), "outcrop-");
            var houses = library.Load("houses");
            Casement = Part(houses, "casement");
            Shutter = Part(houses, "shutter");
            LeftLeaf = Part(houses, "left-leaf");
            RightLeaf = Part(houses, "right-leaf");
            Loft = Part(houses, "loft");
            Awning = Part(houses, "awning");
            Fishmonger = Part(houses, "fishmonger");
            Inn = Part(houses, "inn");
            Produce = new[] { Part(houses, "russets"), Part(houses, "pears"), Part(houses, "greens") };
        }

        static IngredientModel Part(IngredientFamily family, string name)
        {
            var part = family.Model(name);
            var span = part.Max - part.Min;
            if (part.JointCount != 0 || part.Geometry.Group != 0 || span.X <= 0 || span.Y <= 0 || span.Z <= 0)
                throw new InvalidDataException("Invalid static district part " + name);
            return part;
        }

        static IngredientModel[] Series(IngredientFamily family, string prefix, int tiers = 1)
        {
            int count = family.Models.Count / tiers;
            if (count < 1 || count > 8 || count * tiers != family.Models.Count)
                throw new InvalidDataException("Invalid district variants for " + prefix);
            var result = new IngredientModel[count];
            for (int i = 0; i < count; i++) result[i] = Part(family, prefix + i);
            return result;
        }
    }
}
