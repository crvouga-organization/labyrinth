using System;
using System.Collections.Generic;
using System.IO;

namespace Labyrinth.Contracts
{
    // The foe kinds come first, so a death can name its killer.
    public enum Harm : byte { None = 32, Spikes, Fever, Thirst, Left, Fall, Stakes, Thorns, Flood, Blade, Crash, Pages, Grave, Cold, Greed, Roots }

    public enum RunHint : byte
    {
        None, Talk, Read, Search, Take, Full, Turn, Ring, Listen, Warm, Offer, Climb, NeedRope,
        NeedKey, NeedRunes, NeedBells, Sealed, Choose, Broke, Lacking, Empty,
        LetDown, DrawnUp, SwingOver, NeedTurn,
        Errand, NeedThing, Cut, Burn, Tear, Bridge, NeedPlanks, Pull, Crowded, Refused,
        Work, NeedPuzzle, Bars, Pry, Count
    }

    // One hunter's body and belongings. Nothing here outlives the run.
    public sealed class Vital
    {
        public byte Health = RunRules.Health, Most = RunRules.Health;
        public Ware Weapon = Ware.Knife, Armour;
        public byte WeaponWear, ArmourWear, Edge;
        public readonly Ware[] Pocket = new Ware[RunRules.Pockets];
        public readonly byte[] Count = new byte[RunRules.Pockets];
        public ushort Oil = RunRules.StartOil;
        public bool Lit;
        public byte Fever;                       // harm still to come
        public byte Mercy, Dodge, DodgeWait, Swing, Ready, Climb; // ticks
        public short ClimbTo = -1, Speaker = -1; // spots
        public Talk Page;
        public Point Dash, Push;                 // unit vector, m/s
        public byte Felled;                      // Harm or FoeKind of the last blow
        public ushort Kills;
        public RunHint Hint;                     // what the use key would do now
        public short HintArg = -1;

        public int Find(Ware ware)
        {
            for (int i = 0; i < Pocket.Length; i++) if (Count[i] > 0 && Pocket[i] == ware) return i;
            return -1;
        }

        public bool Fits(Ware ware, int count = 1)
        {
            if (!Wares.Pocketed(ware)) return true;
            int room = 0, stack = Wares.Card(ware).Stack;
            for (int i = 0; i < Pocket.Length; i++)
                room += Count[i] == 0 ? stack : Pocket[i] == ware ? stack - Count[i] : 0;
            return room >= count;
        }

        public void Stow(Ware ware, int count)
        {
            int stack = Wares.Card(ware).Stack;
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < Pocket.Length && count > 0; i++)
            {
                if (pass == 0 ? Count[i] == 0 || Pocket[i] != ware : Count[i] != 0) continue;
                int put = Math.Min(count, stack - Count[i]);
                Pocket[i] = ware;
                Count[i] += (byte)put;
                count -= put;
            }
        }

