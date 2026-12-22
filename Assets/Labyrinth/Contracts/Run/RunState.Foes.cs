using System;

namespace Labyrinth.Contracts
{
    // Something a foe left on the ground or in the air. All of them warn
    // first. A wall stops every one, and a roll clears those that strike once.
    public enum HazardKind : byte { None, Cloud, Lane, Wave, Drop, Web, Slime, Count }

    public readonly struct HazardCard
    {
        public readonly short Warn, Live; // ticks before it can hurt, and for how long it then may
        public readonly byte Harm;
        public readonly float Size;       // metres: a radius, or the length of a lane
        public HazardCard(short warn, short live, byte harm, float size) { Warn = warn; Live = live; Harm = harm; Size = size; }
        public int Span => Warn + Live;
    }

    public static class Hazards
    {
        static readonly HazardCard[] cards =
        {
            default,
            new HazardCard(12, 150, 1, 2.6f),
            new HazardCard(27, 11, 3, 8),
            new HazardCard(0, 40, 2, 9),
            new HazardCard(32, 4, 3, 1.5f),
            new HazardCard(10, 540, 0, 1.9f),
            new HazardCard(8, 260, 0, 1.6f),
        };
        public const float LaneHalf = .7f, WaveSpeed = 7.2f, WaveHalf = .42f;
        public static HazardCard Card(HazardKind kind) => cards[(int)kind];

        // How far a wave has come, in metres.
        public static float Front(in Hazard h, float age) => .6f + WaveSpeed * Rules.Seconds * age;

        public static bool Covers(in Hazard h, Point p, float pad = 0)
        {
            Point d = p - h.At;
            switch (h.Kind)
            {
                case HazardKind.Lane:
                    Point way = Point.Forward(h.Yaw);
                    float along = d.Dot(way);
                    return along > -pad && along < h.Size + pad && MathF.Abs(d.Dot(way.Right)) < LaneHalf + pad;
                case HazardKind.Wave: return MathF.Abs(d.Length - Front(h, h.Age)) < WaveHalf + pad;
                default: return d.Squared < (h.Size + pad) * (h.Size + pad);
            }
        }
    }

    public struct Hazard
    {
        public HazardKind Kind;
        public FoeKind By;
        public byte Hits;     // a bit per seat already hurt by it
        public short Age;     // ticks, below nothing while it has yet to begin
        public Point At;
        public float Y, Yaw, Size;
        public bool Warning => Age < Hazards.Card(Kind).Warn;
        public bool Live => Kind != HazardKind.None && !Warning;
    }

    // What some foes keep in mind besides where they are. Most have nothing
    // here, and then it costs one byte to send.
    public struct Mind
    {
        public byte Phase;       // of a boss
        public byte Step;        // of a longer habit
        public byte Count;       // of what it stole
        public Ware Loot;
        public byte Coins;
        public byte Mate;        // the foe at the other end of the chain, or 0
        public short Clock;      // ticks to its next idea
        public Point Aim;        // a place it has settled on
        public bool Blank => Phase == 0 && Step == 0 && Count == 0 && Coins == 0 && Mate == 0 && Clock == 0 && Aim.Squared == 0;
        public bool Laden => Count > 0 || Coins > 0;
    }

    public sealed partial class RunState
    {
        // What a keeper started with, for its phases and for the bar that shows them.
        public static int Whole(FoeKind boss, int threat, int crew, bool heart) => (int)System.MathF.Ceiling(
            Labyrinth.Contracts.Foes.Card(boss).Health * RunRules.FoeHealth(threat, Math.Max(1, crew)) * (heart ? 1 : FoeRules.Lesser));

        public const int MostHazards = 24;
        public readonly Mind[] Minds = new Mind[MostFoes];
        public readonly Hazard[] Hazards = new Hazard[MostHazards];
        public readonly short[] Haunts = new short[6]; // courts where the Hunter lost somebody, plus one, or 0

        partial void ExchangeFoes(Pipe p)
        {
            for (int i = 0; i < FoeCount; i++)
            {
                ref var m = ref Minds[i];
                bool blank = m.Blank;
                p.Flag(ref blank);
                if (blank) { m = default; continue; }
                byte loot = (byte)m.Loot;
                p.Byte(ref m.Phase); p.Byte(ref m.Step); p.Byte(ref m.Count); p.Byte(ref loot); p.Byte(ref m.Coins); p.Byte(ref m.Mate);
                p.Short(ref m.Clock); p.At(ref m.Aim);
                m.Loot = (Ware)loot;
                Pipe.Check(m.Phase <= 3 && m.Mate < FoeCount && (m.Mate == 0 || m.Mate != i) &&
                    (m.Count == 0 ? loot == 0 : Wares.Pocketed(m.Loot) && m.Count <= Wares.Card(m.Loot).Stack));
            }
            for (int i = 0; i < Haunts.Length; i++) { p.Short(ref Haunts[i]); Pipe.Check(Haunts[i] >= 0 && Haunts[i] <= 1024); }
            for (int i = 0; i < Hazards.Length; i++)
            {
                ref var h = ref Hazards[i];
                byte kind = (byte)h.Kind, by = (byte)h.By;
                p.Byte(ref kind);
                if (kind == 0) { h = default; continue; }
                p.Byte(ref by); p.Byte(ref h.Hits); p.Short(ref h.Age); p.At(ref h.At);
                p.Real(ref h.Y); p.Real(ref h.Yaw); p.Real(ref h.Size);
                h.Kind = (HazardKind)kind; h.By = (FoeKind)by;
                Pipe.Check(h.Kind < HazardKind.Count && h.By < FoeKind.Count && h.Age >= -300 && h.Size > 0 && h.Size < 40);
            }
        }
    }
}
