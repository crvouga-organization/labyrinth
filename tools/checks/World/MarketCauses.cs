using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // A second view of precisely the same island. Change one market
        // input without running the settlement search or touching its cache.
        sealed class MarketHistory : ISettlement, ILayeredIsland
        {
            readonly SurveyedIsland source;
            public ulong Seed => source.Seed;
            public Geography Frame => source.Frame;
            public Port Port => source.Port;
            public Works Works => source.Works;
            public Farm Farm => source.Farm;
            public Climate Climate => source.Climate;
            public IReadOnlyList<Plot> Plots => source.Plots;
            public IReadOnlyList<Block> Walls => source.Walls;
            public IReadOnlyList<Stem> Trees => source.Trees;
            public IReadOnlyList<Point> Road => source.Road;
            public Surface Sample(Point at) => source.Sample(at);
            ISettlement PortTown => (ISettlement)source;
            public MillDrive Drive => PortTown.Drive;
            public IReadOnlyList<Residence> Homes => PortTown.Homes;
            public int Attendant => PortTown.Attendant;
            public IReadOnlyList<Point> ToCounter => PortTown.ToCounter;
            public Point FarmTrailhead => PortTown.FarmTrailhead;
            public IReadOnlyList<Point> Grazing => PortTown.Grazing;
            public IslandAtlas Atlas { get; }

            internal MarketHistory(SurveyedIsland island, TownCell[] cells = null,
                                   SiteRecord[] sites = null, AnimalMap wildlife = null)
            {
                source = island;
                if (cells == null && sites == null && wildlife == null) return;
                var a = source.Atlas;
                var town = cells == null && sites == null ? a.Town :
                    new LayerMap<TownCell>(cells ?? a.Town.Cells.ToArray(), sites ?? a.Town.Sites.ToArray());
                Atlas = new IslandAtlas(a.Land, a.Plants, a.Animals, a.Ancients, a.Ruins, a.Regrowth,
                                        wildlife ?? a.Wildlife, town);
            }
        }

        static void CheckIronTrade(SurveyedIsland island, SiteRecord[] people)
        {
            var town = (ISettlement)island;
            var index = Market.For(town);
            int smith = -1, miller = -1;
            for (int i = 0; i < town.Homes.Count; i++)
            {
                if (town.Homes[i].Work == Trade.Mill) miller = i;
                if (!ServiceBay.TryGet(town, i, out var bay) || bay.Seller != Person.Smith) continue;
                Require(smith == -1, $"Same smith in two houses on {island.Seed}");
                smith = i;
            }
            if (miller < 0 || !Interior.TryGet(town, miller, out var mill) ||
                mill.Service.Grindstone.Length == 0) return;

            Require(smith >= 0 && mill.Service.Forge.Length == 0 &&
                    mill.Service.StoneBearer.Height > mill.Service.Grindstone.Height &&
                    ServiceBay.SpindleHeight - ServiceBay.WheelRadius < mill.Service.Grindstone.Height,
                    $"Missing repair shop, dry stone or fire by the hopper on {island.Seed}");
            if (index.ForgePlot < 0)
            {
                Require(smith == miller, "Local fuel unavailable but the grinding bench has no smith");
                return;
            }
            Require(index.Role(smith) == MarketRole.Forester && index.LocalShafts &&
                    town.Homes[smith].Plot == index.ForgePlot && smith != miller, "A forge without a timber lease");
            var geography = island.Atlas.Town;
            int timber = geography.Sites[people[smith].Parent - 1].Source;
            // Remove just the usable wood from this workshop. Keep the
            // forester, all the houses, the mill and the original roads.
            var cells = geography.Cells.ToArray();
            Require(cells[timber].Timber > 0, "The fire consumes an exhausted camp");
            cells[timber].Timber = 0;
            var bare = new MarketHistory(island, cells);
            var next = Market.For(bare);
            Require(Interior.TryGet(town, smith, out var hot) && hot.Service.Forge.Length > 0 &&
                    hot.Service.Screen.Length > 0 && Interior.TryGet(bare, smith, out var quiet) &&
                    quiet.Service.Forge.Length == 0 && hot.Bench.Equals(quiet.Bench) &&
                    hot.Turn.Equals(quiet.Turn) && hot.Bed.Equals(quiet.Bed) &&
                    Interior.TryGet(bare, miller, out var cold) &&
                    mill.Service.Grindstone.Equals(cold.Service.Grindstone) && mill.Bed.Equals(cold.Bed) &&
                    (next.ForgePlot >= 0 || cold.Service.Fitted && cold.Service.Seller == Person.Smith) &&
                    next.Role(smith) == index.Role(smith) && next.Pack == index.Pack &&
                    ReferenceEquals(island.Road, bare.Road) && bare.Drive.Center.Equals(town.Drive.Center),
                    $"One lost wood supply moved the wrong household or lost its smith on {island.Seed}");
            Console.WriteLine($"Ironwork {island.Seed}, plot {index.ForgePlot} from cell {timber}. " +
                $"Without wood at that camp use plot {(next.ForgePlot < 0 ? town.Homes[miller].Plot : next.ForgePlot)}.");
        }

        static void MarketInputs(SurveyedIsland island, SiteRecord[] people)
        {
            var atlas = island.Atlas;
            var town = atlas.Town;
            var market = Market.For(island);
            byte Spear(IIsland chart) => Market.Price(chart, Outfitter.SpearSlot);
            byte Wraps(IIsland chart) => Market.Price(chart, Outfitter.WrapsSlot);
            var old = new MarketHistory(island);
            Require(!Market.For(old).HasLedger && Market.For(old).Role(0) == MarketRole.None &&
                    Spear(old) == Outfitter.Price(Outfitter.SpearSlot, island.Port.Price) &&
                    Wraps(old) == Outfitter.Price(Outfitter.WrapsSlot, island.Port.Price),
                    "An issued voyage acquired new market terms");

            var sites = town.Sites.ToArray();
            ref var order = ref sites[Array.FindIndex(sites, x => x.Kind == Feature.Quest)];
            order.Why = order.Why == Cause.Access ? Cause.Salvage : Cause.Access;
            var gate = new MarketHistory(island, sites: sites);
            Require((Market.For(gate).Request == MarketRequest.Access) == (order.Why == Cause.Access) &&
                    Market.For(gate).Request != market.Request && Market.For(gate).Pack == market.Pack &&
                    gate.Port.Stock == island.Port.Stock && ReferenceEquals(gate.Atlas.Land, atlas.Land),
                    "Entrance damage and the request no longer agree");

            if (market.Pack == MarketPack.Flatbread || market.Pack == MarketPack.DriedFish)
            {
                var cells = town.Cells.ToArray();
                foreach (var resident in people)
                {
                    var work = town.Sites[resident.Parent - 1];
                    if (market.Pack == MarketPack.Flatbread && work.Subtype == (byte)Livelihood.Farmer)
                        cells[work.Source].Cultivation = 0;
                    if (market.Pack == MarketPack.DriedFish && work.Subtype == (byte)Livelihood.Fisher)
                        cells[work.Source].Fish = 0;
                }
                var shortfall = new MarketHistory(island, cells);
                Require(Market.For(shortfall).Pack != market.Pack && Wraps(shortfall) == Wraps(island) &&
                        shortfall.Port.Stock == island.Port.Stock, "exhausted staple still packed");
            }

            if (market.Request == MarketRequest.Seed)
            {
                var cells = town.Cells.ToArray();
                foreach (var resident in people)
                {
                    var work = town.Sites[resident.Parent - 1];
                    if (work.Subtype == (byte)Livelihood.Gardener) cells[work.Source].Cultivation = 170;
                }
                var thriving = new MarketHistory(island, cells);
                Require(Market.For(thriving).Request == MarketRequest.Salvage &&
                        Spear(thriving) == Spear(island) && Wraps(thriving) == Wraps(island),
                        "A full kitchen garden still asks for seed or changes equipment");
            }

            foreach (var role in new[] { Livelihood.Forester, Livelihood.Hunter })
            {
                bool shafts = role == Livelihood.Forester;
                if (!(shafts ? market.LocalShafts : market.LocalHides)) continue;
                var cells = town.Cells.ToArray();
                foreach (var resident in people)
                {
                    var work = town.Sites[resident.Parent - 1];
                    if (work.Subtype != (byte)role) continue;
                    if (shafts) cells[work.Source].Timber = 0;
                    else cells[work.Source].Game = 0;
                }
                var lost = new MarketHistory(island, cells);
                bool covered = market.Request == MarketRequest.Protection;
                Require((shafts
                    ? !Market.For(lost).LocalShafts && Spear(lost) == Spear(island) + (covered ? 0 : 1) &&
                      Wraps(lost) == Wraps(island)
                    : !Market.For(lost).LocalHides && Wraps(lost) == Wraps(old) && Spear(lost) == Spear(island)) &&
                    Market.For(lost).Pack == market.Pack && Market.For(lost).Request == market.Request,
                    "Imported replacement has no basis or changed the staple");
            }

            if (market.Request == MarketRequest.Protection)
            {
                var wild = atlas.Wildlife;
                var empty = wild.Map.Cells.ToArray();
                foreach (var site in sites)
                    if (site.Kind == Feature.Road) empty[site.Cell].Predators = 0;
                var quiet = new MarketHistory(island, wildlife: new AnimalMap(
                    new LayerMap<AnimalCell>(empty, wild.Map.Sites.ToArray()), wild.Homes.ToArray()));
                Require(Market.For(quiet).Request != MarketRequest.Protection &&
                        Spear(quiet) == Spear(island) + (market.LocalShafts ? 0 : 1) &&
                        Wraps(quiet) == Wraps(island) && Market.For(quiet).Pack == market.Pack,
                        "Protection fee survived a quiet road or changed the food supply");
            }
        }
    }
}
