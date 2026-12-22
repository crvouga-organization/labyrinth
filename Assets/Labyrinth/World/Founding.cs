using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.SiteRejected;

namespace Labyrinth.World
{
    internal sealed partial class TownSurvey
    {
        // Reserve the four-metre lot only after choosing its axis. The
        // feathered edges of later foundations also change metre samples.
        internal Wellhead? Headwall;

        internal bool GradesWell(Point center, Point half, float verge) =>
            Headwall is Wellhead well && new Block(center, half, 0).Contains(well.Center, Wellhead.Apron + verge);
    }

    internal static partial class Settlement
    {
        static bool Available(TownSurvey town, Point p, Point half)
        {
            var plan = town.Plan;
            var site = plan.Site;
            float size = Scalar.Max(half.X, half.Z);
            var span = town.Crossing ? town.Bridge : site.Bridge;
            if (!town.Free(p, size + 2) || !town.Undisturbed(p, size + 4.3f) ||
                p.Distance(site.Landing) < 8 + size || town.Headwall.HasValue && p.Distance(town.Well) < 4 + size ||
                p.Distance(town.Garden) < 3 + size || span.Contains(p, 4 + size) ||
                town.MillSeat.Walls.Contains(p, 4 + size) ||
                town.Light.HasValue && p.Distance(town.Light.Value) < 5 + size ||
                plan.Farm.Outward.Squared > 0 && Holding.Contains(plan.Farm, p, 3 + size) ||
                plan.Port.Stock > 0 && (p.Distance(plan.Port.Market) < 5 + size ||
                                       p.Distance(plan.Port.Exit) < 5 + size)) return false;
            foreach (var plot in plan.Plots)
            {
                var d = plot.Walls.Center - p;
                if (Scalar.Abs(d.X) < half.X + plot.Walls.Half.X + 4 &&
                    Scalar.Abs(d.Z) < half.Z + plot.Walls.Half.Z + 4) return false;
            }
            foreach (var job in town.Jobs)
                if (p.Distance(job.Station) < size + 3 ||
                    (job.Job == Livelihood.Forester || job.Job == Livelihood.Hunter) &&
                    p.Distance(town.World(job.Resource)) < size + 6) return false;
            return true;
        }

        // A later foundation's feathered edge can lower the last dry
        // foot of an approach without the building touching the span.
        // Reserve the lattice corners that support the full carrying lane.
        static bool GradesSeat(Block span, Point p, Point half, float verge)
        {
            float left = p.X - half.X - verge, right = p.X + half.X + verge;
            float behind = p.Z - half.Z - verge, ahead = p.Z + half.Z + verge;
            if (behind >= MathF.Ceiling(span.Center.Z + span.Half.Z) ||
                ahead <= MathF.Floor(span.Center.Z - span.Half.Z)) return false;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = span.Center.X + span.Half.X * side;
                if (left < MathF.Ceiling(Scalar.Max(x, x + side)) &&
                    right > MathF.Floor(Scalar.Min(x, x + side))) return true;
            }
            return false;
        }