        public void Spend(int slot, int count = 1)
        {
            Count[slot] -= (byte)count;
            if (Count[slot] == 0) Pocket[slot] = Ware.None;
        }
    }

    // The live half of a run. The authority owns it. The same bytes go into
    // the checkpoint and to every guest.
    public sealed partial class RunState
    {
        public const int MostFoes = 96, MostMissiles = 12, MostPiles = 24;
        public const byte Opened = 8, CoinsTaken = 16, Warmed = 32;
        public byte Day = 1;
        public bool Awake;                 // the treasure has left its chest
        public int AwakeTicks, Ticks;
        public ushort Coins = RunRules.StartCoins, Taken;
        public ulong Marks;
        public byte Deepest;               // Ring
        public byte Killer;                // of the last to fall
        public bool Aid = true;            // the porter can carry somebody once
        public readonly byte[] Dials = new byte[3];
        public byte ChimeStep, BellLit = 255, BellGlow;
        public short ChimePlay, Wary;      // Wary: ticks before the bane works again
        public readonly byte[] Spots;
        public readonly Vital[] Crew = new Vital[Rules.Crew];
        public readonly Foe[] Foes = new Foe[MostFoes];
        public int FoeCount;
        public readonly Missile[] Missiles = new Missile[MostMissiles];
        public readonly List<Pile> Piles = new List<Pile>(MostPiles);

        readonly RunPlan plan;

        public RunState(RunPlan plan)
        {
            this.plan = plan;
            Spots = new byte[plan.Spots.Count];
            for (int i = 0; i < Crew.Length; i++) Crew[i] = new Vital();
            if (plan.Edition < 2) return;
            BeginMaze(); BeginPuzzles(); BeginFoes(); BeginIsland();
        }

        // Each part of the run keeps its own live state in its own file, and
        // writes and checks it there. The first edition has none of it.
        partial void BeginMaze();
        partial void BeginPuzzles();
        partial void BeginFoes();
        partial void BeginIsland();
        partial void ExchangeMaze(Pipe p);
        partial void ExchangePuzzles(Pipe p);
        partial void ExchangeFoes(Pipe p);
        partial void ExchangeIsland(Pipe p);

        // Only the first two editions link every clock and guard to
        // the chest. In later works the release moves its own gates.
        public bool LegacyAlarm => plan.Edition < 3 && Awake;
        public int Threat => Math.Min(RunRules.MostThreat, Day + (LegacyAlarm ? 1 : 0));
        public bool Knows(Mark mark) => ((mark < (Mark)64 ? Marks : more) & 1UL << ((int)mark & 63)) != 0;
        public void Learn(Mark mark)
        {
            if (mark == Mark.None) return;
            if (mark < (Mark)64) Marks |= 1UL << (int)mark; else more |= 1UL << ((int)mark & 63);
        }
        public bool Has(int spot, byte bit) => (Spots[spot] & bit) != 0;
        public bool Allowed(in Choice c) => (c.Need == Mark.None || Knows(c.Need)) && (c.Bar == Mark.None || !Knows(c.Bar));

        // The nth reply shown on a page, or -1.
        public int Reply(Talk talk, int nth)
        {
            var choices = plan.Read(talk).Choices;
            for (int i = 0; i < choices.Length; i++)
                if (Allowed(choices[i]) && nth-- == 0) return i;
            return -1;
        }

        public void Save(BinaryWriter w) => Exchange(new Pipe(null, w));
        public static RunState Load(BinaryReader r, RunPlan plan)
        {
            var state = new RunState(plan);
            state.Exchange(new Pipe(r, null));
            return state;
        }

        // One description for both directions, so they cannot disagree.
        void Exchange(Pipe p)
        {
            p.Byte(ref Day); p.Flag(ref Awake); p.Int(ref AwakeTicks); p.Int(ref Ticks);
            p.Short(ref Coins); p.Short(ref Taken); p.Long(ref Marks);
            p.Byte(ref Deepest); p.Byte(ref Killer); p.Flag(ref Aid);
            for (int i = 0; i < Dials.Length; i++) { p.Byte(ref Dials[i]); Pipe.Check(Dials[i] < 4); }
            p.Byte(ref ChimeStep); p.Byte(ref BellLit); p.Byte(ref BellGlow); p.Short(ref ChimePlay); p.Short(ref Wary);
            Pipe.Check(Day > 0 && ChimeStep < 4 && Deepest <= (byte)Ring.Heart && Coins <= RunRules.MostCoins);
            for (int i = 0; i < Spots.Length; i++) p.Byte(ref Spots[i]);
            foreach (var v in Crew)
            {
                p.Byte(ref v.Health); p.Byte(ref v.Most);
                byte weapon = (byte)v.Weapon, armour = (byte)v.Armour, page = (byte)v.Page, hint = (byte)v.Hint;
                p.Byte(ref weapon); p.Byte(ref armour); p.Byte(ref v.WeaponWear); p.Byte(ref v.ArmourWear); p.Byte(ref v.Edge);
                for (int i = 0; i < RunRules.Pockets; i++)
                {
                    byte ware = (byte)v.Pocket[i];
                    p.Byte(ref ware); p.Byte(ref v.Count[i]);
                    v.Pocket[i] = (Ware)ware;
                    Pipe.Check(v.Count[i] == 0 ? ware == 0 : Wares.Pocketed((Ware)ware) && v.Count[i] <= Wares.Card((Ware)ware).Stack);
                }
                p.Short(ref v.Oil); p.Flag(ref v.Lit); p.Byte(ref v.Fever); p.Byte(ref v.Mercy); p.Byte(ref v.Dodge);
                p.Byte(ref v.DodgeWait); p.Byte(ref v.Swing); p.Byte(ref v.Ready); p.Byte(ref v.Climb);
                p.Short(ref v.ClimbTo); p.Short(ref v.Speaker); p.Byte(ref page);
                p.At(ref v.Dash); p.At(ref v.Push); p.Byte(ref v.Felled); p.Short(ref v.Kills);
                p.Byte(ref hint); p.Short(ref v.HintArg);
                v.Weapon = (Ware)weapon; v.Armour = (Ware)armour; v.Page = (Talk)page; v.Hint = (RunHint)hint;
                Pipe.Check(Wares.IsWeapon(v.Weapon) && (armour == 0 || Wares.IsArmour(v.Armour)) && v.Page < Talk.Count &&
                    v.Hint < RunHint.Count && v.Most <= RunRules.MostHealth && v.Health <= v.Most && v.Oil <= RunRules.MostOil &&
                    v.ClimbTo < Spots.Length && v.Speaker < Spots.Length);
            }
            p.Count(ref FoeCount, MostFoes);
            for (int i = 0; i < FoeCount; i++)
            {
                ref var f = ref Foes[i];
                byte kind = (byte)f.Kind, state = (byte)f.State;
                p.Byte(ref kind); p.Byte(ref state); p.Byte(ref f.Hits); p.Short(ref f.Health); p.Short(ref f.Timer);
                p.Short(ref f.Home); p.Sign(ref f.Target); p.Flag(ref f.Woken);
                p.At(ref f.At); p.At(ref f.Anchor); p.Real(ref f.Y); p.Real(ref f.Yaw);
                f.Kind = (FoeKind)kind; f.State = (FoeState)state;
                Pipe.Check(f.Kind < FoeKind.Count && f.State < FoeState.Count && f.Target < Rules.Crew);
            }
            for (int i = 0; i < Missiles.Length; i++)
            {
                ref var m = ref Missiles[i];
                p.Byte(ref m.Kind);
                if (m.Kind == 0) { m = default; continue; }
                Pipe.Check(m.Kind <= 4);
                p.Sign(ref m.Owner); p.Short(ref m.Life); p.At(ref m.At); p.At(ref m.Velocity); p.Real(ref m.Y); p.Real(ref m.Rise);
            }
            int piles = Piles.Count;
            p.Count(ref piles, MostPiles);
            for (int i = 0; i < piles; i++)
            {
                var pile = p.Reading ? default : Piles[i];
                byte ware = (byte)pile.Ware;
                p.Byte(ref ware); p.Byte(ref pile.Count); p.At(ref pile.At); p.Real(ref pile.Y);
                pile.Ware = (Ware)ware;
                Pipe.Check(Wares.Valid(pile.Ware) && pile.Count > 0);
                if (p.Reading) Piles.Add(pile);
            }
            if (plan.Edition < 2) return;
            ExchangeMaze(p); ExchangePuzzles(p); ExchangeFoes(p); ExchangeIsland(p);
        }

        readonly struct Pipe
        {
            readonly BinaryReader r;
            readonly BinaryWriter w;
            internal Pipe(BinaryReader r, BinaryWriter w) { this.r = r; this.w = w; }
            internal bool Reading => r != null;
            internal void Byte(ref byte v) { if (r != null) v = r.ReadByte(); else w.Write(v); }
            internal void Sign(ref sbyte v) { if (r != null) v = r.ReadSByte(); else w.Write(v); }
            internal void Short(ref short v) { if (r != null) v = r.ReadInt16(); else w.Write(v); }
            internal void Short(ref ushort v) { if (r != null) v = r.ReadUInt16(); else w.Write(v); }
            internal void Int(ref int v) { if (r != null) v = r.ReadInt32(); else w.Write(v); }
            internal void Long(ref ulong v) { if (r != null) v = r.ReadUInt64(); else w.Write(v); }
            internal void Flag(ref bool v)
            {
                if (r == null) { w.Write(v); return; }
                byte b = r.ReadByte();
                Check(b < 2);
                v = b != 0;
            }
            internal void Real(ref float v)
            {
                if (r == null) { w.Write(v); return; }
                v = r.ReadSingle();
                Check(MathF.Abs(v) < 1e6f);
            }
            internal void At(ref Point v)
            {
                if (r == null) { w.Write(v.X); w.Write(v.Z); return; }
                float x = r.ReadSingle(), z = r.ReadSingle();
                Check(MathF.Abs(x) < 1e6f && MathF.Abs(z) < 1e6f);
                v = new Point(x, z);
            }
            internal void Count(ref int n, int most)
            {
                if (r == null) { w.Write((byte)n); return; }
                n = r.ReadByte();
                Check(n <= most);
            }
            internal static void Check(bool ok) { if (!ok) throw new InvalidDataException("Invalid run"); }
        }
    }
}
