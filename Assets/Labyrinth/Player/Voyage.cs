using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Player
{
    // The session owns time, collision, actions and rewards. The display
    // clock may interpolate confirmed travel, never advance the room.
    public sealed class Voyage
    {
        readonly IPlaySession session;
        readonly List<PlayContact> contacts = new List<PlayContact>(16);
        PlaySnapshot previous, earlier;
        double ticks, remaining;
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
            double due = Math.Max(elapsed, 0) * Rules.Hz;
            if (room == null) ticks += Math.Min(due, 8);
            else
            {
                // A reply may arrive between command ticks. Observe it on this
                // frame, including offers and contacts while waiting for credit.
                room.PollFrame();
                Accept(room.Snapshot);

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
                if (room == null && start.Run == Current.Run && start.Tick == Current.Tick) previous = Current;
                ticks = Math.Max(0, ticks - 1);
            }
            if (room != null) return Playback(due, preferences);
            return new ViewFrame(previous, Current, (float)ticks, Controls, preferences);
        }

        // Measure the unshown part of the confirmed walk in room ticks.
        // Spend it at real speed, even if two replies arrived together.
        // An early reply can still need the preceding interval. Keep at most
        // two ticks (67 ms), drain to rest on silence, and cut on a long gap.
        // Sample the interval containing the display time. Blending across a
        // third point instead would cut a corner, and skip a step of the gait.
        // The latest sample still owns actions, handoffs and the HUD.
        ViewFrame Playback(double due, Preferences preferences)
        {
            ulong step = Current.Tick - previous.Tick;
            if (due > 8)
            {
                earlier = previous = Current;
                remaining = 0;
            }
            if (remaining == 0)
                return new ViewFrame(Current, Current, 1, Controls, preferences);
            remaining = Math.Max(0, Math.Min(2, remaining - due));
            if (remaining > step)
            {
                int seat = ViewFrame.Watching(Current);
                if (previous.Tick > earlier.Tick && previous.Grip == Current.Grip &&
                    previous.Holder == Current.Holder && previous.Won == Current.Won &&
                    previous.Wipe == Current.Wipe && seat == ViewFrame.Watching(previous) &&
                    previous.Crew[seat].Life == Current.Crew[seat].Life)
                {
                    float t = (float)(1 - (remaining - step) / (previous.Tick - earlier.Tick));
                    return new ViewFrame(earlier, previous, t, Controls, preferences);
                }
                remaining = step;
            }
            return new ViewFrame(previous, Current, step == 0 ? 1 : (float)(1 - remaining / step), Controls, preferences);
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
                previous = next;
                earlier = session is IPacedRoom ? next : null;
                remaining = 0;
            }
            else if (!sameTick)
            {
                // Discard a gap on arrival. A second packet in this same
                // frame must not make the gap look like a walkable interval.
                if (session is IPacedRoom && next.Tick - Current.Tick > 8)
                {
                    earlier = previous = next;
                    remaining = 0;
                }
                else
                {
                    if (session is IPacedRoom)
                    {
                        earlier = previous;
                        remaining += next.Tick - Current.Tick;
                    }
                    previous = Current;
                }
            }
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
