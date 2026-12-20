using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void LocalSupply(SurveyedIsland island)
        {
            var p = island.Port;
            var village = new Village(island);
            var stand = TradeStand.Fit(island);
            // A boat can sell from the pier several metres above the bed.
            float support = new Ground(island, village.Farmer >= 0).Height(p.Counter);
            Sailor Buyer() => new Sailor
            {
                Occupied = true, Online = true, Purse = p.Price,
                Position = p.Counter, Y = support, Yaw = (p.Seller - p.Counter).Yaw
            };
            var buyer = Buyer();
            buyer.Purse--;
            Require(village.Offer(buyer) == SupplyOffer.TooDear && !village.TryBuy(0, ref buyer) &&
                    buyer.Purse == p.Price - 1 && village.Stock == p.Stock, "unfunded pack");
            buyer = Buyer();
            buyer.Yaw += MathF.PI;
            Require(!village.TryBuy(0, ref buyer) && buyer.Purse == p.Price, "unseen pack");
            buyer = Buyer();
            Require(village.TryBuy(0, ref buyer) && buyer.Purse == 0 && buyer.Provisions == Village.ProvisionSeconds &&
                    !village.TryBuy(0, ref buyer) && village.Stock == p.Stock - 1 &&
                    village.Events.Length == 1 && village.Events[0].Cue == LifeCue.Sale &&
                    village.Events[0].Amount == p.Price && village.Events[0].Position.Equals(stand.Exchange ? stand.Slot : p.Seller) &&
                    (!stand.Exchange || village.Events[0].Y == stand.SlotY(island)),
                    "purchase terms, repacking or point of sale");

            // Supply a fresh, eligible buyer at the same address each time.
            // Two want the final pack. The second must retain every coin.
            var shortfall = village.Save();
            while (village.Stock > 1)
            {
                buyer = Buyer();
                Require(village.TryBuy(0, ref buyer), "early rationing");
            }
            var last = Buyer();
            var rival = Buyer();
            Require(village.CanBuy(last) && village.CanBuy(rival) && village.TryBuy(0, ref last) &&
                    !village.TryBuy(1, ref rival) && rival.Purse == p.Price && rival.Provisions == 0 &&
                    village.Offer(rival) == SupplyOffer.SoldOut && Village.Restore(island, village.Save()).Stock == 0,
                    "oversold or resurrected last pack");

            var pack = Market.For(island).Pack;
            Goods goods = pack == MarketPack.Flatbread ? Goods.Meal :
                          pack == MarketPack.DriedFish ? Goods.Fish : Goods.None;
            village = Village.Restore(island, shortfall);
            int missed = -1;
            for (int i = 0; i < (p.Abandoned ? 30 : 300) * Rules.Hz; i++)
            {
                int stock = village.Stock;
                int kg = goods == Goods.None ? 0 : village.Inventory(Errand.Market, goods);
                ulong market = 0;
                foreach (var worker in village.Residents)
                    if (worker.Errand == Errand.Market) market |= 1UL << worker.Id;
                village.Step(village.Tick + 1, i + 1, default);
                int delivered = 0;
                foreach (var e in village.Events)
                {
                    if (e.Source != Source.Resident || e.Goods != goods || (market & (1UL << e.Id)) == 0) continue;
                    if (e.Cue == LifeCue.Collect) kg -= e.Amount;
                    if (e.Cue == LifeCue.Deliver)
                    {
                        kg += e.Amount;
                        delivered += e.Amount;
                        if (stock < p.Stock && kg > 1) { kg--; stock++; }
                    }
                    if (e.Cue == LifeCue.Work && e.Amount > 0 && missed < 0)
                    {
                        // Same parcel, but dusk falls before unloading. A
                        // missed appointment cannot put a pack on the shelf.
                        var late = Village.Restore(island, village.Save());
                        late.Step(late.Tick + 1, Rules.Dusk, default);
                        foreach (var cue in late.Events)
                            if (cue.Id == e.Id && cue.Cue == LifeCue.Miss && cue.Goods == goods &&
                                cue.Amount == e.Amount) missed = cue.Id;
                        Require(missed == e.Id && late.Stock == village.Stock &&
                                late.Residents[e.Id].LoadKg == e.Amount &&
                                late.Residents[e.Id].Deliveries == village.Residents[e.Id].Deliveries,
                                "missed handoff counted as a delivery");
                    }
                }
                Require(village.Stock == stock && (goods == Goods.None || village.Inventory(Errand.Market, goods) == kg),
                        $"Shelf or food mass after deliveries at tick {village.Tick}");
                if (stock != p.Stock) continue;
                var saved = village.Save();
                Require(delivered > 0 && missed >= 0 && kg > 0 &&
                        Village.Restore(island, saved).Save().AsSpan().SequenceEqual(saved),
                        "fresh pack without a physical delivery or lost on reload");
                Console.WriteLine($"  {goods} delivered {delivered} kg at tick {village.Tick}, " +
                    $"one packed, {kg} kg for the kitchen, late witness {missed}");
                return;
            }
            Console.WriteLine($"  No {pack} replenishment by tick {village.Tick}, {village.Stock}/{p.Stock} remain");
        }
    }
}
