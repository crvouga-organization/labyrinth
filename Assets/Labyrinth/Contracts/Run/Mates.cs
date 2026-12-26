using System;

namespace Labyrinth.Contracts
{
    // Whoever walks with the crew. They all move as a porter does. What they
    // are, and what they will do when the treasure moves, is kept here.
    public enum MateKind : byte { None, Bram, Issa, Corin, Wren, Perrin, Friend, Count }

    // What a hire gives away about themselves. Honest people may do one of
    // these. Whoever serves the maze does two.
    [Flags] public enum Sign : byte { None = 0, Free = 1, Cuffs = 2, Oath = 4, All = 7 }

    public readonly struct MateCard
    {
        public readonly string Name, Gift;    // what they are good for
        public readonly Person Who;
        public readonly short Health;
        public readonly byte Harm, Windup, Recover, Fee, Wage; // coins to hire and at every dawn
        public readonly float Pace, Reach;
        public MateCard(string name, string gift, Person who, short health, byte harm, byte windup, byte recover, byte fee, byte wage,
                        float pace, float reach)
        {
            Name = name; Gift = gift; Who = who; Health = health; Harm = harm; Windup = windup; Recover = recover;
            Fee = fee; Wage = wage; Pace = pace; Reach = reach;
        }
    }

    public static class Mates
    {
        // The same person at the quay and on the road.
        public const ulong IssaFace = 0x5b;
        // A companion’s Mind.Phase during recovery when a committed
        // thrust has to stop short. Zero keeps the ordinary follow-through.
        public const byte Withheld = 1;

        public const int Hired = 2, Party = 5;    // for coins, and with everybody who came for love
        public const float Close = 6;             // near enough to help
        public const int Satchel = 8, MendBeat = 16 * Rules.Hz; // points of health Wren carries each day
        static readonly MateCard[] cards =
        {
            default,
            new MateCard("Bram", "Carries. Takes a corner of the load, and will lift one of you, once.", Person.Count, 16, 2, 12, 20, 11, 0, 4.4f, 1.8f),
            new MateCard("Issa", "Fights. Nobody better, and never for nothing. Four coins at every dawn.", Person.Issa, 22, 3, 10, 14, 9, 4, 4.6f, 2.2f),
            new MateCard("Corin", "Guides. Sees who is waiting by the road, and knows the way to the gates.", Person.Corin, 10, 1, 12, 24, 8, 0, 4.8f, 1.7f),
            new MateCard("Wren", "Lights and mends. Spares your oil, and has a satchel for the hurt.", Person.Wren, 9, 1, 14, 30, 7, 0, 4.5f, 1.5f),
            new MateCard("Perrin", "Is seven.", Person.Perrin, 6, 0, 20, 30, 0, 0, 3.6f, 0),
            new MateCard("a friend from the town", "Came down to the quay for you.", Person.Count, 14, 3, 12, 20, 0, 0, 4.4f, 2),
        };
        public static MateCard Card(MateKind kind) => cards[(int)kind];

        // What each says to three questions, plainly and otherwise.
        static readonly string[,] says =
        {
            // The price, wrists, and why. Honest first in each pair.
            { "Nine now and four at dawn. If I die you may keep the change.", "Nothing. Not until we are out. I like the look of you.",
              "Rope scars, a dog, and a bad tattoo of a better dog. Look all you like.", "They're cold. Leave my cuffs where they are.",
              "My sister went in at midsummer. I want the thing that did it to see my face.", "I only want to help. I swear it on my mother's life." },
            { "Eight coins. I've a roof with a hole in it, and it's going to rain.", "Put your purse away. You can settle with me after.",
              "Ink, mostly. That one's a map of my own kitchen. I get lost easily when I'm not working.", "An old burn. It isn't pretty. Shall we go?",
              "I mapped half of it for a man who never paid. I'd like to finish it.", "Because it's right. On my mother's life, that's all it is." },
            { "Seven, please. The lamp oil is four of that. I did ask if there was a cheaper oil.", "Oh, nothing! It's enough just to be asked.",
              "Just soot. And a bracelet, but that's string, and it's blue. See?", "I'd rather keep my gloves on. If that's all right.",
              "I'm frightened of the dark. I thought I'd do something about it.", "I want to see you get there. I swear on my mother's life I do." },
        };
        public static string Says(MateKind who, int question, bool sign) => says[(int)who - (int)MateKind.Issa, question * 2 + (sign ? 1 : 0)];
        public static readonly string[] Greets =
        {
            "You look like somebody who needs somebody standing in front of them.",
            "You've got the map upside down. I'm not judging. I'm available.",
            "Hello. I carry the light. I'm very good at it. You just hold it up.",
        };

        static Mates()
        {
            if (cards.Length != (int)MateKind.Count) throw new InvalidOperationException("Missing companion");
        }
    }

    public struct Mate
    {
        public MateKind Kind;
        public short Foe;       // the body that walks
        public byte Mood;       // Mates.With and so on
        public ushort Rest;     // ticks before they can help again
        public byte Left;       // points of health in the satchel
        public const byte With = 0, Turning = 1, Turned = 2, Gone = 3;
        public bool Here => Kind != MateKind.None && Mood <= Turning;
    }

    // What changes overnight. A run draws an order for them, so waiting has
    // a price that somebody can read before paying it.
    public enum Dawn : byte { Hounds, Raiders, Prices, Thief, Healer, Builder, Graves, Fog, Count }

    public static class Dawns
    {
        static readonly (string Was, string Will)[] cards =
        {
            ("The hounds have stopped waiting for dark.", "the hounds will hunt by day"),
            ("A black boat came in the night. Two more hunters are ashore.", "more rivals will land"),
            ("Bread went up. So did everything else.", "prices will rise by a quarter"),
            ("Somebody has been through {looted}.", "somebody else will have searched {looted}"),
            ("Odile has gone to the next village, where people listen.", "the healer will have left"),
            ("Pim has packed the yard and sailed. The boards are numbered.", "the builder will have sailed"),
            ("There were footprints in the road this morning. Bare ones.", "the dead will walk the road at night"),
            ("Fog came up from the maze. You see less. They hear more.", "fog will come up from the maze"),
        };
        public static (string Was, string Will) Card(Dawn dawn) => cards[(int)dawn];
        static Dawns()
        {
            if (cards.Length != (int)Dawn.Count) throw new InvalidOperationException("Missing dawn");
        }
    }
}
