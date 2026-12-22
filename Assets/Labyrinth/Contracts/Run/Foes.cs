using System;

namespace Labyrinth.Contracts
{
    public enum FoeKind : byte { Briar, Moth, Rat, Sentinel, Acolyte, Hound, Rival, Hunter, Warden, Porter, Count }

    // Rest is asleep at home. Every blow passes through Windup, which the
    // crew can see and hear, and then through Recover, which they can use.
    public enum FoeState : byte
    {
        Rest, Prowl, Notice, Chase, Windup, Strike, Recover, Stunned, Flee, Dead,
        Sweep, Slam, Charge, Summon, Exposed, Count
    }

    public readonly struct FoeCard
    {
        public readonly string Name, Tell;
        public readonly short Health;
        public readonly byte Harm, Windup, Strike, Recover, Coins;
        public readonly float Pace, Sight, Reach, Lunge, Radius, Height;
        public FoeCard(string name, string tell, short health, byte harm, float pace, float sight, float reach, float lunge,
                       byte windup, byte strike, byte recover, float radius, float height, byte coins)
        {
            Name = name; Tell = tell; Health = health; Harm = harm; Pace = pace; Sight = sight; Reach = reach;
            Lunge = lunge; Windup = windup; Strike = strike; Recover = recover; Radius = radius; Height = height; Coins = coins;
        }
    }

    public static class Foes
    {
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
        };

        public static FoeCard Card(FoeKind kind) => cards[(int)kind];
        public static bool Folk(FoeKind kind) => kind is FoeKind.Acolyte or FoeKind.Rival or FoeKind.Porter;

        static Foes()
        {
            if (cards.Length != (int)FoeKind.Count) throw new InvalidOperationException("Missing foe card");
        }
    }

    public struct Foe
    {
        public FoeKind Kind;
        public FoeState State;
        public byte Hits;       // a bit per seat already hurt by this blow
        public short Health, Timer, Home; // ticks left in the state, bay or -1
        public sbyte Target;    // seat, or -1
        public bool Woken;      // came with the treasure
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
    }
}
