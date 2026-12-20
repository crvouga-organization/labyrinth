using System;

namespace Labyrinth.Contracts
{
    public enum GrowthForm : byte
    {
        Bare, Broadleaf, Conifer, Palm, Shrub, Flower, Grass, TallGrass,
        Reed, Fern, Moss, Vine, Lily, Sedge, Herb, Mangrove, Succulent, Aquatic
    }

    [Flags]
    public enum Rooting : ushort
    {
        None = 0, Soil = 1, Rock = 2, Tree = 4, Masonry = 8, StillWater = 16,
        Bank = 32, Sand = 64, Marsh = 128, Litter = 256, Stream = 512, Sea = 1024
    }

    // Closed tolerance interval. Light, moisture, salt and fertility use
    // fractions, depths metres, gradient rise / run and temperature °C.
    // Elevation is metres above sea level (LandCell.Height - Harbor.Sea).
    public readonly struct Tolerance
    {
        public readonly float Min, Max;
        public Tolerance(float min, float max)
        {
            if (!Rules.Finite(min) || !Rules.Finite(max) || max < min) throw new ArgumentException("Tolerance");
            Min = min; Max = max;
        }
        public bool Allows(float value) => Min <= value && value <= Max;
    }

    public struct PlantSpecies
    {
        public byte Id;
        public string Name;
        public GrowthForm Form;
        public Rooting Support;
        public Tolerance Soil, Fertility, Moisture, Light, Slope, Elevation, Salt, Temperature, Depth;
        public float Height, Spread, Dispersal; // adult height, crown radius, local propagule reach in metres
        public byte Fruit, Seeds, Nectar, Leaves; // yield at maturity, 0..255
    }

    public enum Creature : byte
    {
        None, Bee, Moth, Butterfly, Fly, Beetle, Cricket, Ant, Spider, Snail, Frog,
        Lizard, Snake, Fish, Crab, Hare, Rodent, Deer, Goat, Boar, Songbird, Waterbird,
        Raptor, Owl, Bat, Fox, Cat, Wolf, Otter, Weasel, Turtle, Gull, Dragonfly
    }

    [Flags]
    public enum Diet : ushort
    {
        None = 0, Fruit = 1, Seeds = 2, Nectar = 4, Leaves = 8, Litter = 16,
        Grass = 32, Roots = 64, Insects = 128, Fish = 256, SmallPrey = 512, LargePrey = 1024
    }
    public enum Behaviour : byte { Graze, Browse, Pollinate, Scavenge, Hunt, Stalk, Fish, Forage, Filter }

    public struct AnimalSpecies
    {
        public byte Id;
        public string Name;
        public Creature Form;
        public Rooting Habitat;
        public Diet Eats;
        public ulong Prey, HuntedBy; // bit 1UL << species id
        public Refuge Home;
        public Behaviour Activity;
        public byte Awake, Sleep; // [awake, sleep) local hours, may wrap midnight
        public Tolerance Moisture, Canopy, Temperature;
        // Anterior-to-posterior body length excluding appendages, then forage and water
        // distances in metres, then food units per animal per survey period.
        public float Length, Radius, WaterRange, Demand;
    }

    // Explicit ids. Entry zero is reserved for an empty cell.
    public static partial class FieldGuide
    {
        public static int PlantCount => Flora.Length - 1;
        public static int AnimalCount => Fauna.Length - 1;
        public static PlantSpecies Plant(int id) => Flora[id];
        public static AnimalSpecies Animal(int id) => Fauna[id];
        // Whole centimetres and percentages in the tables, metres and fractions in the contract.
        static Tolerance Hundredths((int Min, int Max) pair) => new(pair.Min * 0.01f, pair.Max * 0.01f);
        static Tolerance Whole((int Min, int Max) pair) => new(pair.Min, pair.Max);

        static readonly AnimalSpecies[] Fauna = { default };
    }
}
