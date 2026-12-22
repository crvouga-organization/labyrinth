namespace Labyrinth.Contracts
{
    // Every number that sets the length or difficulty of a run. Times are in
    // 30 Hz ticks unless named otherwise, distances in metres.
    public static class RunRules
    {
        const int Hz = Rules.Hz;

        // Hunters
        public const byte Health = 10, MostHealth = 14;
        public const int Pockets = Rules.Slots;
        public const ushort StartCoins = 12, MostCoins = 999;
        public const int StartOil = 210 * Hz, MostOil = 600 * Hz, Flask = 150 * Hz;
        public const byte DodgeTicks = 9, DodgeRest = 27, Mercy = 24;
        public const byte Returning = 255; // back from a lost connection and not yet moving
        public const float DodgeSpeed = 8.6f, SwingPace = .55f;
        public const int Bleed = 25 * Hz;
        public const byte ClimbTicks = 75;
        public const byte RestHealth = 5;
        public const ushort PoisonBeat = 6 * Hz;

        // Threat rises once a day, and again when the treasure moves.
        public const int MostThreat = 5;
        public static float FoeHealth(int threat, int crew) => (1 + .14f * (threat - 1)) * (1 + .4f * (crew - 1));
        public static float FoePace(int threat) => 1 + .035f * (threat - 1);
        public const int NightHounds = 2;         // on the island after the first night
        public const int Respawn = 5 * 60 * Hz;   // a cleared passage stays quiet this long

        // The hunter that cannot be killed
        public const byte HunterResolve = 9;      // wounds before it withdraws
        public const int HunterAway = 55 * Hz, HunterAwayAwake = 22 * Hz;
        public const float HunterProwl = 2.1f, HunterChase = 4.35f, HunterAwake = 4.7f;

        // The boss
        public const short WardenHealth = 110;
        public const byte WardenStill = 110;      // ticks his weakness holds him
        public const short WardenWary = 16 * Hz;  // before it can work again

        // The carrier
        public const float HeavyPace = .86f;
        public const int ThirstBeat = 24 * Hz;

        public const int NearFoes = 46;           // metres within which foes think
    }
}
