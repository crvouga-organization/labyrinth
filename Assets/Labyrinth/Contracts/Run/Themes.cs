using System;

namespace Labyrinth.Contracts
{
    // What one kind of island does to a run. The rules read the numbers, the
    // words say them out loud, and whoever draws the island reads the rest.
    public readonly struct ThemeCard
    {
        public readonly string Name, Omen, Rule, Folk; // title, what you see, what it costs, who is affected
        public readonly sbyte Dear;         // percent on every price
        public readonly byte Burn;          // lantern oil used a tick
        public readonly float Sight, Noise; // how far foes see, and how far they hear a runner
        public readonly bool Cold;          // warmth runs out in the open, and shallow water bears weight
        public readonly byte Pools;         // standing water on the road
        public readonly bool Overgrown;     // finds are shut in by brambles
        public readonly bool Toll, Masked;
        public readonly FoeKind Day, Night; // what walks the island, and what joins it after dusk
        public readonly byte Days, Nights;  // how many of each
        public readonly Ware Plenty, Also, Scarce;
        public readonly float Rain, Mist, Snow, Ash; // for the sky and the ground, 0 to 1
        public ThemeCard(string name, string omen, string rule, string folk, FoeKind day, byte days, FoeKind night, byte nights,
                         Ware plenty, Ware also, Ware scarce, int dear = 0, byte burn = 1, float sight = 1, float noise = 1,
                         bool cold = false, byte pools = 0, bool overgrown = false, bool toll = false, bool masked = false,
                         float rain = 0, float mist = 0, float snow = 0, float ash = 0)
        {
            Name = name; Omen = omen; Rule = rule; Folk = folk; Day = day; Days = days; Night = night; Nights = nights;
            Plenty = plenty; Also = also; Scarce = scarce; Dear = (sbyte)dear; Burn = burn; Sight = sight; Noise = noise;
            Cold = cold; Pools = pools; Overgrown = overgrown; Toll = toll; Masked = masked;
            Rain = rain; Mist = mist; Snow = snow; Ash = ash;
        }
    }

    public static class Themes
    {
        // In the order of Theme. The first three also belong to the first edition.
        static readonly ThemeCard[] cards =
        {
            new ThemeCard("Plague-struck", "Half the doors are chalked and nobody rings the bell.",
                "Bites and claws carry fever. A tonic or a fire breaks it. A herb mask keeps it out.",
                "Bread is spoiled and cures cost more. After dusk the swollen ones walk the road. Do not let them close.",
                FoeKind.Rat, 2, FoeKind.FeverSac, 2, Ware.Tonic, Ware.Honey, Ware.Bread, mist: .25f),
            new ThemeCard("Haunted", "The graves on the hill are open, and swept.",
                "Lanterns burn twice as fast. Grave salt does the dead three times the harm.",
                "After dusk they walk the road. Salt is cheap, and nobody will say why.",
                FoeKind.Moth, 1, FoeKind.Acolyte, 3, Ware.Salt, Ware.Handbell, Ware.Flask, burn: 2, mist: .6f),
            new ThemeCard("Overgrown", "The hedge has come out of the maze and down the hill.",
                "Brambles have shut the best finds in. Burn them, or cut with an axe or a billhook.",
                "Honey and fire are cheap. Briars sit beside the paths and look like nothing.",
                FoeKind.Briar, 4, FoeKind.Briar, 1, Ware.Firepot, Ware.Honey, Ware.Flask, overgrown: true),
            new ThemeCard("Pirate-held", "A black sail is drying on the church roof.",
                "Pirates hold the town gate. Pay the toll, or run past three cudgels.",
                "Everything costs a third more. They will all want what you carry out.",
                FoeKind.Rival, 3, FoeKind.Rival, 1, Ware.Rum, Ware.Smokepot, Ware.Bandage, dear: 33, toll: true),
            new ThemeCard("Flooded", "It has rained since Tuesday. Nobody says which Tuesday.",
                "Pools lie over the road. Wading is slow and hounds hear it. Planks bridge a pool for good.",
                "Fire only smoulders in this rain. The builder is doing very well.",
                FoeKind.Rat, 2, FoeKind.Hound, 2, Ware.Planks, Ware.Rope, Ware.Firepot, noise: 1.3f, pools: 5, rain: .85f, mist: .3f),
            new ThemeCard("Frozen", "The brook has stopped in the middle of a sentence.",
                "Cold creeps in outdoors. Fires, broth, rum and a cloak keep it off. Shallow water bears your weight.",
                "Wool and broth are plentiful. The wolves hunt by day, and will not step on ice.",
                FoeKind.Hound, 3, FoeKind.Hound, 2, Ware.Broth, Ware.Cloak, Ware.Honey, cold: true, snow: 1),
            new ThemeCard("Ashen", "The mountain is smoking, and the washing is grey.",
                "Ash hides you as well as them. Walk, and little sees you. Run, and everything hears.",
                "Half the town has sailed. Whoever stayed sells cheap and looks at the sky.",
                FoeKind.Sentinel, 1, FoeKind.Moth, 3, Ware.Flask, Ware.Smokepot, Ware.Broth, dear: -10, sight: .55f, noise: 1.8f, ash: 1, mist: .8f),
            new ThemeCard("The Feast of Masks", "Paper lanterns, a drum, and nobody has a face.",
                "One trader is not who the mask says. What they sell is swill. The board tells you how to know them.",
                "Food is free tonight and prices are low. After dusk some guests do not take the mask off.",
                FoeKind.Rat, 1, FoeKind.Acolyte, 4, Ware.Bread, Ware.Rum, Ware.Tonic, dear: -25, masked: true),
        };

        public static ThemeCard Card(Theme theme) => cards[(int)theme];

        static Themes()
        {
            if (cards.Length != (int)Theme.Count) throw new InvalidOperationException("Missing theme card");
        }
    }

    // Numbers for the island. Times in 30 Hz ticks, distances in metres.
    public static class IslandRules
    {
        const int Hz = Rules.Hz;
        public const int MostWarmth = 240 * Hz, Freeze = 9 * Hz;    // a full body of heat, then a point each
        public const float NightCold = 1.6f, LanternWarmth = .7f, CloakWarmth = .35f, IceDepth = Waters.IceDepth;
        public const float WadePace = .58f, PoolDeep = .34f;
        public const int MostMates = 2, Wage = 3;
        public const int MostSnares = 8, MostErrands = 5, MostPlaces = 8, Hides = 4;
        public const float AmbushSight = 13;   // from cover, until something moves
        public const int AmbushTell = 42, PackEvery = 50 * Hz, MostPack = 4;
        public const short Song = 13 * Hz, SmokeLife = 11 * Hz;
        public const int FullLoad = 150 * Hz, GreedBeat = 22 * Hz; // held, and hungry
        public const int GuardRest = 10 * Hz; // before a buckler can stop another blow
        public const int DayCost = 8;     // percent dearer each day
    }
}
