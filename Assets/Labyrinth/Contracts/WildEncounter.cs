using static System.MathF;

namespace Labyrinth.Contracts
{
    // A change of pace on a fitted lane. Delay is tracked per slot,
    // because the next visitor from a den must wait for its predecessor.
    // All times use the shared day clock, never presentation seconds.
    public readonly struct WildEncounter
    {
        public const int Unit = 64; // subdivisions per clock tick
        public const int Day = Rules.Day * Unit;
        public readonly int Delay;
        public readonly ushort Range, Slot;
        public readonly sbyte Rate, Turn;
        public readonly byte Lift, Hold;

        public int Key => (Range << 16) | Slot;
        public bool Quiet => Delay == 0 && Rate == Unit && Turn == 0 && Lift == 0 && Hold == 0;

        public WildEncounter(int range, int slot, int delay = 0, int rate = Unit,
                             int turn = 0, int lift = 0, int hold = 0)
        {
            Range = checked((ushort)range);
            Slot = checked((ushort)slot);
            Delay = delay;
            Rate = checked((sbyte)rate);
            Turn = checked((sbyte)turn);
            Lift = checked((byte)lift);
            Hold = checked((byte)hold);
        }

        public static float Clock(float clock, float delay)
        {
            float time = clock - delay / Unit;
            return time < 0 ? time + Rules.Day : time >= Rules.Day ? time - Rules.Day : time;
        }

        public WildPose Adjust(in WildPose pose) =>
            pose.WithAttention(Lift / 31f, Turn * (WildPose.LookLimit / 31), pose.Speed * (Abs(Rate) / Unit));
    }
}
