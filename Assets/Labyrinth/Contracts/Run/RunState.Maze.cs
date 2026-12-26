using System;

namespace Labyrinth.Contracts
{
    // The live half of the maze: what has fallen, risen, turned or woken.
    // Anything that only depends on the clock is worked out from the clock.
    public sealed partial class RunState
    {
        public const int MostBoards = 24;
        public const byte BoardGives = 20, BoardGone = 30;    // ticks after the first step on it
        public const byte DoorOpen = 60;
        public const byte Left = 64;                          // of a person: gone from where they sat
        public readonly byte[] Boards = new byte[MostBoards];  // 0 whole, then counting, then gone
        public readonly byte[] BoardRest = new byte[MostBoards]; // half seconds before it is back
        public readonly byte[] Rises = new byte[RunRules.Risers];
        public readonly byte[] Snare = new byte[Rules.Crew], Quarter = new byte[Rules.Crew], Nook = new byte[Rules.Crew];
        public readonly short[] Doze = new short[Rules.Crew], Haul = new short[Rules.Crew];
        public short Hush, Fly;                               // noise in the library, and what it woke
        public sbyte Round;                                   // quarters walked round the great pillar
        public bool Turned;
        public byte Door;                                     // ticks it has been sinking
        public readonly byte[] Lids = new byte[RunRules.Graves];   // how far each tomb is open, in ticks of work
        public readonly sbyte[] Prying = new sbyte[Rules.Crew];    // the tomb somebody is working on, or -1

        partial void BeginMaze() => Array.Fill(Prying, (sbyte)-1);

        partial void ExchangeMaze(Pipe p)
        {
            for (int i = 0; i < MostBoards; i++) { p.Byte(ref Boards[i]); p.Byte(ref BoardRest[i]); Pipe.Check(Boards[i] <= BoardGone); }
            for (int i = 0; i < Rises.Length; i++) { p.Byte(ref Rises[i]); Pipe.Check(Rises[i] <= Riser.Rise && (Rises[i] == 0 || i < plan.Risers.Count)); }
            for (int i = 0; i < Rules.Crew; i++)
            {
                p.Byte(ref Snare[i]); p.Byte(ref Quarter[i]); p.Byte(ref Nook[i]); p.Short(ref Doze[i]); p.Short(ref Haul[i]);
                Pipe.Check(Quarter[i] <= 4 && Doze[i] >= 0 && Haul[i] >= 0 && Haul[i] <= byte.MaxValue);
            }
            for (int i = 0; i < Lids.Length; i++) { p.Byte(ref Lids[i]); Pipe.Check(Lids[i] <= RunRules.PryTicks && (Lids[i] == 0 || i < plan.Graves.Count)); }
            for (int i = 0; i < Rules.Crew; i++) { p.Sign(ref Prying[i]); Pipe.Check(Prying[i] >= -1 && Prying[i] < plan.Graves.Count); }
            p.Short(ref Hush); p.Short(ref Fly); p.Sign(ref Round); p.Flag(ref Turned); p.Byte(ref Door);
            Pipe.Check(Hush >= 0 && Hush <= RunRules.HushMost && Fly >= 0 && Fly <= RunRules.FlyTicks && Math.Abs((int)Round) <= 16 && Door <= DoorOpen);
        }

        // Something under a lid has heard them, and it can still be left alone.
        public bool Stirring(int grave) => plan.Graves[grave].Restless && Lids[grave] >= RunRules.PryTicks * RunRules.PryTell && Lids[grave] < RunRules.PryTicks;

        // Held by a root or a hand, and not yet let go.
        // A careful step fits between the arches in both directions.
        // Old charts have roots that tighten when the glass moves.
        public bool RootsFeelSteps => LegacyAlarm;
        public int Loose => RootsFeelSteps ? RunRules.SnareRestAwake : RunRules.SnareRest;
        public bool Snared(int seat) => Snare[seat] > Loose;
        public int ChimneyDelay => LegacyAlarm ? RunRules.DozeAwake : RunRules.Doze;

