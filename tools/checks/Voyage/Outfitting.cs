using System;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Session;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void ResidentReply(MeasuredIsland island)
        {
            using var life = new VillageLife();
            life.Bind(island, null);
            var visitor = new[] { new Sailor { Online = true, Occupied = true, Position = island.Port.Counter,
                                               Y = island.Sample(island.Port.Counter).Y } };
            int id = life.Village.Attendant;
            Require(id >= 0 && !life.CanAnswer(id, visitor[0]), "sleeping speaker");
            ulong tick = 0;
            while (tick < 30 * Rules.Hz && !life.CanAnswer(id, visitor[0]))
            {
                tick++;
                life.Step(tick, (int)tick, default, default);
            }
            Require(life.CanAnswer(id, visitor[0]), "seller never left home");
            life.Answer(id, 0, visitor[0].Position);
            using var replay = new VillageLife();
            replay.Bind(island, life.Save());
            tick++;
            life.Step(tick, (int)tick, visitor, default);
            replay.Step(tick, (int)tick, visitor, default);
            Require(life.Village.Residents[id].Job == Job.Greet && life.Save().AsSpan().SequenceEqual(replay.Save()),
                    "resident greeting lost on reload");
        }

        static void OutfittingChecks()
        {
            using var w = new Walk(seed: 7);
            ResidentReply(w.Site);
            w.Land();
            Port port = w.Site.Port;
            Point face = (port.Seller - port.Counter).Unit;
            w.Go(port.Counter - face * 0.78f);
            w.Press(Verb.Use, look: -face, slot: Outfitter.SpearSlot);
            Require(w.Game[0].Gear == Gear.None && !w.Game.CanBuy(0), "hire facing away");
            w.Press(Verb.None, look: face);
            Require(w.Game.CanBuy(0), "reachable hire");
            using var blocked = w.Fork();
            blocked.Contacts.Obstruction = new Block(port.Counter - face * 0.38f, new Point(0.02f, 0.3f), 3);
            var hire = w.Press(Verb.Use);
            blocked.Step(hire);
            int trades = 0;
            foreach (var e in w.Game.Events)
                if (e.Kind == VoyageEventKind.Bought && e.Value == 4 && e.At.Equals(port.Counter)) trades++;
            Require(trades == 1 && w.Game[0].Gear == Gear.Spear && w.Game[0].Purse == 1 &&
                    blocked.Game[0].Gear == Gear.None && blocked.Game[0].Purse == 5 &&
                    !HasEvent(blocked.Game, VoyageEventKind.Bought) &&
                    w.Game.Stock == blocked.Game.Stock && w.Game.Stock == port.Stock &&
                    w.Game[BodyId.Tideglass].Equals(blocked.Game[BodyId.Tideglass]), "hire through wall or meal lost");
            w.Reload(); w.Step(hire);
            w.Status(OfferStatus.Equipped);
            w.Press(Verb.Use);
            w.Press(Verb.Use, slot: Outfitter.WrapsSlot);
            w.Status(OfferStatus.NeedCredit);
            Require(w.Game[0].Gear == Gear.Spear && w.Game[0].Purse == 1, "repeated or unaffordable hire");

            using var job = new Walk(seed: 7);
            job.Land();
            job.Go(job.At(0, 8));
            Point speaker = job.At(1.5f, 8);
            job.Village.Resident = new Body(speaker, job.Game[0].Y);
            job.Press(Verb.Use, look: -face, slot: Outfitter.TalkSlot);
            Require(job.Game[0].Commission == Commission.None, "talk facing away");
            job.Press(Verb.None, look: face);
            Interaction offer = job.Game.Hint(0);
            Require(offer.Action == UseAction.Talk && offer.Target == 2, "nearby resident");
            using var wall = job.Fork();
            wall.Contacts.Obstruction = new Block(job.At(0.75f, 8), new Point(0.04f, 0.4f), 3);
            var talk = job.Press(Verb.Use);
            wall.Step(talk);
            bool replied = false;
            foreach (var e in job.Game.Events)
                if (e.Kind == VoyageEventKind.Voice && e.Target == 2 && e.At.Equals(speaker)) replied = true;
            Require(replied && job.Game[0].Commission == Commission.Accepted &&
                    wall.Game[0].Commission == Commission.None && !HasEvent(wall.Game, VoyageEventKind.Voice) &&
                    wall.Game.Stock == job.Game.Stock, "conversation through wall or missing reply");
            job.Reload(); job.Step(talk);
            job.Status(OfferStatus.Working);
            job.Press(Verb.Use);
            Require(job.Game[0].Credit == 0 && !HasEvent(job.Game, VoyageEventKind.Voice), "early payment");

            using var boat = new Walk(Supplier.TradingBoat, seed: 7);
            boat.Land(); boat.Supply();
            boat.Status(OfferStatus.SoldOut);
            boat.Press(Verb.None, slot: Outfitter.TalkSlot);
            Require(boat.Game.Hint(0).Target == -1, "deserted supplier invented a resident");
            boat.Use(UseAction.Talk);
            Require(boat.Game[0].Commission == Commission.Accepted && !HasEvent(boat.Game, VoyageEventKind.Voice) &&
                    HasEvent(boat.Game, VoyageEventKind.Impact), "unattended job box");
            boat.Approach(); boat.Push(); boat.Catch(true);
            boat.Go(boat.At(19, 81.5f)); boat.Go(boat.At(19, 72));
            boat.Go(boat.At(0, 72)); boat.Go(boat.At(0, 12));
            boat.Go(port.Counter - face * 0.78f, look: face);
            Require(boat.Game.Hint(0).Action == UseAction.Report, "missing return offer");
            using var shut = boat.Fork();
            shut.Contacts.Obstruction = blocked.Contacts.Obstruction;
            var report = boat.Press(Verb.Use);
            shut.Step(report);
            Require(boat.Game[0].Credit == 2 && boat.Game[0].Commission == Commission.Reported &&
                    shut.Game[0].Credit == 0 && shut.Game[0].Commission == Commission.Accepted &&
                    boat.Game.Caught && shut.Game.Caught && boat.Game.Hold.Count == 0, "report eligibility");
            boat.Reload(); boat.Step(report); boat.Press(Verb.Use);
            boat.Status(OfferStatus.Working);
            Require(boat.Game[0].Credit == 2, "paid twice");
            using var split = boat.Fork();
            boat.Press(Verb.Use, slot: Outfitter.WrapsSlot);
            split.Press(Verb.Use, slot: Outfitter.SpearSlot);
            Require(boat.Game[0].Gear == Gear.Wraps && boat.Game[0].Credit == 0 && boat.Game[0].Purse == 2 &&
                    split.Game[0].Gear == Gear.Spear && split.Game[0].Credit == 0 && split.Game[0].Purse == 0 &&
                    boat.Game.Stock == 0 && split.Game.Stock == 0, "credit priority or mixed payment");
            Console.WriteLine("Seed 7 resident and deserted box, sight, report replay and mixed gear payments passed");
        }
    }
}
