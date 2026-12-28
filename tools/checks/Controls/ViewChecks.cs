using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Only geometry needed for these recorded seat/prop samples is the
        // surveyed landing. Any attempt to infer offers from scenery fails.
        sealed class ControlIsland : IIsland
        {
            public ulong Seed { get; set; }
            public Port Port => new Port(default, new Point(74, -420), default, default, default,
                default, default, default, default, default, Supplier.TradingBoat, 1, 1, true);
            public Geography Frame => throw new NotSupportedException();
            public IReadOnlyList<Plot> Plots => throw new NotSupportedException();
            public IReadOnlyList<Block> Walls => throw new NotSupportedException();
            public IReadOnlyList<Stem> Trees => throw new NotSupportedException();
            public IReadOnlyList<Point> Road => throw new NotSupportedException();
            public Works Works => throw new NotSupportedException();
            public Farm Farm => throw new NotSupportedException();
            public Climate Climate => throw new NotSupportedException();
            public Func<Point, Surface> Bank;
            public Surface Sample(Point p) => Bank == null ? throw new NotSupportedException() : Bank(p);
        }

        static void CheckResidentPoseIntervals()
        {
            var clock = new ResidentPoses();
            var actor = new ActorPose(1, ActorKind.Resident, default, default, default);
            var cup = new ActorPose(1, ActorKind.Resident, default, default, default, phase: .5f, pose: DayLife.Drinking);
            const float dt = 1f / 60;
            float elapsed = 0;
            int solved = 0;
            for (int i = 0; i < 60; i++)
            {
                if (clock.Due(actor, dt, i, false, false, false, (i & 1) == 0, out float seconds)) solved++;
                elapsed += seconds;
            }
            Require(solved == 30 && MathF.Abs(elapsed - 1) < .00001f, "distant work lost time between poses");

            // A distant walker climbs a bank. The rig can hold the pose
            // between samples but the person must keep travelling.
            var walker = new ResidentPoses();
            var hips = new Vector3(.03125f, .875f, -.015625f);
            for (int i = 0; i < 30; i++)
            {
                var here = new PropPose(new Point(100, i / 16f), i / 64f);
                var next = new PropPose(new Point(100, (i + 1) / 16f), (i + 1) / 64f);
                var half = ViewFrame.Interpolate(here, next, .5f);
                Require(walker.Due(actor, dt, 2 * i, false, false, false, false, out _), "missed a full pose");
                var pelvis = new Vector3(100, here.Bottom, here.At.Z) + hips;
                walker.Anchor(here, pelvis);
                Require(!walker.Due(actor, dt, 2 * i + 1, false, false, false, true, out _) &&
                        walker.Follow(half, out var between) && between == pelvis + new Vector3(0, 1f / 128, 1f / 32) &&
                        !walker.Follow(half, out _), "distant walker held position or moved twice");
                hips.X = -hips.X;
            }
            Require(!ResidentPoses.ShowsTools(new Point(45.01f, 0), default) &&
                ResidentPoses.ShowsTools(new Point(27, 36), default), "hand prop reach changed");
            Require(!clock.Due(actor, dt, 0, false, false, true, false, out _) &&
                clock.Due(actor, dt, 1, false, false, false, true, out float caught) && caught == 2 * dt,
                "a resident returning to view missed the catch-up");
            Require(clock.Due(actor, dt, 2, false, true, false, true, out _) &&
                clock.Due(actor, dt, 2, true, false, true, true, out _) &&
                clock.Due(cup, dt, 2, false, false, true, true, out _) &&
                clock.Due(actor, .045f, 2, false, false, false, true, out _),
                "deferred a close tool, a load, a raised cup or a slow frame");
        }

        static void CheckStandingFeet()
        {
            var at = new Point(18, 21);
            int samples = 0;
            Surface Rise(Point p)
            {
                ++samples;
                return new Surface(.2f * (p.X - at.X), 0, 0, 0, 0, 0, 0, default);
            }
            var shore = new ControlIsland { Seed = 7, Bank = Rise };
            var feet = new StandingFeet();
            var away = new BoatPose(new Point(0, -10), 0);
            feet.Resolve(shore, away, default, at, 0, 0, out var left, out var right);
            int surveyed = samples;
            Require(surveyed > 0 && left.Y < 0 && right.Y > 0, "two soles did not follow a cross slope");
            for (int i = 0; i < 3600; i++)
            {
                feet.Resolve(shore, away, default, at, 0, 0, out var a, out var b);
                Require(a.Y == left.Y && b.Y == right.Y && a.Gradient.X == left.Gradient.X, "a resting tangent drifted");
            }
            var below = new BoatPose(at, 0);
            feet.Resolve(shore, below, new Ride(.08f, 0, 0), at, 0, 0, out left, out right);
            Require(left.Id == 1 && right.Y == .08f, "a launch arriving underfoot inherited the bank");
            feet.Resolve(shore, below, new Ride(.04f, .02f, 0), at, 0, 0, out left, out right);
            Require(left.Y == .04f && right.Gradient.Z == .02f, "the launch stopped following the swell");
            feet.Resolve(shore, away, default, at, 0, 0, out left, out right);
            Require(samples == surveyed && left.Id == 0 && right.Y > 0, "resampled unmoved feet or retained the launch");
            feet.Resolve(shore, away, default, at, 0, MathF.PI, out left, out right);
            Require(left.Y > 0 && right.Y < 0, "turning left the feet on the old slope");
            var step = at + new Point(.22f, 0);
            feet.Resolve(shore, away, default, step, 0, MathF.PI, out left, out right);
            Require(right.Y > 0, "a step did not move the supports");
            feet.Resolve(shore, away, default, step, 1, MathF.PI, out left, out right);
            Require(left.Y == 1 && right.Y == 1, "a raised floor inherited the bank");
            var next = new ControlIsland { Seed = shore.Seed, Bank = _ => new Surface(1.1f, 0, 0, 0, 0, 0, 0, default) };
            feet.Resolve(next, away, default, step, 1, MathF.PI, out left, out right);
            Require(left.Y == 1.1f && right.Y == 1.1f, "a newly mounted island inherited the old floor");
        }

        static PlaySnapshot OnDeck(IIsland island, ulong tick, uint run = 0)
        {
            var sailors = new Sailor[Rules.Crew];
            sailors[0] = new Sailor { Online = true, Occupied = true, Position = island.Port.Harbor.Seat(0),
                Y = Harbor.Deck, Yaw = 0.125f, Pitch = 0.008f, Ack = 19, Purse = 5 };
            return new PlaySnapshot { Island = island, Crew = sailors, Tick = tick, Run = run };
        }

        static void ControlFrames()
        {
            CheckResidentPoseIntervals();
            CheckStandingFeet();
            var preferences = new Preferences { DeckMotion = 0 };
            var island = new ControlIsland { Seed = 7 };
            var counter = OnDeck(island, 0);
            counter.Offers = new[] { new PlayOffer(OfferKind.Buy, price: 2) };
            var keys = new Controls();
            keys.Sample(true, Buttons.None, 0, 0, preferences, counter);
            keys.Sample(true, Buttons.Two | Buttons.E, 0, 0, preferences, counter);
            var choice = keys.Next(0);
            Require(choice.Slot == Outfitter.SpearSlot && choice.Action == Verb.None, "bought with the old quote");
            keys.Sample(true, Buttons.E, 0, 0, preferences, counter);
            Require(keys.Next(0).Action == Verb.None, "bought before the next quote");
            var customer = counter.Crew[0];
            customer.Selected = choice.Slot;
            counter.Crew = new[] { customer };
            counter.Offers = new[] { new PlayOffer(OfferKind.BuySpear, price: 4) };
            keys.Sample(true, Buttons.E, 0, 0, preferences, counter);
            Require(keys.Next(0).Action == Verb.Use, "confirmed price unavailable");
            counter.Offers = new[] { new PlayOffer(OfferKind.Rescue, target: 1) };
            keys.Sample(true, Buttons.Three | Buttons.E, 0, 0, preferences, counter);
            Require(keys.Next(0).Action == Verb.Use, "slot change prevented rescue");
            foreach (int hz in new[] { 15, 30, 60, 90, 120, 144, 165, 240 })
            {
                var replay = new RecordedPlay { Snapshot = OnDeck(island, 0) };
                var cadence = new Player.Voyage(replay);
                cadence.Controls.Sample(true, Buttons.None, 0, 0, preferences);
                for (int i = 0; i < hz * 5; i++)
                {
                    cadence.Controls.Sample(true, i == 1 ? Buttons.E : Buttons.None, 30f / hz, 0, preferences);
                    cadence.Update(1.0 / hz, preferences);
                }
                int pressed = 0;
                foreach (Command input in replay.Inputs) if (input.Action == Verb.Use) ++pressed;
                Require(replay.Inputs.Count == 5 * Rules.Hz && pressed == 1 &&
                    MathF.Abs(cadence.Controls.Yaw - 0.485f) < 0.00005f, "rate-dependent input at " + hz + " Hz");
            }
            var session = new RecordedPlay { Snapshot = OnDeck(island, 0) };
            var voyage = new Player.Voyage(session);
            var controls = voyage.Controls;
            void Frame(Buttons keys, float x = 0, float y = 0) => controls.Sample(true, keys, x, y, preferences);
            Frame(Buttons.Q, 1200, 400);
            Frame(Buttons.W | Buttons.D | Buttons.E | Buttons.Three, 100, 20);
            var view = voyage.Update(1.0 / 120, preferences);
            Require(MathF.Abs(view.Yaw - 0.365f) < 1e-5f && MathF.Abs(view.Pitch - 0.056f) < 1e-5f &&
                    session.Inputs.Count == 0, "look lagged a tick, changed sign or used the focus warp");
            Frame(Buttons.W | Buttons.D | Buttons.Q | Buttons.Four);
            voyage.Update(3.0 / 120, preferences);
            var first = session.Inputs[0];
            Require(first.Sequence == 20 && first.Action == Verb.Use && first.Slot == 2 &&
                MathF.Abs(first.Walk.Length - 1) < 1e-5f && first.Walk.Dot(Point.Forward(view.Yaw)) > 0.7f,
                "diagonal or buffered edge");
            Frame(Buttons.W | Buttons.S | Buttons.A | Buttons.D);
            voyage.Update(2.0 / 30, preferences);
            Require(session.Inputs.Count == 3 && session.Inputs[1].Action == Verb.Drop &&
                    session.Inputs[1].Slot == 3 && session.Inputs[2].Action == Verb.None &&
                    session.Inputs[2].Walk.Length == 0, "one press repeated during catch-up");
            Frame(Buttons.F | Buttons.R | Buttons.Z | Buttons.N);
            foreach (var action in new[] { Verb.Call, Verb.ResetWeight, Verb.Sleep, Verb.New })
                Require(controls.Next(0).Action == action, "lost verb " + action);
            for (byte i = 0; i < 4; ++i)
            {
                Frame((Buttons)((int)Buttons.One << i));
                Require(controls.Next(0).Slot == i, "slot " + i);
            }
            Frame(Buttons.W | Buttons.E);
            controls.Sample(false, Buttons.W, 400, 400, preferences);
            Frame(Buttons.Q, 1500, 1500);
            var neutral = controls.Next(200);
            Require(neutral.Sequence == 201 && neutral.Action == Verb.None && neutral.Walk.Length == 0 &&
                    MathF.Abs(neutral.Yaw - view.Yaw) < 1e-5f, "stuck key or focus jump");
            preferences.InvertY = true;
            Frame(Buttons.None, 10000000, 2000);
            Require(controls.Pitch == -1.48f && controls.Next(0).Valid, "look clamp");
            Frame(Buttons.None, float.NaN, float.PositiveInfinity);
            Require(controls.Next(0).Valid, "invalid mouse sample");
            var count = session.Inputs.Count;
            voyage.Update(60, preferences);
            Require(session.Inputs.Count == count + 8, "unbounded input backlog");
            var review = voyage.Update(1.0 / 30, preferences, (_, input) =>
                new Command(input.Sequence, new Point(0, 1), 1.25f, 0.2f, Verb.Use, 3));
            Require(review.Yaw == 1.25f && review.Pitch == 0.2f &&
                session.Inputs[session.Inputs.Count - 1].Action == Verb.Use, "review disagrees with the legal input");
            Reject(() => voyage.Update(1.0 / 30, preferences, (_, input) => new Command(0, default, 0)),
                "review replacing the sequence");
        }

        static void CameraChecks()
        {
            var island = new ControlIsland { Seed = ulong.MaxValue };
            var harbor = island.Port.Harbor;
            var settings = new Preferences { DeckMotion = 0 };
            var start = OnDeck(island, 10);
            var look = new Controls();
            look.Orient(start.Crew[0]);
            ViewFrame Blend(PlaySnapshot a, PlaySnapshot b) => new ViewFrame(a, b, 0.5f, look, settings);
            var level = Blend(start, start);
            settings.DeckMotion = 100;
            var balance = Blend(start, start);
            Require(level.Roll == 0 && balance.Roll != 0 && MathF.Abs(level.Height - Harbor.Deck - 1.6f) < 1e-5f &&
                    balance.Eye.Equals(level.Eye) && look.Yaw == level.Yaw, "deck motion moved contact or changed look");
            var walking = OnDeck(island, 11);
            var crew = (Sailor[])walking.Crew;
            crew[0].Position = harbor.Landing;
            crew[0].Y = 5;
            var ashore = Blend(start, walking);
            Require(ashore.Roll == 0 && ashore.Eye.Equals(crew[0].Position), "interpolation across a cut");
            var stair = OnDeck(island, 12);
            ((Sailor[])stair.Crew)[0] = crew[0];
            ((Sailor[])stair.Crew)[0].Y += 0.3f;
            Require(MathF.Abs(Blend(walking, stair).Height - 6.75f) < 1e-4f, "stair rise");
            crew[0].Life = Condition.Down;
            Require(MathF.Abs(Blend(stair, walking).Height - 5.56f) < 1e-4f, "downed eye");
            crew[0].Life = Condition.Dead;
            crew[1] = new Sailor { Occupied = true, Online = false };
            crew[2] = new Sailor { Occupied = true, Online = true, Life = Condition.Asleep };
            crew[3] = new Sailor { Occupied = true, Online = true, Position = new Point(17, 43), Y = 3 };
            var watched = Blend(stair, walking);
            Require(watched.EyeSeat == 3 && watched.Eye.Equals(crew[3].Position) &&
                MathF.Abs(watched.Height - 4.6f) < 1e-5f && watched.Yaw == look.Yaw, "survivor eye");
            crew[3].Online = false;
            Require(ViewFrame.Watching(walking) == 0 && Prompts.Status(walking) == "Waiting for the crew",
                "absence invented a wipe");

            var boatA = OnDeck(island, 23);
            var boatB = OnDeck(island, 24);
            boatA.Phase = 133; boatB.Phase = 134;
            ((Sailor[])boatA.Crew)[0].Position = harbor.Boat(boatA.Phase);
            ((Sailor[])boatB.Crew)[0].Position = harbor.Boat(boatB.Phase);
            boatA.Clock = Rules.Day - 1;
            boatA.Cargo = new PropPose(boatA.Crew[0].Position, 1, 3.13f);
            boatB.Cargo = new PropPose(boatB.Crew[0].Position, 1, -3.13f);
            var boat = Blend(boatA, boatB);
            ((Sailor[])boatB.Crew)[0].Moving = true;
            var passenger = boat.SailorAt(0, out Point relativeVelocity);
            Require(relativeVelocity.Length < 0.001f && passenger.Position.Distance(boat.Boat) < 0.001f,
                "launch drift became footsteps");
            Require(boat.Eye.Distance(boat.Boat) < 0.001f && boat.Cargo.At.Distance(boat.Boat) < 0.001f &&
                    MathF.Abs(boat.Cargo.Yaw - MathF.PI) < 0.001f && boat.Clock > Rules.Day - 1,
                    "boat, attached cargo or midnight went the long way around");
            boatB.Grip = Grip.Player;
            boatB.Holder = 0;
            Require(Blend(boatA, boatB).Cargo.At.Equals(boatB.Cargo.At), "handoff invented an intermediate grip");
            boatB.Cargo = default;
            Require(!Blend(boatA, boatB).Cargo.Visible, "cargo persisted after removal");

            var session = new RecordedPlay { Snapshot = start };
            var voyage = new Player.Voyage(session);
            PlayContact At(ulong tick, ulong id) => new PlayContact(tick, id, ContactKind.Bell, 0, harbor.Ship, 0, 0.4f);
            walking.Contacts = new[] { At(11, 1), At(11, 2) };
            stair.Contacts = new[] { At(11, 2), At(12, 3), At(14, 4) };
            foreach (var recorded in new[] { walking, walking, start, stair }) session.Frames.Enqueue(recorded);
            voyage.Update(4.0 / 30, settings);
            Require(voyage.Contacts.Count == 3 && voyage.Contacts[2].Sequence == 3 && voyage.Current.Tick == 12,
                "stale packet, skipped contact or duplicate contact");
            var next = OnDeck(new ControlIsland { Seed = 0 }, 0, 1);
            ((Sailor[])next.Crew)[0].Yaw = 0.76f;
            next.Contacts = new[] { At(0, 1) };
            session.Frames.Enqueue(next);
            voyage.Advance(1.0 / 30);
            int commands = session.Inputs.Count;
            session.Frames.Enqueue(OnDeck(next.Island, 1, 1));
            var arrival = voyage.View(settings);
            Require(voyage.View(settings).Current == next && session.Inputs.Count == commands &&
                session.Frames.Count == 1, "opening the admitted eye advanced the crew");
            Require(arrival.Previous == next && arrival.Current == next && arrival.Yaw == 0.76f && voyage.Contacts.Count == 1,
                "next voyage reused a camera, chart or contact cursor");
        }

        static void OfferChecks()
        {
            var view = OnDeck(new ControlIsland(), 0);
            Require(view.Offers.Count == 0 && Prompts.Status(view) == "", "inferred a destination from the deck");
            string Text(OfferKind kind) => Prompts.Describe(new PlayOffer(kind, 1, 3, 4, "bread"), view.Crew[0]);
            Require(Text(OfferKind.Buy).Contains("3 coins") && Text(OfferKind.Buy).Contains("4 left") &&
                    Text(OfferKind.Buy).Contains("Purse 5"), "offer terms");
            Require(Text(OfferKind.GripWeight).Contains("Grip the barrel") &&
                    Text(OfferKind.RecoverWeight).Contains("Recover the barrel"), "barrel confused with the sledge");
            foreach (var kind in new[] { OfferKind.SoldOut, OfferKind.TooDear, OfferKind.Opening, OfferKind.Lowering })
                Require(!Text(kind).StartsWith("E "), "unavailable action");
            Require(Text(OfferKind.Stow).StartsWith("E ") && Text(OfferKind.Rescue).StartsWith("E ") &&
                    Text(OfferKind.Pass).StartsWith("E ") && Text(OfferKind.DropCargo).StartsWith("Q ") &&
                    Text(OfferKind.CancelReach) == "Q   Cancel reach" &&
                    Text(OfferKind.Sleep).StartsWith("Z ") && Text(OfferKind.RecoverWeight).StartsWith("R "),
                    "contextual bindings");
            view.Grip = Grip.Player;
            Require(Prompts.Status(view) == "", "pickup claimed a reward");
            view.Won = true;
            Require(Prompts.Status(view).Contains("secured") && Text(OfferKind.Next).StartsWith("N "), "banking");
            OutfitterPrompts();
            CommissionCreditPrompts();
        }

        static void CommissionCreditPrompts()
        {
            foreach (byte balance in new byte[] { 7, 8, 9 })
            {
                var view = OnDeck(new ControlIsland { Seed = 7 }, 0);
                ref Sailor me = ref ((Sailor[])view.Crew)[0];
                me.Selected = Outfitter.TalkSlot;
                me.Credit = balance;
                var lines = new PromptLines();
                string expected = $"+{9 - balance} credit";
                void Show(OfferKind kind, double time)
                {
                    view.Offers = new[] { new PlayOffer(kind) };
                    lines.Update(view, Outfitter.TalkSlot, time, true);
                }
                Show(OfferKind.Talk, 0);
                Require(lines.Action.Contains(expected) && lines.Action.Contains("weight lock") &&
                        lines.Action.Contains("limit 9") == (balance > 7), "job quote exceeded credit limit");
                me.Commission = Commission.Accepted;
                Show(OfferKind.Report, 1);
                Require(lines.Action.Contains(expected) && lines.Action.StartsWith("E "), "report quote");
                me.Commission = Commission.Reported;
                me.Credit = 9;
                Show(OfferKind.Working, 2);
                Require(lines.Action.Contains(expected) && lines.Action.Contains("Credit 9 of 9") &&
                        !lines.Action.Contains("paid"), "wrong credit receipt");
                view.Offers = Array.Empty<PlayOffer>();
                lines.Update(view, Outfitter.TalkSlot, 3, true);
                Require(lines.Action.Contains(expected), "walking away lost the credit receipt");
                Show(OfferKind.Working, 4);
                Show(OfferKind.Working, 6);
                Require(!lines.Action.Contains("+"), "receipt persisted at the counter");
                lines.Reset();
                Show(OfferKind.Working, 7);
                Require(!lines.Action.Contains("+") && lines.Action.Contains("Credit 9"), "inferred payment after reload");
            }

            var home = OnDeck(new ControlIsland { Seed = 7 }, 0);
            ref Sailor carrier = ref ((Sailor[])home.Crew)[0];
            carrier.Commission = Commission.Accepted;
            var reminder = new PromptLines();
            home.Grip = Grip.Player; home.Holder = 0;
            home.Offers = new[] { new PlayOffer(OfferKind.DropCargo) };
            reminder.Update(home, carrier.Selected, 0, true);
            reminder.Update(home, Outfitter.TalkSlot, 1, true);
            Require(reminder.Detail == "" && reminder.Action.StartsWith("Q "), "unconfirmed job selection");
            carrier.Selected = Outfitter.TalkSlot;
            reminder.Update(home, carrier.Selected, 1.1, true);
            Require(reminder.Detail.Contains("aside") && reminder.Detail.Contains("before banking") &&
                    reminder.Action.StartsWith("Q "), "carrying hid the job reminder");
            home.Offers = new[] { new PlayOffer(OfferKind.Pass, 1), new PlayOffer(OfferKind.DropCargo) };
            reminder.Update(home, carrier.Selected, 2, true);
            Require(reminder.Detail.Contains("Pass") && reminder.Action.StartsWith("E   Pass") &&
                    reminder.Action.Contains("Q "), "job reminder displaced handoff");
            reminder.Update(home, carrier.Selected, 5, true);
            Require(reminder.Detail == "", "job reminder stayed over the handoff");
            home.Grip = Grip.Free; home.Holder = -1;
            carrier.Items = 1 << Outfitter.TalkSlot;
            var drop = new PlayOffer(OfferKind.DropFruit);
            home.Offers = new[] { new PlayOffer(OfferKind.Lift), drop };
            reminder.Update(home, carrier.Selected, 6, true);
            Require(reminder.Detail.Contains("Step away") && reminder.Action.StartsWith("E   Lift") &&
                    reminder.Action.Contains("apple"), "job reminder displaced lift or apple");
            home.Offers = new[] { drop };
            reminder.Update(home, carrier.Selected, 7, true);
            Require(reminder.Action.StartsWith("Q ") && reminder.Detail.Contains("weight lock"), "apple hid the job");
            home.Offers = new[] { new PlayOffer(OfferKind.Report), drop };
            reminder.Update(home, carrier.Selected, 8, true);
            Require(reminder.Action.StartsWith("E   Report") && reminder.Detail.Contains("Job box") &&
                    reminder.Action.Contains("apple"), "apple displaced the report");
        }

        static void OutfitterPrompts()
        {
            var view = OnDeck(new ControlIsland { Seed = 7 }, 0);
            ref Sailor me = ref ((Sailor[])view.Crew)[0];
            var lines = new PromptLines();
            void Show() => lines.Update(view, view.Crew[0].Selected, 0, true);
            view.Offers = new[] { new PlayOffer(OfferKind.SoldOut) };
            Show();
            Require(lines.Choices && !lines.Action.StartsWith("E ") &&
                Prompts.Key(0, me, true).Contains("Food") && Prompts.Key(1, me, true).Contains("Spear") &&
                Prompts.Key(2, me, true).Contains("Foot wraps") && Prompts.Key(3, me, true).Contains("Talk"),
                "empty food shelf hid the other counter services");
            me.Selected = Outfitter.SpearSlot;
            view.Offers = new[] { new PlayOffer(OfferKind.BuySpear, price: 4, item: "spear") };
            Show();
            string cost = lines.Action;
            Show();
            Require(ReferenceEquals(lines.Action, cost) && cost.StartsWith("E ") && cost.Contains("spear for 4"),
                "lost confirmed price or rebuilt an unchanged offer");
            me.Credit = 2;
            Show();
            Require(lines.Action.Contains("Credit 2") && lines.Action.Contains("Purse 5") &&
                    lines.Action.Contains("spear for 4"), "credit changed the quote or cash");
            lines.Update(view, Outfitter.WrapsSlot, 0, true);
            Require(lines.Choices && lines.Action == "", "stale purchase during selection acknowledgement");
            me.Selected = Outfitter.WrapsSlot;
            me.Items = 1 << Outfitter.WrapsSlot;
            view.Offers = new[] { new PlayOffer(OfferKind.BuyWraps, price: 2, item: "foot wraps"),
                new PlayOffer(OfferKind.DropFruit) };
            Show();
            Require(lines.Action.Contains("foot wraps for 2") && lines.Action.Contains("Q ") &&
                    lines.Detail.Contains("sight") && Prompts.Key(2, me, true).Contains("Apple"),
                    "shoe hire displaced held fruit or promised concealment");
            me.Gear = Gear.Wraps;
            view.Offers = new[] { new PlayOffer(OfferKind.Equipped, item: "foot wraps") };
            Show();
            Require(lines.Action.Contains("wraps on") && !lines.Action.StartsWith("E ") &&
                    Prompts.Key(2, me, false).Contains("Apple"), "repeat hire or lost apple");
            Require(!Prompts.Describe(new PlayOffer(OfferKind.NeedCredit, price: 4, item: "spear"), me)
                    .StartsWith("E "), "unfunded hire");

            me.Selected = Outfitter.TalkSlot;
            ActorPose Resident(Trade trade, float shade = 0.5f) =>
                new ActorPose(0, ActorKind.Resident, default, default, default,
                    appearance: new ResidentAppearance(7, 11, 42, 1.6f, shade, trade));
            view.Actors = new[] { Resident(Trade.Fish) };
            view.Offers = new[] { new PlayOffer(OfferKind.Talk) };
            Show();
            string job = lines.Action;
            Require(job.StartsWith("E ") && job.Contains("weight lock") && lines.Detail.Contains("Job box"),
                "counter attributed to a bystander");
            view.Offers = new[] { new PlayOffer(OfferKind.Talk, 0) };
            Show();
            Require(lines.Detail.Contains("Fisher") && job == lines.Action, "wrong speaker or changed job");
            view.Actors = new[] { Resident(Trade.Mill) };
            Show();
            string miller = lines.Detail;
            Require(miller.Contains("Miller") && job == lines.Action, "trade did not change the voice alone");
            view.Actors = new[] { Resident(Trade.Mill, 0.2f) };
            Show();
            Require(lines.Detail == miller && job == lines.Action, "complexion affected the exchange");
            view.EarlierVoyages = new ulong[] { 7 };
            Show();
            Require(lines.Action.Contains("return lever") && lines.Detail == miller, "return job or speaker");
            me.Commission = Commission.Accepted;
            view.Offers = new[] { new PlayOffer(OfferKind.Working) };
            Show();
            Require(!lines.Action.StartsWith("E ") && lines.Action.Contains("lever") && lines.Action.Contains("port"),
                "accepted job lost the second objective or offered early payment");
            view.Offers = new[] { new PlayOffer(OfferKind.Report, 0) };
            Show();
            Require(lines.Action.StartsWith("E ") && lines.Action.Contains("lever") &&
                    lines.Detail != miller && lines.Detail.Contains("Miller"), "unconfirmed report");
            me.Commission = Commission.Reported;
            me.Credit = 4;
            view.Offers = new[] { new PlayOffer(OfferKind.Working) };
            Show();
            Require(!lines.Action.StartsWith("E ") && lines.Action.Contains("Credit 4"), "repeat report");
            lines.Update(view, me.Selected, 0, false);
            Require(lines.Action == "" && !lines.Choices && lines.Detail == "", "disabled prompts left a guide");

            view.Offers = System.Array.Empty<PlayOffer>();
            lines.Update(view, me.Selected, 4, true);
            Require(lines.Action == "" && !lines.Choices && lines.Detail == "", "prompt followed a distant speaker");
            me.Gear |= Gear.Spear;
            me.Selected = Outfitter.SpearSlot;
            view.Offers = new[] { new PlayOffer(OfferKind.Strike) };
            Show();
            Require(lines.Action.StartsWith("E "), "confirmed thrust");
            view.HunterHealth = 1;
            view.HunterStun = 16;
            Require(Prompts.Status(view) == "", "remote stun leaked into another player's HUD");
            me.StrikeTicks = 10;
            Require(Prompts.Status(view).Contains("stunned"), "local strike unacknowledged");
            view.HunterHealth = view.HunterStun = 0;
            Require(Prompts.Status(view).Contains("slain"), "final strike");
            me.StrikeTicks = 0;
            Require(Prompts.Status(view) == "", "stuck in recovery");
            view.Offers = new[] { new PlayOffer(OfferKind.Rescue, 1), new PlayOffer(OfferKind.RecoverWeight) };
            lines.Update(view, Outfitter.FoodSlot, 5, true);
            Require(lines.Action.Contains("Help up") && lines.Action.Contains("Recover the barrel"),
                "changing gear hid a rescue");
            view.Offers = new[] { new PlayOffer(OfferKind.Pass, 1), new PlayOffer(OfferKind.DropCargo) };
            lines.Update(view, Outfitter.FoodSlot, 6, true);
            Require(lines.Action.Contains("Pass to crewmate") && lines.Action.Contains("Set down the Tideglass"),
                "changing gear hid an independent action");
        }
    }
}
