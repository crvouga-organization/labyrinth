using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Checks.Voyage;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void ContactCues()
        {
            using var w = new Walk();
            w.Game.Join(0);
            Point heading = new Point(0, 1);
            w.Step(w.Input(walk: heading, verb: Verb.Call, loud: 72));
            Require(HasEvent(w.Game, VoyageEventKind.Call) && HasEvent(w.Game, VoyageEventKind.Voice),
                    "call or voice cue");
            ulong previous = 0;
            foreach (var e in w.Game.Events)
            {
                Require(e.CommandSequence == 1 && e.Tick == 1 && e.Sequence > previous, "cue order");
                previous = e.Sequence;
            }
            for (int i = 0; i < 7; i++) w.Step(w.Input(walk: heading));
            using var replay = w.Fork();
            int steps = 0;
            for (int i = 0; i < 30; i++)
            {
                byte before = w.Game[0].FootPhase;
                var c = w.Input(walk: heading);
                w.Step(c); replay.Step(c);
                var a = w.Game.Events; var b = replay.Game.Events;
                byte after = w.Game[0].FootPhase;
                Require(before != 0 && after != 0 && after == replay.Game[0].FootPhase &&
                        ((before <= 127) != (after <= 127)) == (a.Length == 1),
                        "step did not match the transmitted change of support");
                Require(a.Length == b.Length, "missing cue on replay");
                for (int j = 0; j < a.Length; j++)
                {
                    var e = a[j];
                    Require(e.Equals(b[j]) && e.Sequence > previous && e.Tick == w.Game.Tick &&
                            e.CommandSequence == c.Sequence && e.Kind == VoyageEventKind.Foot &&
                            (Support)e.Target == Support.Ship && e.At.Equals(w.Game[0].Position) &&
                            e.Y == Harbor.Deck && e.Value > 3.9f, "foot cue identity or support");
                    previous = e.Sequence; steps++;
                }
            }
            // At 4 m/s the 1.64 m sailor takes 0.719 m steps in light rain.
            // From tick 8 to tick 38 the opposite boot touches down six times.
            Require(steps == 6 && w.Game.Checkpoint().AsSpan().SequenceEqual(replay.Game.Checkpoint()),
                    "stride timing changed across save");
            w.Go(w.Harbor.Boat(0));
            w.Use(UseAction.Ashore);
            for (int i = 1; i < Harbor.Journey; i++)
            {
                w.Wait(1);
                Require(!HasEvent(w.Game, VoyageEventKind.Foot), "footstep from deck drift");
            }
            Require(HasEvent(w.Game, VoyageEventKind.Docked), "missing landing cue");
            Console.WriteLine("Voice, call, ship support, stride replay and docking cues passed");
        }

        static void CrewChecks()
        {
            using var w = new Walk();
            w.Board(); w.Board(1); w.Game.Join(2);
            w.Go(w.Harbor.Ship + new Point(0, Harbor.ShipHalfLength - 0.58f), 2);
            var both = new[] { w.Input(verb: Verb.Use), w.Input(1, verb: Verb.Use) };
            w.Game.Step(both);
            int departures = 0;
            foreach (var e in w.Game.Events) if (e.Kind == VoyageEventKind.CastOff) departures++;
            Require(w.Game.Phase == 1 && departures == 1, "one line, one departure");
            w.Wait(52);
            Point place = w.Game[1].Position - w.Harbor.Boat(w.Game.Phase);
            w.Game.Leave(1); w.Reload();
            w.Wait(85);
            Require((w.Game[1].Position - w.Harbor.Boat(w.Game.Phase)).Distance(place) < 0.002f,
                    "lost passenger reservation");
            w.Game.Join(1);
            w.Wait(Harbor.Journey - w.Game.Phase);
            Require((w.Game[1].Position - w.Harbor.Berth).Distance(place) < 0.002f &&
                    !w.Game[1].Moving && w.Game.Hint(2).Action != UseAction.Recall, "passenger recall or drift");
            w.Game.Step(both);
            Require(w.Game.Phase == Harbor.Journey, "replayed departure");
            w.Go(w.Harbor.Landing); w.Go(w.Harbor.Landing, 1);
            Require(w.Game.Hint(2).Action == UseAction.Recall, "abandoned boat cannot be recalled");
            w.Go(w.Site.Port.Counter); w.Go(w.Site.Port.Counter + new Point(0, 0.5f), 1);
            Point face = w.Site.Port.Seller - w.Site.Port.Counter;
            both = new[] { w.Input(look: face, verb: Verb.Use), w.Input(1, look: face, verb: Verb.Use) };
            w.Game.Step(both);
            Require(w.Game[0].Purse == 2 && w.Game[1].Purse == 5 && w.Game[0].Provisions == 120 &&
                w.Game[1].Provisions == 0 && w.Game.Stock == 0 && !w.Game.CanBuy(1), "contested sale");
            w.Status(OfferStatus.SoldOut, 1);
            w.Contacts.Obstruction = new Block(w.At(2, 6.25f), new Point(0.3f, 0.04f), 2);
            w.Status(OfferStatus.None, 1);
            w.Contacts.Obstruction = null;
            w.Press(Verb.None, 1, -face);
            w.Status(OfferStatus.None, 1);
            w.Reload(); w.Game.Step(both);
            Require(w.Game[0].Purse == 2 && w.Game[1].Purse == 5 && w.Game.Stock == 0, "repeated sale");
            w.Press(Verb.New);
            Require(w.Game.Run == 0 && !w.Game.Found, "early next-voyage request");
            Console.WriteLine("Simultaneous departure, disconnected passenger, recall priority and contested sale passed");
        }

        static void Counter()
        {
            using var w = new Walk(new MeasuredIsland(1, default, Supplier.Merchant, stock: 2, price: 5),
                new MeasuredIsland(33, default, Supplier.Shop));
            w.Land(); w.Supply(); w.Status(OfferStatus.Packed);
            w.Press(Verb.Use);
            Require(w.Game.Stock == 1 && w.Game[0].Purse == 0, "second purchase");
            w.Approach(); w.Push(); w.Catch(false); w.Enter(); w.MoveBarrel(); w.Chest(); w.Retrieve();
            for (int i = 0; i < 4; i++)
            {
                w.Go(w.At(0, 18));
                w.Go(w.At(0, 100));
            }
            w.Go(w.At(0, 10));
            Require(w.Game.HeldBy(0) && w.Game[0].Provisions == 0 && w.Game[0].WorkTicks == 0,
                    "sustained carrying consumes rations");
            w.Press(Verb.Drop);
            Point face = w.Site.Port.Seller - w.Site.Port.Counter;
            w.Go(w.Site.Port.Counter - w.Site.Side(0.7f), look: face);
            w.Status(OfferStatus.TooDear);
            w.Press(Verb.Use);
            Require(w.Game.Stock == 1 && w.Game[0].Purse == 0 && w.Game[0].Provisions == 0,
                    "sale without funds");
            Console.WriteLine("Seller, facing, obstruction, depletion and price matched the use prompt");
        }

        static void RailContacts()
        {
            using var w = new Walk();
            w.Yard(); w.MoveBarrel(); w.Chest();
            Body rest = w.Game[BodyId.Tideglass];
            Point forward = w.Site.Works.Sluice.Outward;
            w.Go(rest.Position - forward, look: forward);
            var reach = new CrewReach(0);
            Sailor sailor = w.Game[0];
            float railY = rest.Y + Harbor.CargoHalfHeight;
            float Span(Point facing, int side)
            {
                Point shoulder = reach.LowShoulder(sailor.Position, sailor.Y, facing, side, out float y);
                Point handle = rest.Position + Harbor.RailOffset(facing, side);
                return MathF.Sqrt((handle - shoulder).Squared + (railY - y) * (railY - y));
            }
            void Denied()
            {
                w.Status(OfferStatus.None);
                w.Press(Verb.Use);
                Require(w.Game.Grip == Grip.Free && !w.Game.Found && !HasEvent(w.Game, VoyageEventKind.Lifted) &&
                        w.Game[BodyId.Tideglass].Equals(rest) && w.Game[0].Position.Equals(sailor.Position),
                        "failed grasp moved the sailor or the load");
            }

            foreach (int side in new[] { -1, 1 })
            {
                Point angled = Point.Forward(forward.Yaw + side * 0.5f);
                float left = Span(angled, -1), right = Span(angled, 1);
                Require(MathF.Min(left, right) < reach.ArmReach && MathF.Max(left, right) > reach.ArmReach,
                        $"one-arm fixture changed: spans {left:F4}/{right:F4} m");
                w.Press(Verb.None, look: angled);
                Denied();
                w.Press(Verb.None, look: forward);
                Require(w.Game.Hint(0).Action == UseAction.Lift, "no offer when both arms fit");
                Point handle = rest.Position + Harbor.RailOffset(forward, side);
                w.Contacts.Obstruction = new Block(handle, new Point(0.02f, 0.02f), 2);
                Require(w.Contacts.Clear(sailor.Position, sailor.Y + 0.8f, rest.Position, railY),
                        "palm obstruction also hid the centre");
                Denied();
                w.Contacts.Obstruction = null;
            }

            CheckReach(w, UseAction.Lift);
            w.Use(UseAction.Lift);
            Require(w.Game.HeldBy(0) && w.Game[BodyId.Tideglass].Equals(rest) &&
                    HasEvent(w.Game, VoyageEventKind.Lifted), "lift drove the cargo before contact");
            using var released = w.Fork();
            released.Press(Verb.Drop);
            Require(released.Game.Grip == Grip.Free && released.Game[BodyId.Tideglass].Equals(rest),
                    "release on first grip did not cancel the drive");
            using var turned = w.Fork();
            turned.Press(Verb.None, look: -forward);
            Require(turned.Game.Grip == Grip.Free && turned.Game[BodyId.Tideglass].Equals(rest),
                    "first drive pulled the cargo with both handles behind the sailor");
            using var blocked = w.Fork();
            blocked.Contacts.Obstruction = new Block(rest.Position + Harbor.RailOffset(forward, 1),
                                                     new Point(0.02f, 0.02f), 2);
            blocked.Wait(1);
            Require(blocked.Game.Grip == Grip.Free && blocked.Game[BodyId.Tideglass].Equals(rest),
                    "obstructing a palm after pickup left a remote grip");

            using var replay = w.Fork();
            float rim = w.Site.Sample(rest.Position).Y + Chest.Rim;
            int vertical = 0;
            for (int i = 0; i < Rules.Hz; i++)
            {
                Body before = w.Game[BodyId.Tideglass];
                w.Wait(1); replay.Wait(1);
                Body after = w.Game[BodyId.Tideglass];
                Require(w.Game.HeldBy(0) && !w.Game.Won && w.Game.Checkpoint().AsSpan().SequenceEqual(
                        replay.Game.Checkpoint()), "grip restore changed the extraction");
                if (before.Y >= rim) continue;
                Require(after.Position.Equals(rest.Position) && after.Y > before.Y &&
                        after.Y - before.Y < 0.05f, "lateral or unbounded drive below the rim");
                vertical++;
            }
            Require(vertical > 0 && w.Game[BodyId.Tideglass].Y > rim &&
                    w.Game[BodyId.Tideglass].Position.Distance(rest.Position) > 0.1f,
                    "failed to withdraw the raised cargo");
            // A halt must not brake an already moving load to the speed
            // of a stationary pickup. It settles into the same grip.
            w.Go(w.At(0, 159), look: -forward);
            w.Wait(Rules.Hz);
            for (int i = 0; i < 12; i++) w.Step(w.Input(walk: -forward));
            float moving = w.Game[BodyId.Tideglass].Velocity.Dot(-forward);
            w.Wait(1);
            float coast = w.Game[BodyId.Tideglass].Velocity.Dot(-forward);
            w.Wait(6);
            Require(moving > 3.3f && MathF.Abs(coast - moving) < 0.02f && w.Game.HeldBy(0) &&
                    w.Game[BodyId.Tideglass].Velocity.Length < 0.1f, "abrupt stop or unsettled carry");
            Console.WriteLine($"Both grips required, first hand drive one tick later, {vertical} vertical steps before withdrawal");
        }

        static void StandingPass(Walk source)
        {
            // On the descent the recipient is about 24 cm below the carrier.
            // The handles are above crouching reach but both fit when standing.
            using var w = source.Fork();
            Point uphill = new Point(0, 1);
            w.Go(w.At(0, 30), look: -uphill);
            w.Go(w.Game[0].Position - uphill * 1.79f, 1);
            w.Wait(Rules.Hz);
            w.Press(Verb.None, 1, -uphill);
            Require(w.Game.Hint(0).Action != UseAction.Pass, "offered pass behind recipient");
            w.Press(Verb.Use);
            Require(w.Game.HeldBy(0), "passed without a recipient in reach");
            w.Press(Verb.None, 1, uphill);
            var reach = new CrewReach(1);
            Sailor receiver = w.Game[1];
            Body item = w.Game[BodyId.Tideglass];
            float y = item.Y + Harbor.CargoHalfHeight;
            foreach (int side in new[] { -1, 1 })
            {
                Point rail = item.Position + Harbor.RailOffset(uphill, side);
                Point low = reach.LowShoulder(receiver.Position, receiver.Y, uphill, side, out float lowY);
                Point high = reach.StandingShoulder(receiver.Position, receiver.Y, uphill, side, out float highY);
                float crouched = MathF.Sqrt((rail - low).Squared + (y - lowY) * (y - lowY));
                float upright = MathF.Sqrt((rail - high).Squared + (y - highY) * (y - highY));
                Require(crouched > reach.ArmReach && upright < reach.ArmReach,
                        $"high pass fixture changed: spans {crouched:F4}/{upright:F4} m");
            }
            w.Use(UseAction.Pass);
            Body taken = w.Game[BodyId.Tideglass];
            Require(w.Game.HeldBy(1) && HasEvent(w.Game, VoyageEventKind.Passed) &&
                    taken.Position.Equals(item.Position) && taken.Y <= item.Y, "pass drove before receiving");
            using var replay = w.Fork();
            w.Wait(1); replay.Wait(1);
            Body drawn = w.Game[BodyId.Tideglass];
            float lateral = drawn.Position.Distance(taken.Position) * Rules.Hz;
            Require(w.Game.HeldBy(1) && lateral > 0.3f && lateral < 1.21f && MathF.Abs(drawn.Y - taken.Y) < 0.05f &&
                    w.Game.Checkpoint().AsSpan().SequenceEqual(replay.Game.Checkpoint()), "lost drive on restored pass");
            Console.WriteLine($"Standing pass down {w.Game[0].Y - receiver.Y:F3} m, first lateral draw {lateral:F3} m/s");
        }

        static void Hands()
        {
            using var w = new Walk();
            w.Yard(true);
            w.MoveBarrel();
            w.Go(w.At(0, 157)); w.Use(UseAction.Lever);
            w.Go(w.At(-0.45f, 161.9f));
            w.Go(w.At(0, 157), 1); w.Go(w.At(0.45f, 161.9f), 1);
            var chest = w.Site.Works.Chest;
            Command[] Take() => new[] { w.Input(look: chest - w.Game[0].Position, verb: Verb.Use),
                                         w.Input(1, look: chest - w.Game[1].Position, verb: Verb.Use) };
            var race = Take(); w.Game.Step(race);
            Require(w.Game.Lid == 2 && !w.Game.Found && w.Game.Grip == Grip.Free, "two hands through lid");
            w.Status(OfferStatus.Opening);
            w.Contacts.Obstruction = new Block(w.At(0, 162.4f), new Point(1, 0.025f), 3);
            w.Status(OfferStatus.None);
            w.Contacts.Obstruction = null;
            w.Game.Step(race); w.Reload(); w.Wait(Harbor.Open);
            // They could reach the latch here. Neither can take both handles yet.
            Require(w.Game.Hint(0).Action == UseAction.None && w.Game.Hint(1).Action == UseAction.None,
                    "lift offered beyond the rail");
            race = Take(); w.Game.Step(race);
            Require(!w.Game.Found && w.Game.Grip == Grip.Free && w.Game[BodyId.Tideglass].Position.Equals(chest),
                    "distant use moved cargo");
            w.Go(w.At(-0.45f, 162.15f), look: chest - w.Game[0].Position);
            w.Go(w.At(0.45f, 162.15f), 1, look: chest - w.Game[1].Position);
            for (int seat = 0; seat < 2; seat++)
            {
                w.Press(Verb.None, seat, chest - w.Game[seat].Position);
                Require(w.Game.Hint(seat).Action == UseAction.Lift, "contestant cannot reach both grips");
            }
            race = Take(); w.Game.Step(race);
            w.FinishReach(0);
            Require(w.Game.HeldBy(0) && !w.Game.HeldBy(1) && !w.Game.Won, "contested coffer priority");
            w.Wait(Rules.Hz);
            StandingPass(w);
            // Leave room between both bodies for the load, as on the pier.
            w.Go(w.At(-0.84f, 160), look: new Point(0, 1));
            w.Go(w.At(0.84f, 160), 1);
            w.Press(Verb.None, 1, w.Game[0].Position - w.Game[1].Position);
            w.Press(Verb.None, look: w.Game[1].Position - w.Game[0].Position); w.Wait(Rules.Hz);
            Require(w.Game.Hint(0).Action == UseAction.Pass, "missing unobstructed pass");
            Point mid = (w.Game[1].Position + w.Game[0].Position) * 0.5f;
            w.Contacts.Obstruction = new Block(mid, new Point(0.025f, 0.4f), 3);
            Require(w.Game.Hint(0).Action != UseAction.Pass, "pass through a screen");
            w.Contacts.Obstruction = null;
            Point before = w.Game[BodyId.Tideglass].Position;
            CheckReach(w, UseAction.Pass);
            // The other sailor is already looking back and pressing Use. Only one
            // pass was available at the beginning of the tick.
            var exchange = new[] { w.Input(verb: Verb.Use),
                w.Input(1, look: w.Game[0].Position - w.Game[1].Position, verb: Verb.Use) };
            using var drop = w.Fork();
            drop.Game.Step(new[] { exchange[0], drop.Input(1, verb: Verb.Drop) });
            drop.FinishReach(1);
            Require(drop.Game.HeldBy(1), "drop of a future item");
            w.Game.Step(exchange);
            w.FinishReach(1);
            Require(w.Game.HeldBy(1) && w.Game[BodyId.Tideglass].Position.Distance(before) < 0.28f,
                    "handoff moved the item without contact");
            w.Wait(10); w.Reload();
            Point dropped = w.Game[BodyId.Tideglass].Position;
            w.Game.Leave(1);
            Require(w.Game.Grip == Grip.Free && w.Game[BodyId.Tideglass].Position.Equals(dropped), "disconnect moved cargo");
            w.Reload(); w.Wait(Rules.Hz); w.Game.Join(1); w.Game.Step(race);
            Require(w.Game.Grip == Grip.Free && w.Game.Found && !w.Game.Won, "stale take");
            // The disconnect was during the draw. Follow the body's remaining
            // momentum to its landing before trying to get a grip again.
            Point landed = w.Game[BodyId.Tideglass].Position;
            Point toward = (landed - w.Game[1].Position).Unit;
            w.Go(landed - toward * 0.8f, 1, toward);
            w.Use(UseAction.Lift, 1, landed - w.Game[1].Position);
            w.Wait(Rules.Hz);
            w.Village.WantsGlass = true;
            w.Village.Resident = new Body(w.Game[BodyId.Tideglass].Position + new Point(4, 0), 0);
            w.Press(Verb.Drop, 1); w.Wait(Rules.Hz);
            Require(w.Game.Grip == Grip.Free, "resident remote claim");
            Body item = w.Game[BodyId.Tideglass];
            w.Village.Resident = new Body(item.Position + new Point(1, 0), 0, -MathF.PI / 2);
            w.Contacts.Obstruction = new Block(item.Position + new Point(0.5f, 0), new Point(0.025f, 0.5f), 3);
            w.Wait(1);
            Require(w.Game.Grip == Grip.Free, "resident through a screen");
            w.Contacts.Obstruction = null;
            w.Wait(1);
            Require(w.Game.Grip == Grip.Resident && w.Game.Carrier == 2, "local claim denied");
            w.Reload();
            w.Press(Verb.None, 1, w.Game[BodyId.Tideglass].Position - w.Game[1].Position);
            CheckReach(w, UseAction.Reclaim, 1);
            w.Use(UseAction.Reclaim, 1);
            Require(w.Game.HeldBy(1), "reclaim with physical access");
            w.Press(Verb.Drop, 1);
            Require(w.Game.Grip == Grip.Resident, "claim after a real drop");
            w.Village.Resident = default; w.Wait(1);
            Require(w.Game.Grip == Grip.Free && !w.Game.Won, "departing resident kept cargo");
            Console.WriteLine("Two coffer takers, blocked pass, handoff, disconnect, drop, local claim and reclaim passed");
        }

        static void WaterContact()
        {
            using var w = new Walk();
            w.Yard(); w.MoveBarrel(); w.Chest(); w.Retrieve();
            w.Go(w.At(0, 6));
            w.Go(w.Site.Port.Bridge.Center);
            w.Wait(Rules.Hz);
            Require(w.Game.Seat(0).Body.On(Support.Bridge) &&
                MathF.Abs(w.Game[0].Y - w.Site.Port.Bridge.Top) < 0.01f, "submerged bridge");
            w.Go(w.At(-17, 6)); w.Wait(Rules.Hz * 2);
            Require(w.Game.HeldBy(0) && MathF.Abs(w.Game[0].Y - Harbor.Sea + Mechanics.SwimDraft) < 0.05f,
                    "swimmer draft");
            w.Press(Verb.Drop); w.Wait(Rules.Hz);
            var before = w.Game[BodyId.Tideglass];
            using var replay = w.Fork();
            w.Wait(Rules.Hz); replay.Wait(Rules.Hz);
            Body after = w.Game[BodyId.Tideglass];
            Require(w.Game.Checkpoint().AsSpan().SequenceEqual(replay.Game.Checkpoint()) &&
                after.Position.X > before.Position.X && MathF.Abs(after.Y - Harbor.Sea + Mechanics.CargoDraft) < 0.05f &&
                w.Game.Grip == Grip.Free && !w.Game.Won, "free Tideglass did not follow surveyed current");
            w.Press(Verb.None, look: after.Position - w.Game[0].Position);
            CheckReach(w, UseAction.Lift);
            w.Use(UseAction.Lift);
            Require(w.Game.HeldBy(0), "lost item in water");
            Console.WriteLine($"Loaded swim and floating recovery passed, one-second drift {after.Position.X - before.Position.X:F3} m");
        }
    }
}
