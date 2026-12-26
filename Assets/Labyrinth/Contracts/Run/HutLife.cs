using System;

namespace Labyrinth.Contracts
{
    // Only the furnished room uses the room's spot byte. It used to
    // be zero, which is still standing at the counter. The other half
    // of the byte records the same positions on the way back. A knock
    // can therefore reverse an errand without advancing the body.
    public readonly struct HutLife
    {
        public const int Shelf = 51, Bedside = 73, Asleep = 127;
        public readonly int Step;             // ticks from the counter, at 30 Hz
        public readonly bool Returning;
        public HutLife(byte value)
        {
            Returning = value > Asleep;
            Step = Returning ? 255 - value : value;
        }

        public static byte Encode(int step, bool returning) => (byte)(returning ? 255 - step : step);
        public float Rest => MathF.Max(0, (Step - Bedside) / (float)(Asleep - Bedside));

        // The rack is opposite the rear edge of the board. The last two
        // strides take her into the narrow space beside the cot. Ease in
        // and out at the ends of a leg, keeping a steady walking pace.
        static float Along(float step, float length)
        {
            const float slow = 5;
            if (step > length * .5f) return 1 - Along(length - step, length);
            return (step < slow ? step * step / (2 * slow) : step - slow * .5f) / (length - slow);
        }

        public Point Feet(WoodlandHut home)
        {
            Point rack = home.Host + home.Front.Right * (WoodlandHut.Rack - WoodlandHut.Trade);
            if (Step <= Shelf) return home.Host + (rack - home.Host) * Along(Step, Shelf);
            Point side = home.Bed + home.Front.Right * .98f;
            return Step >= Bedside ? side : rack + (side - rack) * Along(Step - Shelf, Bedside - Shelf);
        }

        public Point At(WoodlandHut home)
        {
            Point feet = Feet(home);
            if (Step <= Bedside) return feet;
            // The same fraction that places the hips on the quilt.
            float t = Rules.Clamp((Rest - .09f) / .54f, 0, 1);
            return feet + (home.Bed - feet) * (t * t * (3 - 2 * t));
        }

        public float Facing(WoodlandHut home)
        {
            if (Step == 0) return home.Front.Yaw;
            if (Step == Shelf || Step >= Bedside) return (-home.Front).Yaw;
            Point walking = Step < Shelf ? -home.Front.Right : home.Bed + home.Front.Right * .98f -
                (home.Host + home.Front.Right * (WoodlandHut.Rack - WoodlandHut.Trade));
            return (Returning ? -walking : walking).Yaw;
        }

        // Four alternating plants between board and shelf, two more
        // around the bed. The same strides drive the boots and the sound.
        float Cycles => Step <= Shelf ? 2 * Along(Step, Shelf) :
            Step < Bedside ? 2 + Along(Step - Shelf, Bedside - Shelf) : 3;

        public float Phase => Returning ? 3 - Cycles : Cycles;
        public bool Plants(HutLife next)
        {
            float a = next.Returning ? 3 - Cycles : Cycles;
            return (int)(a * 2) != (int)(next.Phase * 2);
        }

        public byte Next(RunPlan plan, int clock, bool visiting)
        {
            // Finish the trip back even if the caller leaves before she
            // can see them. A batch takes roughly half a minute. Check the
            // rack for four seconds between batches until a visitor calls.
            int goal = visiting || Returning ? 0 :
                clock >= Rules.Night ? Asleep : Fetch(plan, clock) ? Shelf : 0;
            if (Step == goal) return (byte)Step;
            return Step < goal ? Encode(Step + 1, false) : Encode(Step - 1, true);
        }

        static bool Fetch(RunPlan plan, int clock)
        {
            int span = Rules.Hz * (28 + (int)(Rules.Stream(plan.Seed, 0x53504f4f) % 16));
            int start = (int)(Rules.Stream(plan.Seed, 0x5241434b) % (uint)span);
            return (clock + start) % span < Shelf + 4 * Rules.Hz;
        }
    }

    public sealed partial class RunState
    {
        public HutLife Host => plan.Hut == null ? default : new HutLife(Spots[plan.Hut.Index]);

        // Every other spot retains its original collision and reach anchor,
        // including the old campsite without an interior.
        public Point Location(in Spot s) => s.Kind == SpotKind.Person && s.Arg == (byte)Person.Sedge &&
            plan.Hut != null && s.Link == plan.Hut.Index ? Host.At(plan.Hut) : s.At;
    }
}
