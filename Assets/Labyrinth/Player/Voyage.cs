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
        const int WalkTicks = 2, PassengerTicks = 6;
        // RoomWindow.Pump can deliver a full half-window in one frame.
        const int PollTicks = RoomLimits.CommandsInFlight / 2;
        const int RecoveryTicks = 12;
        readonly IPlaySession session;
        readonly List<PlayContact> contacts = new List<PlayContact>(16);
        readonly List<PlaySnapshot> history;
        readonly Action afterReply;
        PlaySnapshot previous;
        // Keep the exact admitted interval across loading. Constructing the eye
        // asks for the launch's ride, which needs both the sea and the brooks.
        (PlaySnapshot Left, PlaySnapshot Right, float Alpha) interval;

        double ticks, remaining, shownLag, burstTime, replyPhase;
        Buttons slowWalk;
        bool hasContact;
        ulong lastTick, lastSequence;

        public readonly Controls Controls = new Controls();
        public PlaySnapshot Current { get; private set; }
        public IReadOnlyList<PlayContact> Contacts => contacts;

        public Voyage(IPlaySession session)
        {
            this.session = session;
            if (session is IPacedRoom)
            {
                history = new List<PlaySnapshot>(PollTicks);
                afterReply = () => Accept(session.Snapshot);
            }
            Accept(session.Snapshot);
            interval = (Current, Current, 1);
        }

        public ViewFrame View(Preferences preferences) =>
            new ViewFrame(interval.Left, interval.Right, interval.Alpha, Controls, preferences);

        public ViewFrame Update(double elapsed, Preferences preferences,
            Func<PlaySnapshot, Command, Command> beforeAdvance = null)
        {
            Advance(elapsed, beforeAdvance);
            return View(preferences);
        }

        public void Advance(double elapsed, Func<PlaySnapshot, Command, Command> beforeAdvance = null)
        {
            contacts.Clear();
            var room = session as IPacedRoom;
            double due = Math.Max(elapsed, 0) * Rules.Hz;
            if (room == null) ticks += Math.Min(due, 8);
            else
            {
                // A reply may arrive between command ticks. Observe it on this
                // frame, including offers and contacts while waiting for credit.
                room.PollFrame(afterReply);
                Accept(room.Snapshot);

                // Keep one half-window for replies. A single long gap cannot
                // establish how long a new key has been down. Consecutive slow
                // frames with the same walk can sample the bounded batch again.
                var held = due >= PollTicks && elapsed < 2 ? Controls.Movement : Buttons.None;
                bool continuing = held != Buttons.None && held == slowWalk;
                slowWalk = held;
                ticks += due > RoomLimits.CommandsInFlight && !continuing ? 1 : Math.Min(due, PollTicks);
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
                    Controls.DiscardTap();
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
            interval = room != null ? Playback(due) : (previous, Current, (float)ticks);
        }

        // Measure the unshown part of the confirmed walk in room ticks.
        // Spend it at real speed, even if two replies arrived together.
        // An early reply can still need a preceding interval. Drain to rest
        // on silence and cut on a long gap.
        // Sample the interval containing the display time. Blending across a
        // third point instead would cut a corner, and skip a step of the gait.
        // The latest sample still owns actions, handoffs and the HUD.
        (PlaySnapshot, PlaySnapshot, float) Playback(double due)
        {
            if (due > 8 || remaining == 0)
            {
                history.Clear();
                remaining = shownLag = burstTime = replyPhase = 0;
                return (Current, Current, 1);
            }
            double received = remaining - shownLag;
            // Compare the delay at the start of each tick. Keep the
            // fraction since the last update across display frames.
            replyPhase = Math.Min(1, Math.Max(0, replyPhase + due - received));
            double step = due;
            if (received > WalkTicks + .5)
            {
                // Give recurrent bursts half a second of ordinary replies
                // before reducing the allowance by one tick per twelve.
                burstTime = Rules.Hz * .5 + (PollTicks - WalkTicks) * RecoveryTicks;
                // If the first batch straddled a command boundary, start
                // with that fraction of a step. Keep at least a quarter
                // frame visible. At 59 Hz a full frame here can leave
                // a short step several batches later.
                if (shownLag == 0 && due < 1 && ticks > 1e-9 && Current.Phase == history[0].Phase)
                    step = Math.Min(due, Math.Max(ticks, due * .25));
            }
            else burstTime = Math.Max(0, burstTime - due);
            remaining = Math.Max(0, remaining - step);
            int index = history.Count - 1;
            PlaySnapshot right = Current, left = history[index];
            if (remaining + replyPhase > WalkTicks) remaining = Math.Min(remaining, Window(left, due));
            while (index > 0 && remaining > Current.Tick - left.Tick)
            {
                int seat = ViewFrame.Watching(right);
                if (left.Grip != right.Grip || left.Holder != right.Holder || left.Won != right.Won ||
                    left.Wipe != right.Wipe || seat != ViewFrame.Watching(left) ||
                    left.Crew[seat].Life != right.Crew[seat].Life) break;
                right = left;
                left = history[--index];
            }
            if (index > 0) history.RemoveRange(0, index);
            remaining = Math.Min(remaining, Current.Tick - left.Tick);
            shownLag = remaining;
            double behind = remaining - (Current.Tick - right.Tick);
            return (left, right, (float)(1 - behind / (right.Tick - left.Tick)));
        }

        // Play confirmed motion at its original pace while standing or
        // continuing a stride. A new pair of replies can cross the falling
        // limit. Bound the pace of that frame as well as the total delay.
        double Window(PlaySnapshot last, double due)
        {
            double Steady() => Math.Min(PollTicks, Math.Max(WalkTicks + burstTime / RecoveryTicks - replyPhase,
                remaining - due / RecoveryTicks));
            double CatchUp() => Math.Max(WalkTicks, Math.Min(shownLag, remaining - due));

            var harbor = Current.Island.Port.Harbor;
            int seat = ViewFrame.Watching(Current);
            var sailor = Current.Crew[seat];
            bool riding = last.Phase != Current.Phase && ViewFrame.OnLaunch(harbor, sailor, Current.Phase);
            if (!riding)
            {
                // Use both ends of the buffered path. A bundle can
                // contain the first step out of a standing pause.
                var before = history[0].Crew[seat];
                if (seat == Current.Seat)
                {
                    if (sailor.Moving && Controls.WalkingAlong(sailor.Position - before.Position)) return Steady();
                    // A stop or turn can precede a whole batch of old
                    // steps. Spend those at up to twice their usual pace.
                    if (before.Moving) return Math.Max(WalkTicks, Math.Min(PollTicks, remaining - due));
                }
                if (sailor.Moving || before.Moving || !sailor.Position.Equals(before.Position) || sailor.Y != before.Y)
                    return WalkTicks;
                if (Controls.Movement == Buttons.None) return Steady();
            }
            // Spend an existing surplus while waiting for the first step.
            // Pressing a movement key must not cause a four-tick jump.
            if (Controls.Movement != Buttons.None || sailor.Moving)
                return CatchUp();
            // Let a passenger watch the whole crossing. Meet the quay
            // within the walking budget in either direction.
            int phase = Current.Phase % harbor.Crossing;
            return phase == 0 ? WalkTicks : Math.Min(PassengerTicks, WalkTicks + (harbor.Crossing - phase) * .1);
        }

        // Discard only time spent standing at the same spot. A first
        // confirmed step can then start on the frame it arrives, even
        // with a queue of idle replies ahead of it.
        bool LeavingRest(PlaySnapshot next)
        {
            if (remaining == 0 || Controls.Movement == Buttons.None || Current.Phase != next.Phase) return false;
            int seat = Current.Seat;
            var rest = Current.Crew[seat];
            if (rest.Moving || !rest.Active || !next.Crew[seat].Moving) return false;
            foreach (var frame in history)
            {
                var prior = frame.Crew[seat];
                if (frame.Phase != Current.Phase || prior.Moving || !prior.Active ||
                    !prior.Position.Equals(rest.Position) || prior.Y != rest.Y) return false;
            }
            return true;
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
                history?.Clear();
                remaining = shownLag = burstTime = replyPhase = 0;
            }
            else if (!sameTick)
            {
                // Discard a gap on arrival. A second packet in this same
                // frame must not make the gap look like a walkable interval.
                if (history != null && next.Tick - Current.Tick > 8)
                {
                    history.Clear();
                    previous = next;
                    remaining = shownLag = burstTime = replyPhase = 0;
                }
                else
                {
                    if (history != null)
                    {
                        if (LeavingRest(next))
                        {
                            history.Clear();
                            remaining = shownLag = replyPhase = 0;
                        }
                        if (history.Count == PollTicks) history.RemoveAt(0);
                        history.Add(Current);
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
