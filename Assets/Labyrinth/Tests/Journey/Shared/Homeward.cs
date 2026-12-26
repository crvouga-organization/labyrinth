using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        JourneyReport Sail(bool cooperative, bool overnight)
        {
            report.Seed = Site.Seed;
            report.Cooperative = cooperative;
            report.Supplier = Site.Port.Supplier;
            report.Floor = Passages.Survey(Site);
            Check(report.Floor >= 64 * 8 * 8, $"only {report.Floor} m² of new floor");
            banks = paid = 0;
            walked = 0;
            foot = Passages.District(Site, 0.5f, Mechanics.SailorRadius + 0.35f);
            loaded = Passages.District(Site, 0.5f, LoadedClearance);
            SailAshore();
            VisitPort();
            RaiseLock();
            Retrieve();
            CompareReturns();
            if (overnight) TestNextDay();
            SailHome();
            Secure();
            report.WalkedMetres = walked;
            report.EndTick = game.Tick;
            return report;
        }

        void CarryOut(bool shortcut)
        {
            Cross(DoorId.Sluice, Works.Sluice, false);
            if (shortcut) Cross(DoorId.Shortcut, Works.Shortcut, false);
            else Cross(DoorId.Lock, Works.Lock, false);
            Cross(DoorId.Entrance, Works.Entrance, false);
            Check(game.HeldBy(0) && game.Caught && game.Latched && !game.Won, "lost cargo or latch");
        }

        void CompareReturns()
        {
            // Same opened chest, carrier, stores, weather, villagers and time.
            // The only choice changed in the control run is the return opening.
            ulong start = game.Tick;
            float before = walked;
            using (var control = Fork())
            {
                control.stage = "LoadedLock";
                control.CarryOut(false);
                report.LongMetres = control.walked;
                report.LongTicks = checked((int)(control.game.Tick - start));
            }
            stage = "LoadedShortcut";
            CarryOut(true);
            report.ShortMetres = walked - before;
            report.ShortTicks = checked((int)(game.Tick - start));
            Check(report.ShortTicks < report.LongTicks && report.ShortMetres < report.LongMetres,
                $"no saving at the shortcut ({report.ShortTicks} vs {report.LongTicks} ticks)");
            Reload();
            using var reverse = Fork();
            reverse.stage = "LoadedReverse";
            reverse.CarryIn();
            report.ReverseTicks = checked((int)(reverse.game.Tick - game.Tick));
        }

        void CarryIn()
        {
            Cross(DoorId.Entrance, Works.Entrance, true);
            Cross(DoorId.Shortcut, Works.Shortcut, true);
            Cross(DoorId.Sluice, Works.Sluice, true);
            Check(game.HeldBy(0) && game.Caught && game.Latched, "loaded reverse crossing failed after reload");
        }

        void TestNextDay()
        {
            // Leave the primary voyage and its clock untouched. Remain awake
            // outside with the load while the settlement and animals continue.
            using var night = Fork();
            night.stage = "Night";
            night.Until(() => night.game.Clock >= Rules.Night &&
                night.game[DoorId.Entrance].Lift <= Mechanics.Bevel, Rules.Day, "entrance never shut");
            night.Reload();
            night.Check(night.game.Caught && night.game.Latched &&
                night.game[DoorId.Shortcut].Lift >= Mechanics.LockTravel - Mechanics.Bevel &&
                night.game.HeldBy(0), "night lost the open shortcut or the load");
            night.Until(() => night.game.Clock < Rules.Dusk &&
                night.game[DoorId.Entrance].Lift >= Mechanics.EntranceTravel - Mechanics.Bevel,
                Rules.Day * 2, "entrance never reopened");
            night.stage = "NextDay";
            night.Reload();
            night.CarryIn();
            night.Reload();
            night.CarryOut(true);
            report.NextDayTicks = checked((int)(night.game.Tick - game.Tick));
        }

        void PassAtPier()
        {
            stage = "Handoff";
            Point down = new Point(0, -1);
            Point meeting = Harbor.Landing + down * (Harbor.PierLength * 0.5f);
            LeaveTender(1);
            Go(meeting + down * 0.84f, 1);
            Go(meeting - down * 0.84f);
            Face(game[1].Position, -0.24f);
            Face(Here, -0.24f, 1);
            Wait(Rules.Hz / 2);
            Use(UseAction.Pass);
            Check(game.HeldBy(1) && !game.HeldBy(0), "handoff did not transfer ownership");
            Wait(Rules.Hz / 2);
            Reload();
            using (var loss = Fork())
            {
                loss.Leave(1);
                loss.Check(loss.game.Grip == Grip.Free && !loss.game.Won, "disconnect retained cargo");
                loss.Wait(Rules.Hz);
                loss.Reload();
                loss.Use(UseAction.Lift);
                loss.Check(loss.game.HeldBy(0), "could not recover dropped cargo");
            }
            Use(UseAction.Pass, 1);
            Check(game.HeldBy(0) && !game.HeldBy(1), "return handoff");
            if (Harbor.Davits)
            {
                Go(Harbor.Toe + new Point(0,.69f),1);
                Go(Harbor.Berth,1);
            }
            Go(Harbor.Berth + (Harbor.Davits ? new Point(-.39f, -.81f) : new Point(.9f, -.5f)),1);
            Leave(1);
        }

        void ReportAtPort()
        {
            stage = "Report";
            Sailor reporter = game[0], partner = game[1];
            Check(reporter.Commission == Commission.Accepted && game.Caught && game.Latched &&
                game.HeldBy(0), "missing return job or cargo");
            // Free both hands clear of the counter so Lift cannot mask Report.
            Go(Harbor.Landing - new Point(0, Harbor.PierLength / 2));
            Face(Harbor.Berth);
            Wait(Rules.Hz / 2);
            // The ordinary walk rejects any loss of grip. Check this deliberate Q separately.
            Command drop = Input(0, verb: Verb.Drop);
            ulong tick = game.Tick;
            Check(game.CanDrop(0) && game.Step(new[] { drop }) && game.Tick == tick + 1 &&
                game[0].Ack == drop.Sequence && game.Grip == Grip.Free && game.Carrier == -1, "drop on pier");
            int drops = 0;
            foreach (var e in game.Events)
            {
                if (e.Kind == VoyageEventKind.Dropped && e.Seat == 0) drops++;
                Check(e.Kind != VoyageEventKind.Paid && e.Kind != VoyageEventKind.Banked, "award on drop");
            }
            Until(() => Cargo.On(Support.Pier), Rules.Hz, "cargo did not settle on pier");
            Check(drops == 1 && Cargo.Position.Distance(Site.Port.Counter) > Harbor.Reach, "unsafe drop");
            Go(Harbor.Landing);
            Route(Site.Port.Counter, map: Passages.Port(Site));
            Face(Site.Port.Seller, -0.18f);
            Step(Input(0, slot: Outfitter.TalkSlot));
            Check(game[0].Credit == reporter.Credit, "early job payment");
            Command delivery = Use(UseAction.Report);
            void CheckPayment() => Check(game[0].Commission == Commission.Reported &&
                game[0].Credit == reporter.Credit + Outfitter.JobCredit && game[0].Purse == reporter.Purse &&
                game[1].Credit == partner.Credit && game[1].Commission == Commission.None &&
                !game.Won && game.Hold.Count == 1 && banks == 0 && paid == 0, "wrong job payment or bank");
            CheckPayment();
            Reload();
            Step(delivery);
            Step(Input(0, verb: Verb.Use));
            CheckPayment();
        }

        void SailHome()
        {
            stage = "Return";
            Road(false);
            if (game.Run == 1)
            {
                using var reporting = Fork();
                reporting.ReportAtPort();
            }
            if (!report.Cooperative) PassAtPier();
            stage = "Launch";
            if (Harbor.Davits) Go(Harbor.Toe + new Point(0,.72f));
            Go(Harbor.Berth);
            Check(game.HeldBy(0) && !game.Won && game.Seat(0).Body.On(Support.Boat),
                "return launch contact");
            if (Harbor.Davits && !report.Cooperative)
            {
                // A returning carrier can order home while the other
                // player is still standing at the heel of the brow.
                using var trial = Fork();
                trial.stage = "Loaded brow";
                trial.Join(1);
                trial.Go(Harbor.Berth+new Point(-.014f,2.54f),1);
                trial.Check(trial.game.Hint(0).Action != UseAction.Home,"lowered the plank under an arriving passenger");
                trial.Step(trial.Input(0,verb:Verb.Use));
                trial.Check(trial.game.Phase == Harbor.Crossing && trial.game.HeldBy(0),"lowered the brow through a boot");
                trial.Go(Harbor.Berth+new Point(.014f,1.086f),1);
                Point rider = trial.game[1].Position-Harbor.Berth;
                var arrived = trial.game.Seat(1).Body;
                var alongside = Harbor.Passage(Harbor.Crossing);
                float arrival = arrived.Y-alongside.Floor(arrived.Position);
                trial.Check(arrived.On(Support.Boat) && System.MathF.Abs(arrival) < .1f,
                    $"descending brow at {rider}, {arrived.Support}, clearance {arrival:F3} m, vertical {arrived.Vertical:F3} m/s");
                trial.Use(UseAction.Home);
                do
                {
                    var pose = Harbor.Passage(trial.game.Phase);
                    var feet = trial.game[1];
                    trial.Check(trial.game.HeldBy(0) && !trial.game.Won &&
                        feet.Position.Distance(pose.World(rider)) < .12f &&
                        System.MathF.Abs(feet.Y-pose.Floor(feet.Position)) < .1f,
                        $"rider on loaded brow at {pose.Tick}, {pose.Local(feet.Position)}, y {feet.Y-pose.Sole:F3}, " +
                        $"{trial.game.Seat(1).Body.Support} from {rider}, clearance {arrival:F3} m");
                    trial.Step();
                }
                while (trial.game.Phase > 0);
            }
            Use(UseAction.Home);
            Wait(Rules.Hz - 1);
            Check(game.Phase > Harbor.Crossing && !game.Won, "wrong homeward phase");
            Reload();
            Until(() => game.Phase == 0, Harbor.Crossing, "missing home berth");
            Check(game.HeldBy(0) && !game.Won && !game[1].Online, "early award at ship");
            stage = "Cradle";
            if (Harbor.Davits)
            {
                // The load travels aft of the carrier on the way home.
                // Turn it clear of the quarter before walking through the gate.
                Face(Harbor.Ship + new Point(-1.79f,.64f));
                Wait(Rules.Hz / 2);
                Go(Harbor.Ship + new Point(-1.79f,.64f));
                Go(Harbor.Ship + new Point(-1.39f,2.42f));
            }
            Go(Harbor.Ship + new Point(0.58f, 4));
            Face(Harbor.Cradle, -0.62f);
            Wait(Rules.Hz / 2);
        }

        void Secure()
        {
            byte payer = game[0].Credit, absent = game[1].Credit;
            Command stow = Use(UseAction.Stow);
            Check(game.Grip == Grip.Stowing && !game.Won, "instant award");
            Wait(2);
            Check(game.Grip == Grip.Stowing, "missed lowering");
            Reload();
            Until(() => game.Won, 3 * Rules.Hz, "no physical bank");
            report.BankTick = game.Tick;
            Check(!game[1].Online && banks == 1 && paid == 3, "absent participant not paid once");
            stage = "Home";
            Reload();
            Step(stow);
            Step(Input(0, verb: Verb.Use));
            Wait(6 * Rules.Hz - 1);
            Step(Input(0)); // Preserve the full quiet tail in the sparse action stream.
            Join(1);
            Reload();
            Check(game.Won && game.Hold[game.Hold.Visible - 1] == Site.Seed &&
                game[0].Credit == Outfitter.Earn(payer, Outfitter.BankCredit) &&
                game[1].Credit == Outfitter.Earn(absent, Outfitter.BankCredit) &&
                game[1].Trophies == game.Hold.Count && banks == 1 && paid == 3, "bank did not survive restart");
        }
    }
}