        // The centre sounding can miss a higher upstream arm of the
        // channel. Probe the entire plank area, including both rails.
        // Keep the span on its chosen banks, raising only dry approaches.
        static Block FitBridge(TownSurvey town)
        {
            Plan plan = town.Plan;
            Block offer = plan.Site.Bridge;
            // On an oblique reach the bank can be dry at its centre and
            // flooded under one shoulder. Extend to the first firm pair of
            // seats on this axis, at most two metres further on each side.
            float reach = offer.Half.X;
            float limit = Scalar.Min(8, reach + 2);
            while (reach <= limit && !Seated(reach)) reach += 0.5f;
            Unless(reach <= limit, "No dry load-width bridge seats");
            Point half = new Point(reach, offer.Half.Z);
            float stage = SurveyDeck(offer.Center, half, plan.Sample).Water;
            float top = Scalar.Max(offer.Top, MathF.Ceiling((stage + 0.19f) * 100) * 0.01f);
            Unless(top - offer.Top <= 0.55f, "High water exceeds the bridge approaches");
            // A flush seat produces intersecting triangles when the bank
            // and the metre cuts have different bearings. Bed the planks
            // above the dry seat, then measure both shoulders and the bed.
            float seat = top - 0.08f;
            foreach (int side in new[] { -1, 1 })
            {
                Point end = offer.Center + East * (half.X * side);
                Unless(Scalar.Abs(seat - plan.Natural(end).Y) <= 1.35f, "Unsupported bridge seat");
                plan.Level(end, new Point(1.2f, 2), seat, 3.5f);
            }
            float crest = SurveyDeck(offer.Center, half, plan.Sample).Bed;
            top = Scalar.Max(top, MathF.Ceiling((crest + 0.04f) * 100) * 0.01f);
            Unless(top - offer.Top <= 0.55f, "High bank under the crossing");
            var deck = new Block(offer.Center, half, top);
            Unless(DrySeats(deck, plan.Sample), "Wet or steep bridge abutment");
            return deck;

            bool Seated(float extent)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Point end = offer.Center + East * (extent * side);
                    if (!town.Free(end, 5.5f) || town.GradesWell(end, new Point(1.2f, 2), 3.5f) ||
                        town.MillSeat.Walls.Contains(end, 3) || Holding.Contains(plan.Farm, end, 2))
                        return false;
                    foreach (Plot house in plan.Plots)
                        if (house.Walls.Contains(end, 3)) return false;
                    // Plan.Level cannot raise submerged metre samples.
                    // Seat both guards, even when the carrying lane is dry.
                    for (int x = Scalar.Floor(end.X); x <= MathF.Ceiling(end.X); x++)
                    for (int z = Scalar.Floor(end.Z - offer.Half.Z); z <= MathF.Ceiling(end.Z + offer.Half.Z); z++)
                    {
                        var foot = plan.Natural(new Point(x, z));
                        if (foot.Depth > 0 || foot.Y < Harbor.Sea + 0.17f) return false;
                    }
                }
                return true;
            }
        }

        internal static (float Bed, float Water) SurveyDeck(Point center, Point half, Func<Point, Surface> sample)
        {
            float bed = float.MinValue, water = float.MinValue;
            int xs = (int)MathF.Ceiling(16 * half.X), zs = (int)MathF.Ceiling(16 * half.Z);
            for (int x = 0; x <= xs; x++)
            for (int z = 0; z <= zs; z++)
            {
                var s = sample(center + new Point(half.X * (2f * x / xs - 1), half.Z * (2f * z / zs - 1)));
                bed = Scalar.Max(bed, s.Y);
                water = Scalar.Max(water, s.Water);
            }
            return (bed, water);
        }

        // The finished port must still meet the construction survey
        // after later grading, including mill, market and seller's home.
        internal static bool DrySeats(Block deck, Func<Point, Surface> sample)
        {
            for (int side = -1; side <= 1; side += 2)
            for (int j = -10; j <= 10; j++)
            {
                Point end = deck.Center + East * (deck.Half.X * side) + North * (deck.Half.Z * j / 10);
                float last = deck.Top;
                for (int k = 0; k <= 4; k++)
                {
                    var bank = sample(end + East * ((0.01f + 0.25f * k) * side));
                    if (bank.Depth > 0 || Scalar.Abs(last - bank.Y) > (k == 0 ? 0.2f : 0.21f)) return false;
                    last = bank.Y;
                }
            }
            return true;
        }

        // First contacts are in actual event order. The six charter addresses
        // are filed in the order required by the issued census at year twenty.
        internal static void Found(TownSurvey town, CancellationToken token)
        {
            Plan plan = town.Plan;
            var site = plan.Site;
            Point pier = site.Landing;
            var harbor = new Harbor(pier);
            Point forward = new Point(-site.Frame.North.X, site.Frame.North.Z);
            Unless(Coast.Sound(plan.Land, site.Frame.ToGeographic(pier), forward, 0.5f),
                   "Swept hull crosses a shoal");
            Unless(town.Free(pier + North, 5) && town.Free(site.Wheel, 5) &&
                   town.Free(site.Bridge.Center, site.Bridge.Half.Length + 1) &&
                   town.Undisturbed(site.Bridge.Center - East * site.Bridge.Half.X, 5.5f) &&
                   town.Undisturbed(site.Bridge.Center + East * site.Bridge.Half.X, 5.5f), "Earlier pier at the landfall");
            Grounds(town);
            // Only a few dry banks carry an axle to the stream. Leave the
            // best intact until there is grain to mill, without grading it.
            town.MillSeat = Mill(plan, town, out var drive);
            plan.Level(pier + North, new Point(1.7f, 1.1f), Harbor.Deck, 2.8f);
            town.Record(Feature.Landing, pier, 1, Cause.Shelter, town.Cell(harbor.Berth),
                        Harbor.PierHalfWidth, Harbor.Deck - Harbor.Sea, -North, support: Harbor.Deck);
            town.Record(Feature.Fishery, harbor.Berth, 1, Cause.Fishing, town.Catch,
                        Harbor.BoatHalfWidth, Harbor.Deck - Harbor.Sea, -North, support: Harbor.Sea);
            town.Stamp(pier, pier + North, 1, Harbor.PierHalfWidth, 1, 0.5f);
            town.Bank = Travel.Bank(town, token);
            var well = Water(town, out byte depth);
            town.Well = well.Center;
            town.Headwall = well;
            // The first search priced bare banks. The first carrier must
            // already walk around the headwall to the working edge.
            town.Bank = Travel.Bank(town, token);
            town.Record(Feature.Well, town.Well, 1, Cause.Water, town.Spring, Wellhead.Radius, Wellhead.Lip,
                        town.World(town.Spring) - town.Well, depth);
            void Journey(Point a, Point b, int year, float traffic) =>
                town.Walk(Travel.FoundingWalk(town, a, b, token), year, 1.55f, traffic);
            town.Walk(town.Bank.To(well.Stance, "Water carrier"), 1, 1.55f, 0.65f);

            var fisher = new Calling(Livelihood.Fisher, pier, town.Catch, 2);
            Plot quay = Build(town, fisher, token);
            Journey(quay.Door, pier, 2, 0.62f);
            Journey(quay.Door, well.Stance, 2, 0.35f);
            town.Garden = KitchenGarden(town);
            town.Record(Feature.Garden, town.Garden, 3, Cause.Soil, town.Cell(town.Garden),
                        2, 0.65f, town.Well - town.Garden);
            town.Stamp(town.Garden, town.Garden, 3, 2, 0.9f, cultivation: 0.8f);
            var grower = new Calling(Livelihood.Gardener, town.Garden, town.Cell(town.Garden), 3);
            Plot garden = Build(town, grower, token);
            Journey(garden.Door, town.Garden, 3, 0.45f);
            Journey(town.Garden, well.Stance, 3, 0.65f);

            town.Bank = null;
            plan.Farm = Holding.Find(plan, Array.IndexOf(Charter, Trade.Grain), town);
            var farm = plan.Farm;
            town.Bridge = FitBridge(town);
            Journey(pier, farm.Gate, 6, 0.65f);
            var farmer = new Calling(Livelihood.Farmer, farm.Gate, town.Cell(farm.Crop), 7);
            Plot farmstead = Build(town, farmer, token);
            Journey(farmstead.Door, farm.Gate, 7, 0.58f);

            plan.Drive = drive;
            Plot mill = town.MillSeat;
            Foundation(plan, mill);
            Point loading = mill.Door + East * (2 * Math.Sign(site.Wheel.X - mill.Walls.Center.X));
            var miller = new Calling(Livelihood.Miller, loading, town.Cell(site.Wheel), 9);
            Add(town, mill, miller);
            town.Record(Feature.Mill, site.Wheel, 9, Cause.Power, miller.Resource, plan.Drive.Radius,
                        2 * plan.Drive.Radius, plan.Drive.Flow, support: plan.Drive.Axle);
            Journey(farm.Gate, mill.Door, 9, 0.75f);
            Journey(mill.Door, pier, 10, 0.70f);

            Point beacon = Daymark(town, harbor);
            town.Light = beacon;
            town.Record(Feature.Beacon, beacon, 11, Cause.Navigation, town.Shoal, QuayFitting.FoundationRadius, QuayFitting.Pinnacle,
                        harbor.Ship - beacon);
            town.Stamp(beacon, beacon, 11, QuayFitting.FoundationRadius, 1);
            Point market = TradingPlace(town, mill);
            Point exit = CartExit(town, market);
            // An itinerant seller starts with the first cargo. A permanent
            // stand requires continuing custom and deliveries over time.
            plan.Port = Counter(town, market, exit, Supplier.Merchant, 1, 1);
            Journey(pier, market, 12, 0.8f);
            Journey(market, farm.Gate, 12, 0.75f);
            Journey(mill.Door, market, 12, 0.8f);
            var trader = new Calling(Livelihood.Shopkeeper, plan.Port.Seller, town.Cell(harbor.Ship), 13);
            Plot shop = Build(town, trader, token);
            Journey(shop.Door, market, 13, 0.8f);
            var keeper = new Calling(Livelihood.Innkeeper, market, town.Cell(market), 15);
            Plot inn = Build(town, keeper, token);
            Journey(inn.Door, market, 15, 0.65f);

            plan.Plots.Clear();
            plan.Plots.AddRange(new[] { mill, inn, quay, shop, farmstead, garden });
            town.Jobs.Clear();
            town.Jobs.AddRange(new[] { miller, keeper, fisher, trader, farmer, grower });
            TownEconomy.Grow(town, token);
        }

        internal static Port Counter(TownSurvey town, Point market, Point exit, Supplier supplier, byte price, byte stock)
        {
            var site = town.Plan.Site;
            bool vacant = supplier == Supplier.TradingBoat;
            Point counter = vacant ? site.Landing + North * 3 : market - North * 1.25f;
            return new Port(market + (town.Well - market).Unit * 2.5f, site.Landing, town.Light.Value,
                site.Wheel, town.Well, market, exit, town.Bridge, counter, counter + East * 1.35f,
                supplier, price, stock, vacant);
        }

        static void Grounds(TownSurvey town)
        {
            Point landing = town.Plan.Site.Landing;
            float best = 0, sum = 0;
            int n = 0;
            // A coastal transect stops at the next spit. No lake on the
            // far side of an obstruction can contribute to the catch.
            for (int d = 16; d <= 64; d += 4)
            for (int sign = -1; sign <= 1; sign += 2)
            for (int offset = sign < 0 ? 0 : 4; offset <= 44; offset += 4)
            {
                int i = town.Cell(landing + new Point(sign * offset, -d));
                if (i < 0 || town.Land[i].Catchment != 0 || town.Land[i].Depth < 0.4f) break;
                float yield = TownSurvey.Fish(town.Land[i], town.Wildlife.Map[i]);
                n++;
                sum += yield;
                if (yield > best) { best = yield; town.Catch = i; }
            }
            Unless(best > 0, "No accessible nearshore fishing ground");
            town.Fishery = 0.5f * (town.Plan.Site.Fisheries + sum / n);
        }

        static Wellhead Water(TownSurvey town, out byte depth)
        {
            Plan plan = town.Plan;
            var site = plan.Site;
            float score = float.MaxValue;
            Wellhead chosen = default;
            depth = 0;
            for (int x = -40; x <= 40; x += 4)
            for (int z = 8; z <= 68; z += 4)
            {
                int i = town.Cell(site.Landing + new Point(x, z));
                if (i < 0 || !TownSurvey.Fresh(town.Land[i])) continue;
                var wet = town.World(i);
                for (int j = 0; j < Bearings.Length; j += 4)
                for (int step = 4; step <= 12; step += 2)
                {
                    var p = Snap(wet + Bearings[j] * step);
                    if (p.Distance(site.Landing) < 11 || p.Distance(site.Wheel) < 9 ||
                        !town.Free(p, 4) || town.MillSeat.Walls.Contains(p, Wellhead.Apron + 4.3f) ||
                        site.Bridge.Contains(p, 5) ||
                        !Lot(plan, p, new Point(Wellhead.Apron, Wellhead.Apron), out float relief)) continue;
                    var s = plan.Natural(p);
                    var soil = town.Land[town.Cell(p)];
                    if (soil.Salt >= 112) continue;
                    // The head is a height above datum at the survey cell.
                    // The rope starts at the curb on the actual building lot.
                    float dig = Scalar.Max(0, plan.Sample(p).Y - AfterTime.HeadCm(soil) * .01f);
                    if (dig > Wellhead.MaximumDepth) continue;
                    // Site the permanent shaft by the surveyed soil. A dry
                    // harvest can reduce output after the charter is settled.
                    float cost = 2 * dig + town.Bank.Reach(p) * 0.42f + town.Cost(p) + relief * 4 +
                                 0.5f * step - 3 * soil.Moisture / 255f + 2 * Scalar.Abs(s.Y - town.Land[i].WaterCm * 0.01f);
                    if (cost >= score) continue;
                    var well = new Wellhead(p, site.Landing, plan.Sample);
                    var footing = plan.Sample(well.Stance);
                    if (footing.Depth > 0 || !well.InReach(well.Stance, footing.Y)) continue;
                    score = cost;
                    town.Spring = i;
                    chosen = well;
                    depth = Wellhead.Reading(dig);
                }
            }
            Unless(score < float.MaxValue, "No well on a fresh bank");
            return chosen;
        }

        static Point KitchenGarden(TownSurvey town)
        {
            float best = float.NegativeInfinity;
            Point chosen = default;
            for (int x = -16; x <= 16; x += 2)
            for (int z = -16; z <= 16; z += 2)
            {
                var p = town.Well + new Point(x, z);
                var half = new Point(2, 2);
                float fertility = town.Crop(p);
                if (fertility <= 0 || !Available(town, p, half) || p.Distance(town.Plan.Site.Wheel) < 9 ||
                    !Lot(town.Plan, p, half, out float relief)) continue;
                float merit = 50 * fertility - 2 * relief - town.Cost(p) - p.Distance(town.Well) * 0.14f -
                              town.Bank.Reach(p) * 0.20f;
                if (merit > best) { best = merit; chosen = p; }
            }
            Unless(Rules.Finite(best), "No workable garden near the well");
            return chosen;
        }

        static Point Daymark(TownSurvey town, Harbor harbor)
        {
            Plan plan = town.Plan;
            Point chosen = default;
            float best = float.NegativeInfinity;
            for (int x = -60; x <= 60; x += 4)
            for (int z = -20; z <= 28; z += 4)
            {
                Point p = Snap(harbor.Landing + new Point(x, z));
                var half = new Point(2, 2);
                if (Scalar.Abs(x) < 13 || !Available(town, p, half) ||
                    !Lot(plan, p, half, out float relief)) continue;
                float high = plan.Sample(p).Y + Scalar.Abs(x) * 0.08f - relief - town.Cost(p) * 0.25f;
                if (high <= best) continue;
                // Search seaward from the promontory until a real sounding
                // puts a shallow bank within sight of the lantern.
                for (int d = 8; d <= 32; d += 4)
                {
                    int hazard = town.Cell(p - North * d);
                    if (hazard < 0) continue;
                    var sea = town.Land[hazard];
                    if (sea.Catchment != 0 || sea.Depth < 0.08f || sea.Depth > 5) continue;
                    float merit = high - sea.Depth - d * 0.08f;
                    if (merit <= best || !LightRay(plan, p, harbor.Ship) || !LightRay(plan, p, harbor.Berth) ||
                        !LightRay(plan, p, town.World(hazard)) ||
                        !LightRay(plan, p, harbor.Ship - North * Harbor.ShipHalfLength)) continue;
                    best = merit;
                    chosen = p;
                    town.Shoal = hazard;
                }
            }
            Unless(Rules.Finite(best), "No headland overlooks the approach and shoal");
            return chosen;
        }

        // The two central bands of the fitted lens are at 16.595–17.005 m.
        // A sailor's eye is 1.60 m above deck. Curvature is negligible here.
        internal const float FocalHeight = 16.8f;

        static bool LightRay(Plan plan, Point light, Point eye)
        {
            float top = plan.Sample(light).Y + FocalHeight;
            int steps = (int)MathF.Ceiling(light.Distance(eye));
            for (int k = 1; k < steps; k++)
            {
                float t = k / (float)steps;
                Point at = light + (eye - light) * t;
                float y = top + (Harbor.Deck + 1.6f - top) * t;
                if (plan.Sample(at).Y >= y) return false;
                foreach (var plot in plan.Plots)
                    if (plot.Walls.Top > y && plot.Walls.Contains(at, 0.5f)) return false;
            }
            return true;
        }

        static Point TradingPlace(TownSurvey town, Plot mill)
        {
            Plan plan = town.Plan;
            var site = plan.Site;
            Point chosen = default;
            float best = float.NegativeInfinity;
            for (int x = -40; x <= 40; x += 2)
            for (int z = 12; z <= 66; z += 2)
            {
                Point p = Snap(site.Landing + new Point(x, z));
                // A market is open ground where paths meet. The stand and
                // its customers need less space than a walled house.
                var half = new Point(2.5f, 2.5f);
                float traffic = town.Traffic(p);
                foreach (Point axis in Axes)
                    traffic += 0.35f * town.Traffic(p + axis * 3);
                if (traffic <= 0 || !town.Free(p, 6) || p.Distance(site.Wheel) < 6 ||
                    town.GradesWell(p, new Point(2, 2), 4) ||
                    p.Distance(town.Garden) < 5 || p.Distance(town.Light.Value) < 6 ||
                    Holding.Contains(plan.Farm, p, 3) || town.Bridge.Contains(p, 4) ||
                    GradesSeat(town.Bridge, p, new Point(2, 2), 4) ||
                    !Lot(plan, p, half, out float relief)) continue;
                bool open = true;
                foreach (var home in plan.Plots)
                    if (home.Walls.Contains(p, 4)) { open = false; break; }
                if (!open) continue;
                float merit = traffic * 16 - 4 * relief - town.Cost(p) -
                    0.19f * (p.Distance(mill.Door) + p.Distance(site.Landing) + p.Distance(town.Well)) -
                    0.12f * p.Distance(plan.Farm.Gate);
                if (merit > best) { best = merit; chosen = p; }
            }
            Unless(Rules.Finite(best), "No dry trading place on the supply paths");
            plan.Level(chosen, new Point(2, 2), plan.Natural(chosen).Y, 4);
            town.Stamp(chosen, chosen, 12, 3.5f, 1, 0.7f);
            town.Record(Feature.Court, chosen, 12, Cause.Traffic, town.Cell(chosen), 4, 0, site.Landing - chosen);
            return chosen;
        }

        static Point CartExit(TownSurvey town, Point market)
        {
            var plan = town.Plan;
            float best = float.MaxValue;
            Point chosen = default;
            for (int x = -44; x <= 44; x += 4)
            for (int z = 60; z <= 78; z += 3)
            {
                Point p = Snap(plan.Site.Landing + new Point(x, z));
                var half = new Point(3, 3);
                if (!Available(town, p, half) || p.Distance(plan.Site.Wheel) < 7 || p.Distance(market) < 8 ||
                    !Lot(plan, p, half, out float relief)) continue;
                float cost = p.Distance(plan.Works.Entrance.Center) + p.Distance(market) * 0.6f + relief * 8 +
                             town.Cost(p) - town.Traffic(p) * 8 - town.Ruins[town.Cell(p)].Road / 22f;
                if (cost < best) { best = cost; chosen = p; }
            }
            Unless(best < float.MaxValue, "No upland freight exit");
            return chosen;
        }

        static void Add(TownSurvey town, Plot plot, Calling work)
        {
            town.Plan.Plots.Add(plot);
            town.Jobs.Add(work);
            town.Address(plot, work);
        }

        internal static Plot Build(TownSurvey town, Calling work, CancellationToken token)
        {
            var plan = town.Plan;
            var pier = plan.Site.Landing;
            bool frontage = work.Guild == Trade.Inn || work.Guild == Trade.Market;
            var half = work.Guild switch
            {
                Trade.Inn => new Point(3.35f, 3.25f),
                Trade.Market => new Point(3.1f, 2.8f),
                Trade.Fish => new Point(2.65f, 2.95f),
                Trade.Grain => new Point(3, 2.75f),
                _ => new Point(2.45f, 2.55f)
            };
            int best = int.MaxValue;
            Plot result = default;
            for (int x = -46; x <= 46; x += 2)
            {
                token.ThrowIfCancellationRequested();
                for (int z = 10; z <= 74; z += 2)
                {
                    Point p = Snap(pier + new Point(x, z));
                    if (town.GradesWell(p, half, 4.3f) ||
                        town.Crossing && GradesSeat(town.Bridge, p, half, 4.3f)) continue;
                    // Include the 4.3 m foundation verge and the metre
                    // lattice which supports the grove's reserved stem.
                    if (town.SeedTree is Point root && new Block(p, half, 0).Contains(root, 5.3f)) continue;
                    if ((work.Job == Livelihood.Forester || work.Job == Livelihood.Hunter) &&
                        (p.Distance(work.Station) < 7 || p.Distance(town.World(work.Resource)) < 10)) continue;
                    if (p.Distance(plan.Site.Wheel) < 10) continue;
                    float cost = town.Cost(p);
                    if (!Rules.Finite(cost)) continue;
                    float well = 0.17f * p.Distance(town.Well), traffic = 10 * town.Traffic(p);
                    float market = plan.Port.Stock > 0 ? p.Distance(plan.Port.Market) * 0.17f : 0;
                    float relief = 0;
                    bool surveyed = false, dry = false;
                    foreach (Point axis in Axes)
                    {
                        Point door = p + axis * (Scalar.Abs(axis.Dot(half)) + 1);
                        float lane = Scalar.Max(town.Traffic(door), town.Traffic(door + axis * 2));
                        if (frontage) lane = Scalar.Max(lane, town.Traffic(door + axis * 4) * 0.75f);
                        if (frontage && lane <= 0) continue;
                        float trip = door.Distance(work.Station) * (frontage ? 0.92f : 0.6f);
                        float access = lane * (frontage ? 18 : 4);
                        float garden = work.Guild == Trade.Garden ? town.Crop(door) * 10 : 0;
                        int Rank(float rise) =>
                            Round((5 * rise + cost + well + traffic + market + trip - access - garden) * 100);

                        // Relief can only raise this door's price. Survey the shared
                        // footprint once, when even ground could improve the bid.
                        if (!surveyed)
                        {
                            if (Rank(0) >= best) continue;
                            if (!Available(town, p, half) || !Lot(plan, p, half, out relief)) break;
                            surveyed = true;
                        }
                        int rank = Rank(relief);
                        if (rank >= best) continue;
                        var s = plan.Sample(door);
                        if (s.Depth > 0 || s.Y < Harbor.Deck ||
                            town.Bank != null && !Rules.Finite(town.Bank.Reach(door))) continue;
                        if (!dry && !DryFloor(plan, p, half)) break;
                        dry = true;
                        float roof = frontage ? 5.65f : 4.25f + 0.65f * (1 - town.Land[town.Cell(p)].Wind / 255f);
                        result = new Plot(new Block(p, half, plan.Natural(p).Y + roof), door, work.Guild);
                        best = rank;
                    }
                }
            }
            Unless(best < int.MaxValue, "No eligible frontage for " + work.Job);
            Foundation(plan, result);
            Add(town, result, work);
            return result;
        }
    }
}
