using System;

namespace Labyrinth.Contracts
{
    public enum FoeKind : byte
    {
        Briar, Moth, Rat, Sentinel, Acolyte, Hound, Rival, Hunter, Warden, Porter,
        Pilferer, Tethered, Listener, Lurker, Crawler, Crier, Doorward, FeverSac, FalseCoffer,
        Rootmother, Weaver, PaleMother, Carillon, BlindKing,
        Count // a death also names its cause with this, so it stays under Harm.None
    }

    // Rest is asleep at home. Every blow passes through Windup, which the
    // crew can see and hear, and then through Recover, which they can use.
    public enum FoeState : byte
    {
        Rest, Prowl, Notice, Chase, Windup, Strike, Recover, Stunned, Flee, Dead,
        Sweep, Slam, Charge, Summon, Exposed,
        // Out of reach on a wall, in the air, under the water, and lying
        // where a friend may still raise it.
        Cling, Leap, Sunk, Fallen, Raise,
        // Bosses: something sent from afar, a wait in the air, and the dive that follows.
        Cast, Hover, Swoop, Count
    }

    public readonly struct FoeCard
    {
        public readonly string Name, Tell;
        public readonly short Health;
        public readonly byte Harm, Windup, Strike, Recover, Coins;
        public readonly float Pace, Sight, Reach, Lunge, Radius, Height;
        // Torso above the feet, in metres. Both crews and their
        // companions aim and check the line of a blow at this height.
        public float AimHeight => MathF.Min(1, Height * .6f);
        public FoeCard(string name, string tell, short health, byte harm, float pace, float sight, float reach, float lunge,
                       byte windup, byte strike, byte recover, float radius, float height, byte coins)
        {
            Name = name; Tell = tell; Health = health; Harm = harm; Pace = pace; Sight = sight; Reach = reach;
            Lunge = lunge; Windup = windup; Strike = strike; Recover = recover; Radius = radius; Height = height; Coins = coins;
        }
    }

    // Lands three ticks before the end of the wind-up.
    public readonly struct BossBlow
    {
        public const int Lands = 3;
        public readonly byte Windup, Harm, Recover;
        public readonly float Reach, Arc; // metres from the middle of the boss, cosine of the half angle
        public BossBlow(byte windup, float reach, byte harm, float arc, byte recover)
        {
            Windup = windup; Reach = reach; Harm = harm; Arc = arc; Recover = recover;
        }
    }

    public static class Foes
    {
        // Time from a hound lying down to all four feet bearing weight, in ticks.
        public const int HoundRise = 3 * Rules.Hz / 10;

        static readonly FoeCard[] cards =
        {
            new FoeCard("briar", "It shivers, then springs.", 5, 2, 2.1f, 7, 3.1f, 3.4f, 17, 7, 34, .55f, 1.0f, 1),
            new FoeCard("gloam moth", "It wants the lantern, not you.", 2, 1, 3.3f, 15, 1.0f, 0, 9, 4, 30, .35f, 1.9f, 0),
            new FoeCard("cellar rat", "Listen for the scratching.", 1, 1, 4.0f, 9, 1.15f, 1.0f, 10, 5, 24, .28f, .4f, 0),
            new FoeCard("sentinel", "It is stone while you look at it. Look away, roll, then strike.", 8, 4, 3.9f, 17, 1.75f, .7f, 20, 6, 36, .55f, 2.1f, 2),
            new FoeCard("acolyte", "The hand glows before the throw.", 5, 2, 2.9f, 18, 13, 0, 26, 4, 46, .35f, 1.75f, 1),
            new FoeCard("hound", "It drops its head, then leaps.", 4, 2, 5.0f, 20, 2.9f, 3.6f, 15, 7, 30, .42f, .9f, 0),
            new FoeCard("rival", "The cudgel goes back before it comes down.", 9, 2, 4.0f, 26, 1.8f, .6f, 16, 5, 26, .35f, 1.78f, 3),
            new FoeCard("the Hunter", "It growls, crouches, then pounces.", RunRules.HunterResolve, 4, RunRules.HunterChase, 24, 2.9f, 3.4f, 21, 8, 40, .45f, 1.36f, 0),
            new FoeCard("the Drowned Warden", "", RunRules.WardenHealth, 4, 2.7f, 40, 4.0f, 0, 26, 6, 34, 1.0f, 3.3f, 20),
            new FoeCard("Bram the porter", "", 14, 2, 4.4f, 9, 1.8f, 0, 12, 4, 20, .33f, 1.82f, 0),
            new FoeCard("pilferer", "It chatters before it snatches. Hurt it and it drops what it took.", 3, 1, 4.9f, 14, 1.5f, 1.3f, 15, 5, 22, .3f, 1.0f, 1),
            new FoeCard("tethered", "Two on one chain. Each will raise the other, so fell them close together.", 6, 2, 3.3f, 17, 2.4f, 1.3f, 19, 6, 34, .4f, 1.9f, 2),
            new FoeCard("listener", "It is blind. Walk, do not run, and it will pass you by.", 12, 4, 4.7f, 0, 2.7f, 2.4f, 21, 7, 42, .5f, 2.3f, 3),
            new FoeCard("sump eel", "The water swells before it strikes. Keep to the wall.", 8, 3, 1.7f, 0, 2.9f, 2.4f, 21, 8, 46, .42f, .9f, 2),
            new FoeCard("wall crawler", "Dust falls before it does. Look up.", 5, 2, 4.2f, 9, 3.0f, 2.8f, 18, 8, 32, .42f, .7f, 1),
            new FoeCard("crier", "It draws a long breath, then calls the rest. Stop it before it does.", 3, 0, 3.4f, 17, 15, 0, 54, 4, 40, .35f, 1.7f, 2),
            new FoeCard("doorward", "Its shield covers its front and it never leaves its door. Get behind it, or go away.", 14, 4, 2.2f, 9, 2.7f, .9f, 27, 7, 50, .6f, 2.3f, 4),
            new FoeCard("fever sac", "It swells before it bursts. Keep away, or burst it from afar.", 3, 2, 2.3f, 13, 1.9f, 0, 34, 4, 60, .45f, 1.1f, 0),
            new FoeCard("false coffer", "A real coffer does not breathe.", 9, 3, 2.5f, 0, 2.0f, 1.9f, 16, 6, 38, .55f, .9f, 6),
            new FoeCard("the Rootmother", "The ground opens where she points. Step aside, then go in while her arms are still buried.", 124, 3, 1.3f, 40, 4.4f, 0, 34, 6, 46, 1.25f, 3.6f, 20),
            new FoeCard("the Weaver", "It crouches before it leaps, and lands where you were standing.", 70, 3, 3.6f, 40, 2.8f, 6.5f, 26, 12, 40, .95f, 1.9f, 20),
            new FoeCard("the Pale Mother", "Where she has been, you will be slow. Fight her on dry stone.", 118, 4, 1.7f, 40, 4.0f, 0, 36, 6, 44, 1.2f, 2.5f, 20),
            new FoeCard("the Carillon", "Roll through the ring as it reaches you, not away from it.", 118, 4, 2.3f, 40, 3.7f, 0, 36, 6, 44, .95f, 3.4f, 20),
            new FoeCard("the Blind King", "He dives at what he hears. Let him hear you beside a wall.", 116, 3, 2.4f, 40, 3.3f, 0, 34, 6, 40, .9f, 2.4f, 20),
        };

