using System;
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
            public void PollFrame() { }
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
            player.Controls.Sample(true, Buttons.F, 0, 0, settings);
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
                live.Inputs.Count == 1 && live.Inputs[0].Action == Verb.Call, "stale travel or lost edge");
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
            BrowserPassenger(island, settings);
        }

        // The room keeps ticking. Only the delivery times of its answers
        // change. The deck and wind share the displayed seconds.
        static void BrowserStanding(ControlIsland island)
        {
            var settings = new Preferences();
            foreach (int hz in new[] { 60, 144 })
            foreach (int batch in new[] { 3, 4, 6 })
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
                Require(held == 0 && worst < .001 && lag <= 6.001 && room.Snapshot.Tick - old <= 2.001 &&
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
