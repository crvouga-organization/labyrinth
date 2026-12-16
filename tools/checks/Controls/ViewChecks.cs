using System;
using System.Collections.Generic;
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
            public Surface Sample(Point p) => throw new NotSupportedException();
        }

        static PlaySnapshot OnDeck(IIsland island, ulong tick, uint run = 0)
        {
            var sailors = new Sailor[Rules.Crew];
            sailors[0] = new Sailor { Online = true, Occupied = true, Position = new Harbor(island.Port.Landing).Seat(0),
                Y = Harbor.Deck, Yaw = 0.125f, Pitch = 0.008f, Ack = 19, Purse = 5 };
            return new PlaySnapshot { Island = island, Crew = sailors, Tick = tick, Run = run };
        }

        static void ControlFrames()
        {
            var preferences = new Preferences { DeckMotion = 0 };
            var island = new ControlIsland { Seed = 7 };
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
            var harbor = new Harbor(island.Port.Landing);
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
            var arrival = voyage.Update(1.0 / 30, settings);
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
        }
    }
}