        public static FoeCard Card(FoeKind kind) => cards[(int)kind];
        public static bool Folk(FoeKind kind) => kind is FoeKind.Acolyte or FoeKind.Rival or FoeKind.Porter;

        // Too heavy, or too single-minded, for one hard blow to break off an attack.
        public static bool Stubborn(FoeKind kind) => kind is FoeKind.Warden or FoeKind.Sentinel or FoeKind.Hunter or
            FoeKind.Doorward or FoeKind.Listener || Boss(kind);

        // The six that a run may keep at its heart.
        public static bool Boss(FoeKind kind) => kind == FoeKind.Warden || kind >= FoeKind.Rootmother && kind <= FoeKind.BlindKing;

        // What each of them cannot bear. It is the same on every island, so
        // whoever learns it once knows it.
        public static Ware Bane(FoeKind boss) => boss switch
        {
            FoeKind.Rootmother or FoeKind.Weaver => Ware.Firepot,
            FoeKind.Carillon or FoeKind.BlindKing => Ware.Handbell, _ => Ware.Salt
        };

        // When a boss's blow lands, counted in ticks before the state ends, and
        // how far it goes. The simulation, the pictures and the bots all read this.
        public static BossBlow Blow(FoeKind boss, FoeState state) => state switch
        {
            FoeState.Sweep => boss switch
            {
                FoeKind.Rootmother => new BossBlow(30, 4.7f, 4, -.1f, 30), FoeKind.Weaver => new BossBlow(23, 3.1f, 3, .45f, 26),
                FoeKind.PaleMother => new BossBlow(31, 3.9f, 3, 0, 30), FoeKind.Carillon => new BossBlow(29, 3.9f, 3, 0, 30),
                FoeKind.BlindKing => new BossBlow(27, 3.6f, 4, 0, 28), _ => new BossBlow(29, 4.4f, 3, .05f, 30)
            },
            FoeState.Slam => boss switch
            {
                FoeKind.PaleMother => new BossBlow(37, 4.3f, 5, .1f, 46), FoeKind.Carillon => new BossBlow(39, 4.1f, 5, .35f, 48),
                _ => new BossBlow(40, 5.4f, 5, -2, 44)
            },
            _ => new BossBlow(0, 0, 0, 0, 0)
        };

        // Out of a weapon's way whatever its reach.
        public static bool Hidden(in Foe f) => f.State == FoeState.Sunk || f.State == FoeState.Fallen;

        static Foes()
        {
            if (cards.Length != (int)FoeKind.Count || FoeKind.Count > (FoeKind)Harm.None) throw new InvalidOperationException("Missing foe card");
        }
    }

    public struct Foe
    {
        public FoeKind Kind;
        public FoeState State;
        public byte Hits;       // a bit per seat already hurt by this blow
        public short Health, Timer, Home; // ticks left in the state, bay or -1
        public sbyte Target;    // seat, or -1
        public bool Woken;      // personally alarmed, or raised with the treasure on old charts
        public Point At, Anchor;
        public float Y, Yaw;
        public bool Alive => State != FoeState.Dead;
    }

    public struct Missile
    {
        public byte Kind;       // 0 none, 1 ember, 2 firepot, 3 salt
        public sbyte Owner;     // seat, or -1 for a foe
        public short Life;
        public Point At, Velocity;
        public float Y, Rise;
    }

    public struct Pile
    {
        public Ware Ware;
        public byte Count;
        public Point At;
        public float Y;

        // An item left on the pier lip or ship keeps its fixed bearing
        // even if the launch is abreast of that same point.
        public readonly bool OnLaunch(in Harbor harbor, in BoatPose pose) =>
            pose.Contains(At) && !harbor.OnPier(At) && !harbor.OnShip(At) &&
            MathF.Abs(pose.Floor(At) - Y) <= .002f;
    }
}
