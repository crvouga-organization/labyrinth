using System;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void LifeTick(IIsland map, Village v, Sailor[] crew, Command[] intents = null)
        {
            ulong t = v.Tick + 1;
            v.Step(t, Crew.NextClock(v.Clock, t, map.Climate.DaylightHours), crew, intents);
        }

        static void MarketCall(FieldIsland map)
        {
            Point at = map.Port.Market + new Point(0, 1.4f);
            var crew = new[] { LifeWitness(map, at, MathF.PI) };
            var observed = new Village(map);
            int id = -1;
            while (id == -1 && observed.Tick < 120 * Rules.Hz)
            {
                LifeTick(map, observed, crew);
                foreach (var e in observed.Events)
                {
                    if (e.Cue != LifeCue.Work || e.Amount == 0 || e.Position.Distance(at) >= 2.2f) continue;
                    Resident worker = observed.Residents[e.Id];
                    if (worker.Job == Job.Tend && worker.Errand == Errand.Market) id = worker.Id;
                }
            }
            Require(id >= 0, "no unprompted loaded arrival during the market watch");
            var quiet = Reload(map, observed);
            var loud = Reload(map, observed);
            Resident initial = observed.Residents[id];
            var call = new[] { new Command(1, default, MathF.PI, action: Verb.Call) };
            var silence = new[] { new Command(1, default, MathF.PI) };
            LifeTick(map, quiet, crew, silence);
            LifeTick(map, loud, crew, call);
            Require(quiet.Residents[id].Job == Job.Tend && loud.Residents[id].Job == Job.Startled,
                    "worker did not hear a nearby call");
            float retreat = 0;
            int resume = 0, depart = 0, later = 0, delivered = 0, delayed = 0;
            Village witness = null;
            for (int n = 1; n <= 15 * Rules.Hz && (later == 0 || depart == 0); n++)
            {
                Resident a = quiet.Residents[id], b = loud.Residents[id];
                if (resume == 0)
                {
                    Require(b.Load == initial.Load && b.LoadKg == initial.LoadKg, "load lost or unloaded during startle");
                    retreat = MathF.Max(retreat, b.Position.Distance(at) - initial.Position.Distance(at));
                    if (b.Job == Job.Tend)
                    {
                        // A caller's footprint keeps a worker off by shoulder and body
                        // alike, so the stall it settles at is wider than a shoulder.
                        Require(b.Position.Distance(initial.Position) < 0.25f, "remote return to interrupted delivery");
                        resume = n;
                    }
                }
                foreach (var e in quiet.Events)
                    if (e.Id == id && e.Cue == LifeCue.Deliver) delivered = n;
                foreach (var e in loud.Events)
                    if (e.Id == id && e.Cue == LifeCue.Deliver) delayed = n;
                if (delivered > 0 && depart == 0 && a.Job == Job.Walk && a.Position.Distance(initial.Position) > 0.20f)
                    depart = n;
                if (delayed > 0 && later == 0 && b.Job == Job.Walk && b.Position.Distance(initial.Position) > 0.20f)
                    later = n;
                if (n == 15) witness = Reload(map, loud);
                LifeTick(map, quiet, crew);
                LifeTick(map, loud, crew);
                if (witness != null)
                {
                    LifeTick(map, witness, crew);
                    SameLifeEvents(loud, witness);
                }
            }
            Console.WriteLine($"market {observed.Tick} worker {id}, {initial.LoadKg} kg {initial.Load}, " +
                $"retreat {retreat:F3} m, resumed +{resume}, delivered +{delivered}/+{delayed}, left +{depart}/+{later}");
            Require(retreat > 0.25f && resume > 0 && delivered > 0 && delayed > delivered && depart > 0 &&
                    later > depart + Rules.Hz / 2 && loud.Residents[id].Deliveries == initial.Deliveries + 1 &&
                    quiet.Residents[id].Deliveries == initial.Deliveries + 1, "no delayed physical delivery");
            Require(witness != null && witness.Save().AsSpan().SequenceEqual(loud.Save()), "interrupted delivery replay");
        }

        static void RackCall(FieldIsland site)
        {
            var village = new Village(site);
            var crew = new[] { LifeWitness(site, site.Farm.Shelter + site.Farm.Outward.Right * 2.6f) };
            int tending = 0;
            while (tending < Rules.Hz && village.Tick < 240 * Rules.Hz)
            {
                LifeTick(site, village, crew);
                var r = village.Residents[village.Farmer];
                if (r.Job == Job.Tend && r.Errand == Errand.Fold && r.Load == Goods.Hay &&
                    r.Position.Distance(site.Farm.Shelter) < 0.4f) tending++;
                else tending = 0;
            }
            Require(tending == Rules.Hz && village.FodderGrams == 0, "no mid-lift checkpoint");
            var loud = Reload(site, village);
            var call = new[] { new Command(1, default, 0, action: Verb.Call) };
            int clear = 0, delayed = 0, contact = 0;
            for (int i = 1; i <= 9 * Rules.Hz && delayed == 0; i++)
            {
                LifeTick(site, village, crew);
                LifeTick(site, loud, crew, i == 1 ? call : null);
                Resident r = loud.Residents[loud.Farmer];
                if (village.FodderGrams > 0 && clear == 0) clear = i;
                if (r.Job == Job.Tend && r.Errand == Errand.Fold) contact++;
                else contact = 0;
                if (loud.FodderGrams > 0) delayed = i;
                else Require(r.Load == Goods.Hay && r.LoadKg == 1, "interrupted bale left the carrier");
            }
            Require(clear == Rules.Hz && delayed > clear && contact == 2 * Rules.Hz &&
                    loud.FodderGrams == 1000 && loud.Residents[loud.Farmer].LoadKg == 0, "partial or duplicate rack deposit");
            Console.WriteLine($"rack call after 30 contact ticks, ordinary +{clear}, interrupted +{delayed}, " +
                              $"{contact} consecutive contact ticks before release");
        }

        static void LifeTrade(JsonElement fixture)
        {
            foreach (Supplier supplier in Enum.GetValues(typeof(Supplier)))
            {
                var site = new FieldIsland(fixture, supplier, supplier == Supplier.TradingBoat);
                var v = new Village(site);
                Point p = site.Port.Counter;
                float yaw = (site.Port.Seller - p).Yaw;
                Sailor buyer = LifeWitness(site, p, yaw);
                if (supplier == Supplier.TradingBoat) buyer.Y = Harbor.Deck;
                Sailor other = buyer;
                Require(v.Offer(buyer) == SupplyOffer.Buy, "no offer at the counter");
                var invalid = buyer;
                invalid.Yaw += MathF.PI;
                Require(!v.CanBuy(invalid) && v.Offer(invalid) == SupplyOffer.None, "wrong-facing purchase");
                invalid = buyer; invalid.Position -= new Point(2, 0);
                Require(!v.CanBuy(invalid), "remote purchase");
                invalid = buyer; invalid.Life = Condition.Down;
                Require(!v.CanBuy(invalid), "downed purchase");
                invalid = buyer; invalid.Y += 2;
                Require(!v.CanBuy(invalid), "wrong-height purchase");
                invalid = buyer; invalid.Purse = 0;
                Require(v.Offer(invalid) == SupplyOffer.TooDear && !v.TryBuy(1, ref invalid) &&
                        v.Stock == site.Port.Stock, "unpaid provision");
                Require(v.TryBuy(1, ref buyer) && buyer.Provisions == 120 && buyer.Purse == 5 - v.Price &&
                        other.Purse == 5 && other.Provisions == 0 && !v.TryBuy(1, ref buyer), "purchase accounting");
                v = Reload(site, v);
                Require(v.Stock == site.Port.Stock - 1 && !v.CanBuy(buyer) && v.Offer(buyer) == SupplyOffer.Packed,
                        "purchase reset on load");
                for (int i = 0; i < site.Port.Stock - 1; i++)
                {
                    var fresh = other;
                    Require(v.TryBuy(i, ref fresh), "lost remaining parcel");
                }
                Require(v.Offer(other) == SupplyOffer.SoldOut && v.Offer(buyer) == SupplyOffer.SoldOut &&
                        !v.TryBuy(0, ref other) && other.Purse == 5 && v.Stock == 0, "oversold stock");
                other.Position += new Point(0, 1.5f);
                Require(v.Offer(other) == SupplyOffer.None, "remote stock report");
                if (site.Port.Abandoned)
                {
                    var crew = new[] { buyer };
                    do LifeTick(site, v, crew); while (v.Clock != 0 && v.Tick < Rules.Day * 3);
                    Require(v.Clock == 0 && v.Residents.Length == 0 && v.Sheep.Length == 0 &&
                            v.Attendant == -1 && v.Farmer == -1 && v.Crop == 0, "repopulated abandoned port");
                }
            }
            Console.WriteLine("shop, travelling merchant and trading boat verified with reload and deserted day");
        }
    }
}
