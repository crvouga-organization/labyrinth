using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static partial class Settlement
    {
        internal const int Generations = 8, MaxPlots = 32;
        static readonly Trade[] Charter = { Trade.Mill, Trade.Inn, Trade.Fish, Trade.Market, Trade.Grain, Trade.Garden };

        // The issued worker and its seasonal comparison retain this recipe.
        // New surveys enter Found(TownSurvey, ...) in Founding.cs.
        internal static void Found(Plan plan, CancellationToken token)
        {
            Offer site = plan.Site;
            Point pier = site.Landing;
            var forward = new Point(-site.Frame.North.X, site.Frame.North.Z);
            SiteRejected.Unless(Coast.Sound(plan.Land, site.Frame.ToGeographic(pier), forward, 0.5f),
                                "Swept hull crosses a shoal");
            // Only the end of the pier, abutments and occupied lots pay for grading.
            plan.Level(pier + North, new Point(1.7f, 1.1f), Harbor.Deck, 2.8f);
            foreach (int side in new[] { -1, 1 })
            {
                var end = site.Bridge.Center + East * (site.Bridge.Half.X * side);
                plan.Level(end, new Point(1.2f, 2), site.Bridge.Top, 3.5f);
            }
            Plot mill = Mill(plan);
            plan.Plots.Add(mill);
            plan.Farm = Holding.Find(plan, Array.IndexOf(Charter, Trade.Grain));
            Point marker = Light(plan);
            Point market = Square(plan, mill);
            Point well = Spring(plan, market, marker);
            Point exit = Exit(plan, market);
            var center = market + (well - market).Unit * 2.5f;
            var history = History(plan);
            bool deserted = history.Occupied == 0;
            var supplier = deserted ? Supplier.TradingBoat :
                history.Occupied >= 17 && history.Imports >= 8 ? Supplier.Shop : Supplier.Merchant;
            Point counter = deserted ? pier + North * 3 : market - North * 1.25f;
            Point seller = counter + East * 1.35f;
            byte price = (byte)Math.Min(5, 1 + history.Shortage / 3 + (int)(2 * (1 - site.Shelter)));
            byte stock = (byte)Math.Min(40, 3 + history.Imports + (history.Fish + history.Grain) / 3);
            plan.Port = new Port(center, pier, marker, site.Wheel, well, market, exit, site.Bridge,
                                 counter, seller, supplier, price, stock, deserted);
            BuildHouses(plan, token);
        }

        static Plot Mill(Plan plan, TownSurvey town = null)
        {
            Point wheel = plan.Site.Wheel;
            float best = float.MaxValue;
            Plot result = default;
            foreach (int sign in new[] { -1, 1 })
            for (int d = 6; d <= 9; d++)
            for (int offset = town == null ? 0 : -2; offset <= (town == null ? 0 : 2); offset++)
            {
                // The shaft must intersect the long bank wall. Leave the
                // whole one-metre bearing inside that wall near a bend.
                Point p = Snap(wheel + East * (sign * d) + North * offset);
                var half = new Point(3.3f, 3.2f);
                if (!Lot(plan, p, half, out float relief)) continue;
                if (town != null && (!town.Free(p, 7.6f) || p.Distance(plan.Site.Landing) < 10 ||
                    plan.Site.Bridge.Contains(p, 5.5f) || MathF.Abs(p.Z - wheel.Z) > half.Z - 1)) continue;
                float price = relief + 0.38f * d + (town?.Cost(p) ?? 0) + Math.Abs(offset) * 0.20f;
                if (price >= best) continue;
                for (int side = -1; side <= (town == null ? -1 : 1); side += 2)
                {
                    var door = p + North * (side * (half.Z + 1));
                    if (plan.Natural(door).Depth > 0 || plan.Site.Bridge.Contains(door, 2)) continue;
                    float bid = price;
                    if (town != null)
                    {
                        Point load = door - East * (2 * sign);
                        if (plan.Natural(load).Depth > 0 || plan.Site.Bridge.Contains(load, 1)) continue;
                        bid += 0.05f * load.Distance(plan.Site.Landing);
                    }
                    if (bid >= best) continue;
                    result = new Plot(new Block(p, half, plan.Natural(p).Y + 6.4f), door, Trade.Mill);
                    best = bid;
                }
            }
            SiteRejected.Unless(best < float.MaxValue, "No dry mill foundation on the measured reach");
            if (town == null) Foundation(plan, result.Walls);
            return result;
        }

        static bool Lot(Plan plan, Point p, Point half, out float relief)
        {
            relief = 0;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                var s = plan.Natural(p + new Point(i * half.X, j * half.Z));
                if (s.Depth > 0 || s.Y < Harbor.Sea + 0.83f || s.Flood > 0.65f) return false;
                low = MathF.Min(low, s.Y);
                high = MathF.Max(high, s.Y);
            }
            relief = high - low;
            return relief <= 2.45f;
        }

        static void Foundation(Plan plan, Block b) =>
            plan.Level(b.Center, b.Half + new Point(0.8f, 0.8f), plan.Natural(b.Center).Y, 3.5f);

        static Point Light(Plan plan)
        {
            var pier = plan.Site.Landing;
            var harbor = new Harbor(pier);
            int best = int.MinValue;
            Point chosen = default;
            for (int x = -48; x <= 48; x += 4)
            for (int z = -16; z <= 24; z += 4)
            {
                if (Math.Abs(x) < 13) continue;
                Point p = Snap(pier + new Point(x, z));
                Surface s = plan.Natural(p);
                if (s.Depth > 0 || s.Y < Harbor.Deck + 0.5f || plan.Plots[0].Walls.Contains(p, 5) ||
                    plan.Site.Bridge.Contains(p, 5) || p.Distance(plan.Site.Wheel) < 7 ||
                    Holding.Contains(plan.Farm, p, 3)) continue;
                Point hazard = p - North * 12;
                float depth = plan.Natural(hazard).Depth;
                if (depth < 0.08f || depth > 5 ||
                    !Sees(plan, p, harbor.Ship) || !Sees(plan, p, harbor.Berth) || !Sees(plan, p, hazard)) continue;
                int score = Round(100 * (s.Y + MathF.Abs(x) * 0.12f - depth));
                if (score > best) { best = score; chosen = p; }
            }
            SiteRejected.Unless(best > int.MinValue, "No headland sees ship, berth and shoal");
            return chosen;
        }

        static bool Sees(Plan plan, Point light, Point target)
        {
            float start = plan.Natural(light).Y + 7;
            for (int i = 1; i < 32; i++)
            {
                float t = i / 32f;
                if (plan.Natural(light + (target - light) * t).Y > start + (Harbor.Deck + 1.6f - start) * t)
                    return false;
            }
            return true;
        }

        static Point Square(Plan plan, Plot mill)
        {
            var bridge = plan.Site.Bridge;
            int bank = Math.Sign(bridge.Center.X - mill.Walls.Center.X);
            int best = int.MinValue;
            Point chosen = default;
            for (int x = 10; x <= 28; x += 2)
            for (int z = -6; z <= 20; z += 2)
            {
                Point p = Snap(bridge.Center + new Point(bank * x, z));
                Point d = p - plan.Site.Landing;
                if (MathF.Abs(d.X) > 40 || d.Z < 13 || d.Z > 62 || Holding.Contains(plan.Farm, p, 6) ||
                    mill.Walls.Contains(p, 6) || p.Distance(plan.Site.Wheel) < 8 ||
                    !Lot(plan, p, new Point(4, 4), out float relief)) continue;
                int score = Round(100 * (12 - 2 * relief - x * 0.17f - MathF.Abs(z - 5) * 0.26f));
                if (score > best) { best = score; chosen = p; }
            }
            SiteRejected.Unless(best > int.MinValue, "No market on the mill's customer bank");
            plan.Level(chosen, new Point(2, 2), plan.Natural(chosen).Y, 4);
            return chosen;
        }

        static Point Spring(Plan plan, Point market, Point beacon)
        {
            // The district walk stands on the well or the next half-metre cell.
            // A wet bank can be within two metres of a path and still be a cliff.
            var reached = Approaches(plan, market, beacon);
            int best = int.MinValue;
            Point chosen = default;
            var pad = new Block(beacon, new Point(2, 2), 0);
            for (int x = -14; x <= 14; x += 2)
            for (int z = -14; z <= 14; z += 2)
            {
                Point p = market + new Point(x, z);
                var s = plan.Natural(p);
                if (p.Distance(market) < 5 || plan.Site.Bridge.Contains(p, 4) ||
                    plan.Plots[0].Walls.Contains(p, 4) || p.Distance(plan.Site.Wheel) < 5 ||
                    Holding.Contains(plan.Farm, p, 3) || pad.Contains(p, 0.48f) ||
                    !Lot(plan, p, new Point(2, 2), out _) || !reached(p)) continue;
                int score = Round(100 * (s.Moisture * 6 + s.Flood * 2 - p.Distance(market) * 0.20f));
                if (score > best) { best = score; chosen = p; }
            }
            SiteRejected.Unless(best > int.MinValue, "No dry footing for the well");
            return chosen;
        }

        // Half-metre steps and a 0.34 m rise, matching the district observer.
        static Func<Point, bool> Approaches(Plan plan, Point market, Point beacon)
        {
            const float step = 0.5f, rise = 0.34f;
            const int span = 34;
            int n = span * 2 + 1;
            var open = new byte[n * n];
            var height = new float[n * n];
            var walked = new int[n * n];
            Array.Fill(walked, -1);
            var pad = new Block(beacon, new Point(2, 2), 0);
            var mill = plan.Plots[0].Walls;
            var bridge = plan.Site.Bridge;
            int Index(Point p)
            {
                int x = (int)MathF.Round((p.X - market.X) / step);
                int z = (int)MathF.Round((p.Z - market.Z) / step);
                if (Math.Abs(x) > span || Math.Abs(z) > span) return -1;
                return (z + span) * n + (x + span);
            }
            bool Dry(int i)
            {
                if (open[i] != 0) return open[i] == 2;
                int x = i % n - span, z = i / n - span;
                Point p = market + new Point(x * step, z * step);
                bool deck = bridge.Contains(p);
                if (deck && MathF.Abs(p.Z - bridge.Center.Z) + 0.48f > bridge.Half.Z ||
                    pad.Contains(p, 0.48f) || mill.Contains(p, 0.48f))
                {
                    open[i] = 1;
                    return false;
                }
                var s = plan.Sample(p);
                if (!deck && s.Depth > 0.01f) { open[i] = 1; return false; }
                height[i] = deck ? bridge.Top : s.Y;
                open[i] = 2;
                return true;
            }
            int start = Index(market);
            if (start >= 0 && Dry(start))
            {
                var queue = new int[n * n];
                int count = 1;
                queue[0] = start;
                walked[start] = 0;
                for (int k = 0; k < count; k++)
                {
                    int i = queue[k];
                    int col = i % n;
                    void Step(int j)
                    {
                        if ((uint)j >= (uint)walked.Length || walked[j] >= 0 || !Dry(j) ||
                            MathF.Abs(height[i] - height[j]) > rise) return;
                        walked[j] = walked[i] + 1;
                        queue[count++] = j;
                    }
                    if (col < n - 1) Step(i + 1);
                    if (col > 0) Step(i - 1);
                    Step(i + n);
                    Step(i - n);
                }
            }
            return p =>
            {
                int i = Index(p);
                if (i < 0) return false;
                if (walked[i] >= 0) return true;
                int col = i % n;
                return col < n - 1 && walked[i + 1] >= 0 || col > 0 && walked[i - 1] >= 0 ||
                       i + n < walked.Length && walked[i + n] >= 0 || i >= n && walked[i - n] >= 0;
            };
        }

        static Point Exit(Plan plan, Point market)
        {
            int best = int.MinValue;
            Point chosen = default;
            for (int x = -44; x <= 44; x += 4)
            for (int z = 60; z <= 78; z += 3)
            {
                Point p = Snap(plan.Site.Landing + new Point(x, z));
                if (Holding.Contains(plan.Farm, p, 5) || plan.Plots[0].Walls.Contains(p, 5) ||
                    p.Distance(plan.Site.Wheel) < 7 || plan.Site.Bridge.Contains(p, 6) ||
                    !Lot(plan, p, new Point(3, 3), out float relief)) continue;
                int score = -Round(100 * (p.Length + p.Distance(market) * 0.6f + relief * 8));
                if (score > best) { best = score; chosen = p; }
            }
            SiteRejected.Unless(best > int.MinValue, "No upland cart exit");
            return chosen;
        }

        internal static Census History(Plan plan)
        {
            ulong families = Rules.Stream(plan.Land.Seed, 501);
            var crop = plan.Natural(plan.Farm.Crop);
            float harvest = crop.Fertility * (1 - crop.Flood) * MathF.Min(1.2f, plan.Land.Climate.RainMm / 162);
            float stock = 0.32f + plan.Site.Fisheries, timber = 6 + 22 * crop.Cover;
            int houses = Charter.Length, occupied = houses, stress = 0;
            float connection = 0.45f + 0.8f * Rules.Unit(families, 81);
            for (int generation = 0; generation < Generations; generation++)
            {
                ulong season = Rules.Stream(families, (ulong)generation);
                float demand = 0.76f + 0.5f * Rules.Unit(season, 1);
                int fish = Round(stock * (6 + occupied * 0.46f));
                int grain = Round(MathF.Min(plan.Site.Power * 2 + 6, harvest * (16 + occupied)));
                int imports = Round(connection * demand * (2 + 7 * plan.Site.Shelter + plan.Site.Fisheries * 6));
                int shortage = Math.Max(0, occupied * 2 - fish - imports - grain);
                int leavers = Math.Min(occupied, shortage / 3 + (Rules.Unit(season, 2) < 0.2f ? 1 : 0));
                occupied -= leavers;
                // Persistent shortages erode a trading link. A passing boat
                // can still provision a crew at a disused landing.
                stress = shortage >= 3 ? stress + 1 : Math.Max(0, stress - 1);
                connection = Rules.Clamp(connection + (shortage > 2 ? -0.065f : 0.028f), 0.12f, 1.2f);
                int work = Math.Max(0, (fish + grain + imports + 5) / 2 - occupied);
                int arrivals = Math.Min(work, 1 + (int)(Rules.Unit(season, 3) * 4));
                int repairs = Math.Min(houses - occupied, Math.Min(arrivals, (int)timber));
                timber -= repairs;
                int builds = Math.Min(MaxPlots - houses, Math.Min(arrivals - repairs, (int)(timber / 3)));
                timber += 3 + 6 * crop.Cover - builds * 3;
                houses += builds;
                arrivals = repairs + builds;
                occupied += arrivals;
                if (stress >= 3 && connection < 0.58f && generation == Generations - 1)
                {
                    leavers += occupied;
                    occupied = 0;
                }
                plan.History.Add(new Census(houses, occupied, arrivals, leavers, repairs, fish, grain, imports, shortage));
                stock = Rules.Clamp(stock + 0.29f * (1 + plan.Site.Fisheries - stock) - fish * 0.016f, 0.18f, 1.3f);
            }
            return plan.History[Generations - 1];
        }

        static void BuildHouses(Plan plan, CancellationToken token)
        {
            var port = plan.Port;
            var end = plan.History[Generations - 1];
            var locations = new List<(Point At, Point Half, float Cost)>();
            ulong lots = Rules.Stream(plan.Land.Seed, 502);
            for (int x = -46; x <= 46; x += 4)
            for (int z = 10; z <= 74; z += 4)
            {
                ulong key = Rules.Stream(lots, (ulong)((x + 50) * 100 + z));
                Point p = Snap(port.Landing + new Point(x + Signed(key, 1), z + Signed(key, 2)));
                var half = new Point(2.35f + Rules.Unit(key, 3), 2.35f + Rules.Unit(key, 4));
                if (p.Distance(port.Landing) < 12 || p.Distance(port.Market) < 9 || p.Distance(port.Exit) < 9 ||
                    p.Distance(port.Well) < 7 || p.Distance(port.Beacon) < 9 || p.Distance(port.Wheel) < 9 ||
                    port.Bridge.Contains(p, 8) || Holding.Contains(plan.Farm, p, 7) ||
                    !Lot(plan, p, half, out var relief)) continue;
                var s = plan.Natural(p);
                float cost = 4 * relief + 15 * s.Flood + 2 * s.Cover + p.Distance(port.Well) * 0.18f;
                locations.Add((p, half, cost));
            }
            for (int i = 1; i < end.Houses; i++)
            {
                token.ThrowIfCancellationRequested();
                int preference = (int)(Rules.Stream(lots, (ulong)i) % (ulong)(end.Fish + end.Grain + 4));
                Trade trade = i < Charter.Length ? Charter[i] :
                    preference < end.Fish ? Trade.Fish : preference < end.Fish + end.Grain ? Trade.Grain : Trade.Garden;
                Point work = trade == Trade.Fish ? port.Landing : trade == Trade.Grain ? plan.Farm.Gate :
                             trade == Trade.Garden ? port.Well : port.Market;
                int best = int.MaxValue;
                Plot house = default;
                foreach (var site in locations)
                {
                    Point p = site.At;
                    bool clear = true;
                    foreach (var old in plan.Plots)
                        if (old.Walls.Contains(p, 7.4f)) { clear = false; break; }
                    if (!clear) continue;
                    Point facing = Cardinal((port.Market - p) * 0.45f + (work - p).Unit * 9);
                    float depth = MathF.Abs(facing.Dot(site.Half));
                    Point door = p + facing * (depth + 1);
                    var s = plan.Natural(door);
                    if (s.Depth > 0 || s.Y < Harbor.Deck) continue;
                    float price = site.Cost + door.Distance(work) * 0.55f + door.Distance(port.Market) * 0.22f;
                    if (trade == Trade.Garden) price -= s.Fertility * 12;
                    int bid = Round(price * 100);
                    if (bid >= best) continue;
                    float roof = 4.1f + 1.8f * Rules.Unit(lots, (ulong)i);
                    house = new Plot(new Block(p, site.Half, plan.Natural(p).Y + roof), door, trade);
                    best = bid;
                }
                SiteRejected.Unless(best < int.MaxValue, "Household demand exceeds usable lots");
                plan.Plots.Add(house);
                Foundation(plan, house.Walls);
            }
        }
    }
}
