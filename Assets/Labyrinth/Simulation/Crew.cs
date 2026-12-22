using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // One writer per authority. Seats are visited in slot order, independent of socket timing.
    public sealed class Crew
    {
        readonly Sailor[] seats = new Sailor[Rules.Crew];
        readonly Command[] admitted = new Command[Rules.Crew];
        public Harbor Harbor { get; }
        public ulong Tick { get; private set; }
        public int Clock { get; private set; }
        public int Phase { get; private set; }
        public bool Sailing => Phase != 0 && Phase != Harbor.Journey;
        public Sailor this[int seat] => seats[seat];

        public Crew(Harbor harbor) => Harbor = harbor;

        public const float Ahead = .125f; // towards the launch and the port

        public void Join(int seat, float yaw = Ahead)
        {
            ref var person = ref seats[seat];
            if (!person.Occupied)
            {
                person = new Sailor
                {
                    Occupied = true, Position = Harbor.Seat(seat), Y = Harbor.Deck + 0.02f,
                    Yaw = yaw, Pitch = 0.008f, Purse = 5, Ack = person.Ack,
                    Trophies = person.Trophies, Credit = person.Credit
                };
            }
            person.Online = true;
        }

        public void Leave(int seat)
        {
            seats[seat].Online = false;
            seats[seat].Moving = false;
            seats[seat].Voice = 0;
            admitted[seat] = default;
        }

        public bool Observe(ReadOnlySpan<Command> inputs)
        {
            if (inputs.Length > Rules.Crew) throw new ArgumentOutOfRangeException(nameof(inputs));
            bool occupied = false;
            for (int i = 0; i < seats.Length; i++)
            {
                admitted[i] = default;
                ref Sailor person = ref seats[i];
                if (!person.Online) continue;
                occupied = true;
                if (i >= inputs.Length) continue;
                Command input = inputs[i];
                if (!input.Valid || input.Sequence <= person.Ack) continue;
                person.Ack = input.Sequence;
                person.Yaw = input.Yaw;
                person.Pitch = input.Pitch;
                person.Selected = input.Slot;
                person.Voice = (byte)Math.Min((int)input.Loud, 100);
                admitted[i] = input;
            }
            return occupied;
        }

        public Command Intent(int seat) => admitted[seat];

        public bool CanCastOff(int seat)
        {
            Sailor me = seats[seat];
            if (!me.Active || Sailing || MathF.Abs(me.Y - Harbor.Deck) > 0.32f) return false;
            if (Harbor.OnBoat(me.Position, Phase, 0.42f, 0.95f)) return true;

            // Recall an empty boat from the opposite dock. A passenger always has priority.
            Point bell = Phase == 0 ? Harbor.Berth + new Point(0, Harbor.BoatHalfLength + 0.64f)
                                    : Harbor.Ship + new Point(0, Harbor.ShipHalfLength - 0.58f);
            if (me.Position.Distance(bell) >= 1.7f) return false;
            foreach (var passenger in seats)
                if (passenger.Online && Harbor.OnBoat(passenger.Position, Phase)) return false;
            return true;
        }

        public Point Sail(bool castOff, float daylightHours)
        {
            Tick++;
            Clock = NextClock(Clock, Tick, daylightHours);
            if (!Sailing && !castOff) return default;
            int before = Phase;
            Phase = (Phase + 1) % (2 * Harbor.Journey);
            Point drift = Harbor.Boat(Phase) - Harbor.Boat(before);
            for (int i = 0; i < seats.Length; i++)
            {
                ref Sailor sailor = ref seats[i];
                if (!sailor.Online && sailor.Occupied && MathF.Abs(sailor.Y - Harbor.Deck) < 0.2f &&
                    Harbor.OnBoat(sailor.Position, before)) sailor.Position += drift;
            }
            return drift;
        }

        // Nights follow local daylight. Preserve the full warning windows either side.
        public static int NextClock(int clock, ulong tick, float daylightHours)
        {
            const int warning = Rules.Night - Rules.Dusk;
            if (clock < Rules.Night || clock >= Rules.Day - warning) return (clock + 1) % Rules.Day;
            float dark = MathF.Max(24 - daylightHours, 1);
            int duration = (int)MathF.Floor(Rules.Dusk * 0.5f * dark / MathF.Max(daylightHours, 1) + 0.5f);
            const int night = Rules.Day - warning - Rules.Night;
            int span = Math.Max(duration - 2 * warning, night / 4);
            long n = (long)(tick % (ulong)span);
            return Math.Min(Rules.Day - warning, clock + (int)(((n+1) * night / span) - (n * night / span)));
        }

        public void Contact(int seat, Point at, float y, Point supportDrift)
        {
            ref var person = ref seats[seat];
            if (!person.Online || !at.Finite || !Rules.Finite(y) || !supportDrift.Finite)
                throw new InvalidOperationException("Invalid resolved sailor contact");
            person.Moving = at.Distance(person.Position + supportDrift) * Rules.Hz > 0.16f;
            person.Position = at;
            person.Y = y;
        }

        internal ref Sailor Mutable(int seat) => ref seats[seat];
        internal ReadOnlySpan<Command> Commands => admitted;
        internal ReadOnlySpan<Sailor> Sailors => seats;
        internal void Dawn() => Clock = 0;
        internal void Restore(ulong tick, int clock, int phase)
        {
            Tick = tick;
            Clock = clock;
            Phase = phase;
        }
    }
}
