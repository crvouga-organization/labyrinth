using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Player
{
    // Input cadence only. The session owns time, collision, actions and rewards.
    public sealed class Voyage
    {
        readonly IPlaySession session;
        readonly List<PlayContact> contacts = new List<PlayContact>(16);
        PlaySnapshot previous;
        double ticks;
        Buttons slowWalk;
        bool hasContact;
        ulong lastTick, lastSequence;

        public readonly Controls Controls = new Controls();
        public PlaySnapshot Current { get; private set; }
        public IReadOnlyList<PlayContact> Contacts => contacts;

        public Voyage(IPlaySession session)
        {
            this.session = session;
            Accept(session.Snapshot);
        }

        public ViewFrame Update(double elapsed, Preferences preferences,
            Func<PlaySnapshot, Command, Command> beforeAdvance = null)
        {
            contacts.Clear();
            var room = session as IPacedRoom;
            room?.PollFrame();
            double due = Math.Max(elapsed, 0) * Rules.Hz;
            if (room == null) ticks += Math.Min(due, 8);
            else
            {
                // Keep one half-window for replies. A single long gap cannot
                // establish how long a new key has been down. Consecutive slow
                // frames with the same walk can sample the bounded batch again.
                const int budget = RoomLimits.CommandsInFlight / 2;
                var held = due >= budget && elapsed < 2 ? Controls.Movement : Buttons.None;
                bool continuing = held != Buttons.None && held == slowWalk;
                slowWalk = held;
                ticks += due > RoomLimits.CommandsInFlight && !continuing ? 1 : Math.Min(due, budget);
            }
            while (ticks >= 1 - 1e-9)
            {
                // A guest reply or a durable solo checkpoint may have arrived
                // since the previous command. Read it before sampling the seat.
                var start = Current;
                Accept(session.Snapshot);
                if (room != null && !room.CanAdvance)
                {
                    // Time spent waiting for credit is not future movement.
                    // Keep the fractional display phase and unsampled edges.
                    ticks = Math.Max(0, ticks - Math.Floor(ticks + 1e-9));
                    slowWalk = Buttons.None;
                    previous = Current;
                    break;
                }
                var local = Current.Crew[Current.Seat];
                var command = Controls.Next(local.Ack);
                if (beforeAdvance != null)
                {
                    var sample = beforeAdvance(Current, command);
                    if (!sample.Valid || sample.Sequence != command.Sequence)
                        throw new ArgumentException("Review input must preserve the command sequence.");
                    Controls.Follow(sample);
                    command = sample;
                }
                session.Advance(command);
                Accept(session.Snapshot);
                // Repeated snapshots hold the last pose. Resetting alpha on a
                // stale packet must not replay the previous interpolation.
                if (start.Run == Current.Run && start.Tick == Current.Tick) previous = Current;
                ticks = Math.Max(0, ticks - 1);
            }
            return new ViewFrame(previous, Current, (float)ticks, Controls, preferences);
        }

        void Accept(PlaySnapshot next)
        {
            if (Current != null && ReferenceEquals(Current, next)) return;
            if (next == null || next.Island == null || next.Crew.Count != Rules.Crew ||
                next.Seat < 0 || next.Seat >= Rules.Crew || next.Phase < 0 || next.Phase >= next.Island.Port.Harbor.Crossing * 2)
                throw new PlayException("The expedition view is incomplete. Please reconnect.");

            if (Current != null && (unchecked((int)(next.Run - Current.Run)) < 0 ||
                (next.Run == Current.Run && next.Tick < Current.Tick))) return;

            // A disconnect, handoff or offer can change during a stopped tick.
            bool sameTick = Current != null && next.Run == Current.Run && next.Tick == Current.Tick;
            if (sameTick && next.Seat == Current.Seat &&
                next.Crew[next.Seat].Ack < Current.Crew[Current.Seat].Ack) return;

            bool cut = Current == null || next.Run != Current.Run || next.Island != Current.Island ||
                       next.Seat != Current.Seat;
            if (cut)
            {
                contacts.Clear();
                Controls.Orient(next.Crew[next.Seat]);
                slowWalk = Buttons.None;
                hasContact = false;
            }
            if (cut || !sameTick) previous = cut ? next : Current;
            Current = next;

            // A remote packet may repeat the tail of the last packet. Don't echo
            // sounds on every display frame, replay history on join, or lose a
            // contact when a slow frame consumes several snapshots.
            for (int i = 0; i < next.Contacts.Count; ++i)
            {
                var c = next.Contacts[i];
                if (c.Tick > next.Tick || (cut && c.Tick < next.Tick) ||
                    (hasContact && (c.Tick < lastTick || c.Tick == lastTick && c.Sequence <= lastSequence))) continue;
                lastTick = c.Tick;
                lastSequence = c.Sequence;
                hasContact = true;
                contacts.Add(c);
            }
        }
    }
}
