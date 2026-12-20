using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Checks.Voyage;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void FruitOnLaunch()
        {
            using var w = new Walk(seed: 7);
            w.Yard(); w.TakeFruit();
            w.Go(w.At(0, 144)); w.Go(w.At(0, 59)); w.Go(w.Harbor.Landing);
            // From one stance near the bow, aim just inside or just beyond the deck.
            w.Go(w.Harbor.Berth + new Point(0, Harbor.BoatHalfLength - Mechanics.FruitDrop + 0.08f));
            using var pier = w.Fork();
            w.Press(Verb.Drop, look: new Point(0.65f, 1));
            pier.Press(Verb.Drop, look: new Point(0, 1));
            Point aboard = w.Game.Fruit.Value, fixedAt = pier.Game.Fruit.Value;
            Require(w.Harbor.OnBoat(aboard, w.Game.Phase) && !w.Harbor.OnPier(aboard) &&
                    !w.Harbor.OnBoat(fixedAt, pier.Game.Phase) && w.Harbor.OnPier(fixedAt), "apple support at bow");
            Point offset = aboard - w.Harbor.Berth;
            w.Use(UseAction.Home); pier.Use(UseAction.Home);
            void CheckSupport()
            {
                Point expected = w.Harbor.Boat(w.Game.Phase) + offset;
                Require(w.Game.Fruit.Value.Distance(expected) < 0.001f && pier.Game.Fruit.Value.Equals(fixedAt) &&
                        w.Game.FruitBottom == Harbor.Deck && pier.Game.FruitBottom == Harbor.Deck &&
                        w.Game[0].Position.Equals(pier.Game[0].Position), "apple left its support during crossing");
            }
            w.Wait(Harbor.Journey / 2 - 1); pier.Wait(Harbor.Journey / 2 - 1);
            w.Reload(); pier.Reload();
            CheckSupport();
            using var pickup = w.Fork();
            pickup.Use(UseAction.TakeFruit);
            Require(!pickup.Game.Fruit.HasValue && pickup.Game[0].Items == 1, "lost apple on moving launch");
            w.Wait(Harbor.Journey / 2); pier.Wait(Harbor.Journey / 2);
            CheckSupport();
        }

        // Drop it off-centre on the real return, turn away from the rail
        // to use the launch, then come back for it after two crossings.
        static void DeckCargo(Walk start)
        {
            using var w = start.Fork();
            w.Go(w.Harbor.Landing);
            w.Go(w.Harbor.Berth);
            Point south = new Point(0, -1);
            w.Press(Verb.None, look: south);
            w.Wait(Rules.Hz);
            w.Press(Verb.Drop, look: south);
            w.Wait(Rules.Hz);
            w.Press(Verb.None, look: new Point(0, 1));
            Point place = w.Game[BodyId.Tideglass].Position - w.Harbor.Berth;
            Require(w.Game.Grip == Grip.Free && w.Game[BodyId.Tideglass].On(Support.Boat), "loose deck landing");
            foreach (var direction in new[] { UseAction.Home, UseAction.Ashore })
            {
                w.Use(direction);
                for (int n = 1; n <= Harbor.Journey; ++n)
                {
                    if (n == Harbor.Journey / 2) w.Reload();
                    var load = w.Game[BodyId.Tideglass];
                    Point here = w.Harbor.Boat(w.Game.Phase);
                    Require(load.On(Support.Boat) && MathF.Abs(load.Y - Harbor.Deck) < .001f &&
                            load.Position.Distance(here + place) < .001f && w.Game.Grip == Grip.Free && !w.Game.Won,
                            $"loose cargo left its support on {direction} step {n}");
                    if (n < Harbor.Journey) w.Wait(1);
                }
            }
            w.Press(Verb.None, look: south);
            w.Use(UseAction.Lift);
            Require(w.Game.HeldBy(0) && !w.Game.Won, "lost returning cargo");
        }

        static void AppleOverEdge()
        {
            const float r = Mechanics.FruitRadius;
            foreach (Point north in new[] { new Point(0, 1), new Point(.8f, -.6f) })
            {
                var site = new SiteRecord
                {
                    Kind = Feature.Bridge, Direction = new Point(1, 0), At = new Point(12, -30),
                    Y = -3.24f, Height = .28f, Radius = 6, Subtype = 30
                };
                var span = new HistoricalSlab(site, new Geography(default, north));
                void Check(Point a, float y, Point b, float end, bool touch)
                {
                    Require(Journey.SurveyContacts.SweepsSlab(span, a, y, b, end, r) == touch &&
                            Journey.SurveyContacts.SweepsSlab(span, b, end, a, y, r) == touch,
                            "Apple clearance changed at a deck edge");
                }
                Point lip = span.Center + span.Along * span.Half.X;
                foreach (float gap in new[] { -.001f, .001f })
                {
                    float distance = r + gap;
                    bool hit = gap < 0;
                    foreach (bool corner in new[] { false, true })
                    {
                        // Approach the end from below. At the nearest point
                        // each exposed axis contributes equally to the gap.
                        float d = distance / MathF.Sqrt(corner ? 3 : 2);
                        Point foot = lip + span.Along * d;
                        if (corner) foot += span.Along.Right * (span.Half.Z + d);
                        float y = span.Bottom - d;
                        Check(foot - span.Along * .37f, y - .37f, foot + span.Along * .24f, y + .24f, hit);
                        Check(foot, y, foot, y, hit);
                        Check(foot, y, foot + span.Along * .5f, y, hit);
                    }
                    Check(lip + span.Along * distance, span.Top + .25f,
                          lip + span.Along * distance, span.Bottom - .25f, hit);
                    Check(span.Center, span.Top + distance, lip, span.Top + distance, hit);
                }
                Check(span.Center, span.Bottom - 2, span.Center, span.Top + 2, true);
            }
        }

        // A clear line to the centre of an apple need not leave room for it.
        // Move only the stone edge beside that line after the same drop.
        static void AppleByReveal(Walk w)
        {
            using var start = w.Fork();
            start.Press(Verb.Drop, look: start.Site.Side(1));
            Point fruit = start.Game.Fruit.Value, feet = start.Game[0].Position;
            Point middle = (feet + fruit) * .5f;
            foreach (int side in new[] { -1, 1 })
            foreach (float margin in new[] { -.02f, .02f })
            {
                using var pick = start.Fork();
                float offset = Mechanics.FruitRadius + margin;
                pick.Contacts.Obstruction = new Block(middle + new Point(0, side * (offset + .3f)),
                                                     new Point(.16f, .3f), pick.Game[0].Y + 2);
                Require(pick.Contacts.Clear(feet, pick.Game[0].Y + 1.35f, fruit,
                            pick.Game.FruitBottom + Mechanics.FruitHeight * .5f),
                        "stone hid the centre of the apple");
                bool visible = pick.Game.Hint(0).Action == UseAction.TakeFruit;
                pick.Press(Verb.Use);
                Require(visible == (margin > 0) && pick.Game.Fruit.HasValue == (margin < 0) &&
                        pick.Game[0].Items == (margin > 0 ? 1 : 0), "fruit ignored the width of a reveal");
            }
        }

        static void AppleByWeight(Walk w)
        {
            using var attempt = w.Fork();
            var game = attempt.Game;
            Point barrel = game[BodyId.Barrel].Position, side = attempt.Site.Side(1);
            attempt.Go(barrel - side * Mechanics.FruitDrop, look: side);
            attempt.Press(Verb.None, look: side);
            byte items = game[0].Items;
            Require(items != 0 && !game.Fruit.HasValue &&
                    (game[0].Position + Point.Forward(game[0].Yaw) * Mechanics.FruitDrop).Distance(barrel) < .05f,
                "apple approach missed the weight");
            using var control = attempt.Fork();
            Require(!game.CanDrop(0), "apple offered inside the closed weight");
            attempt.Press(Verb.Drop);
            control.Press(Verb.None);
            Require(!game.Fruit.HasValue && game[0].Items == items &&
                    game.Checkpoint().AsSpan().SequenceEqual(control.Game.Checkpoint()), "rejected drop changed play");
            attempt.Reload();
            Require(!attempt.Game.CanDrop(0), "reload opened the closed weight");
            attempt.Press(Verb.None, look: Point.Forward(side.Yaw + .725f));
            Require(attempt.Game.CanDrop(0), "weight blocked neighbouring ground");
            attempt.Press(Verb.Drop);
            attempt.Reload();
            Require(attempt.Game.Fruit is Point fruit &&
                    fruit.Distance(barrel) >= Foundations.CaskRadius + Mechanics.FruitRadius &&
                    attempt.Game[0].Items == 0, "apple beside the weight did not persist");
            attempt.Use(UseAction.TakeFruit);
            Require(attempt.Game[0].Items == items, "apple beside the weight was lost");
        }

        static void AppleBySluice(Walk w)
        {
            var gate = w.Site.Works.Sluice;
            void Drop(Walk branch, float offset, bool free)
            {
                Point goal = gate.Along(-offset);
                branch.Go(goal - gate.Outward * Mechanics.FruitDrop, look: gate.Outward);
                branch.Press(Verb.None, look: gate.Outward);
                Require(branch.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel &&
                        branch.Game[0].Items != 0 && branch.Game.CanDrop(0) == free,
                        $"Loaded sill, offset {offset}, expected free={free}");
                branch.Press(Verb.Drop, look: gate.Outward);
                branch.Reload();
                if (free)
                {
                    Require(branch.Game.Fruit is Point fruit && fruit.Distance(goal) < .05f,
                        "apple beside or below the secured shutter lost on reload");
                    branch.Use(UseAction.TakeFruit);
                }
                Require(branch.Game[0].Items == w.Game[0].Items && branch.Game.Fruit == null,
                    "shutter caught or lost the apple");
            }
            float limit = GateSize.Sluice.HalfDepth + Mechanics.FruitRadius;
            using var open = w.Fork();
            Drop(open, 0, false);
            Drop(open, limit - .05f, false);
            Drop(open, limit + .05f, true);
            // Secure this same opening from inside. The centre is now free.
            open.Go(gate.Along(2));
            open.Use(UseAction.Lever);
            Require(open.Game.Latched && open.Game[DoorId.Sluice].Stop == Mechanics.SluiceTravel,
                    "far pawl did not catch the open sluice");
            Drop(open, 0, true);
        }

        static void Waterworks()
        {
            FruitOnLaunch();
            using var w = new Walk();
            w.Yard();
            w.TakeFruit();
            AppleOverEdge();
            AppleByReveal(w);
            AppleByWeight(w);
            using var kept = w.Fork();
            w.Offer();
            kept.Press(Verb.None, look: kept.Site.Side(1));
            kept.Go(kept.At(0, 149));
            kept.Wait((int)(w.Game.Tick - kept.Game.Tick));
            Require(!kept.Game.Feeding && kept.Game.Fruit == null && kept.Game[0].Items == 1 &&
                kept.Game[DoorId.Sluice].Load == 0 && kept.Game[DoorId.Sluice].Lift == 0 &&
                kept.Game[BodyId.Barrel].Position.Equals(w.Game[BodyId.Barrel].Position), "withheld fruit");
            using var quiet = w.Fork();
            w.Press(Verb.Call);
            w.Until(() => w.Game[DoorId.Sluice].Lift < 3.2f, 2 * Rules.Hz, "call, retreat and descent");
            Require(w.Game.Scared && !w.Game.Feeding && w.Game[DoorId.Sluice].Speed < 0, "interrupted grazer");
            using var descending = w.Fork();
            w.Wait(2 * Rules.Hz); descending.Wait(2 * Rules.Hz);
            quiet.Wait((int)(w.Game.Tick - quiet.Game.Tick));
            Require(w.Game.Checkpoint().AsSpan().SequenceEqual(descending.Game.Checkpoint()), "fear and descent replay");
            Require(w.Game[DoorId.Sluice].Lift == 0 && quiet.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel &&
                quiet.Game.Feeding && w.Game.Scared && w.Game.Fruit.Equals(quiet.Game.Fruit), "one omitted call");

            w.Go(w.Site.Works.Plate - w.Site.Side(1.65f));
            w.Use(UseAction.TakeFruit);
            w.Go(w.At(0, 149));
            w.MoveBarrel();
            AppleBySluice(w);
            using (var socket = w.Fork())
            {
                Point spot = socket.Site.Works.Barrel;
                socket.Go(spot - socket.Site.Side(Mechanics.FruitDrop));
                socket.Press(Verb.Drop, look: socket.Site.Side(1));
                socket.Reload();
                Require(socket.Game.Fruit is Point apple && apple.Distance(spot) < .05f &&
                    !socket.Game.CanResetWeight(0), "occupied cask socket accepted a reset");
                socket.Press(Verb.ResetWeight);
                Require(socket.Game[BodyId.Barrel].On(Support.Plate) && socket.Game.Fruit.HasValue,
                    "blocked reset displaced the weight or the apple");
                socket.Use(UseAction.TakeFruit);
                Require(socket.Game.CanResetWeight(0), "clearing the cask socket did not restore reset");
            }
            w.Go(w.Site.Works.Barrel - w.Site.Side(1.5f));
            Require(w.Game.CanResetWeight(0), "weight recovery unavailable at the original cradle");
            w.Press(Verb.ResetWeight);
            w.Wait(3 * Rules.Hz);
            Require(w.Game[BodyId.Barrel].Position.Distance(w.Site.Works.Barrel) < 0.01f &&
                w.Game[DoorId.Sluice].Lift == 0 && w.Game[DoorId.Sluice].Load == 0, "weight recovery");

            using var light = new Walk(tuning: new VoyageTuning(20, 24));
            light.Yard(); light.TakeFruit();
            light.Press(Verb.Drop, look: light.Site.Side(1)); light.Go(light.At(0, 149)); light.Wait(8 * Rules.Hz);
            Require(light.Game.Feeding && light.Game[DoorId.Sluice].Load == 20 &&
                light.Game[DoorId.Sluice].Lift == 0, "underweight grazer");
            // Bring a second independently insufficient body onto the same plate.
            Point side = light.Site.Side(1.55f);
            light.Go(light.Site.Works.Barrel - side);
            light.Use(UseAction.TakeBarrel, look: side);
            light.Go(light.Site.Works.Plate - side, look: side);
            light.Wait(8);
            light.Use(UseAction.ReleaseBarrel);
            light.Go(light.At(0, 149));
            light.Until(() => light.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel, 6 * Rules.Hz,
                        "two light bodies raise one gate");
            Require(light.Game[DoorId.Sluice].Load == 44, "combined pressure");
            light.Press(Verb.Call);
            light.Wait(3 * Rules.Hz);
            Require(light.Game[DoorId.Sluice].Load == 24 && light.Game[DoorId.Sluice].Lift == 0,
                    "underweight barrel without the grazer");

            using var empty = new Walk(tuning: new VoyageTuning(0, 58));
            empty.Yard(); empty.TakeFruit(); empty.Press(Verb.Drop, look: empty.Site.Side(1));
            empty.Go(empty.At(0, 149)); empty.Wait(8 * Rules.Hz); empty.Reload();
            Require(!empty.Game[BodyId.Grazer].Active && !empty.Game.Feeding &&
                empty.Game[DoorId.Sluice].Load == 0 && empty.Game[DoorId.Sluice].Lift == 0 &&
                empty.Game.Fruit.Value.Distance(empty.Site.Works.Plate) < 0.04f, "absent grazer");
            Console.WriteLine("Sluice held shut at 0, 20 and 24 kg. Combined 44 kg, feeding and barrel each reached 3.5 m.");
        }

        static void EastCourt()
        {
            using var w = new Walk(new MeasuredIsland(0, new Point(-96, 14), Supplier.Shop, eastCourt: true),
                new MeasuredIsland(1, default, Supplier.TradingBoat));
            w.Yard();
            Works court = w.Site.Works;
            Portal gate = court.Sluice;
            Point side = gate.Outward.Right * 1.55f;
            w.Go(court.Barrel - side);
            w.Use(UseAction.TakeBarrel, look: side);
            w.Go(court.Plate - side, look: side);
            w.Wait(12); w.Use(UseAction.ReleaseBarrel);
            w.Go(gate.Along(-6));
            w.Until(() => w.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel, Rules.Hz * 5, "east sluice");
            w.Go(gate.Along(2)); w.Use(UseAction.Lever);
            w.Go(court.Chest - gate.Outward * 1.1f);
            Require(Chest.Hinge(court).Distance(court.Chest + new Point(Chest.Half.Z, 0)) < 0.001f,
                    "coffer opens across the approach");
            w.Use(UseAction.Unseal); w.Reload(); w.Wait(Harbor.Open);
            w.Retrieve();
            w.Go(gate.Along(-4));
            Require(w.Game.HeldBy(0) && (w.Game[BodyId.Tideglass].Position - gate.Center).Dot(gate.Outward) < -2,
                    "east coffer return");
            w.Go(w.At(0, 132)); w.Go(w.At(0, 59)); w.Home();
            w.Until(() => w.Game.Won, 2 * Rules.Hz, "bank after east court");
            Console.WriteLine("East-facing sluice, rotated coffer, loaded return and bank passed");
        }

        static void FarLever()
        {
            using var w = new Walk();
            w.Yard(true);
            w.Go(w.At(0, 149));
            w.Go(w.At(0, 149), 1);
            w.Go(w.Site.Works.Plate, 1);
            w.Until(() => w.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel, Rules.Hz * 4, "load from partner");
            Require(w.Game.Hint(0).Action != UseAction.Lever, "lever through the wrong side");
            w.Go(w.At(0, 157));
            w.Game.Leave(1);
            w.Wait(3 * Rules.Hz);
            Require(w.Game[DoorId.Sluice].Lift == 0 && !w.Game.Latched, "unlatched slab falls");
            using var untouched = w.Fork();
            w.Use(UseAction.Lever);
            float onset = w.Game[DoorId.Sluice].Lift;
            Require(w.Game.Latched && onset > 0 && onset < 0.14f, "lever skipped to open");
            w.Wait(2 * Rules.Hz); w.Reload();
            var one = w.Game[DoorId.Sluice];
            Require(one.Lift >= 0.14f && one.Lift < 1.12f && one.Lift == one.Stop &&
                one.Stop % Mechanics.Tooth == 0, "single stroke or pawl");
            int strokes = 1;
            for (; strokes < 15 && w.Game[DoorId.Sluice].Stop < Mechanics.SluiceTravel; strokes++)
            {
                float old = w.Game[DoorId.Sluice].Lift;
                w.Use(UseAction.Lever);
                w.Wait(Rules.Hz);
                Require(w.Game[DoorId.Sluice].Load == 0 && w.Game[DoorId.Sluice].Lift > old, "mechanical stroke");
            }
            untouched.Wait((int)(w.Game.Tick - untouched.Game.Tick));
            Require(w.Game[DoorId.Sluice].Stop == Mechanics.SluiceTravel &&
                untouched.Game[DoorId.Sluice].Lift == 0 && !untouched.Game.Latched, "lever control");
            Console.WriteLine($"Far lever first stroke {one.Lift:F3} m, {strokes} strokes to full clearance with 0 kg");
        }
    }
}
