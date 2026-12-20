using System;
using System.Linq;
using System.Threading;
using Labyrinth.Tests.Journey;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckMarket(SurveyedIsland island)
        {
            var market = Market.For(island);
            var sites = island.Atlas.Town.Sites;
            var people = sites.Where(s => s.Kind == Feature.Resident).ToArray();
            Require(market.HasLedger && ReferenceEquals(Market.For(island), market) &&
                    market.Role(-1) == MarketRole.None && market.Role(people.Length) == MarketRole.None,
                    "Lost market or invented an occupied address");
            for (int id = 0; id < people.Length; id++)
            {
                var job = sites[people[id].Parent - 1];
                string role = ((Livelihood)job.Subtype).ToString();
                Require(market.Role(id).ToString() == role,
                        $"Wrong market role at {island.Seed}/{id}");
                string ask = MarketDialogue.Advice(market, new PlayOffer(OfferKind.Talk, id), default);
                string report = MarketDialogue.Advice(market, new PlayOffer(OfferKind.Report, id), default);
                Require(ask.StartsWith(role) && report.StartsWith(role) && ask != report,
                        $"Missing {role} dialogue at {island.Seed}/{id}");
            }

            MarketInputs(island, people);
            LocalSupply(island);
            byte spear = Market.Price(island, Outfitter.SpearSlot);
            byte wraps = Market.Price(island, Outfitter.WrapsSlot);
            var p = island.Port;
            Require(spear > wraps && spear <= 5 && wraps > 0 && wraps <= Outfitter.BankCredit &&
                    p.Price <= 5 && p.Stock >= Rules.Crew, "Unusable starting goods");
            Require(!p.Abandoned || people.Length == 0 && p.Supplier == Supplier.TradingBoat &&
                    market.Pack == MarketPack.ShipBiscuit && !market.LocalShafts && !market.LocalHides,
                    "An empty home supplied the trading boat");
            Console.WriteLine($"Market {island.Seed} {p.Supplier}, {p.Stock} {market.Pack} at {p.Price}, " +
                $"spear {spear}, wraps {wraps}, shafts {market.LocalShafts}, hides {market.LocalHides}, {market.Request}");
            var next = Chronology.Survey(Rules.Successor(island.Seed), null, CancellationToken.None);
            JourneyDriver.VisitMarket(new Chart(island, next));
        }
    }
}