        // Whether somebody has a reason to go, once nobody is looking.
        public bool Leaving(int spot)
        {
            var s = plan.Spots[spot];
            if (s.Kind != SpotKind.Person || s.Arg < (byte)Person.Una || s.Arg > (byte)Person.Esker) return false;
            return plan.Edition < 3 && (Awake || s.Arg == (byte)Person.Halvard && Knows(Mark.HalvardFed) ||
                s.Arg == (byte)Person.Maren && Knows(Mark.MarenDoubts));
        }

        // A spanner in the works.
        public bool Still(HazardKind kind) => kind is HazardKind.Axe or HazardKind.Hand && Knows(Mark.WorksHeld);

        // Whether a thing that can come and go is there now.
        public bool Stands(in Built b) => b.Kind switch
        {
            BuiltKind.Trap => Boards[b.Key] < BoardGives,
            BuiltKind.Riser => Rises[b.Key] >= Riser.Rise / 2,
            BuiltKind.Door => Door < DoorOpen * 2 / 3,
            _ => true
        };

        public bool Risen(int a, int b)
        {
            if (!Awake) return false;
            for (int i = 0; i < plan.Risers.Count; i++)
            {
                var r = plan.Risers[i];
                if (Rises[i] > 0 && (r.From == a && r.To == b || r.From == b && r.To == a)) return true;
            }
            return false;
        }

        // Bit 7 belongs to the flame on hearth spots. The one-use
        // warmth mark stays with the bowl when the flame returns.
        public const byte Doused = 128;
        public bool Burning(int spot)
        {
            if (plan.Edition < 2) return true;
            var ring = plan.Spots[spot].Ring;
            if (ring == Ring.Heart && !Knows(Mark.WardenDown)) return false;
            if (plan.Edition >= 3) return !Has(spot, Doused);
            if (!Awake || ring == Ring.Heart) return true;
            int seconds = ring == Ring.Stone ? RunRules.InnerFires : ring == Ring.Hedge ? RunRules.OuterFires : int.MaxValue / 64;
            return AwakeTicks < Rules.Hz * seconds;
        }

        // Whether somebody here is getting their breath back.
        public bool Mending(int seat, Point at, bool moving, float? feet = null)
        {
            var v = Crew[seat];
            if (moving || plan.Edition < 2 || v.Health == 0 || v.Health >= v.Most * 3 / 4) return false;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var fire = plan.Spots[i];
                if (fire.Kind != SpotKind.Hearth || fire.Ring == Ring.None ||
                    (fire.At - at).Squared >= RunRules.FireReach * RunRules.FireReach || !Burning(i)) continue;
                if (plan.Edition < 3 || plan.ByHearth(fire, at, feet, this)) return true;
            }
            return false;
        }

        // The flood under the undercroft keeps its own time. Below zero there
        // is only the roar of it coming.
        public int SurgePeriod => LegacyAlarm ? RunRules.SurgePeriodAwake : RunRules.SurgePeriod;
        public int Surge
        {
            get
            {
                int period = SurgePeriod, beat = Ticks % period;
                return beat < RunRules.SurgeLength ? beat + 1 : beat >= period - RunRules.SurgeRoar ? beat - period : 0;
            }
        }

        // How deep the water stands over the floor, for the eye and the feet.
        public float Flood
        {
            get
            {
                int s = Surge;
                if (s <= 0) return 0;
                return RunRules.SurgeDeep * Rules.Clamp(MathF.Min(s / 24f, (RunRules.SurgeLength - s) / 40f), 0, 1);
            }
        }

        // Noise raises the books. Earlier editions also stir them on a timer.
        public bool Flying(out bool warn)
        {
            if (LegacyAlarm)
            {
                int beat = Ticks % RunRules.FlyAwake;
                warn = beat >= RunRules.FlyAwake - RunRules.FlyWarn;
                return beat < RunRules.FlyAwake * 2 / 5;
            }
            warn = Fly > RunRules.FlyTicks - RunRules.FlyWarn;
            return Fly > 0 && !warn;
        }
    }
}
