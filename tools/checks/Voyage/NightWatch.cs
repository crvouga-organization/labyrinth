using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Checks.Voyage;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static bool HasEvent(Expedition game, VoyageEventKind kind)
        {
            foreach (var e in game.Events) if (kind == e.Kind) return true;
            return false;
        }

        static void Daylight()
        {
            using var w = new Walk();
            w.Game.Join(0);
            w.Wait(Rules.Night - 1);
            using var summer = w.Fork();
            summer.Village.Daylight = 18;
            w.Wait(1); summer.Wait(1);
            Require(HasEvent(w.Game, VoyageEventKind.Night) && HasEvent(summer.Game, VoyageEventKind.Night) &&
                    summer.Game.Weather.DaylightHours == 18 && w.Game.Weather.DaylightHours == 12,
                    "weather changed the dusk warning");
            ulong DawnAt(Walk x)
            {
                x.Reload();
                x.Until(() => HasEvent(x.Game, VoyageEventKind.DawnWarning), Rules.Day, "dawn warning");
                Require(x.Game.Clock == Rules.Day - 30 * Rules.Hz && x.Game[DoorId.Entrance].Lift == 0,
                        "missing dawn warning window");
                x.Wait(30 * Rules.Hz - 1);
                Require(x.Game.Clock == Rules.Day - 1 && x.Game[0].Life == Condition.Awake,
                        "night ended early or sleeper forced");
                x.Wait(1);
                Require(HasEvent(x.Game, VoyageEventKind.Dawn) && x.Game.Clock == 0 && !x.Game.Wipe,
                        "natural dawn");
                return x.Game.Tick;
            }
            ulong standard = DawnAt(w), longDay = DawnAt(summer);
            Require(standard == Rules.Day && longDay == 22950 && summer.Game[0].Position.Equals(w.Game[0].Position) &&
                    w.Game[BodyId.Ballast].Position.Equals(summer.Game[BodyId.Ballast].Position),
                    "daylight duration or independent resting bodies");
            Console.WriteLine($"Natural dawn at {standard} and {longDay} ticks, both warning windows stayed 30 s");
        }

        static void NightWatch()
        {
            using var w = new Walk();
            w.Yard(true); w.MoveBarrel(); w.Chest(); w.Retrieve();
            w.Go(w.At(0, 149));
            w.Go(w.At(-11, 142), 1); w.Go(w.Site.Works.Den, 1);
            w.Late(2); w.Enter(2); w.Go(w.At(-11, 142), 2); w.Go(w.At(-11, 147.3f), 2);
            w.Game.Leave(2);
            w.Late(3); w.Go(w.At(0, 60), 3);

            // No test time injection. Leave one sailor in the entrance and let dusk arrive.
            // The unprovisioned walk, crossing and alignment take over a minute.
            w.Wait(Rules.Dusk - 70 * Rules.Hz - w.Game.Clock);
            using (var carrier = w.Fork())
            {
                carrier.Go(carrier.Site.Works.Den);
                carrier.Wait(Rules.Night - 1 - carrier.Game.Clock);
                Require(carrier.Game.HeldBy(0) && carrier.Game[0].Life == Condition.Awake, "safe before night");
                Point glass = carrier.Game[BodyId.Tideglass].Position;
                carrier.Wait(1);
                Require(carrier.Game[0].Life == Condition.Down && carrier.Game.Grip == Grip.Free &&
                    carrier.Game[BodyId.Tideglass].Position.Distance(glass) < 0.28f &&
                    HasEvent(carrier.Game, VoyageEventKind.Dropped) && !carrier.Game.Won, "fallen carrier");
                carrier.Reload();
                Require(carrier.Game.Grip == Grip.Free && carrier.Game.Found && !carrier.Game.Won, "fallen grip recovery");
            }

            w.Go(w.At(0, 59));
            w.Home(stow: false);
            Require(w.Game.Clock < Rules.Dusk, "return before dusk warning");
            w.Wait(Rules.Dusk - w.Game.Clock);
            Require(HasEvent(w.Game, VoyageEventKind.Dusk) && w.Game[1].Life == Condition.Awake &&
                w.Game[DoorId.Entrance].Lift == Mechanics.EntranceTravel, "dusk warning");
            w.Wait(Rules.Night - Rules.Dusk - 1);
            Require(w.Game[1].Life == Condition.Awake, "night attacked too soon");
            w.Wait(1);
            Require(HasEvent(w.Game, VoyageEventKind.Night) && w.Game[1].Life == Condition.Down &&
                w.Game[3].Life == Condition.Awake && w.Game.Seat(1).BleedTicks == Rules.Hz * 20 - 1,
                "physical attack without automatic death elsewhere");
            // Join beside the casualty while the hunter is still attacking.
            // Trying again cannot restart their clock. Stay close, let the
            // hunter move off, then try the same action from the same place.
            using (var pinned = w.Fork())
            {
                pinned.Game.Join(2);
                pinned.Reload();
                var g = pinned.Game;
                int left = g.Seat(1).BleedTicks;
                for (int j = 0; j < 3; j++)
                {
                    pinned.Use(UseAction.Rescue, 2);
                    Require(g[1].Life == Condition.Down && g.Seat(1).BleedTicks == --left &&
                        !HasEvent(g, VoyageEventKind.Rescued) && !HasEvent(g, VoyageEventKind.Down),
                        "interrupted rescue renewed a wound or reported success");
                }
                pinned.Until(() => g[BodyId.Hunter].Position.Distance(g[1].Position) > .78f,
                    2 * Rules.Hz, "hunter breaking contact");
                pinned.Use(UseAction.Rescue, 2);
                Require(g[1].Life == Condition.Awake && g.Seat(1).BleedTicks == 0 &&
                    HasEvent(g, VoyageEventKind.Rescued) && !HasEvent(g, VoyageEventKind.Down),
                    "aid did not resume after contact ended");
                pinned.Reload();
            }
            w.Wait(2 * Rules.Hz); w.Reload();
            using (var rescue = w.Fork())
            {
                rescue.Game.Join(2);
                rescue.Use(UseAction.Rescue, 2);
                Require(rescue.Game[1].Life == Condition.Awake && rescue.Game.Seat(1).BleedTicks == 0 &&
                    HasEvent(rescue.Game, VoyageEventKind.Rescued), "rescue before bleeding out");
                rescue.Reload();
            }
            w.Wait(6 * Rules.Hz);
            Require(MathF.Abs(w.Game[DoorId.Entrance].Lift - Mechanics.SailorHeight) < 0.01f &&
                w.Game[3].Position.Distance(w.Site.Works.Entrance.Center) < 0.04f &&
                w.Game[3].Life == Condition.Awake, "entrance stalled on a traveller");
            w.Go(w.At(0, 58), 3); w.Wait(4 * Rules.Hz);
            Require(w.Game[DoorId.Entrance].Lift == 0, "night entrance after withdrawal");
            w.Game.Forget(3);
            w.Game.Forget(2);
            using (var abandoned = w.Fork())
            {
                abandoned.Game.Leave(0);
                abandoned.Reload();
                using var last = abandoned.Fork();
                last.Game.Forget(0);
                last.Wait(Rules.Hz * 10); abandoned.Wait(Rules.Hz * 10);
                Require(last.Game.Wipe && !last.Game.Won && last.Game[1].Life == Condition.Dead &&
                    !abandoned.Game.Wipe && abandoned.Game[1].Life == Condition.Dead &&
                    !abandoned.Game[0].Online && abandoned.Game.Participated(0), "false wipe or missing wipe");
                last.Reload();
                Command retry = last.Press(Verb.New, 1); last.Step(retry, 1);
                Require(!last.Game.Wipe && last.Game.Run == 1 && last.Game.Hold.Count == 0 &&
                    last.Game[1].Life == Condition.Awake && last.Game.Harbor.OnShip(last.Game[1].Position),
                    "retry after real wipe");
                abandoned.Game.Join(0);
                abandoned.Go(abandoned.Harbor.Boat(0));
                abandoned.Use(UseAction.Ashore);
                abandoned.Wait(Harbor.Journey - 1);
                abandoned.Go(abandoned.Harbor.Landing);
                Require(abandoned.Game.CanSleep(0), "voluntary shelter");
                abandoned.Press(Verb.Sleep);
                Require(abandoned.Game.Clock == 0 && HasEvent(abandoned.Game, VoyageEventKind.Dawn) &&
                    abandoned.Game[0].Life == Condition.Awake && abandoned.Game[1].Life == Condition.Awake &&
                    abandoned.Game[1].Position.Distance(abandoned.Harbor.Landing) < 1, "dawn recovery");
                abandoned.Wait(9 * Rules.Hz);
                Require(abandoned.Game[DoorId.Entrance].Lift == Mechanics.EntranceTravel &&
                    abandoned.Game.Caught && abandoned.Game[DoorId.Shortcut].Lift == Mechanics.LockTravel,
                    "lasting shortcut and dawn entrance");
                abandoned.Reload();
            }

            w.Wait(Rules.Hz * 10);
            Require(w.Game[1].Life == Condition.Dead && !w.Game.Wipe && !w.Game.Won &&
                w.Game.HeldBy(0), "one surviving carrier");
            w.Use(UseAction.Stow);
            w.Until(() => w.Game.Won, Rules.Hz, "bank with dead teammate");
            w.Reload();
            Require(w.Game.PaidMask == 3 && w.Game[1].Life == Condition.Dead && w.Game[1].Trophies == 1 &&
                w.Game[0].Trophies == 1 && w.Game[1].Credit == Outfitter.BankCredit &&
                w.Game[0].Credit == Outfitter.BankCredit, "dead teammate payout");
            Console.WriteLine("Night contact, carrier loss, rescue, 20 s bleed, absent survivor, wipe, retry, sleep, dawn and fallen payout passed");
        }
    }
}
