using System;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void EncounterChecks()
        {
            using var w = new Walk(seed: 7);
            w.Land(true);
            for (int i = 0; i < 2; i++)
            {
                w.Go(w.Site.Port.Counter, i);
                w.Press(Verb.None, i, w.Site.Port.Seller - w.Site.Port.Counter, Outfitter.SpearSlot);
                w.Use(UseAction.BuySpear, i);
                w.Approach(i);
            }
            w.Push(); w.Catch(false); w.Enter(); w.Enter(1);
            Point Aim(int seat = 0) => w.Game[BodyId.Hunter].Position - w.Game[seat].Position;
            w.Go(w.At(-11, 146));
            w.Press(Verb.Use, look: Aim());
            Require(Aim().Length > 2.5f && w.Game.HunterHealth == 2, "long-distance strike");
            w.Go(w.At(-11, 147.5f));
            w.Go(w.At(-9.85f, 147.6f), 1);
            w.Press(Verb.Use, look: -Aim());
            w.Press(Verb.Use, look: Aim(), slot: Outfitter.FoodSlot);
            w.Press(Verb.None, look: Aim(), slot: Outfitter.SpearSlot);
            Require(w.Game.HunterHealth == 2 && w.Game.Hint(0).Action == UseAction.Strike, "aim or slot");
            using (var laden = w.Fork())
            {
                laden.MoveBarrel(); laden.Chest(); laden.Retrieve();
                laden.Go(laden.At(0, 149)); laden.Go(w.Game[0].Position);
                laden.Press(Verb.Use, look: laden.Game[BodyId.Hunter].Position - laden.Game[0].Position);
                Require(laden.Game.HeldBy(0) && laden.Game.HunterHealth == 2 && laden.Game[0].StrikeTicks == 0,
                    "carrier thrust through the Tideglass");
                laden.Press(Verb.Drop);
                Require(laden.Game.Hint(0).Action == UseAction.Strike, "free hands did not restore the offer");
            }
            w.Contacts.Obstruction = new Block(w.Game[0].Position + Aim() * 0.5f, new Point(1, 0.025f), 3);
            w.Press(Verb.Use);
            Require(w.Game.HunterHealth == 2 && w.Game.Hint(0).Action != UseAction.Strike &&
                w.Game[0].StrikeTicks == 0, "thrust through a wall");
            w.Contacts.Obstruction = null;

            // The hunter must actually close from the den. Back up a few steps
            // to keep it in front, within contact distance, as night starts.
            w.Wait(Rules.Night - w.Game.Clock - 7);
            for (int i = 0; i < 6; i++) w.Step(w.Input(walk: new Point(0, -1), look: Aim()));
            w.Reload();
            Body before = w.Game[BodyId.Hunter];
            using var exposed = w.Fork();
            exposed.Wait(1);
            Require(exposed.Game[0].Life == Condition.Down && exposed.Game.Clock == Rules.Night,
                $"unguarded sailor escaped contact at {Aim().Length:F2} m");
            using (var aid = exposed.Fork())
            {
                aid.Reload();
                var game = aid.Game;
                Point aim = game[BodyId.Hunter].Position - game[1].Position;
                Require(game.Hint(1).Action == UseAction.Rescue, "ordinary aid lost to an unaimed weapon");
                aid.Step(aid.Input(1, look: aim, verb: Verb.Use), 1);
                Require(game.HunterStun == Rules.HunterStun && game[0].Life == Condition.Down &&
                    !HasEvent(game, VoyageEventKind.Rescued) && game.Hint(1).Action == UseAction.Rescue,
                    "a casualty masked the aimed defence or a single strike also completed aid");
                using (var expiry = aid.Fork())
                {
                    expiry.Wait(Rules.HunterStun - 2);
                    Require(expiry.Game.HunterStun == 2 && expiry.Game.Hint(1).Action == UseAction.Rescue,
                        "lost aid before the final safe tick");
                    expiry.Wait(1);
                    expiry.Reload();
                    Require(expiry.Game.HunterStun == 1 && expiry.Game.Hint(1).Action == UseAction.Strike,
                        "offered aid for a command that would strike");
                    expiry.Use(UseAction.Strike, 1);
                    Require(expiry.Game.HunterHealth == 0 && expiry.Game.Hint(1).Action == UseAction.Rescue,
                        "missed the last defence or lost aid after it");
                    expiry.Use(UseAction.Rescue, 1);
                    Require(expiry.Game[0].Life == Condition.Awake, "could not help after striking");
                }
                aid.Use(UseAction.Rescue, 1);
                Require(game[0].Life == Condition.Awake && HasEvent(game, VoyageEventKind.Rescued) &&
                    !HasEvent(game, VoyageEventKind.Down), "rescue after defence");
                aid.Reload();
            }
            Command first = w.Input(look: Aim(), verb: Verb.Use);
            Command second = w.Input(1, look: Aim(1), verb: Verb.Use);
            using (var teammate = w.Fork())
            {
                teammate.Step(second, 1);
                Require(teammate.Game[1].StrikeTicks == Rules.StrikeDuration && teammate.Game[0].Life == Condition.Awake,
                    "second sailor could not defend the first");
            }
            w.Game.Step(new[] { first, second });
            Require(w.Game.HunterHealth == 1 && w.Game.HunterStun == Rules.HunterStun &&
                w.Game[0].StrikeTicks == Rules.StrikeDuration && w.Game[1].StrikeTicks == 0 &&
                w.Game[0].Life == Condition.Awake && w.Game[BodyId.Hunter].Position.Equals(before.Position) &&
                w.Game[BodyId.Ballast].Position.Equals(exposed.Game[BodyId.Ballast].Position) &&
                w.Game.Clock == exposed.Game.Clock, "contested strike, stale pursuit or unrelated change");
            int hits = 0;
            foreach (var e in w.Game.Events)
                if (e.Kind == VoyageEventKind.Thrust && e.Target == (int)BodyId.Hunter &&
                    e.CommandSequence == first.Sequence && e.Seat == 0 && e.At.Equals(before.Position)) hits++;
            Require(hits == 1, "missing or duplicate thrust sound");
            w.Reload();
            using (var lapse = w.Fork())
            {
                lapse.Wait(Rules.HunterStun - 1);
                Require(lapse.Game.HunterStun == 1 && lapse.Game[0].Life == Condition.Awake, "early attack");
                lapse.Wait(1);
                Require(lapse.Game.HunterStun == 0 && lapse.Game[0].Life == Condition.Down, "stun expiry");
            }
            w.Wait(Rules.StrikeDuration - 2);
            w.Press(Verb.Use);
            Require(w.Game.HunterHealth == 1 && w.Game[0].StrikeTicks == 1, "early second strike");
            w.Step(first);
            Require(w.Game.HunterHealth == 1 && w.Game[0].StrikeTicks == 0, "stale second strike");
            w.Use(UseAction.Strike);
            Require(w.Game.HunterHealth == 0 && w.Game.HunterStun == 0 && !w.Game[BodyId.Hunter].Active &&
                w.Game[0].Life == Condition.Awake && !w.Game.Won, "hunter defeat");
            w.Reload();
            w.Wait(Rules.Day - w.Game.Clock + 1);
            Require(!w.Game[BodyId.Hunter].Active && w.Game[0].Life == Condition.Awake, "respawn at dawn");
            w.Go(w.At(0, 142)); w.MoveBarrel(); w.Chest(); w.Retrieve();
            w.Go(w.At(0, 59)); w.Home();
            w.Until(() => w.Game.Won, Rules.Hz, "bank after night encounter");
            w.Press(Verb.New);
            w.Reload();
            Require(w.Game.HunterHealth == 2 && w.Game[BodyId.Hunter].Active &&
                w.Game[0].Gear == Gear.None && w.Game.Hold[0] == 7, "new island hunter or cargo");
            QuietApproach();
            Console.WriteLine("Seed 7 night contact, contested strike, stun, recovery, defeat, dawn, return and next den passed");
        }

        static void QuietApproach()
        {
            using var plain = new Walk(seed: 7);
            plain.Land();
            plain.Go(plain.Site.Port.Counter);
            plain.Press(Verb.None, look: plain.Site.Port.Seller - plain.Site.Port.Counter, slot: Outfitter.WrapsSlot);
            using var soft = plain.Fork();
            plain.Press(Verb.None);
            soft.Use(UseAction.BuyWraps);
            float Foot(Walk w)
            {
                for (int i = 0; i < 8; i++)
                {
                    w.Step(w.Input(walk: new Point(0, 1), slot: Outfitter.FoodSlot));
                    foreach (var e in w.Game.Events) if (e.Kind == VoyageEventKind.Foot) return e.Value;
                }
                throw new InvalidOperationException("missing walk sound");
            }
            float normal = Foot(plain), wrapped = Foot(soft);
            Require(normal > 3.9f && wrapped == normal / 2 && plain.Game[0].Position.Equals(soft.Game[0].Position) &&
                plain.Game[0].FootPhase == soft.Game[0].FootPhase && plain.Game.Stock == soft.Game.Stock,
                "wraps changed travel, foot timing or food stock");
            foreach (Walk w in new[] { plain, soft })
            {
                w.Approach(); w.Push(); w.Catch(false); w.Enter();
                w.Contacts.Obstruction = new Block(w.At(-11, 147), new Point(4, 0.05f), 3);
                w.Go(w.At(-11, 146));
                w.Until(() =>
                {
                    Body cat = w.Game[BodyId.Hunter];
                    Point d = w.Game[0].Position - cat.Position;
                    return d.Length > 2.5f && d.Length < 3.6f && Point.Forward(cat.Yaw).Dot(d.Unit) < -0.65f;
                }, 15 * Rules.Hz, "hunter looking away behind cover");
                w.Contacts.Obstruction = null;
            }
            using var still = plain.Fork();
            using var hidden = plain.Fork();
            hidden.Contacts.Obstruction = new Block(hidden.At(-11, 147), new Point(4, 0.05f), 3);
            foreach (Walk w in new[] { plain, soft, hidden })
            {
                w.Step(w.Input(walk: w.Site.Side(1)));
                w.Wait(1);
            }
            still.Wait(2);
            Body resting = still.Game[BodyId.Hunter];
            Require(plain.Game[BodyId.Hunter].Yaw != resting.Yaw && soft.Game[BodyId.Hunter].Yaw == resting.Yaw &&
                hidden.Game[BodyId.Hunter].Yaw == resting.Yaw && soft.Game.Tick == plain.Game.Tick,
                "hunter failed to distinguish footsteps, silent flank and solid cover");
            soft.Go(soft.At(-11, 147.6f));
            soft.Wait(2 * Rules.Hz);
            soft.Go(soft.At(-10, 145));
            soft.Wait(Rules.Hz);
            Body watching = soft.Game[BodyId.Hunter];
            Point seen = soft.Game[0].Position - watching.Position;
            Require(seen.Length > 3 && Point.Forward(watching.Yaw).Dot(seen.Unit) > 0.95f,
                "wraps concealed a sailor in plain sight");
            Console.WriteLine($"Walking sound {normal:F2} / {wrapped:F2} with wraps at unchanged pace");
        }
    }
}
