using System;
using static Labyrinth.Contracts.Behaviour;
using static Labyrinth.Contracts.Refuge;
using static Labyrinth.Contracts.Rooting;

namespace Labyrinth.Contracts
{
    public static partial class FieldGuide
    {
        // The same names identify a row and its place in another animal's diet.
        const byte Honeybee = 1, MiningBee = 2, HawkMoth = 3, Skipper = 4, Hoverfly = 5,
                   Midge = 6, Chafer = 7, FieldCricket = 8, Harvester = 9, WoodSnail = 10,
                   ShoreCrab = 11, Minnow = 12, Parrotfish = 13, Mullet = 14, BrownHare = 15,
                   FieldMouse = 16, Dormouse = 17, BarkDeer = 18, CragGoat = 19, RootBoar = 20,
                   Finch = 21, FruitBat = 22, Teal = 23, Terrapin = 24, SeaTurtle = 25,
                   Weaver = 26, Darter = 27, ReedFrog = 28, Skink = 29, Warbler = 30,
                   Pipistrelle = 31, Trout = 32, SeaBass = 33, Heron = 34, Adder = 35,
                   Stoat = 36, RedFox = 37, Wildcat = 38, WoodOwl = 39, Kestrel = 40,
                   ShoreGull = 41, RiverOtter = 42, GreyWolf = 43, Osprey = 44;

        static AnimalSpecies Profile(byte id, string name, Creature form, Rooting habitat, Diet eats,
            Refuge home, Behaviour activity, byte awake, byte sleep, (int, int) moisture,
            (int, int) canopy, (int, int) celsius, float length, float radius, float waterRange,
            float demand, params byte[] prey)
        {
            ulong mask = 0;
            foreach (byte food in prey)
            {
                if (food == 0 || food >= id || food >= 64)
                    throw new InvalidOperationException($"Invalid prey {food} for {name}");
                mask |= 1UL << food;
            }
            return new AnimalSpecies
            {
                Id = id, Name = name, Form = form, Habitat = habitat, Eats = eats, Prey = mask,
                Home = home, Activity = activity, Awake = awake, Sleep = sleep,
                Moisture = Percent(moisture), Canopy = Percent(canopy), Temperature = Whole(celsius),
                Length = length, Radius = radius, WaterRange = waterRange, Demand = demand
            };
        }

        // Declare each feeding link once. Earlier prey make every dependency finite.
        static FieldGuide()
        {
            if (Fauna.Length > 64) throw new InvalidOperationException("Animal IDs exceed the prey mask");
            for (int hunter = 1; hunter < Fauna.Length; hunter++)
            {
                if (Fauna[hunter].Id != hunter) throw new InvalidOperationException($"Animal at {hunter}");
                for (int food = 1; food < hunter; food++)
                    if ((Fauna[hunter].Prey & (1UL << food)) != 0)
                        Fauna[food].HuntedBy |= 1UL << hunter;
            }
        }

