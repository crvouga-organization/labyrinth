using System;

namespace Labyrinth.Contracts
{
    public struct Snare { public Point At; public float Y; public bool Set; }
    public struct Cloud { public Point At; public float Y; public short Life; }

    // The island's own live state. Nothing here exists in the first edition.
    public sealed partial class RunState
    {
        public const byte Cut = 64;                  // brambles cleared away
        public const int MostClouds = 3;
        ulong more;                                  // marks past the sixty-fourth
        public uint Lore;                            // pieces of the story read in this run
        public readonly ushort[] Warmth = new ushort[Rules.Crew];
        public readonly byte[] Balm = new byte[Rules.Crew];    // points of honey still to come
        public readonly byte[] Numb = new byte[Rules.Crew];    // blows that rum will soften
        public readonly ushort[] Guard = new ushort[Rules.Crew]; // ticks until the buckler is up again
        public byte Planked;                         // a bit for each pool
        public readonly Mate[] Party = new Mate[Mates.Party];
        public readonly short[] Clocks = new short[IslandRules.MostErrands]; // ticks left to run or to stand
        public readonly Snare[] Snares = new Snare[IslandRules.MostSnares];
        public readonly Cloud[] Clouds = new Cloud[MostClouds];
        public Point BirdAt;
        public float BirdY;
        public short Bird;                           // ticks of song left
        public byte Packs;                           // sent out of the gate since it woke
        public ushort Heft;                          // ticks the Gathering Tideglass has been held
        public bool Resting;                         // whether it was lying still a tick ago

        partial void BeginIsland()
        {
            for (int i = 0; i < Warmth.Length; i++) Warmth[i] = IslandRules.MostWarmth;
        }

        partial void ExchangeIsland(Pipe p)
        {
            p.Long(ref more);
            int lore = (int)Lore;
            p.Int(ref lore);
            Lore = (uint)lore;
            Pipe.Check(Lore < 1u << Contracts.Lore.Count);
            for (int i = 0; i < Rules.Crew; i++)
            {
                p.Short(ref Warmth[i]); p.Byte(ref Balm[i]); p.Byte(ref Numb[i]); p.Short(ref Guard[i]);
                Pipe.Check(Warmth[i] <= IslandRules.MostWarmth && Balm[i] <= 12 && Numb[i] <= 2 && Guard[i] <= IslandRules.GuardRest);
            }
            p.Byte(ref Planked);
            for (int i = 0; i < Party.Length; i++)
            {
                ref var m = ref Party[i];
                byte kind = (byte)m.Kind;
                p.Byte(ref kind);
                m.Kind = (MateKind)kind;
                Pipe.Check(m.Kind < MateKind.Count);
                if (m.Kind == MateKind.None) { m = default; continue; }
                p.Short(ref m.Foe); p.Byte(ref m.Mood); p.Short(ref m.Rest); p.Byte(ref m.Left);
                Pipe.Check(m.Mood <= Mate.Gone && m.Foe >= 0 && m.Foe < FoeCount && m.Left <= Mates.Satchel);
            }
            for (int i = 0; i < Clocks.Length; i++) { p.Short(ref Clocks[i]); Pipe.Check(Clocks[i] >= 0); }
            for (int i = 0; i < Snares.Length; i++)
            {
                p.Flag(ref Snares[i].Set);
                if (Snares[i].Set) { p.At(ref Snares[i].At); p.Real(ref Snares[i].Y); }
                else Snares[i] = default;
            }
            for (int i = 0; i < Clouds.Length; i++)
            {
                p.Short(ref Clouds[i].Life);
                Pipe.Check(Clouds[i].Life >= 0);
                if (Clouds[i].Life > 0) { p.At(ref Clouds[i].At); p.Real(ref Clouds[i].Y); }
                else Clouds[i] = default;
            }
            p.Short(ref Bird);
            Pipe.Check(Bird >= 0);
            if (Bird > 0) { p.At(ref BirdAt); p.Real(ref BirdY); }
            else { BirdAt = default; BirdY = 0; }
            p.Byte(ref Packs); p.Short(ref Heft); p.Flag(ref Resting);
        }

        public bool Since(Dawn dawn) => plan.Edition > 1 && plan.Since(dawn, Day);

        // What a thing costs this morning. Every night it costs a little more.
        public int Price(in Choice c)
        {
            if (plan.Edition < 2 || c.Cost == 0) return c.Cost;
            int percent = 100 + plan.Card.Dear + IslandRules.DayCost * (Math.Min(Day, (byte)6) - 1) +
                (Since(Dawn.Prices) ? 25 : 0) + (Knows(Mark.Offended) ? 20 : 0);
            return Math.Max(1, (c.Cost * percent + 50) / 100);
        }

        // Whether somebody is still where the plan put them.
        public bool Present(int spot)
        {
            var s = plan.Spots[spot];
            if (s.Kind != SpotKind.Person) return true;
            // The glass and the date cannot remove someone at a distant
            // counter. A hire or a challenge transfers the same person.
            if (plan.Edition >= 3 && (Person)s.Arg != Person.Perrin)
                return !Has(spot, Left) && (Person)s.Arg switch
                {
                    Person.Issa => !Knows(Mark.IssaHired),
                    Person.Corin => !Knows(Mark.CorinHired),
                    Person.Wren => !Knows(Mark.WrenHired),
                    _ => true
                };
            switch ((Person)s.Arg)
            {
                case Person.Ansel: return !Knows(Mark.AnselTrusted) && !Knows(Mark.AnselExposed);
                case Person.Healer: return !Since(Dawn.Healer);
                case Person.Builder: return !Since(Dawn.Builder);
                case Person.Issa: return !Knows(Mark.IssaHired) && !Awake;
                case Person.Corin: return !Knows(Mark.CorinHired) && !Awake;
                case Person.Wren: return !Knows(Mark.WrenHired) && !Awake;
                case Person.Captain: return !Awake;
                case Person.Perrin:
                    foreach (var m in Party) if (m.Kind == MateKind.Perrin) return false;
                    return true;
                default: return !Has(spot, Left);
            }
        }

        public int Wage(MateKind kind) =>
            kind == MateKind.Issa && plan.FalseMate == kind ? 0 : Mates.Card(kind).Wage;

        public int Company()
        {
            int n = 0;
            foreach (var m in Party) if (m.Here && m.Kind <= MateKind.Wren) n++;
            return n;
        }

        // Which companion a body belongs to, or -1.
        public int Mated(int foe)
        {
            for (int i = 0; i < Party.Length; i++) if (Party[i].Here && Party[i].Foe == foe) return i;
            return -1;
        }

        public bool Beside(MateKind kind, Point at, float range = Mates.Close)
        {
            foreach (var m in Party)
                if (m.Kind == kind && m.Here && Foes[m.Foe].Alive && Foes[m.Foe].At.Distance(at) < range) return true;
            return false;
        }

        public bool Frozen(int seat) => plan.Edition > 1 && plan.Card.Cold && Warmth[seat] == 0;
    }
}
