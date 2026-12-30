using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        sealed class WalkRoom : RecordedPlay, IPacedRoom
        {
            public bool CanAdvance { get; set; } = true;
            public readonly Queue<PlaySnapshot> Replies = new Queue<PlaySnapshot>();
            public void PollFrame(Action afterReply)
            {
                while (Replies.Count > 0)
                {
                    Snapshot = Replies.Dequeue();
                    afterReply();
                }
            }
        }

        // A straight walk at 3 m/s. Only delivery changes. The room publishes
        // its latest confirmed sample when two replies arrive together.
        static void BrowserWalk()
        {
            var island = new ControlIsland();
            var settings = new Preferences { DeckMotion = 0 };
            PlaySnapshot Step(int tick)
            {
                var view = OnDeck(island, (ulong)tick);
                ref var sailor = ref ((Sailor[])view.Crew)[0];
                sailor.Position = new Point(.1f * tick, 0);
                sailor.Moving = true;
                view.Clock = tick;
                return view;
            }

            // Change the phase of a single-frame tap relative to the
            // 30 Hz commands. Turn on release. Only the original direction
            // should reach the room, once, alongside the button edge.
            foreach (int hz in new[] { 60, 90, 120, 144, 240 })
            for (int offset = 0; offset < hz / 2; ++offset)
            {
                var room = new WalkRoom { Snapshot = Step(0) };
                var run = new Player.Voyage(room);
                var keys = run.Controls;
                keys.Sample(true, Buttons.None, 0, 0, settings);
                var forward = Point.Forward(keys.Yaw);
                for (int i = 0; i < hz; ++i)
                {
                    keys.Sample(true, i == offset ? Buttons.W | Buttons.F : Buttons.None,
                        i == offset + 1 ? 120 : 0, 0, settings);
                    run.Advance(1.0 / hz);
                }
                int calls = 0;
                foreach (var input in room.Inputs)
                {
                    if (input.Action == Verb.Call) ++calls;
                    var expected = input.Action == Verb.Call ? forward : default;
                    Require(input.Walk.Distance(expected) < .00001f, $"lost or repeated tap at {hz} Hz, frame {offset}");
                }
                Require(calls == 1 && room.Inputs.Count == Rules.Hz, "tap changed command or action count");
            }

            {
                var room = new WalkRoom { Snapshot = Step(0) };
                var run = new Player.Voyage(room);
                var keys = run.Controls;
                void Read(Buttons held, Buttons taps = Buttons.None)
                    => keys.Sample(true, held, 0, 0, settings, null, taps);
                Read(Buttons.None);
                Read(Buttons.None, Buttons.A);
                run.Advance(4.0 / Rules.Hz);
                Require(room.Inputs.Count == 4 && room.Inputs[0].Walk.Dot(Point.Forward(keys.Yaw).Right) < -.99f &&
                    room.Inputs.TrueForAll(q => q.Sequence == room.Inputs[0].Sequence || q.Walk.Squared == 0),
                    "tap within a display frame was lost or stretched over a batch");
                Read(Buttons.W);
                Require(keys.Next(0).Walk.Squared > 0, "held key did not move");
                Read(Buttons.W);
                Read(Buttons.None);
                Require(keys.Next(0).Walk.Squared == 0, "extra step after releasing a hold");
                Read(Buttons.A);
                keys.Next(0);
                Read(Buttons.D);
                Read(Buttons.None);
                Require(keys.Next(0).Walk.Dot(Point.Forward(keys.Yaw).Right) > .99f && keys.Next(0).Walk.Squared == 0,
                    "a new direction tapped at the end of a hold did not get one step");
                Read(Buttons.S);
                Read(Buttons.W | Buttons.S);
                Read(Buttons.None);
                Require(keys.Next(0).Walk.Squared == 0, "opposing keys left a pending step");
                Read(Buttons.W);
                Read(Buttons.None);
                Read(Buttons.D, Buttons.S);
                Require(keys.Next(0).Walk.Dot(Point.Forward(keys.Yaw).Right) > .99f, "old tap overrode a held turn");
                Read(Buttons.None);
                Read(Buttons.A);
                keys.Release();
                Read(Buttons.None);
                Require(keys.Next(0).Walk.Squared == 0, "tap crossed focus loss");
            }

            foreach (int hz in new[] { 60, 120, 144 })
            foreach (bool jitter in new[] { false, true })
            {
                var room = new WalkRoom { Snapshot = Step(0) };
                var voyage = new Player.Voyage(room);
                voyage.Controls.Sample(true, Buttons.None, 0, 0, settings);
                double worst = 0, lag = 0;
                int held = 0;
                ViewFrame previous = default;
                for (int i = 1; i <= hz * 10; ++i)
                {
                    int tick = i * Rules.Hz / hz;
                    if (jitter && tick % 7 == 3) --tick;
                    if ((ulong)tick > room.Snapshot.Tick) room.Snapshot = Step(tick);
                    voyage.Controls.Sample(true, Buttons.W | (i == 5 ? Buttons.F : 0), 1, 0, settings);
                    var frame = voyage.Update(1.0 / hz, settings);
                    Require(frame.Alpha >= 0 && frame.Alpha <= 1 && frame.Yaw == voyage.Controls.Yaw &&
                        frame.Seconds >= previous.Seconds && frame.Seconds <= tick / (double)Rules.Hz + .00001,
                        "browser walked beyond the room, rewound, or delayed look");
                    if (i > hz)
                    {
                        float dx = frame.Eye.X - previous.Eye.X;
                        if (dx == 0) held++;
                        worst = Math.Max(worst, Math.Abs(dx * hz - 3));
                        lag = Math.Max(lag, tick - frame.Seconds * Rules.Hz);
                    }
                    previous = frame;
                }
                Console.WriteLine($"Browser walk at {hz} Hz, paired replies {jitter}: {held} holds, " +
                    $"worst speed error {worst:F3} m/s, furthest behind {lag:F2} ticks");
                Require(held == 0 && worst < .1 && lag <= 2.01, "uneven browser walk or stale view");
                Require(room.Inputs.Count == 10 * Rules.Hz &&
                    room.Inputs.FindAll(c => c.Action == Verb.Call).Count == 1,
                    "display timing changed command cadence or replayed a button");
            }

            // Jump to a pair of replies, then turn a corner. There is no
            // input credit. The button must wait, the sound must not.
            var live = new WalkRoom { Snapshot = Step(0), CanAdvance = false };
            var player = new Player.Voyage(live);
            player.Controls.Sample(true, Buttons.None, 0, 0, settings);
            player.Controls.Sample(true, Buttons.F | Buttons.W, 0, 0, settings);
            player.Controls.Sample(true, Buttons.None, 0, 0, settings);
            live.Snapshot = Step(2);
            var corner = Step(3);
            ((Sailor[])corner.Crew)[0].Position = new Point(.2f, .1f);
            corner.Contacts = new[] { new PlayContact(3, 1, ContactKind.Bell, 0, island.Port.Harbor.Ship, 0, .4f) };
            ViewFrame Half() => player.Update(.5 / Rules.Hz, settings);
            Half();
            Half();
            live.Snapshot = corner;
            var before = Half();
            Require(player.Current == corner && player.Contacts.Count == 1 && live.Inputs.Count == 0 &&
                before.Eye.Distance(new Point(.15f, 0)) < .00001f, "early turn, late reply or input without credit");
            Require(Half().Eye.Distance(new Point(.2f, 0)) < .00001f && player.Contacts.Count == 0 &&
                Half().Eye.Distance(new Point(.2f, .05f)) < .00001f, "cut a corner or repeated a sound");
            live.CanAdvance = true;
            Half();
            var still = Half();
            still.SailorAt(0, out Point speed);
            Require(still.Eye.Equals(corner.Crew[0].Position) && speed.Length == 0 &&
                live.Inputs.Count == 1 && live.Inputs[0].Walk.Squared == 0 &&
                live.Inputs[0].Action == Verb.Call, "stale travel or lost edge");
            // The same turn and bell in one browser poll. The second reply
            // also carries the last sound from the first.
            var pair = new WalkRoom { Snapshot = Step(1) };
            var bend = new Player.Voyage(pair);
            var first = Step(2);
            first.Contacts = new[] { new PlayContact(2, 1, ContactKind.Bell, 0, island.Port.Harbor.Ship, 0, .4f) };
            var second = Step(3);
            ((Sailor[])second.Crew)[0] = corner.Crew[0];
            second.Contacts = first.Contacts;
            pair.Replies.Enqueue(first);
            pair.Replies.Enqueue(second);
            Require(bend.Update(1d / 60, settings).Eye.Distance(new Point(.15f, 0)) < .00001f &&
                    bend.Current == second && bend.Contacts.Count == 1 &&
                    bend.Update(1d / 60, settings).Eye.Distance(new Point(.2f, 0)) < .00001f &&
                    bend.Contacts.Count == 0 &&
                    bend.Update(1d / 60, settings).Eye.Distance(new Point(.2f, .05f)) < .00001f,
                    "one poll cut the corner, lost a reply or repeated a contact");
            var offer = Step(3);
            ((Sailor[])offer.Crew)[0] = corner.Crew[0];
            offer.Holder = 0;
            offer.Grip = Grip.Player;
            offer.Cargo = new PropPose(new Point(1, 1), 3);
            live.Snapshot = offer;
            Require(Half().Cargo.At.Equals(offer.Cargo.At), "late change of grip on a stopped tick");
            live.Snapshot = Step(24);
            var jump = Half();
            Require(jump.Eye.Equals(live.Snapshot.Crew[0].Position) && jump.Previous == live.Snapshot,
                "long pause played as travel");
            live.Snapshot = Step(26);
            Half();
            var fallen = Step(27);
            ((Sailor[])fallen.Crew)[0].Life = Condition.Down;
            live.Snapshot = fallen;
            Require(Half().Eye.Equals(fallen.Crew[0].Position), "fall held a stale eye");
            live.Snapshot = OnDeck(new ControlIsland { Seed = 1 }, 0, 1);
            var next = Half();
            Require(next.Current == live.Snapshot && next.Previous == live.Snapshot && next.Seconds == 0 &&
                player.Contacts.Count == 0, "next trip inherited a previous interval");

            live = new WalkRoom { Snapshot = Step(0) };
            player = new Player.Voyage(live);
            Half();
            live.Snapshot = Step(100);
            live.Frames.Enqueue(Step(101));
            var reconnect = Half();
            Require(reconnect.Previous.Tick == 100 && reconnect.Current.Tick == 101 &&
                    Math.Abs(reconnect.Seconds * Rules.Hz - 100.5) < .001, "two arrivals replayed a gap");

            BrowserStanding(island);
            BrowserStride(island, settings);
            BrowserPassenger(island, settings);
        }

        static void BrowserStride(ControlIsland island, Preferences settings)
        {
            PlaySnapshot Walk(int tick)
            {
                var view = OnDeck(island, (ulong)tick);
                ref var sailor = ref ((Sailor[])view.Crew)[0];
                sailor.Position = new Point(0, tick * .125f);
                sailor.Yaw = 0;
                sailor.Moving = tick > 0;
                view.Clock = tick;
                return view;
            }

            // The previous command was still at rest. The first moving
            // reply can be anywhere in a full poll. Show it immediately.
            const int poll = RoomLimits.CommandsInFlight / 2;
            for (int rest = 0; rest < poll; rest++)
            {
                var room = new WalkRoom { Snapshot = Walk(0) };
                var voyage = new Player.Voyage(room);
                voyage.Controls.Sample(true, Buttons.None, 0, 0, settings);
                voyage.Controls.Sample(true, Buttons.W, 0, 0, settings);
                for (int i = 1; i <= poll; i++)
                {
                    var step = Walk(Math.Max(0, i - rest));
                    step.Tick = (ulong)i;
                    step.Clock = i;
                    room.Replies.Enqueue(step);
                }
                var first = voyage.Update(1d / 60, settings);
                Require(first.Eye.Z == .0625f && voyage.Current.Tick == poll,
                        $"a bundle with {rest} idle replies delayed or skipped the first step");
            }
            foreach (int hz in new[] { 59, 60, 61, 144 })
            foreach (int batch in new[] { 3, 4, 6, 7, 8 })
            foreach (bool mixed in new[] { false, true })
            {
                var room = new WalkRoom { Snapshot = Walk(0) };
                var voyage = new Player.Voyage(room);
                voyage.Controls.Sample(true, Buttons.None, 0, 0, settings);
                double old = 0, worst = 0, lag = 0, fastest = 0;
                int sent = 0, held = 0;
                for (int i = 1; i <= 8 * hz; i++)
                {
                    int tick = i * Rules.Hz / hz;
                    // Once per half second hold the first few replies, then
                    // deliver the rest separately. End with three clear seconds.
                    int phase = tick % (Rules.Hz / 2);
                    int pending = mixed ? (phase < batch ? phase : 0) : tick % batch;
                    int delivered = i <= 5 * hz ? tick - pending : tick;
                    while (sent < delivered) room.Replies.Enqueue(Walk(++sent));
                    voyage.Controls.Sample(true, Buttons.W | (i == 3 * hz ? Buttons.F : 0), .1f, 0, settings);
                    var view = voyage.Update(1d / hz, settings);
                    double at = view.Eye.Z * 8;
                    Require(at <= sent + .0001 && at >= old && view.Yaw == voyage.Controls.Yaw,
                        "held walk delayed look, rewound or led the room");
                    double pace = (at - old) * hz / Rules.Hz;
                    if (i > hz && i <= 5 * hz)
                    {
                        if (at == old) held++;
                        worst = Math.Max(worst, Math.Abs(pace - 1));
                    }
                    if (i > 5 * hz) fastest = Math.Max(fastest, pace);
                    lag = Math.Max(lag, sent - at);
                    old = at;
                }
                Console.WriteLine($"Walking at {hz} Hz in batches of {batch}, mixed {mixed}, holds {held}, worst pace error {worst:P2}, lag {lag:F2} ticks, recovery {fastest:F3}");
                Require(held == 0 && worst < .001 && lag <= batch + .001 && fastest < 1.085 &&
                    sent - old <= 2.001 && room.Inputs.Count == 8 * Rules.Hz &&
                    room.Inputs.FindAll(c => c.Action == Verb.Call).Count == 1, "a bundle interrupted a continuing walk");
            }

            // Release, reverse, turn with the mouse or meet an obstacle
            // just after a burst. Drain the old stride at up to twice
            // its pace. No extra commands and no motion past the last step.
            foreach (int batch in new[] { 6, poll })
            {
                Change(batch, Buttons.None);
                Change(batch, Buttons.S);
                Change(batch, Buttons.W, dx: 660);
                Change(batch, Buttons.W, stopped: true);
            }
            // The button can come up just before the moving replies
            // arrive. They still belong to the walk, in the same order.
            var late = new WalkRoom { Snapshot = Walk(12) };
            var released = new Player.Voyage(late);
            for (int i = 13; i <= 18; i++) late.Replies.Enqueue(Walk(i));
            Require(released.Update(1d / 60, settings).Eye.Z == 13 * .125f, "release skipped a late stride");

            void Change(int batch, Buttons keys, float dx = 0, bool stopped = false)
            {
                var room = new WalkRoom { Snapshot = Walk(12) };
                var voyage = new Player.Voyage(room);
                voyage.Controls.Sample(true, Buttons.None, 0, 0, settings);
                voyage.Controls.Sample(true, Buttons.W, 0, 0, settings);
                int end = 12 + batch;
                for (int i = 13; i <= end; i++) room.Replies.Enqueue(Walk(i));
                float at = voyage.Update(1d / 60, settings).Eye.Z * 8;
                Require(at == 12.5f, "an established walk skipped the first confirmed step");
                if (stopped)
                {
                    var stop = Walk(end + 1);
                    ref var sailor = ref ((Sailor[])stop.Crew)[0];
                    sailor.Moving = false;
                    sailor.Position = room.Snapshot.Crew[0].Position;
                    room.Replies.Enqueue(stop);
                }
                for (int i = 1; i <= 12; i++)
                {
                    voyage.Controls.Sample(true, keys, i == 1 ? dx : 0, 0, settings);
                    var view = voyage.Update(1d / 60, settings);
                    float now = view.Eye.Z * 8;
                    Require(now >= at && now <= at + 1 && now <= end && view.Yaw == voyage.Controls.Yaw,
                        $"changed stride jumped from {at} to {now}");
                    if (i == batch - 1) Require(room.Snapshot.Tick - view.Seconds * Rules.Hz <= 2.001, "late change of stride");
                    at = now;
                }
                Require(at == end && room.Inputs.Count == 6, "stale stride or held command after stopping");
            }
        }

        // The room keeps ticking. Only the delivery times of its answers
        // change. The deck and wind share the displayed seconds.
        static void BrowserStanding(ControlIsland island)
        {
            var settings = new Preferences();
            foreach (int hz in new[] { 59, 60, 61, 144 })
            foreach (int batch in new[] { 3, 4, 6, 7, 8 })
            {
                var room = new WalkRoom { Snapshot = OnDeck(island, 0) };
                var player = new Player.Voyage(room);
                player.Controls.Sample(true, Buttons.None, 0, 0, settings);
                double old = 0, worst = 0, lag = 0;
                int held = 0;
                for (int i = 1; i <= 8 * hz; i++)
                {
                    int tick = i * Rules.Hz / hz;
                    int delivered = i <= 5 * hz ? tick - tick % batch : tick;
                    if (room.Snapshot.Tick < (ulong)delivered)
                        room.Snapshot = OnDeck(island, (ulong)delivered);
                    player.Controls.Sample(true, i == 2 * hz ? Buttons.F : Buttons.None, 1, 0, settings);
                    var view = player.Update(1.0 / hz, settings);
                    double now = view.Seconds * Rules.Hz;
                    Require(view.Yaw == player.Controls.Yaw && now >= old - .00001 && now <= delivered + .00001,
                            "standing on deck delayed look, rewound or went beyond the room");
                    if (i > hz && i <= 5 * hz)
                    {
                        if (now == old) ++held;
                        worst = Math.Max(worst, Math.Abs((now - old) * hz / Rules.Hz - 1));
                    }
                    lag = Math.Max(lag, delivered - now);
                    old = now;
                }
                Console.WriteLine($"Deck at {hz} Hz in batches of {batch}, holds {held}, worst pace error {worst:P2}, lag {lag:F2} ticks");
                Require(held == 0 && worst < .001 && lag <= batch + .001 && room.Snapshot.Tick - old <= 2.001 &&
                        room.Inputs.Count == 8 * Rules.Hz && room.Inputs.FindAll(c => c.Action == Verb.Call).Count == 1,
                        "a burst stopped the deck, delayed a later walk or changed a command");
            }

            var live = new WalkRoom { Snapshot = OnDeck(island, 0) };
            var voyage = new Player.Voyage(live);
            voyage.Controls.Sample(true, Buttons.None, 0, 0, settings);
            live.Snapshot = OnDeck(island, 6);
            double at = voyage.Update(1.0 / 60, settings).Seconds * Rules.Hz;
            Require(Math.Abs(at - .5) < .001, "the first burst jumped the deck");
            voyage.Controls.Sample(true, Buttons.W, 1, 0, settings);
            var waiting = voyage.Update(1.0 / 60, settings);
            Require(waiting.Seconds * Rules.Hz <= at + 1.001 && live.Inputs.Count == 1,
                    "pressing walk jumped the deck or waited for an update");
            live.Snapshot = OnDeck(island, 7);
            ((Sailor[])live.Snapshot.Crew)[0].Moving = true;
            Require(7 - voyage.Update(1.0 / 60, settings).Seconds * Rules.Hz <= 2.001,
                    "a confirmed step inherited the standing delay");
        }

        static void BrowserPassenger(ControlIsland island, Preferences settings)
        {
            var harbor = island.Port.Harbor;
            PlaySnapshot Ride(int tick)
            {
                var view = OnDeck(island, (ulong)tick);
                view.Clock = tick;
                view.Phase = tick % (2 * harbor.Crossing);
                ref var sailor = ref ((Sailor[])view.Crew)[0];
                sailor.Position = harbor.Boat(view.Phase);
                sailor.Y = harbor.BoatStanding(sailor.Position, view.Phase);
                view.Cargo = new PropPose(sailor.Position, sailor.Y);
                return view;
            }

            // A seven tick batch can move the boat more than a metre, even
            // though nothing on the launch has gone anywhere relative to it.
            var earlier = Ride(harbor.Crossing / 2 - 3);
            var later = Ride(harbor.Crossing / 2 + 4);
            var middle = new ViewFrame(earlier, later, .5f, new Controls(), settings);
            var rider = middle.SailorAt(0, out var velocity);
            Require(earlier.Cargo.At.Distance(later.Cargo.At) > 1 && middle.Eye.Distance(middle.Boat) < .001f &&
                rider.Position.Distance(middle.Boat) < .001f && velocity.Length == 0 &&
                middle.Cargo.At.Distance(middle.Boat) < .001f, "long batch separated passenger or cargo from launch");

            var walk = new WalkRoom { Snapshot = Ride(90) };
            var up = new Player.Voyage(walk);
            up.Controls.Sample(true, Buttons.None, 0, 0, settings);
            walk.Snapshot = Ride(96);
            double at = up.Update(1.0 / 60, settings).Seconds * Rules.Hz;
            Require(Math.Abs(at - 90.5) < .001, "late batch jumped ahead on arrival");
            for (int i = 1; i <= 10; ++i)
            {
                if (i % 2 == 0) walk.Snapshot = Ride(96 + i / 2);
                up.Controls.Sample(true, Buttons.W, 1, 0, settings);
                var view = up.Update(1.0 / 60, settings);
                double now = view.Seconds * Rules.Hz;
                Require(now >= at && now <= at + 1.001 && view.Yaw == up.Controls.Yaw,
                    "walking on a moving launch jumped the view or delayed look");
                at = now;
            }
            Require(walk.Snapshot.Tick - at <= 2.001 && walk.Inputs.Count == 5,
                "walking inherited the full passenger delay or missed input");

            // The same passage in both directions. Withhold five updates,
            // then send them together. Alternate individual and late replies.
            foreach (int start in new[] { 0, harbor.Crossing })
            foreach (int hz in new[] { 60, 144 })
            {
                var room = new WalkRoom { Snapshot = Ride(start) };
                var voyage = new Player.Voyage(room);
                voyage.Controls.Sample(true, Buttons.None, 0, 0, settings);
                double old = start, worst = 0, lag = 0, shortest = 1;
                int shortened = 0;
                int frames = harbor.Crossing * hz / Rules.Hz;
                for (int i = 1; i <= frames; ++i)
                {
                    int tick = i * Rules.Hz / hz;
                    int delivered = tick % 12 <= 6 ? tick : tick - tick % 12 + 6;
                    if (tick >= harbor.Crossing - 54) delivered = tick;
                    if (room.Snapshot.Tick < (ulong)(start + delivered)) room.Snapshot = Ride(start + delivered);
                    voyage.Controls.Sample(true, Buttons.None, 1, 0, settings);
                    var frame = voyage.Update(1.0 / hz, settings);
                    double shown = frame.Seconds * Rules.Hz;
                    Require(frame.Yaw == voyage.Controls.Yaw && shown >= old - .00001 &&
                        shown <= start + delivered + .00001, "delayed look, reversed or unconfirmed passage");
                    if (frame.Eye.Distance(frame.Boat) >= .001f)
                        throw new InvalidOperationException($"Left the boat at {shown:F2} between " +
                            $"{frame.Previous.Tick} and {frame.Current.Tick} by {frame.Eye.Distance(frame.Boat):F3} m");
                    if (tick > 12 && tick < harbor.Crossing - 54)
                    {
                        // 144 Hz is not a multiple of 30. At the first longer
                        // batch interval the display reaches the end of the
                        // known passage part way through one frame.
                        double speed = (shown - old) * hz / Rules.Hz;
                        if (old + Rules.Hz / (double)hz > start + delivered + .00001)
                        {
                            ++shortened;
                            shortest = Math.Min(shortest, speed);
                        }
                        else worst = Math.Max(worst, Math.Abs(speed - 1));
                    }
                    lag = Math.Max(lag, start + delivered - shown);
                    old = shown;
                }
                Console.WriteLine($"Passenger at {hz} Hz from phase {start}, {shortened} partial frames, " +
                    $"shortest {shortest:P0}, worst error with travel left {worst:P2}, lag {lag:F2} ticks");
                Require(shortened <= (hz == 60 ? 0 : 1) && shortest > .59 && worst < .001 &&
                    lag <= 6.001 && start + harbor.Crossing - old <= 2.001 &&
                    room.Inputs.Count == harbor.Crossing, "late updates broke the ride, arrival or command rate");
                for (int i = 0; i < hz; ++i)
                    old = voyage.Update(1.0 / hz, settings).Seconds * Rules.Hz;
                Require(Math.Abs(start + harbor.Crossing - old) < .00001, "continued sailing without an update");
            }
        }
    }
}
