using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        void SailAshore()
        {
            stage = "Deck";
            // An unsuccessful hunt also advances the voyage. Only the
            // secured cargo from earlier landfalls belongs on the ship.
            Check(game.Phase == 0 && !game.Found && !game.Won && game.Grip == Grip.Free &&
                game.Lid == 0 && Cargo.Position.Distance(Works.Chest) < 0.1f &&
                game.PaidMask == 0 && (game.Hunt == null ? game.Hold.Visible == game.Run : game.Hold.Count <= game.Run),
                "wrong cargo or display at departure");
            for (int i = 0; i < 2; i++)
                Check(game[i].Active && Harbor.OnShip(game[i].Position), "crew did not start aboard");
            Face(Harbor.Cradle, -0.48f);
            Wait(Rules.Hz);
            stage = "Board";
            if (Harbor.Davits)
            {
                for (int passenger = 0; passenger < 2; ++passenger)
                {
                    Go(Harbor.Ship + new Point(-1.00f, 2.16f), passenger);
                    Go(Harbor.Ship + new Point(-1.02f, .64f), passenger);
                    Go(Harbor.Boat(0), passenger);
                    Go(Harbor.Boat(0) + (passenger == 0 ? new Point(-.40f,.74f) : new Point(.39f,-.81f)),passenger);
                }
            }
            else
            {
                Go(Harbor.Boat(0) + new Point(-0.28f, 1));
                Go(Harbor.Boat(0) + new Point(0.78f, -0.65f), 1);
            }
            Check(game.Seat(0).Body.On(Support.Boat) && game.Seat(1).Body.On(Support.Boat),
                "launch lacks support");
            stage = "Crossing";
            Use(UseAction.Ashore);
            Wait(Rules.Hz - 1);
            Check(game.Phase == Rules.Hz, "launch failed to leave");
            Point seat = game[1].Position - Harbor.Boat(game.Phase);
            Leave(1);
            Reload();
            Until(() => game.Phase == Harbor.Crossing, Harbor.Crossing, "did not reach the pier");
            Check(!game[1].Online && game[1].Position.Distance(Harbor.Berth + seat) < 0.08f,
                "lost passenger in transit");
            Join(1);
            Check(game.Seat(1).Body.On(Support.Boat), "rejoined passenger lost the launch");
            LeaveTender(0);
            Go(Harbor.Landing);
        }

        // The bankside cleats straddle the gangplank. First step out of
        // either seat into its centre, then walk up the pier at will.
        void LeaveTender(int seat)
        {
            if (!Harbor.Davits) return;
            Go(Harbor.Berth + new Point(0,.621f),seat);
            Go(Harbor.Berth + new Point(0,1.28f),seat);
        }

        void VisitPort()
        {
            stage = "Port";
            var map = Passages.Port(Site);
            Port port = Site.Port;
            // A surveyed address can be vacant. Charts without a census carry
            // the twelve working households and any additional farmer's address.
            int expected = Site is ISettlement district ? district.Homes.Count :
                System.Math.Min(Site.Plots.Count, System.Math.Max(12, life.Village.Farmer + 1));
            Check(life.Village.Residents.Length == (port.Abandoned ? 0 : expected),
                "wrong occupied addresses");
            Route(port.Counter, map: map);
            int price = port.Price, purse = game[0].Purse, spectator = game[1].Purse, stock = game.Stock;
            Face(Here - (port.Seller - Here));
            Check(!game.CanBuy(0), "sale while looking away");
            Face(port.Seller, -0.18f);
            Use(UseAction.Buy);
            Check(game[0].Purse == purse - price && game[1].Purse == spectator &&
                game[0].Provisions == Village.ProvisionSeconds && !game.CanBuy(0) &&
                game.Stock == stock - 1 && life.Village.Stock == game.Stock, "supply debit or inventory");
            Reload();
            Check(game.Stock == stock - 1 && game[0].Purse == purse - price, "purchase lost on restart");
            if (game.Run == 1)
            {
                // Carry the first award through the real transfer. Keep a
                // comparison at this counter with the same inputs except Use.
                int cost = Market.Price(Site, Outfitter.WrapsSlot);
                Check(game[0].Credit == Outfitter.BankCredit && game[1].Credit == Outfitter.BankCredit &&
                    game[0].Gear == Gear.None && cost <= game[0].Credit, "first award unavailable");
                Step(Input(0, slot: Outfitter.WrapsSlot));
                using var declined = Fork();
                declined.Step(declined.Input(0));
                Command hire = Use(UseAction.BuyWraps);
                Check(game[0].Gear == Gear.Wraps && declined.game[0].Gear == Gear.None &&
                    game[0].Credit == declined.game[0].Credit - cost &&
                    game[0].Purse == declined.game[0].Purse && game.Stock == declined.game.Stock &&
                    game[1].Equals(declined.game[1]) && Cargo.Equals(declined.Cargo), "equipment debit");
                Reload();
                Step(hire);
                Check(game[0].Gear == Gear.Wraps && game[0].Credit == Outfitter.BankCredit - cost &&
                    game[0].Purse == purse - price && game.Hold.Count == 1, "lost or repeated equipment debit");
                Step(Input(0, slot: Outfitter.TalkSlot));
                Use(UseAction.Talk);
                Check(game[0].Commission == Commission.Accepted && game[1].Commission == Commission.None &&
                    game.Hint(0, out var work).Action == UseAction.None && work == OfferStatus.Working,
                    "job accepted by the wrong sailor or paid early");
                Step(Input(0, slot: Outfitter.FoodSlot));
            }
            Route(port.Exit, map: map);
            if (report.Cooperative)
            {
                LeaveTender(1);
                Go(Harbor.Landing, 1);
                Point toward = (port.Landing - port.Exit).Unit;
                Route(port.Exit + toward * 2, 1, map);
                following = true;
                trail.Clear();
                trail.Enqueue(last = Here);
            }
            stage = "Country";
            Road(true);
            stage = "Entrance";
            Cross(DoorId.Entrance, Works.Entrance, true);
        }

        void RaiseLock()
        {
            Portal gate = Works.Lock;
            Point axis = (Works.Pan - Works.Ballast).Unit;
            Point stone = game[BodyId.Ballast].Position;
            Check(!game.Caught && game[DoorId.Lock].Lift <= Mechanics.Bevel &&
                game[DoorId.Shortcut].Lift <= Mechanics.Bevel,
                "opened before loading");
            if (report.Cooperative)
            {
                stage = "Crew";
                Route(gate.Along(-5));
                following = false;
                // Approach together, then take turns stepping onto the pan.
                // A following sailor can otherwise arrive on its near corner.
                Route(gate.Along(-7.5f), 1);
                Route(Works.Pan + axis * 0.85f);
                Face(gate.Center);
                Until(() => game[DoorId.Lock].Lift > 0.18f, 2 * Rules.Hz, "missing partial lift");
                Check(!game.Caught && game[DoorId.Lock].Load == Mechanics.SailorKg, "one sailor load");
                using (var alone = Fork())
                {
                    alone.Wait(8 * Rules.Hz);
                    alone.Check(!alone.game.Caught && alone.game[DoorId.Lock].Load == Mechanics.SailorKg &&
                        alone.game[DoorId.Lock].Lift < Mechanics.SailorHeight &&
                        alone.game[DoorId.Shortcut].Lift <= Mechanics.Bevel,
                        "one stationary sailor released the lock");
                }
                Route(Works.Pan - axis * 0.85f, 1);
                Check(game[DoorId.Lock].Load == 2 * Mechanics.SailorKg &&
                    stone.Distance(game[BodyId.Ballast].Position) < 0.1f, "combined load moved ballast");
            }
            else
            {
                stage = "Ballast";
                Route(stone - axis * 1.55f);
                Face(stone, -0.28f);
                Go(Works.Pan - axis * (Mechanics.SailorRadius + Mechanics.BallastHalf), face: axis);
                // The runner and the pan meet at a seam. A pushed stone may
                // cross the target while airborne. Stop pushing and observe
                // actual load transfer before testing the moving shutter.
                for (int i = 0; i < Rules.Hz && !game[BodyId.Ballast].On(Support.Pan); i++)
                    Step(default);
                var sled = game[BodyId.Ballast];
                var sailor = game.Seat(0).Body;
                Check(game[DoorId.Lock].Load == Mechanics.SailorKg + Mechanics.BallastKg &&
                    sled.On(Support.Pan), $"unsupported ballast, {game[DoorId.Lock].Load:F1} kg at {Works.Pan}, " +
                    $"stone {sled.Position} {sled.Support} y={sled.Y:F4} vy={sled.Vertical:F4}, " +
                    $"sailor {sailor.Support} y={sailor.Y:F4} vy={sailor.Vertical:F4}, pan y={gate.Base + Mechanics.PanLip:F4}");
            }
            stage = "Lift";
            Until(() => game[DoorId.Lock].Lift > 0.18f, 3 * Rules.Hz, "lock did not move");
            Check(!game.Caught && game[DoorId.Lock].Speed > 0 && game[DoorId.Shortcut].Lift <= Mechanics.Bevel,
                "missed moving lock or released shortcut early");
            Reload();
            Face(gate.Center, 0.04f);
            Until(() => game.Caught, 10 * Rules.Hz, "catch did not engage");
            if (report.Cooperative) Leave(1);
            Until(() => game[DoorId.Shortcut].Lift > 0.1f, 2 * Rules.Hz, "shortcut did not move");
            Reload();
            Until(() => game[DoorId.Shortcut].Lift >= Mechanics.LockTravel - Mechanics.Bevel,
                8 * Rules.Hz, "shortcut not fully raised");
            stage = "Lock";
            Cross(DoorId.Lock, gate, true);
            Check(game.Caught && game[DoorId.Lock].Load < Mechanics.SailorKg, "unloaded catch did not hold");
        }

        void FeedGrazer()
        {
            stage = "Fruit";
            Portal sluice = Works.Sluice;
            Point side = (Works.Plate - sluice.Center).Dot(sluice.Outward.Right) > 0
                ? sluice.Outward.Right : -sluice.Outward.Right;
            // Approach from across the fruit, leaving the animal its direct
            // return to the pen even when it startles at the pickup.
            Route(Works.Fruit - side * 1.45f);
            Face(Works.Fruit, -0.65f);
            Use(UseAction.TakeFruit);
            Check(!game.Fruit.HasValue && game[0].Items != 0, "fruit was not taken");
            // Keep the whole standing capsule off the raised plate. A boot
            // on the edge can load it before the fruit leaves the hand.
            float setback = Mechanics.PlateHalf + Mechanics.SailorRadius + 0.06f;
            Point serving = Works.Plate - side * (setback - Mechanics.FruitDrop);
            Route(Works.Plate - side * setback);
            Face(Works.Plate, -0.55f);
            Check(game.CanDrop(0) && !game.Feeding && game[DoorId.Sluice].Load == 0,
                $"fruit stance, drop {game.CanDrop(0)}, feeding {game.Feeding}, " +
                $"load {game[DoorId.Sluice].Load:F1} kg, feet {game.Seat(0).Body.Support}");
            using var withheld = Fork();
            Step(Input(0, verb: Verb.Drop));
            Check(game.Fruit.HasValue && game.Fruit.Value.Distance(serving) < 0.08f &&
                game.Fruit.Value.Distance(Works.Plate) < Mechanics.PlateHalf / 2, "missed plate");
            Go(sluice.Along(-4), face: side);
            Face(Works.Plate, -0.32f);
            Until(() => game.Feeding && game[DoorId.Sluice].Lift >= Mechanics.SluiceTravel - Mechanics.Bevel,
                14 * Rules.Hz, "grazer did not open the sluice");
            Check(game[BodyId.Grazer].On(Support.Plate) &&
                game[DoorId.Sluice].Load == VoyageTuning.Default.GrazerKg, "non-grazer on plate");
            // Repeat the retreat and wait to the same instant, changing only
            // the choice to retain the fruit.
            withheld.Step(withheld.Input(0));
            withheld.Go(sluice.Along(-4), face: side);
            withheld.Face(Works.Plate, -0.32f);
            withheld.Check(withheld.game.Tick <= game.Tick, "control retreat exceeded the feeding interval");
            withheld.Wait(checked((int)(game.Tick - withheld.game.Tick)));
            withheld.Check(!withheld.game.Feeding && withheld.game[DoorId.Sluice].Lift <= Mechanics.Bevel &&
                withheld.game.Caught && withheld.game.Clock == game.Clock && withheld.game.Stock == game.Stock &&
                withheld.game[0].Items != 0, "unoffered fruit opened the sluice or changed the port");
        }

        void MoveBarrel()
        {
            stage = "Barrel";
            Point barrel = game[BodyId.Barrel].Position;
            Point axis = (Works.Plate - barrel).Unit;
            Route(barrel - axis * 1.3f);
            Face(barrel, -0.45f);
            Use(UseAction.TakeBarrel);
            Go(Works.Plate - axis * 1.4f, face: axis);
            Wait(Rules.Hz / 2);
            Use(UseAction.ReleaseBarrel);
            Route(Works.Sluice.Along(-4));
            Until(() => game[DoorId.Sluice].Lift >= Mechanics.SluiceTravel - Mechanics.Bevel,
                7 * Rules.Hz, "barrel did not open the sluice");
            Check(game.Holder < 0 && game[BodyId.Barrel].On(Support.Plate) &&
                game[DoorId.Sluice].Load == VoyageTuning.Default.BarrelKg, "unsupported barrel");
        }

        // After lifting at arm's length, back away facing the coffer. The
        // carrier must be able to turn towards the sluice with the glass.
        internal const float WithdrawMetres = 2.6f;
        internal const float LoadedClearance = Rules.FreightRadius + .05f;

        internal static Point ChestApproach(IIsland site)
        {
            // Keep the rear hinge clear. Choose a side that leaves room to
            // lift and withdraw on the local grade, even downhill of the box.
            Point chest = site.Works.Chest;
            float rim = site.Sample(chest).Y + Chest.Rim;
            Point best = default;
            float clearance = float.NegativeInfinity;
            Point forward = site.Works.Sluice.Outward;
            foreach (Point d in new[] { -forward, forward.Right, -forward.Right })
            {
                Point turn = chest + d * WithdrawMetres;
                bool blocked = false;
                foreach (var wall in site.Walls)
                    if (wall.Contains(turn, LoadedClearance)) { blocked = true; break; }
                if (blocked) continue;
                float margin = float.PositiveInfinity;
                for (float metres = 1.25f; metres <= 2.5f; metres += 0.125f)
                    margin = MathF.Min(margin, site.Sample(chest + d * metres).Y + Harbor.GripHeight - rim);
                if (margin > clearance) { best = d; clearance = margin; }
                if (clearance > 0.12f) break;
            }
            if (best.Equals(default(Point)))
                throw new InvalidOperationException($"Island {site.Seed} has no space to turn after lifting at {chest}");
            return best;
        }

        void Retrieve()
        {
            if (report.Cooperative) MoveBarrel(); else FeedGrazer();
            stage = "Sluice";
            Cross(DoorId.Sluice, Works.Sluice, true);
            Face(Works.Latch, -0.25f);
            Use(UseAction.Lever);
            Check(game.Latched && game[DoorId.Sluice].Stop == Mechanics.SluiceTravel, "far pawl");
            stage = "Chest";
            Point front = ChestApproach(Site);
            Route(Works.Chest + front * 1.25f);
            Face(Works.Chest, -0.64f);
            Use(UseAction.Unseal);
            Check(!game.Found && game.Lid > 0 && game.Lid < Harbor.Open, "missed moving lid");
            Reload();
            Until(() => game.Lid == Harbor.Open, Harbor.Open, "lid jam");
            // The latch is accessible before both palms can reach the rail.
            // Step up to the actual face, leaving the capsule clear of the boards.
            float half = front.Dot(Works.Sluice.Outward) < -0.5f ? Chest.Half.Z : Chest.Half.X;
            float stance = half + Mechanics.SailorRadius + 0.04f;
            Go(Works.Chest + front * stance, face: -front, pitch: -0.64f);
            Face(Works.Chest, -0.64f);
            Use(UseAction.Lift);
            // Keep the same second between pressing Use and stepping back.
            Wait(Rules.Hz - (Harbor.ReachDuration - 1));
            Check(game.HeldBy(0) && game.Found && !game.Won && Cargo.Y > Site.Sample(Works.Chest).Y +
                Chest.Rim, "cargo did not clear coffer");
            Go(Works.Chest + front * WithdrawMetres, face: -front);
            Check(game.HeldBy(0) && Cargo.Position.Distance(Works.Chest) > 1, "cargo caught on rim");
            Reload();
        }
    }
}