        // Refuge, activity, local waking and sleeping hours, moisture %, canopy %, °C.
        // Body length m, foraging radius m, water range m, food units per animal, prey.
        static readonly AnimalSpecies[] Fauna =
        {
            default,

            // Flowers, fallen foliage and seeds support the first insect cohorts.
            Profile(Honeybee, "Amber honeybee", Creature.Bee, Tree, Diet.Nectar,
                Hive, Pollinate, 7, 18, (21,86), (12,91), (10,35),
                .014f, 188, 160, .7f),
            Profile(MiningBee, "Sand mining bee", Creature.Bee, Sand | Soil, Diet.Nectar,
                Burrow, Pollinate, 8, 17, (9,59), (0,37), (8,33),
                .011f, 96, 88, .5f),
            Profile(HawkMoth, "Moon hawkmoth", Creature.Moth, Tree | Litter, Diet.Nectar,
                Hollow, Pollinate, 18, 5, (29,93), (10,97), (10,34),
                .048f, 140, 100, 1.1f),
            Profile(Skipper, "Saffron skipper", Creature.Butterfly, Soil | Bank | Tree, Diet.Nectar,
                Roost, Pollinate, 8, 17, (23,82), (0,60), (9,32),
                .023f, 84, 68, .6f),
            Profile(Hoverfly, "Glass hoverfly", Creature.Fly, Tree | Rock, Diet.Nectar,
                Hollow, Pollinate, 7, 18, (24,94), (0,76), (6,32),
                .012f, 64, 52, .45f),
            Profile(Midge, "Reed midge", Creature.Fly, Marsh | StillWater | Stream, Diet.Litter,
                Pool, Filter, 16, 23, (76,100), (0,85), (4,34),
                .006f, 36, 12, .3f),
            Profile(Chafer, "Bronze leaf chafer", Creature.Beetle, Litter | Soil, Diet.Litter | Diet.Leaves,
                Burrow, Scavenge, 16, 6, (34,96), (12,100), (6,33),
                .021f, 28, 24, .9f),
            Profile(FieldCricket, "Rye cricket", Creature.Cricket, Soil | Litter, Diet.Grass | Diet.Seeds,
                Burrow, Forage, 15, 4, (14,79), (0,65), (8,35),
                .024f, 32, 28, .8f),
            Profile(Harvester, "Russet harvester ant", Creature.Ant, Soil | Sand, Diet.Seeds,
                Nest, Forage, 6, 18, (9,68), (0,53), (9,36),
                .007f, 24, 20, .35f),
            Profile(WoodSnail, "Banded wood snail", Creature.Snail, Litter | Rock | Masonry, Diet.Leaves | Diet.Litter,
                Hollow, Browse, 17, 8, (49,100), (12,100), (5,30),
                .042f, 12, 12, 1.3f),

            // Shore wrack, benthic detritus and submerged leaves sustain separate aquatic webs.
            Profile(ShoreCrab, "Red claw shore crab", Creature.Crab, Sand | Marsh | Sea, Diet.Litter | Diet.Leaves,
                Burrow, Scavenge, 15, 6, (42,100), (0,79), (8,35),
                .068f, 36, 20, 2.6f),
            Profile(Minnow, "Brook minnow", Creature.Fish, Stream | StillWater, Diet.Leaves | Diet.Litter,
                Pool, Graze, 5, 20, (80,100), (0,94), (4,31),
                .083f, 48, 8, 2.1f),
            Profile(Parrotfish, "Jade parrotfish", Creature.Fish, Sea, Diet.Leaves,
                Pool, Graze, 6, 18, (88,100), (0,45), (18,35),
                .16f, 64, 8, 4.6f),
            Profile(Mullet, "Silver shoal mullet", Creature.Fish, Sea, Diet.Litter | Diet.Leaves,
                Pool, Filter, 5, 20, (84,100), (0,55), (6,34),
                .19f, 96, 8, 5.1f),

            // Grazers, browsers and seed carriers.
            Profile(BrownHare, "Fallow hare", Creature.Hare, Soil | Sand, Diet.Grass | Diet.Leaves,
                Lair, Graze, 16, 8, (13,75), (0,51), (4,31),
                .46f, 116, 100, 12),
            Profile(FieldMouse, "Meadow mouse", Creature.Rodent, Soil | Litter, Diet.Seeds | Diet.Roots,
                Burrow, Forage, 16, 8, (14,84), (0,76), (3,33),
                .094f, 32, 28, 2.8f),
            Profile(Dormouse, "Hazel dormouse", Creature.Rodent, Tree | Litter, Diet.Fruit | Diet.Seeds,
                Hollow, Forage, 17, 7, (31,90), (23,100), (5,29),
                .11f, 56, 40, 3.2f),
            Profile(BarkDeer, "Laurel deer", Creature.Deer, Soil | Litter | Tree, Diet.Leaves | Diet.Fruit | Diet.Grass,
                Lair, Browse, 4, 20, (29,92), (16,98), (4,32),
                1.12f, 228, 184, 46),
            Profile(CragGoat, "Slate horn goat", Creature.Goat, Rock | Soil, Diet.Grass | Diet.Leaves,
                Lair, Graze, 5, 19, (8,67), (0,49), (1,30),
                1.03f, 196, 180, 39),
            Profile(RootBoar, "Bristle boar", Creature.Boar, Soil | Litter, Diet.Roots | Diet.Seeds | Diet.Fruit,
                Lair, Forage, 17, 7, (31,94), (18,97), (5,33),
                1.18f, 212, 148, 54),
            Profile(Finch, "Russet finch", Creature.Songbird, Tree | Soil, Diet.Seeds | Diet.Fruit,
                Nest, Forage, 5, 19, (14,84), (3,79), (4,31),
                .135f, 124, 96, 3.3f),
            Profile(FruitBat, "Orchard flying fox", Creature.Bat, Tree, Diet.Fruit | Diet.Nectar,
                Roost, Forage, 18, 5, (42,98), (28,100), (17,35),
                .21f, 340, 280, 9.4f),
            Profile(Teal, "Barred teal", Creature.Waterbird, Marsh | Bank | StillWater, Diet.Seeds | Diet.Leaves,
                ReedBed, Filter, 5, 20, (63,100), (0,65), (4,32),
                .36f, 160, 60, 10),
            Profile(Terrapin, "Pond terrapin", Creature.Turtle, StillWater | Stream, Diet.Leaves | Diet.Seeds,
                Pool, Graze, 7, 18, (80,100), (0,68), (10,33),
                .24f, 44, 12, 6.5f),
            Profile(SeaTurtle, "Olive sea turtle", Creature.Turtle, Sea, Diet.Leaves,
                Pool, Graze, 6, 19, (88,100), (0,32), (18,35),
                .84f, 220, 12, 29),

            // Refuge, activity, local waking and sleeping hours, moisture %, canopy %, °C.
            // Body length m, foraging radius m, water range m, food units per animal, prey.
            Profile(Weaver, "Copper orb weaver", Creature.Spider, Tree | Rock | Masonry, Diet.Insects,
                Hollow, Hunt, 15, 7, (23,95), (0,92), (6,33),
                .018f, 12, 12, 1.1f, Honeybee, MiningBee, Hoverfly, Midge, Harvester),
            Profile(Darter, "Blue fen darter", Creature.Dragonfly, Marsh | StillWater | Stream | Bank, Diet.Insects,
                ReedBed, Hunt, 8, 19, (62,100), (0,56), (9,34),
                .057f, 76, 24, 1.8f, Hoverfly, Midge, Skipper),
            Profile(ReedFrog, "Bell frog", Creature.Frog, Marsh | StillWater | Bank | Stream, Diet.Insects,
                Pool, Hunt, 16, 6, (70,100), (0,88), (7,33),
                .081f, 36, 16, 2.7f, Midge, Chafer, FieldCricket, Hoverfly),
            Profile(Skink, "Sun skink", Creature.Lizard, Rock | Masonry | Soil, Diet.Insects,
                Hollow, Hunt, 8, 18, (9,73), (0,61), (11,36),
                .17f, 36, 32, 2.5f, Harvester, FieldCricket, Chafer, Hoverfly),
            Profile(Warbler, "Thorn warbler", Creature.Songbird, Tree | Bank, Diet.Insects,
                Nest, Hunt, 5, 19, (26,93), (13,91), (6,32),
                .12f, 132, 108, 4, Hoverfly, Midge, Skipper, FieldCricket, Chafer),
            Profile(Pipistrelle, "Dusk pipistrelle", Creature.Bat, Tree | Rock | Masonry, Diet.Insects,
                Roost, Hunt, 18, 6, (18,96), (0,100), (6,33),
                .054f, 260, 228, 3.2f, HawkMoth, Midge, Chafer),
            Profile(Trout, "Freckled trout", Creature.Fish, Stream | StillWater, Diet.Fish | Diet.Insects,
                Pool, Hunt, 5, 20, (80,100), (0,91), (3,21),
                .32f, 92, 8, 9, Minnow, Midge, Darter),
            Profile(SeaBass, "Channel bass", Creature.Fish, Sea, Diet.Fish,
                Pool, Hunt, 4, 21, (82,100), (0,61), (6,34),
                .58f, 164, 12, 16, Mullet, Parrotfish),
            Profile(Heron, "Pale reed heron", Creature.Waterbird, Marsh | Bank | Tree, Diet.Fish | Diet.SmallPrey,
                Nest, Fish, 5, 20, (44,100), (0,77), (5,33),
                .82f, 268, 124, 14, Minnow, ReedFrog, ShoreCrab),
            Profile(Adder, "Fern adder", Creature.Snake, Rock | Soil | Litter, Diet.SmallPrey,
                Den, Stalk, 14, 23, (19,88), (0,91), (10,34),
                .71f, 68, 52, 5, FieldMouse, Dormouse, ReedFrog, Skink),
            Profile(Stoat, "White bib weasel", Creature.Weasel, Soil | Rock | Litter, Diet.SmallPrey,
                Burrow, Hunt, 14, 6, (18,84), (0,87), (3,27),
                .24f, 128, 96, 7, FieldMouse, Dormouse, Skink),
            Profile(RedFox, "Coast fox", Creature.Fox, Soil | Sand | Rock, Diet.SmallPrey,
                Den, Hunt, 16, 8, (11,83), (0,82), (3,31),
                .62f, 284, 216, 18, BrownHare, FieldMouse, Dormouse, Finch, ShoreCrab),
            Profile(Wildcat, "Striped forest cat", Creature.Cat, Tree | Rock | Litter, Diet.SmallPrey,
                Lair, Stalk, 16, 7, (27,95), (15,100), (6,33),
                .53f, 216, 160, 15, FieldMouse, Dormouse, Finch, Warbler, Skink),
            Profile(WoodOwl, "Oak owl", Creature.Owl, Tree | Rock | Masonry, Diet.SmallPrey,
                Hollow, Hunt, 18, 6, (17,93), (5,100), (3,30),
                .37f, 316, 260, 11, FieldMouse, Dormouse, ReedFrog, Pipistrelle),
            Profile(Kestrel, "Red crag kestrel", Creature.Raptor, Rock | Tree | Masonry, Diet.SmallPrey | Diet.Insects,
                Nest, Hunt, 6, 19, (9,80), (0,70), (4,33),
                .33f, 380, 312, 12, FieldMouse, Skink, Finch, FieldCricket, Darter),
            Profile(ShoreGull, "Slate gull", Creature.Gull, Sand | Rock | Bank, Diet.Fish | Diet.SmallPrey,
                Nest, Forage, 5, 21, (15,100), (0,41), (3,34),
                .49f, 320, 248, 13, Mullet, Minnow, ShoreCrab, WoodSnail),
            Profile(RiverOtter, "Silver river otter", Creature.Otter, Bank | Stream | Rock, Diet.Fish | Diet.SmallPrey,
                Den, Fish, 16, 8, (42,100), (0,92), (4,31),
                .79f, 260, 52, 24, Minnow, Trout, ReedFrog, ShoreCrab),
            Profile(GreyWolf, "Ridge wolf", Creature.Wolf, Rock | Soil | Litter, Diet.LargePrey | Diet.SmallPrey,
                Den, Hunt, 16, 9, (17,84), (0,86), (2,26),
                1.26f, 512, 416, 45, BarkDeer, CragGoat, RootBoar, BrownHare),
            Profile(Osprey, "Crested fish hawk", Creature.Raptor, Tree | Rock, Diet.Fish,
                Nest, Fish, 6, 19, (18,95), (0,78), (5,33),
                .59f, 440, 348, 19, Trout, Mullet, Parrotfish),
        };
    }
}
