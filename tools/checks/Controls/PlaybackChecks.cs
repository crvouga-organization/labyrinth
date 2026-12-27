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
        }
    }
}
