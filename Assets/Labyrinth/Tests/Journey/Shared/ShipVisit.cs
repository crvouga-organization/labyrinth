using System;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Real input from the issued seat. Independently measured waypoints
        // keep a badly moved step, door or fitting from moving the test too.
        internal static string VisitShip(Chart chart, Func<VillageLife, IVoyageContacts> create)
        {
            using var sha = SHA256.Create();
            IVoyageContacts current = null;
            using var walk = new JourneyDriver(chart, sha.ComputeHash(chart.Encode()),
                life => current = create(life), null);
            walk.Join(0);
            walk.Join(1);
            walk.Wait(5);
            string drift = "";
            if (walk.Harbor.Davits)
            {
                // The watch can stay exactly where they first stepped
                // aboard while a single sailor brings the glass home.
                for (int i = 0; i < Rules.Crew; i++)
                {
                    Point at = walk.Harbor.Seat(i);
                    walk.Check(at.Distance(walk.Harbor.Cradle) > Harbor.StowReach + 2 * Mechanics.SailorRadius,
                        $"Seat {i} occupies the loaded turn at the cradle");
                    Point local = at - walk.Harbor.Ship;
                    foreach (var part in ShipLayout.Aboard(walk.Harbor))
                    {
                        if (part.Top <= 0 || part.Bottom >= Mechanics.SailorHeight) continue;
                        var d = local - part.Center;
                        var gap = new Point(MathF.Max(0, MathF.Abs(d.X) - part.Half.X),
                            MathF.Max(0, MathF.Abs(d.Z) - part.Half.Z));
                        walk.Check(gap.Length >= Mechanics.SailorRadius, $"Seat {i} overlaps {part.Kind}");
                    }
                    for (int j = 0; j < i; j++)
                        walk.Check(at.Distance(walk.Harbor.Seat(j)) > 2 * Mechanics.SailorRadius,
                            $"Seat {i} overlaps {j}");
                }
                // This independent world has four players and no link to
                // the recorder or contacts currently observed below.
                using var party = new JourneyDriver(chart,sha.ComputeHash(chart.Encode()),create,null);
                party.Join(0); party.Join(1); party.Wait(5);
                drift = party.CheckTenderCrew();
            }
            Point home = walk.Harbor.Ship;
            Point At(float x, float z) => home + new Point(x, z);
            const float deck = Harbor.Deck, sole = deck - 2.22f;
            float lastY = deck;
            int lowerSteps = 0;
            void ObserveDeck()
            {
                float y = walk.game[0].Y;
                walk.Check(MathF.Abs(y - lastY) < .13f, $"jumped from {lastY:F3} m to {y:F3} m aboard");
                lastY = y;
                foreach (var e in walk.game.Events)
                {
                    if (e.Seat != 0) continue;
                    walk.Check(e.Kind != VoyageEventKind.Splash, "splash inside the hull");
                    if (e.Kind == VoyageEventKind.Foot && y < deck - 1.8f) lowerSteps++;
                }
            }
            void Move(float x, float z) => walk.Go(At(x, z), witness: ObserveDeck);
            void Stand(float level)
            {
                Point at = walk.Here;
                walk.Wait(Rules.Hz / 2);
                walk.Check(at.Distance(walk.Here) < .08f && MathF.Abs(level - walk.game[0].Y) < .09f &&
                    walk.game.Seat(0).Body.On(Support.Ship), $"lost footing at {at}, y={walk.game[0].Y:F3}");
            }
            void Rest(int number)
            {
                walk.Check(ShipBerth.Beside(walk.Harbor, walk.game[0], out var bed) &&
                    bed.Number == number && walk.game.CanSleep(0), $"cannot reach berth {number}");
                // Change one command from the same checkpoint. The other
                // sailor still has the choice to keep watch through the night.
                using var trial = walk.Fork();
                var sleep = trial.Input(0, verb: Verb.Sleep);
                trial.Check(trial.game.Step(new[] { sleep, default }) && trial.game[0].Life == Condition.Asleep &&
                    trial.game[1].Active && trial.game.Clock != 0, "one sleeper forced dawn");
                trial.Reload();
                trial.Check(trial.game[0].Life == Condition.Asleep &&
                    ShipBerth.Beside(trial.Harbor, trial.game[0], out var restored) && restored.Number == number,
                    "restored sleeper in another berth");
                trial.Leave(1);
                trial.Check(trial.game.Step(Array.Empty<Command>()) && trial.game.Clock == 0 &&
                    trial.game[0].Active && trial.Here.Distance(walk.Here) < .05f, "sleep lost the berth at dawn");
                walk.Check(walk.game[0].Active && walk.game[1].Active && walk.game.Hold.Count == 0 &&
                    trial.game.Hold.Count == 0 && trial.Harbor.Ship.Equals(home), "a rest moved the ship or paid out");
            }
            void LaunchSight()
            {
                Point stage = walk.Harbor.Boat(walk.game.Phase);
                if (walk.Harbor.Davits)
                {
                    float y = walk.Harbor.BoatFloor(walk.game.Phase);
                    bool Rail(float z) => current.Clear(stage+new Point(0,z),y+.35f,
                                                       stage+new Point(1.35f,z),y+.35f,.03f);
                    bool Step(float z) => current.Clear(stage+new Point(0,z),y+1.2f,
                                                       stage+new Point(0,z),y+.25f,.03f);
                    bool stowed = walk.game.Phase == 0;
                    walk.Check(Rail(0) == stowed && !Rail(1.12f), "shutter and side rail clearance");
                    walk.Check(Step(.65f) && Step(2.54f) == stowed, "brow failed to lie down or rise to landing");
                    return;
                }
                bool Across(float y, float to) => current.Clear(stage, deck + y, stage + new Point(to,0), deck + y, .025f);
                walk.Check(!Across(.31f, 1.75f) && !Across(.31f, -1.75f) &&
                    Across(.63f, 1.75f) && Across(.63f, -1.75f), "launch benches lost their actual level");
                bool Ahead(float x) => current.Clear(stage + new Point(x,-4), deck + 1.05f,
                    stage + new Point(x,-2.4f), deck + 1.05f, .04f);
                walk.Check(Ahead(0) && !Ahead(-1.12f), "open boarding lane and mast cast the same sight");
            }
            void Sight()
            {
                bool Door(float x) => current.Clear(At(x, -5.80f), deck + 1.60f, At(x, -7.55f), deck + 1.60f, .05f);
                bool Hatch(float x) => current.Clear(At(x, -2.80f), deck + .80f, At(x, -2.80f), sole + 1.50f, .05f);
                bool Chest(float y) => current.Clear(At(1.204f,5.52f),sole+y,At(2.114f,5.52f),sole+y,.02f);
                bool Drum(float y) => current.Clear(At(0,8.8f),deck+y,At(0,9.98f),deck+y,.02f);
                walk.Check(!Chest(.28f) && Chest(1.4f),"storage bench failed to carry its fitted seat clearance");
                walk.Check(Drum(.653f) != walk.Harbor.Davits && Drum(1.59f),"windlass missing or too tall");
                walk.Check(Door(-.68f) && !Door(.54f), "cabin wall and doorway cast the same sight");
                walk.Check(Hatch(1.845f) && !Hatch(.66f), "deck and hatch cast the same sight");
                walk.Check(!current.Clear(At(1.845f, -.85f), deck + .25f,
                    At(1.845f, -.85f), sole + .35f, .04f), "stair missing from sight");
            }
            walk.stage = "Stern cabin";
            Sight();
            LaunchSight();
            walk.Check(!walk.game.CanSleep(0), "a bunk was available through the deck");
            Move(-.89f, 2.10f);
            Move(-.89f, -5.88f);
            Move(-.71f, -7.36f);
            Move(.34f, -7.62f);
            Stand(deck);
            Rest(0);
            Move(.08f, -8.55f);
            Stand(deck);
            walk.Reload();
            Stand(deck);
            Move(-.71f, -7.36f);
            Move(-.89f, -5.88f);
            Move(-.89f, 1.94f);
            walk.stage = "Companionway";
            Move(1.845f, 1.94f);
            Move(1.845f, -1.02f);
            Stand(deck - 1.11f);
            walk.Reload();
            Stand(deck - 1.11f);
            Move(1.845f, -4.04f);
            Stand(sole);
            walk.stage = "Cargo and forecastle";
            Move(1.62f, -5.76f);
            Move(-.75f, -5.76f);
            Move(-.75f, 2.86f);
            Stand(sole);
            Rest(1);
            Move(-.75f, 3.76f);
            Stand(sole);
            Rest(2);
            Move(.75f, 3.76f);
            Stand(sole);
            Rest(4);
            Move(.75f, 2.86f);
            Stand(sole);
            Rest(3);
            Move(-.05f, 4.18f);
            Stand(sole);
            walk.Reload();
            Stand(sole);
            Sight();
            foreach (int side in new[] { -1,1 })
            {
                Move(0,4.68f);
                Move(1.235f*side,4.68f);
                Move(1.235f*side,5.54f);
                walk.Face(At(0,5.54f),-.23f);
                Stand(sole);
                walk.Check(!walk.game.CanSleep(0),"sat in a mess seat through a bulkhead");
                Move(1.235f*side,4.68f);
                Move(0,4.68f);
            }
            Move(0,4.18f);
            walk.Check(lowerSteps > 5, "no footfalls along the lower aisle");
            Move(-.75f, 2.24f);
            Move(-.75f, -3.98f);
            Move(1.845f, -3.98f);
            walk.stage = "Climb to the launch";
            Move(1.845f, 1.94f);
            Move(0, 1.94f);
            Move(0, 8.55f);
            Stand(deck);
            walk.Check(walk.game[1].Position.Distance(walk.Harbor.Seat(1)) < .05f &&
                walk.game.Phase == 0 && walk.game.Hold.Count == 0, "ship visit affected the other seat or launch");
            float aboard = walk.walked;
            walk.SailAshore();
            LaunchSight();
            walk.Check(walk.Harbor.OnPier(walk.Here) || walk.Here.Distance(walk.Harbor.Landing) < .08f,
                "launch did not meet the pier");
            if (walk.Harbor.Davits)
            {
                walk.stage = "Davit recovery";
                walk.Go(walk.Harbor.Toe + new Point(0,.69f));
                walk.Go(walk.Harbor.Berth);
                walk.Use(UseAction.Home);
                Point unchanged = walk.Harbor.Cradle;
                bool turned = false, attached = false, hoisted = false;
                while (walk.game.Phase != 0)
                {
                    int phase = walk.game.Phase;
                    var pose = walk.Harbor.Passage(phase);
                    var sailor = walk.game[0];
                    walk.Check(walk.game.Seat(0).Body.On(Support.Boat) &&
                        MathF.Abs(sailor.Y - pose.Sole) < .09f && sailor.Position.Distance(pose.Center) < .13f,
                        $"left the boat at {phase}, seat {sailor.Position} at {sailor.Y:F2}, boat {pose.Center} at {pose.Sole:F2}");
                    walk.Check(walk.Harbor.Cradle.Equals(unchanged) && !walk.game.Won, "lift moved or filled the cradle");
                    if (!turned && pose.Yaw > .18f) { turned = true; walk.Reload(); }
                    if (!attached && pose.Released < .05f) { attached = true; walk.Reload(); }
                    if (!hoisted && pose.Paid < .56f) { hoisted = true; walk.Reload(); }
                    walk.Step();
                }
                walk.Check(turned && attached && hoisted, "missed a stage of recovery");
                walk.Go(At(-1.02f,.64f));
                Stand(deck);
                LaunchSight();
            }
            return $"Ship {chart.First.Seed}, {(walk.Harbor.Davits ? "four aboard, late gate, release, recovery and two empty recalls" : "issued crossing")}, " +
                   $"{aboard:F1} m walked aboard, {lowerSteps} lower footfalls, " +
                   $"{walk.report.Reloads} reloads through landfall and five separate overnight berth checks{drift}";
        }

        // Additional authority input with an unfilled spot, four actual
        // players, and independent volunteers at either end of the route.
        // Keep the two-seat journey recording unchanged.
        string CheckTenderCrew()
        {
            var commands = new Command[Rules.Crew];
            void Advance(int id = -1, Command input = default)
            {
                if (id >= 0) commands[id] = input;
                bool ran = game.Step(commands);
                if (id >= 0) commands[id] = default;
                Check(ran && !game.Wipe && !game.Won && game.Phase <= 2*Harbor.Crossing &&
                    game.Hold.Count == 0 && game.Grip == Grip.Free && game.PaidMask == 0,
                    "launch moved the account or cargo");
            }
            string Contact(int id)
            {
                var boat = Harbor.Passage(game.Phase);
                var body = game.Seat(id).Body;
                return $"{id} at {boat.Local(body.Position)} on {body.Support}, " +
                    $"clearance {body.Y - boat.Floor(body.Position):F3} m, vertical {body.Vertical:F3} m/s";
            }
            void MoveTo(int id, Point target, float arrival = .041f)
            {
                for (int i = 0; i < Rules.Hz*8; ++i)
                {
                    Point delta = target-game[id].Position;
                    if (delta.Length < arrival) return;
                    Advance(id,Approach(id,delta.Unit*MathF.Min(1,delta.Length*7.45f),delta));
                }
                Check(false,$"passenger {Contact(id)} blocked going to {target}");
            }
            void Order(int id, UseAction action)
            {
                var offer = game.Hint(id);
                Check(offer.Action == action,$"seat {id} expected {action}, offered {offer.Action}. " +
                    $"{Contact(0)}, {Contact(1)}, {Contact(2)}, {Contact(3)}");
                Advance(id,Input(id,verb:Verb.Use));
            }
            Point station = Harbor.Ship + new Point(-1.02f,Tender.Station);
            Point boat = Harbor.Boat(0);
            Point Place(int id) => new Point(id < 2 ? -.411f : .411f,id%2 == 0 ? .743f : -.81f);
            void Board(int id, bool tryGate)
            {
                MoveTo(id,Harbor.Ship+new Point(-1.03f,2.18f));
                MoveTo(id,station);
                if (tryGate)
                {
                    MoveTo(id,boat+new Point(.756f,0));
                    Check(game.Hint(0).Action != UseAction.Ashore,"folded the gate through a late arrival");
                    Advance(0,Input(0,verb:Verb.Use));
                    Check(game.Phase == 0,"departed through a blocked gate");
                }
                MoveTo(id,boat);
                MoveTo(id,boat+Place(id));
            }

            stage = "Four aboard";
            Join(2); Join(3);
            for (int i = 0; i < Rules.Crew; ++i) Board(i,i == Rules.Crew-1);
            Order(2,UseAction.Ashore);
            float forward = 0;
            var returnAt = new Point[Rules.Crew];
            for (int t = 1; t < 2*Harbor.Crossing; t++)
            {
                Check(game.Phase == t,"lost travel on the loaded crossing");
                var craft = Harbor.Passage(t);
                for (int id = 0; id < Rules.Crew; ++id)
                {
                    var p = game[id];
                    Point local = craft.Local(p.Position);
                    bool pressing = id == 3 && t > Harbor.Crossing;
                    Point resting = t > Harbor.Crossing ? returnAt[id] : Place(id);
                    Check(game.Seat(id).Body.On(Support.Boat) && MathF.Abs(p.Y-craft.Floor(p.Position)) < .096f &&
                        (pressing ? MathF.Abs(local.X) < .08f && local.Z > 2.04f && local.Z < 2.56f :
                                    local.Distance(resting) < .103f),$"lost passenger {Contact(id)} at {t} from {resting}");
                    if (pressing)
                    {
                        int elapsed = t-Harbor.Crossing;
                        forward = MathF.Max(forward,local.Z);
                        if (elapsed > 80) Check(local.Z <= 2.34f,"trapped against the breast hook");
                    }
                }
                if (t == Harbor.Crossing)
                {
                    // Seed 7 with four hunters stopped the last passenger
                    // here as the loaded captain called home. Delay the
                    // call, then walk toward the stem as it starts to fall.
                    MoveTo(3,Harbor.Berth);
                    MoveTo(3,Harbor.Berth+new Point(-.01f,2.54f));
                    Check(game.Hint(2).Action != UseAction.Home,"cast off over a late passenger");
                    Advance(2,Input(2,verb:Verb.Use));
                    Check(game.Phase == Harbor.Crossing,"cut loose under a boarding foot");
                    MoveTo(3,Harbor.Berth+new Point(-.01f,2.17f));
                    // Passing the third body between the front pair
                    // shoulders both of them out to the gunwales. Make
                    // the starboard station explicit even on a fixture
                    // without capsule-to-capsule pressure.
                    MoveTo(2, Harbor.Berth + new Point(.64f,.714f), .009f);
                    for (int id = 0; id < 3; id++)
                    {
                        Point q = returnAt[id] = craft.Local(game[id].Position);
                        Check(game.Seat(id).Body.On(Support.Boat) && q.Distance(Place(id)) < Mechanics.SailorRadius &&
                            MathF.Abs(q.X) + Mechanics.SailorRadius <= Tender.Beam(q.Z),
                            $"unseated while passing, {Contact(id)}");
                    }
                    Order(2,UseAction.Home);
                }
                else if (t > Harbor.Crossing && t < Harbor.Crossing+22)
                {
                    float gap = 2.444f-craft.Local(game[3].Position).Z;
                    Advance(3,Approach(3,new Point(0,gap*3.2f),new Point(0,1)));
                }
                else Advance();
            }
            Check(game.Phase == 0 && forward > 2.415f,"four did not regain the ship through the closing brow");

            // Clear three riders back onto the ship. The keeper answers
            // the recall only after the last passenger has stepped off.
            stage = "Call the boat";
            for (int id = 3; id > 0; --id)
            {
                MoveTo(id,boat);
                MoveTo(id,station);
                if (id == 1) break;
                MoveTo(id,Harbor.Ship+new Point(-1.16f,2.17f));
                MoveTo(id,Harbor.Seat(id));
                Leave(id);
            }
            MoveTo(1,Harbor.Ship+new Point(-1.58f,.187f));
            MoveTo(0,boat+new Point(0,.623f));
            MoveTo(0,boat+new Point(.014f,1.086f));
            Point foot = game[0].Position-boat;
            Order(0,UseAction.Ashore);
            for (int t = 1; t < Harbor.Crossing; ++t)
            {
                var pose = Harbor.Passage(t);
                Check(game[0].Position.Distance(pose.World(foot)) < .1f && MathF.Abs(game[0].Y-pose.Floor(game[0].Position)) < .10f,
                    $"unladen passenger left brow at {t}, {pose.Local(game[0].Position)}");
                Advance();
            }
            Check(game.Phase == Harbor.Crossing && game.Hint(1).Action != UseAction.Recall,
                "recalled a boat over a passenger's objection");
            // Reverse under the same planted passenger. Measure actual
            // downhill and uphill motion relative to the hull until the
            // plank lies flat. Do not feed the measured slip back as input.
            float low = 0, high = 0, cross = 0;
            Point heel = Harbor.Passage(game.Phase).Local(game[0].Position);
            using (var trial = Fork())
            {
                trial.stage = "Planted at the heel";
                trial.Use(UseAction.Home);
                for (int t = 1; t < Harbor.Crossing; ++t)
                {
                    var pose = Harbor.Passage(trial.game.Phase);
                    var footDown = trial.game.Seat(0).Body;
                    Point slip = pose.Local(footDown.Position) - heel;
                    low = MathF.Min(low, slip.Z);
                    high = MathF.Max(high, slip.Z);
                    cross = MathF.Max(cross, MathF.Abs(slip.X));
                    trial.Check(footDown.On(Support.Boat) && slip.Length < .1f,
                        $"foot moved at {pose.Tick} from {heel} by {slip} on {footDown.Support}");
                    if (pose.HeadY == 0) break;
                    trial.Step();
                }
            }
            MoveTo(0,Harbor.Berth+new Point(0,.621f));
            MoveTo(0,Harbor.Berth+new Point(0,1.28f));
            MoveTo(0,Harbor.Toe+new Point(0,.946f));
            Order(1,UseAction.Recall);
            for (int t = 1; t < Harbor.Crossing; ++t)
            {
                if (t == Harbor.Crossing/2) Reload();
                Advance();
            }
            Check(game.Phase == 0 && game.Seat(1).Body.On(Support.Ship) &&
                game.Seat(0).Body.On(Support.Pier),"recall moved a waiting volunteer");
            Order(0,UseAction.Recall);
            for (int t = 1; t < Harbor.Crossing; ++t) Advance();
            Check(game.Phase == Harbor.Crossing && game.Seat(1).Body.On(Support.Ship) &&
                game.Seat(0).Body.On(Support.Pier),"return recall lost the crew");
            return $", heel {heel.Z:F3} m, return drift {low*1000:F2} to {high*1000:F2} mm along, {cross*1000:F2} mm across";
        }
    }
}
