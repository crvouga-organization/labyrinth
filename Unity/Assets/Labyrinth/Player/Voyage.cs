using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // Input cadence only. The session owns time, collision, actions and rewards.
    public sealed class Voyage
    {
        readonly IPlaySession session;
        readonly List<PlayContact> contacts = new List<PlayContact>(16);
        PlaySnapshot previous;
        double ticks;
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
            // Never issue a burst of seconds of stale intent after waking a laptop.
            ticks += Math.Min(Math.Max(elapsed, 0) * Rules.Hz, 8);
            while (ticks >= 1 - 1e-9)
            {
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
                ticks = Math.Max(0, ticks - 1);
            }
            return new ViewFrame(previous, Current, (float)ticks, Controls, preferences);
        }

        void Accept(PlaySnapshot next)
        {
            if (next == null || next.Island == null || next.Crew.Count != Rules.Crew ||
                next.Seat < 0 || next.Seat >= Rules.Crew || next.Phase < 0 || next.Phase >= Harbor.Journey * 2)
                throw new PlayException("The expedition view is incomplete. Please reconnect.");

            if (Current != null && (unchecked((int)(next.Run - Current.Run)) < 0 ||
                (next.Run == Current.Run && next.Tick <= Current.Tick)))
            {
                previous = Current;
                return;
            }

            bool cut = Current == null || next.Run != Current.Run || next.Island != Current.Island ||
                       next.Seat != Current.Seat;
            if (cut)
            {
                contacts.Clear();
                Controls.Orient(next.Crew[next.Seat]);
                hasContact = false;
            }
            previous = cut ? next : Current;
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
