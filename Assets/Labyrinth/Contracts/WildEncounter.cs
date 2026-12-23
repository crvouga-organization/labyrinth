using static System.MathF;

namespace Labyrinth.Contracts
{
    // A change of pace on a fitted lane. Delay is tracked per slot,
    // because the next visitor from a den must wait for its predecessor.
    // Whoever is walked into for a while steps off that lane, and back
    // onto it once there is room again.
    // All times use the shared day clock, never presentation seconds.
    public readonly struct WildEncounter
    {
        public const int Unit = 64; // subdivisions per clock tick
        public const int Day = Rules.Day * Unit;
        public readonly int Delay;
        public readonly ushort Range, Slot;
        public readonly sbyte Rate, Turn;
        public readonly byte Lift, Hold;

        // Where it stands beside its place on the lane, in parts of a metre
        // east, north and up, and how fast it is on its way there or back.
        public const int Metre = 256, Pace = 32;
        // Ticks of being walked into until it goes, the last of which it
        // takes to get up or to lift its head. What goes on above that
        // keeps it aside for a while after they have let go of it.
        public const int Patience = 36, Rouse = 16, Most = Patience + 20;
        public readonly short X, Z, Rise;
        public readonly byte Push, Step;
        public bool Aside => X != 0 || Z != 0;
        public Point Shift => new Point(X, Z) * (1f / Metre);

        public int Key => (Range << 16) | Slot;
        public bool Quiet => Delay == 0 && Rate == Unit && Turn == 0 && Lift == 0 && Hold == 0 && Push == 0 && !Aside;

        public WildEncounter(int range, int slot, int delay = 0, int rate = Unit,
                             int turn = 0, int lift = 0, int hold = 0,
                             int x = 0, int z = 0, int rise = 0, int push = 0, int step = 0)
        {
            Range = checked((ushort)range);
            Slot = checked((ushort)slot);
            Delay = delay;
            Rate = checked((sbyte)rate);
            Turn = checked((sbyte)turn);
            Lift = checked((byte)lift);
            Hold = checked((byte)hold);
            X = checked((short)x); Z = checked((short)z); Rise = checked((short)rise);
            Push = checked((byte)push); Step = checked((byte)step);
        }

        public static float Clock(float clock, float delay)
        {
            float time = clock - delay / Unit;
            return time < 0 ? time + Rules.Day : time >= Rules.Day ? time - Rules.Day : time;
        }

        // The pose on its lane, moved to where it stands.
        public WildPose Place(in WildPose pose) =>
            Push == 0 && !Aside ? pose : pose.Beside(Shift, Rise * (1f / Metre), Up(Push));

        // How far a sleeper is on its feet again, or a grazer has done.
        internal static float Up(float push) => Rules.Clamp((push - (Patience - Rouse)) / Rouse, 0, 1);

        public WildPose Adjust(in WildPose pose) =>
            Place(pose).WithAttention(Lift / 31f, Turn * (WildPose.LookLimit / 31),
                                      Max(pose.Speed * (Abs(Rate) / Unit), Step * (1f / Pace)));
    }
}
