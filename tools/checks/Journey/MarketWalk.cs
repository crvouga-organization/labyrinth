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

        // Occlude the sightline to the seller's counter on a checkpoint
        // fork. Keep the buyer, stock, facing and all ground contacts.
        sealed class ShutteredCounter : IVoyageContacts
        {
            readonly SurveyContacts ground = new SurveyContacts();
            Point counter;
            public void Bind(IIsland island, MotionFrame frame)
            {
                counter = island.Port.Counter;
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
            if (request != MarketRequest.Access)
            {
                using var early = Fork();
                early.BackToCounter(port);
                early.Step(early.Input(0, verb: Verb.Use));
                early.Check(early.game[0].Commission == Commission.Accepted && early.game[0].Credit == 0,
                            "the weight lock alone earned this fee");
            }

            stage = $"Do {request}";
            if (request == MarketRequest.Salvage) MoveBarrel();
            if (request == MarketRequest.Seed)
            {
                var sluice = Works.Sluice;
                Point side = (Works.Plate - sluice.Center).Dot(sluice.Outward.Right) > 0
                    ? sluice.Outward.Right : -sluice.Outward.Right;
                Route(Works.Fruit - side * 1.45f);
                Face(Works.Fruit, -.65f);
                Use(UseAction.TakeFruit);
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
                Route(Site.Port.Exit, map: port);
                Face(Site.Road[Site.Road.Count - 1]);
                Step(Input(0, slot: Outfitter.FoodSlot, verb: Verb.Drop));
                Check(game.Fruit.HasValue, "could not set down the sample");
                Reload();
            }
            Console.WriteLine($"Walked {request} on {Site.Seed} in {game.Tick} ticks, {report.Reloads} reloads, " +
                $"fee {game[0].Credit}, hold {game.Hold.Count}");
            if (request != MarketRequest.Seed) BuyAtPort(pair, Outfitter.WrapsSlot);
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
            Check(quote.StartsWith("E ") && before.Offers[0].Price == price &&
                  (price == 0 ? quote.Contains("+2 credit") && before.Offers[0].Target == offer.Target :
                   quote.Contains($"for {price}") && quote.Contains(before.Offers[0].Item)), "offer terms");
            room.Step(new[] { use });
            var after = Publish();
            lines.Update(after, use.Slot, .1, true);
            string response = lines.Action + " " + lines.Detail;
            var cue = price > 0 ? ContactKind.Trade : offer.Target >= 0 ? ContactKind.Voice : ContactKind.Impact;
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
            lines.Reset();
            lines.Update(after, use.Slot, .2, true);
            Check(!lines.Action.Contains("+") && !lines.Detail.Contains("Bought") && !lines.Detail.Contains("Hired"),
                  "reconstructed receipt on rejoin");
            Console.WriteLine($"  {quote}  ->  {response}");
        }
    }
}
