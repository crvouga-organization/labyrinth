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
        public const int HunterAwayLate = 38 * Hz, HunterStart = 30 * Hz; // the same from the second edition

        // Which of the woken lairs give something up, for a crew of this size,
        // and one in how many of those comes looking for the treasure.
        public static bool Rises(int lair, int crew) => (lair + 1) * (3 + crew) / 7 > lair * (3 + crew) / 7;
        public static int Seekers(int crew) => crew > 2 ? 2 : crew == 2 ? 3 : 4;
        public const float HunterProwl = 2.1f, HunterChase = 4.35f, HunterAwake = 4.7f;

        // The boss
        public const short WardenHealth = 110;
        public const byte WardenStill = 110;      // ticks his weakness holds him
        public const short WardenWary = 16 * Hz;  // before it can work again

        // The carrier
        public const float HeavyPace = .86f;
        public const int ThirstBeat = 24 * Hz;

        public const int NearFoes = 46;           // metres within which foes think

        // The maze itself
        public const int Ladders = 4, LadderGain = 5; // let down from the far side of a wall, courts saved
        public const float ClimbPace = 2.6f;      // m/s up a rope or a ladder
        public const float BankHeight = 1.1f;     // of a dry step in the undercroft
        public const int Risers = 4, RiserPace = 7, LongestDetour = 26; // walls that come up, seconds a court, courts
        public const float SafeDrop = 2.75f, HeartDrop = .9f; // metres fallen for nothing, and for each half heart after
        public const byte SnareTicks = 40;        // held by a root or a cold hand
        public const byte SnareRest = 45, SnareRestAwake = 110; // before the same roots can take hold again
        public const int Doze = 3 * Hz, DozeAwake = 2 * Hz; // standing where one should not
        public const int Graves = 14, PryTicks = 5 * Hz;       // tombs that open, and how long that takes one pair of hands
        public const float PryDin = 12, PryMore = 6;           // metres a lid is heard, and for every further pair of hands
        public const float PryTell = .55f;                     // of the way open, whoever lies there lets it be known
        public const byte RiseTicks = 42;                      // from the lid sliding off to the owner standing
        public const int SurgePeriod = 58 * Hz, SurgePeriodAwake = 38 * Hz, SurgeRoar = 5 * Hz, SurgeLength = 9 * Hz;
        public const int HushMost = 900, HushRun = 7, HushEase = 2, FlyTicks = 7 * Hz, FlyWarn = 40, FlyAwake = 12 * Hz;
        public const int SurgeBeat = 75, PageBeat = 40; // from one hurt to the next, in the water and among the books
        public const int SurgeBreath = 105;       // under way before the water starts to hurt
        public const float SurgeDeep = .85f;
        public const int FireBeat = 11 * Hz;      // sitting still beside a fire for half a heart, up to three quarters
        public const float FireReach = 3.4f;
        public const byte Embers = 6;             // mended by the fire that burns where the Warden stood
        public const byte LeastHealth = 6;        // however much of it was promised away
        public const int WaveFirst = 50 * Hz, WaveEvery = 60 * Hz, Waves = 4, WaveCrowd = 3; // what gets up on the way out, and how many near by are enough
        public const int InnerFires = 75, OuterFires = 210; // seconds after the treasure moves
    }
}
