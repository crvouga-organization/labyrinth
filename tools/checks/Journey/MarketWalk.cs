using System;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Player;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // The normal two-island journey exercises the fully latched return
        // and the bank. Here turn back sooner, before even opening the chest.
        internal static void VisitMarket(Chart chart)
        {
            byte[] bytes = chart.Encode();
            var pair = RoomCharts.Read(chart.First.Seed, bytes);
            using var walk = new JourneyDriver(chart, SHA256.HashData(bytes), _ => new SurveyContacts(), null);
            var port = walk.Site.Port;
            var market = Market.For(walk.Site);
            walk.Check(Market.For(pair.First).Request == market.Request && Market.For(pair.First).Pack == market.Pack,
                       "guest has a different request or staple");
            walk.Join(0);
            walk.Join(1);
            walk.SailAshore();
            var map = Passages.Port(walk.Site);
            walk.Route(port.Counter, map: map);
            walk.Face(port.Seller, -.18f);
            // A counter is no refuge from the street. Press a worker on a fork.
            using (var street = walk.Fork())
            {
                CheckResidentSweep(walk.Site);
                Console.WriteLine(walk.life.Village.Residents.Length == 0 ? "Counter press: nobody lives here, the trading boat only" :
                    "Counter press: " + street.CheckResidentPassage(map));
            }
            var stand = TradeStand.Fit(walk.Site);
            if (stand.Exchange && !stand.Outboard)
            {
                for (int side = -1; side <= 1; ++side)
                {
                    using var close = walk.Fork();
                    close.Go(stand.Slot + stand.Forward * .74f + stand.Forward.Right * (side * .43f));
                    close.Face(stand.Slot, stand.Present ? -.42f : -.94f);
                    close.BuyAtPort(pair, Outfitter.FoodSlot);
                }
            }
            using (var empty = walk.Fork()) empty.LastPack(pair);
            using (var food = walk.Fork()) food.BuyAtPort(pair, Outfitter.FoodSlot);
            using (var wraps = walk.Fork()) wraps.BuyAtPort(pair, Outfitter.WrapsSlot);
            if (market.Request == MarketRequest.Protection) walk.BuyAtPort(pair, Outfitter.SpearSlot);
            else
            {
                using var spear = walk.Fork();
                spear.BuyAtPort(pair, Outfitter.SpearSlot);
            }
            walk.VisitWorks(pair, map, market.Request);
        }

        void LastPack(RoomCharts pair)
        {
            // The settlement is shared. Prior customers have taken all
            // except the last pack. Keep the expedition's own purse intact.
            var shopper = game[0];
            while (game.Stock > 1)
            {
                var prior = shopper;
                Check(life.Village.TryBuy(1, ref prior), "lost an eligible customer");
            }
            var saved = game.Checkpoint();
            var offer = game.Hint(0);
            var use = Use(UseAction.Buy);
            ConfirmMarket(pair, saved, use, offer, Site.Port.Price);
            // A delivery on this very step can legitimately refill the shelf.
            if (game.Stock == 0)
            {
                Check(game.Hint(0, out var empty).Action == UseAction.None && empty == OfferStatus.SoldOut,
                      "missing sold-out notice");
                Step(Input(0, slot: Outfitter.TalkSlot));
                Check(game.Hint(0).Action == UseAction.Talk, "an empty shelf closed the job box");
            }
            Step(Input(0, slot: Outfitter.SpearSlot));
            int cost = Market.Price(Site, Outfitter.SpearSlot);
            bool affordable = game[0].Purse >= cost;
            var next = game.Hint(0, out var status);
            Check(affordable ? next.Action == UseAction.BuySpear : status == OfferStatus.NeedCredit,
                  "provisions overrode equipment terms");
            if (affordable)
            {
                var current = game.Checkpoint();
                var hire = Use(UseAction.BuySpear);
                ConfirmMarket(pair, current, hire, next, cost);
                Check(game[0].Gear == Gear.Spear && game[0].Purse == shopper.Purse - Site.Port.Price - cost &&
                      game[0].Provisions == Village.ProvisionSeconds, "packed food prevented a legitimate hire");
            }
            else
            {
                Step(Input(0, verb: Verb.Use));
                Check(game[0].Purse == shopper.Purse - Site.Port.Price && game[0].Gear == Gear.None,
                      "buyer charged for unaffordable equipment");
            }
        }

        // Occlude the sightline to the seller's counter on a checkpoint
        // fork. Keep the buyer, stock, facing and all ground contacts.
        sealed class ShutteredCounter : IVoyageContacts
        {
            readonly SurveyContacts ground = new SurveyContacts();
            Point counter;
            public void Bind(IIsland island, MotionFrame frame)
            {
                var stand = TradeStand.Fit(island);
                counter = stand.Exchange ? stand.Slot : island.Port.Counter;
                ground.Bind(island, frame);
            }
            public void Solve(MotionFrame frame, ContactReport report) => ground.Solve(frame, report);
            public bool Clear(Point a, float yA, Point b, float yB, float radius = 0) =>
                !b.Equals(counter) && ground.Clear(a, yA, b, yB, radius);
            public void Dispose() => ground.Dispose();
        }

        void BuyAtPort(RoomCharts pair, byte slot)
        {
            stage = $"Buy at {Site.Port.Supplier}, slot {slot}";
            Step(Input(0, slot: slot));
            var p = game[0];
            int price = slot == Outfitter.FoodSlot ? Site.Port.Price : Market.Price(Site, slot);
            int credit = slot == Outfitter.FoodSlot ? 0 : Math.Min(price, p.Credit);
            int stock = game.Stock;
            var action = slot switch
            {
                Outfitter.SpearSlot => UseAction.BuySpear,
                Outfitter.WrapsSlot => UseAction.BuyWraps,
                _ => UseAction.Buy
            };
            var saved = game.Checkpoint();
            var offer = game.Hint(0);
            using var blind = new JourneyDriver(chart, digest, _ => new ShutteredCounter(), null, saved);
            Check(!blind.game.CanBuy(0) && !game.CanBuy(1), "through-screen or distant sale");
            var use = Use(action);
            blind.Step(use);
            Check(game[0].Purse == p.Purse - price + credit && game[0].Credit == p.Credit - credit &&
                  game.Stock == stock - (slot == Outfitter.FoodSlot ? 1 : 0) &&
                  (slot != Outfitter.FoodSlot || game[0].Provisions == Village.ProvisionSeconds) &&
                  blind.game.Stock == stock && blind.game[0].Purse == p.Purse && blind.game[0].Gear == p.Gear &&
                  blind.game[0].Provisions == 0 && blind.game[1].Equals(game[1]) && blind.Cargo.Equals(Cargo),
                  "local price, blocked order or independent state");
            ConfirmMarket(pair, saved, use, offer, price);
            Reload();
            Step(use);
            Step(Input(0, verb: Verb.Use));
            Check(!game.CanBuy(0) && game[0].Purse == p.Purse - price + credit &&
                  game[0].Credit == p.Credit - credit, "repeat purchase");
            if (slot == Outfitter.WrapsSlot) CheckSofterSteps(blind);
        }

        void CheckSofterSteps(JourneyDriver bare)
        {
            // Keep both walks on exactly the same footing and stride.
            // Catch up the two duplicate inputs used on the equipped fork.
            bare.Wait(2);
            Point away = (Here - Site.Port.Seller).Unit;
            float Foot(Expedition expedition)
            {
                foreach (var e in expedition.Events)
                    if (e.Kind == VoyageEventKind.Foot && e.Seat == 0) return e.Value;
                return 0;
            }
            for (int i = 0; i < Rules.Hz; i++)
            {
                var stride = Input(0, move: away);
                Step(stride);
                bare.Step(stride);
                Check(Here.Equals(bare.Here), "wraps changed speed or footing");
                if (Foot(game) == 0) continue;
                Check(2 * Foot(game) == Foot(bare.game), "the wraps did not halve footfall gain");
                return;
            }
            Check(false, "no footfall on a completed stride");
        }

        void VisitWorks(RoomCharts pair, Passages port, MarketRequest request)
        {
            stage = $"Take {request}";
            Step(Input(0, slot: Outfitter.TalkSlot));
            var saved = game.Checkpoint();
            var offer = game.Hint(0);
            var accept = Use(UseAction.Talk);
            ConfirmMarket(pair, saved, accept, offer, 0);
            Reload();
            Step(accept);
            Check(game[0].Commission == Commission.Accepted && game[1].Commission == Commission.None &&
                game.Hint(0, out var status).Action == UseAction.None && status == OfferStatus.Working &&
                game[0].Credit == 0, "early or shared commission");

            Step(Input(0, slot: Outfitter.FoodSlot));
            Route(Site.Port.Exit, map: port);
            Road(true);
            foot = Passages.District(Site, .5f, Mechanics.SailorRadius + .35f);
            Cross(DoorId.Entrance, Works.Entrance, true);
            RaiseLock();
            stage = $"Do {request}";
            if (request == MarketRequest.Salvage)
            {
                MoveBarrel();
                using var reset = Fork();
                reset.Route(Works.Barrel - (Works.Plate - Works.Barrel).Unit * 1.3f);
                reset.Check(reset.game.CanResetWeight(0), "weight recovery out of reach");
                reset.Step(reset.Input(0, verb: Verb.ResetWeight));
                reset.Check(!reset.game[BodyId.Barrel].On(Support.Plate), "weight recovery failed");
                reset.NoReport(port, "removed barrel");
            }
            if (request == MarketRequest.Seed)
            {
                var sluice = Works.Sluice;
                Point side = (Works.Plate - sluice.Center).Dot(sluice.Outward.Right) > 0
                    ? sluice.Outward.Right : -sluice.Outward.Right;
                Route(Works.Fruit - side * 1.45f);
                Face(Works.Fruit, -.65f);
                Use(UseAction.TakeFruit);
                using var lost = Fork();
                lost.Step(lost.Input(0, verb: Verb.Drop));
                lost.Check(lost.game.Fruit.HasValue, "apple still carried");
                lost.NoReport(port, "dropped sample");
            }
            if (request == MarketRequest.Protection)
            {
                Step(Input(0, slot: Outfitter.SpearSlot));
                Route(Works.Den + (Works.Pen - Works.Den).Unit * 1.45f);
                Face(Works.Den, -.21f);
                Until(() => game.Hint(0).Action == UseAction.Strike, 3 * Rules.Hz, "no clear thrust");
                Use(UseAction.Strike);
                Check(game.HunterStun > 0 && game.HunterHealth == 1, "lost stun");
                Reload();
                using var stunned = Fork();
                stunned.NoReport(port, "temporary stun");
                Until(() => game.Hint(0).Action == UseAction.Strike, 2 * Rules.Hz, "second strike");
                Use(UseAction.Strike);
                Check(!game[BodyId.Hunter].Active && game.HunterHealth == 0, "cat still hunting");
            }

            BackToCounter(port);
            Reload();
            saved = game.Checkpoint();
            offer = game.Hint(0);
            var deliver = Use(UseAction.Report);
            ConfirmMarket(pair, saved, deliver, offer, 0);
            Reload();
            Step(deliver);
            Step(Input(0, verb: Verb.Use));
            Check(game[0].Commission == Commission.Reported && game[0].Credit == Outfitter.JobCredit &&
                game[1].Credit == 0 && !game.Latched && !game.Found && !game.Won && game.PaidMask == 0 &&
                game.Hold.Count == 0, "duplicate local payment, lost proof or award without banking");
            if (request == MarketRequest.Seed)
            {
                Check(game[0].Items != 0, "report consumed the puzzle apple");
                BuyAtPort(pair, Outfitter.FoodSlot);
                Route(Site.Port.Exit, map: port);
                Face(Site.Road[Site.Road.Count - 1]);
                Step(Input(0, slot: Outfitter.FoodSlot, verb: Verb.Drop));
                Check(game.Fruit.HasValue, "could not set down the sample");
                Reload();
                Use(UseAction.TakeFruit);
                Check(game[0].Items != 0 && game[0].Credit == Outfitter.JobCredit, "sample lost or sold twice");
            }
            Console.WriteLine($"Walked {request} on {Site.Seed} in {game.Tick} ticks, {report.Reloads} reloads, " +
                $"fee {game[0].Credit}, hold {game.Hold.Count}");
            if (request == MarketRequest.Seed) BankAfterReport(port);
            else BuyAtPort(pair, Outfitter.WrapsSlot);
        }

        // Keep the apple and the report fee. After a voluntary rest, take
        // the open shortcut back in and work the sluice with the barrel.
        void BankAfterReport(Passages port)
        {
            stage = "Return after report";
            ulong seed = Site.Seed;
            Leave(1);
            Route(Harbor.Landing, map: port);
            Step(Input(0, verb: Verb.Sleep));
            Check(game.Clock == 0 && game[0].Items != 0 && game[0].Credit == Outfitter.JobCredit,
                  "lost the sample or spent credit on food");
            Reload();
            for (int i = 1; i < Site.Road.Count - 1; i++) Go(Site.Road[i]);
            Go(Works.Entrance.Along(-3));
            Cross(DoorId.Entrance, Works.Entrance, true);
            Cross(DoorId.Shortcut, Works.Shortcut, true);
            loaded = Passages.District(Site, .5f, 1.35f);
            report.Cooperative = true; // use the weight, leave the absent sailor on the launch
            Retrieve();
            CarryOut(true);
            SailHome();
            Check(game[0].Provisions < Village.ProvisionSeconds && game[0].Credit == Outfitter.JobCredit &&
                  game[1].Credit == 0 && game.Hold.Count == 0, "food never used or early voyage credit");
            Secure();
            byte earned = Outfitter.Earn(Outfitter.JobCredit, Outfitter.BankCredit);
            Check(game[0].Commission == Commission.Reported && game[0].Credit == earned &&
                  game[1].Credit == Outfitter.BankCredit, "report replaced or multiplied the bank");
            var sail = Input(0, verb: Verb.New);
            Step(sail);
            Reload();
            Step(sail);
            Check(Site.Seed == Rules.Successor(seed) && game.Run == 1 && game.Hold.Count == 1 &&
                  game.Hold[0] == seed && game[0].Credit == earned && game[1].Credit == Outfitter.BankCredit &&
                  game[0].Commission == Commission.None && game[0].Items == 0 && game[0].Provisions == 0,
                  "transfer lost earnings or carried the spent order to another port");
            Console.WriteLine($"  Banked after report on {seed}, transferred to {Site.Seed}, " +
                              $"credit {game[0].Credit}/{game[1].Credit}, hold {game.Hold.Count}");
        }

        void NoReport(Passages port, string reason)
        {
            Reload();
            BackToCounter(port);
            Check(game.Hint(0, out var status).Action == UseAction.None && status == OfferStatus.Working,
                  $"offered a report after {reason}");
            Step(Input(0, verb: Verb.Use));
            Check(game.Caught && game[0].Commission == Commission.Accepted && game[0].Credit == 0,
                  $"earned a fee after {reason}");
        }

        void BackToCounter(Passages port)
        {
            stage = "Report before banking";
            Cross(DoorId.Shortcut, Works.Shortcut, false);
            Cross(DoorId.Entrance, Works.Entrance, false);
            // Walk the same road to the landing as a loaded return.
            // The standard Road(false) also requires a live treasure grip.
            for (int i = Site.Road.Count - 2; i >= 0; i--) Go(Site.Road[i]);
            Route(Site.Port.Counter, map: port);
            Face(Site.Port.Seller, -.18f);
            Step(Input(0, slot: Outfitter.TalkSlot));
        }

        void ConfirmMarket(RoomCharts pair, byte[] saved, Command use, Interaction offer, int price)
        {
            using var room = new VoyageGame(pair, digest, saved, _ => new SurveyContacts(), shared: true);
            var offers = new PlayOffer[Rules.Crew][];
            PlaySnapshot Publish()
            {
                var frame = new RoomFrame(room.Tick, room.Player(0).Ack, room.Run, room.Snapshot());
                var view = SnapshotCodec.Read(frame, pair, offers);
                view.Seat = 0;
                view.Offers = offers[0];
                return view;
            }
            var before = Publish();
            var lines = new PromptLines();
            lines.Update(before, use.Slot, 0, true);
            string quote = lines.Action;
            string speaker = offer.Target < 0 ? "Job box" : Market.For(Site).Role(offer.Target).ToString();
            if (price == 0) Check(lines.Detail.StartsWith(speaker), "wrong occupation or borrowed voice");
            Check(quote.StartsWith("E ") && before.Offers[0].Price == price &&
                  (price == 0 ? quote.Contains("+2 credit") && before.Offers[0].Target == offer.Target :
                   quote.Contains($"for {price}") && quote.Contains(before.Offers[0].Item)), "offer terms");
            room.Step(new[] { use });
            var after = Publish();
            lines.Update(after, use.Slot, .1, true);
            string response = lines.Action + " " + lines.Detail;
            var cue = price > 0 ? ContactKind.Trade : offer.Target >= 0 ? ContactKind.Voice : ContactKind.Impact;
            var point = TradeStand.Fit(Site);
            if (point.Exchange && cue != ContactKind.Voice)
            {
                Check(after.Contacts.Any(c => c.Kind == cue && c.Tick == after.Tick &&
                      c.At.Equals(point.Slot) && MathF.Abs(c.Y - point.SlotY(Site)) < .001f),
                      "trade or job confirmed away from the boat exchange");
                if (price == 0)
                {
                    using var blind = new JourneyDriver(chart, digest, _ => new ShutteredCounter(), null, saved);
                    var prior = blind.game[0];
                    blind.Step(use);
                    Check(blind.game[0].Commission == prior.Commission && blind.game[0].Credit == prior.Credit &&
                          blind.game.Stock == game.Stock && blind.Cargo.Equals(Cargo), "job through a closed slot");
                }
            }
            int credit = before.Crew[0].Credit - after.Crew[0].Credit;
            int coins = before.Crew[0].Purse - after.Crew[0].Purse;
            Check(after.Contacts.Count(c => c.Kind == cue && c.Tick == after.Tick &&
                  c.Source == (offer.Target >= 0 ? offer.Target : 0)) == 1 &&
                  room.Checkpoint().SequenceEqual(game.Checkpoint()) &&
                  (price > 0 ? response.Contains(before.Offers[0].Item) &&
                      (coins == 0 || response.Contains($"{coins} coin")) &&
                      (credit == 0 || response.Contains($"{credit} credit")) :
                   offer.Action == UseAction.Report ? response.Contains("Job reported  /  +2") :
                   response.Contains("lock") && !response.Contains("+2")), "unconfirmed sale or job");
            if (cue == ContactKind.Voice)
            {
                var actor = after.Actors[offer.Target];
                var voice = new VoiceObservation();
                double now = after.Tick / (double)Rules.Hz + .1;
                float mouth = voice.Observe(after, actor, now, after.Contacts);
                Check(mouth > 0 && mouth == voice.Observe(after, actor, now, Array.Empty<PlayContact>()),
                      "the speaker's reply never reached the animation");
            }
            if (offer.Action == UseAction.BuySpear)
            {
                var hand = new SpearObservation();
                Check(Prompts.Aside(after, after.Offers[0]).Contains("cat") &&
                      Prompts.Pocket(after.Crew[0], false, Market.For(Site).Request).Contains("cat"),
                      "the spear directions could refer to a villager");
                Check(!hand.Observe(before, before, 0, 1, before.Contacts).Drawn &&
                      hand.Observe(before, after, 0, 1, after.Contacts).Drawn,
                      "the spear appeared before payment or stayed hidden after it");
            }
            lines.Reset();
            lines.Update(after, use.Slot, .2, true);
            Check(!lines.Action.Contains("+") && !lines.Detail.Contains("Bought") && !lines.Detail.Contains("Hired"),
                  "reconstructed receipt on rejoin");
            if (price > 0)
            {
                var contact = after.Contacts.Single(c => c.Kind == ContactKind.Trade && c.Source == 0 &&
                                                         c.Tick == after.Tick);
                void NoReceipt(params PlayContact[] observed)
                {
                    lines.Reset();
                    lines.Update(before, use.Slot, .3, true);
                    after.Contacts = observed;
                    lines.Update(after, use.Slot, .4, true);
                    Check(!lines.Detail.Contains("Bought") && !lines.Detail.Contains("Hired"),
                          "inferred payment from purse or another trade");
                }
                NoReceipt();
                NoReceipt(new PlayContact(after.Tick, contact.Sequence, cue, 1, contact.At, contact.Y, contact.Loudness));
                NoReceipt(new PlayContact(before.Tick, contact.Sequence, cue, 0, contact.At, contact.Y, contact.Loudness));
            }
            Console.WriteLine($"  {(price == 0 ? speaker + "  " : "")}{quote}  ->  {response}");
        }
    }
}
