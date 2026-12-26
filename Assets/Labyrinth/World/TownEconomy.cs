using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // Sacks per representative season. Arrivals can spend the last season's
    // surplus. This season's catch cannot pay for the boats that made it.
    internal static class TownEconomy
    {
        // The representative strip supplies thirty-six harvest units
        // before the year's rain, labour and shaft capacity limit the yield.
        internal static float Grain(TownSurvey town) => town.Harvest * 36;

        readonly struct Camp
        {
            internal readonly int Source;
            internal readonly Point At;
            internal readonly float Yield;
            internal Camp(int source, Point at, float yield)
            {
                Source = source;
                At = at;
                Yield = yield;
            }
        }

        static Camp Find(TownSurvey town, bool wood)
        {
            var plan = town.Plan;
            Point pier = plan.Port.Landing;
            Camp camp = default;
            float best = 0;
            for (int x = -80; x <= 80; x += 4)
            for (int z = 12; z <= 112; z += 4)
            {
                int i = town.Cell(pier + new Point(x, z));
                if (i < 0 || town.Land[i].Depth > 0 || town.Land[i].Slope > 0.45f) continue;
                float yield = wood ? TownSurvey.Timber(town.Plants[i]) : TownSurvey.Game(town.Wildlife, i);
                if (yield <= 0 || town.Traffic(town.World(i)) > 0) continue;
                Point root = town.World(i);
                Point p = Snap(root + (plan.Port.Market - root).Unit * 5);
                if (p.Distance(plan.Port.Market) < 22 || p.Distance(plan.Port.Exit) < 7 ||
                    p.Distance(plan.Port.Wheel) < 7 || p.Distance(plan.Port.Beacon) < 6 ||
                    plan.Port.Bridge.Contains(p, 5) || Holding.Contains(plan.Farm, p, 4) ||
                    Holding.Contains(plan.Farm, root, 4) || plan.Region.Contains(SurveyGrid.At(i))) continue;
                bool clear = true;
                foreach (var plot in plan.Plots)
                    if (plot.Walls.Contains(p, 5) || plot.Walls.Contains(root, 4)) { clear = false; break; }
                var s = plan.Sample(p);
                if (!clear || !town.Free(p, 3) || s.Depth > 0 || s.Y < Harbor.Deck || s.Wear > 0) continue;
                float value = yield / (1 + 0.02f * p.Distance(plan.Port.Market) + town.Cost(p) * 0.14f);
                if (value <= best || wood && !town.ReserveGrove(i)) continue;
                best = value;
                camp = new Camp(i, p, yield);
            }
            return camp;
        }

        internal static void Grow(TownSurvey town, CancellationToken token)
        {
            Plan plan = town.Plan;
            Port port = plan.Port;
            var site = plan.Site;
            Camp grove = Find(town, true), range = Find(town, false);
            float exchange = Connection(site, town.Land[town.Cell(port.Landing)].Wind);
            float catchment = ShoalCapacity(town.Fishery);
            float stock = catchment;
            int occupied = plan.Plots.Count, stress = 0, lumber = 0;
            int foresters = 0, hunters = 0, sailors = 0;
            Census prior = default;
            for (int season = 0; season < Settlement.Generations; season++)
            {
                token.ThrowIfCancellationRequested();
                int leavers = 0, arrivals = season == 0 ? occupied : 0, repairs = 0;
                int start = season * TownSurvey.Period + 1;
                // First reuse a vacated address. If the last six trades cannot
                // subsist together, a further season of losses closes the port.
                if (season > 0 && occupied > 0)
                {
                    int excess = prior.Fish + prior.Grain + prior.Imports - 2 * occupied;
                    stress = excess < 0 ? stress + 1 : Math.Max(0, stress - 1);
                    leavers = stress >= 2 && occupied == 6 ? occupied :
                        Math.Min(occupied - 6, Math.Max(0, (1 - excess) / 2));
                    for (int j = occupied - leavers; j < occupied; j++) town.Vacate(j, start);
                    occupied -= leavers;
                    exchange = Rules.Clamp(exchange + (excess < 0 ? -0.12f : 0.025f * site.Shelter), 0, 1);
                    // Cargo or local wood. One load repairs an existing door,
                    // three loads frame a new home. No wood, no new address.
                    lumber += prior.Imports / 2;
                    int places = Math.Min(3, Math.Max(0, excess / 2));
                    int needed = 3 * places - 2 * Math.Min(places, plan.Plots.Count - occupied);
                    int capacity = Round(grove.Yield * (1 + 3 * foresters));
                    lumber += town.Hew(grove.Source, grove.At, Math.Min(needed - lumber, capacity), start);
                    for (int n = 0; n < places; n++)
                    {
                        int year = start + n;
                        if (occupied < plan.Plots.Count)
                        {
                            if (lumber < 1) break;
                            Plot house = plan.Plots[occupied];
                            town.Record(Feature.Workshop, house.Walls.Center, year, Cause.Salvage,
                                        town.Cell(house.Walls.Center), house.Walls.Half.Length,
                                        house.Walls.Top - plan.Sample(house.Walls.Center).Y,
                                        house.Door - house.Walls.Center);
                            var old = town.Jobs[occupied];
                            town.Jobs[occupied] = new Calling(old.Job, old.Station, old.Resource, year);
                            repairs++;
                            lumber--;
                        }
                        else
                        {
                            if (lumber < 3 || occupied == Settlement.MaxPlots) break;
                            Calling work;
                            if (sailors == 0 && prior.Imports > 0)
                            {
                                work = new Calling(Livelihood.Sailor, port.Landing,
                                                   town.Cell(port.Harbor.Ship), year);
                                sailors++;
                            }
                            else if (foresters == 0 && grove.Yield > 0 && lumber < 3 * (places + 1))
                            {
                                work = new Calling(Livelihood.Forester, grove.At, grove.Source, year);
                                foresters++;
                            }
                            else if (hunters == 0 && range.Yield > 0 && prior.Grain < occupied * 2)
                            {
                                work = new Calling(Livelihood.Hunter, range.At, range.Source, year);
                                hunters++;
                            }
                            else
                            {
                                int fishing = 0, farming = 0;
                                foreach (var job in town.Jobs)
                                {
                                    if (job.Job == Livelihood.Fisher) fishing++;
                                    if (job.Job == Livelihood.Farmer) farming++;
                                }
                                if (prior.Fish * farming > prior.Grain * fishing)
                                    work = new Calling(Livelihood.Fisher, port.Landing, town.Catch, year);
                                else work = new Calling(Livelihood.Farmer, plan.Farm.Gate, town.Cell(plan.Farm.Crop), year);
                            }
                            // Unused provisions do not entitle an arrival to
                            // build across a channel or evict an earlier industry.
                            if (!Settlement.TryBuild(town, work, token, out Plot house)) break;
                            var path = Travel.FoundingWalk(town, house.Door, work.Station, token);
                            town.Walk(path, year, 1.45f, 0.58f);
                            lumber -= 3;
                        }
                        occupied++;
                        arrivals++;
                    }
                }
                int boats = 0, hands = 0, kitchens = 0;
                foresters = hunters = sailors = 0;
                for (int i = 0; i < occupied; i++)
                {
                    switch (town.Jobs[i].Job)
                    {
                        case Livelihood.Forester: foresters++; break;
                        case Livelihood.Hunter: hunters++; break;
                        case Livelihood.Sailor: sailors++; break;
                        case Livelihood.Fisher: boats++; break;
                        case Livelihood.Gardener: kitchens++; break;
                        case Livelihood.Farmer: hands++; break;
                    }
                }
                int fish = Round(Catch(town.Fishery, stock, boats, site.Shelter));
                float yield = Grain(town) * MathF.Min(1.15f, plan.Land.Climate.RainMm / 150f);
                int grain = Round(MathF.Min(4 + site.Power * 1.5f, MathF.Min(hands * 5, yield)) +
                                  kitchens * MathF.Min(3, town.Crop(town.Garden) * 7));
                int imports = occupied == 0 ? 0 : Round(Cargo(exchange, site.Shelter, sailors,
                    hunters * range.Yield, foresters * grove.Yield));
                int shortage = Math.Max(0, 2 * occupied - fish - grain - imports);
                prior = new Census(plan.Plots.Count, occupied, arrivals, leavers, repairs,
                                   fish, grain, imports, shortage);
                plan.History.Add(prior);
                stock += 0.42f * (catchment - stock) - fish * 0.18f;
            }
            town.ShoalStock = Saturate(stock / catchment);
            var supplier = occupied == 0 ? Supplier.TradingBoat :
                occupied >= 14 && prior.Imports >= 8 ? Supplier.Shop : Supplier.Merchant;
            byte price = (byte)Math.Min(5, 1 + prior.Shortage / 3 + Round(3 * (1 - exchange)));
            byte provisions = (byte)Math.Min(40, 4 + prior.Imports + (prior.Fish + prior.Grain) / 3);
            plan.Port = Settlement.Counter(town, port.Market, port.Exit, supplier, price, provisions);
        }

        // The harbour receives fractional loads. Only whole sacks enter the census.
        internal static float ShoalCapacity(float fishery) => 2 + 20 * fishery;

        internal static float Catch(float fishery, float stock, int boats, float shelter) =>
            MathF.Min(stock, boats * (4 + fishery * 5) * (0.4f + 0.6f * shelter));

        // A coastal run brings six loads. The fraction of the season
        // sheltered from the swell opens up a further twenty load slots.
        // Crew work, meat and sawn timber pay for additional freight.
        internal static float Cargo(float exchange, float shelter, int sailors, float game, float timber) =>
            exchange * (6 + 20 * shelter + sailors * 3 + game * 4 + timber * 3);

        internal static float Connection(Offer site, byte wind) =>
            Saturate(site.Shelter * 0.72f + site.Fisheries * 0.32f - wind / 1020f);
    }
}
