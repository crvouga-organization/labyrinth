using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static partial class Settlement
    {
        static readonly Point StorageBay = new Point(.45f, .50f);

        // Half frontage and depth in metres, relative to the working door.
        // A net loft needs a long dry run. The inn and shop need enough
        // frontage to serve callers without giving up the family hearth.
        static Point BaysFor(Livelihood job) => job switch
        {
            Livelihood.Innkeeper => new Point(5.60f, 4.65f),
            Livelihood.Shopkeeper or Livelihood.Merchant => new Point(5.05f, 4.10f),
            Livelihood.Fisher => new Point(3.60f, 4.45f),
            Livelihood.Sailor => new Point(4.40f, 3.55f),
            Livelihood.Farmer => new Point(4.45f, 3.75f),
            Livelihood.Forester => new Point(3.60f, 4.65f),
            Livelihood.Hunter => new Point(3.65f, 3.45f),
            _ => new Point(3.95f, 3.50f)
        };

        // Before levelling the market, count the dry sides that can
        // actually take a public room. Price the first two most highly.
        // These are probes only. The door bids still survey the whole bank.
        static float ShopFronts(TownSurvey town, Point court)
        {
            var plan = town.Plan;
            var hall = BaysFor(Livelihood.Innkeeper) - StorageBay;
            float value = 0;
            foreach (Point axis in Axes)
            {
                Point half = axis.X == 0 ? hall : new Point(hall.Z, hall.X);
                float best = 0;
                for (int run = 11; run <= 15; run += 2)
                for (int side = -4; side <= 4; side += 4)
                {
                    Point p = court + axis * run + axis.Right * side;
                    var d = p - plan.Site.Landing;
                    if (MathF.Abs(d.X) > 46 || d.Z < 6 || d.Z > 74 ||
                        town.GradesWell(p, half, 4.3f) || GradesSeat(town.Bridge, p, half, 4.3f) ||
                        !Available(town, p, half) || !Lot(plan, p, half, out float relief)) continue;
                    float quality = 1 - .097f * relief - .047f * (run - 11);
                    if (quality > best && DryFloor(plan, p, half)) best = quality;
                }
                value += best;
            }
            return 16 * MathF.Min(2, value) + MathF.Max(0, value - 2) * 2;
        }

        static Plot Build(TownSurvey town, Calling work, CancellationToken token)
        {
            SiteRejected.Unless(TryBuild(town, work, token, out Plot plot), "No eligible frontage for " + work.Job);
            return plot;
        }

        // Bid from the actual place of work. A house across a channel has
        // to pay for both walks to the bridge. Later households inherit the
        // lanes, obstructions and gradients of all their predecessors.
        static Travel.Field Access(TownSurvey town, Point station, CancellationToken token)
        {
            Point pier = town.Plan.Site.Landing;
            if (station.Equals(pier) && town.Bank != null) return town.Bank;
            var low = pier - new Point(58, 12);
            var high = pier + new Point(58, 86);
            low = new Point(MathF.Min(low.X, station.X - 12), MathF.Min(low.Z, station.Z - 12));
            high = new Point(MathF.Max(high.X, station.X + 12), MathF.Max(high.Z, station.Z + 12));
            var field = new Travel.Field(town.Plan, low, high, 1, .54f, town, town.Routes.Walk);
            field.Search(station, null, token);
            return field;
        }

        internal static bool TryBuild(TownSurvey town, Calling work, CancellationToken token, out Plot result)
        {
            Plan plan = town.Plan;
            var site = plan.Site;
            bool frontage = work.Guild == Trade.Inn || work.Guild == Trade.Market;
            bool marine = work.Guild == Trade.Fish;
            bool wild = work.Job == Livelihood.Hunter || work.Job == Livelihood.Forester;
            Point bays = BaysFor(work.Job);
            var access = Access(town, work.Station, token);
            int best = int.MaxValue;
            result = default;
            for (int x = -46; x <= 46; x += 2)
            {
                token.ThrowIfCancellationRequested();
                for (int z = 6; z <= 74; z += 2)
                {
                    Point p = Snap(site.Landing + new Point(x, z));
                    // The first catch has to get to the shed, and a
                    // public room must share a street with the square.
                    if (marine && !town.Crossing && p.Distance(site.Landing) > 27 ||
                        frontage && p.Distance(plan.Port.Market) > 30 ||
                        p.Distance(site.Wheel) < 10 ||
                        wild && (p.Distance(work.Station) < 8 || p.Distance(town.World(work.Resource)) < 11)) continue;
                    float cost = town.Cost(p);
                    if (!Rules.Finite(cost)) continue;
                    float water = .14f * p.Distance(town.Well);
                    float market = plan.Port.Stock > 0 ? p.Distance(plan.Port.Market) * .14f : 0;
                    float traffic = 13 * town.Traffic(p);
                    float exposure = town.Land[town.Cell(p)].Wind / 255f;
                    foreach (Point axis in Axes)
                    {
                        // Compare a full workshop and one fewer bay. Losing
                        // useful floor must save real haulage or earthwork.
                        for (int shorter = 0; shorter <= 1; shorter++)
                        {
                            Point size = bays - StorageBay * shorter;
                            Point half = axis.X == 0 ? size : new Point(size.Z, size.X);
                            Point door = p + axis * (size.Z + 1);
                            float walk = access.Reach(door);
                            if (!Rules.Finite(walk)) continue;
                            float lane = MathF.Max(town.Traffic(door), town.Traffic(door + axis * 2));

                            // A stall can pay to extend the public court to a
                            // near door. Distant sites need a trading lane.
                            if (frontage)
                            {
                                lane = MathF.Max(lane, town.Traffic(door + axis * 4) * .75f);
                                float yard = door.Distance(plan.Port.Market);
                                lane = MathF.Max(lane, Saturate((17 - yard) / 10));
                                if (lane <= 0 || yard > 25) continue;
                            }
                            float garden = work.Guild == Trade.Garden ? town.Crop(door) * 10 : 0;
                            float haul = (frontage ? 1.18f : marine ? .86f : .54f) * walk;
                            float lost = shorter * (frontage ? 8 : 5);
                            float bid = cost + water + market + traffic + haul + lost - garden -
                                        lane * (frontage ? 18 : marine ? 11 : 8);
                            if (Round(bid * 100) >= best) continue;
                            if (town.GradesWell(p, half, 4.3f) ||
                                town.Crossing && GradesSeat(town.Bridge, p, half, 4.3f) ||
                                town.SeedTree is Point root && new Block(p, half, 0).Contains(root, 5.3f) ||
                                !Available(town, p, half) || !Lot(plan, p, half, out float relief)) continue;
                            int rank = Round((bid + relief * 5) * 100);
                            if (rank >= best) continue;
                            var step = plan.Sample(door);
                            if (step.Depth > 0 || step.Y < Harbor.Deck || !DryFloor(plan, p, half)) continue;
                            float eaves = work.Guild == Trade.Inn ? 5.25f : frontage ? 4.15f :
                                          marine ? 3.35f : 3.12f + (1 - exposure) * .72f;
                            float roof = eaves + MathF.Min(size.X, size.Z) * (.62f - exposure * .12f);
                            result = new Plot(new Block(p, half, plan.Natural(p).Y + roof), door, work.Guild);
                            best = rank;
                        }
                    }
                }
            }
            if (best == int.MaxValue) return false;
            Foundation(plan, result);
            Add(town, result, work);
            return true;
        }
    }
}
