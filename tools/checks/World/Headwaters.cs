using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Terrain;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Build the identical bare island in isolation. Stop its history at
        // the first harvest and withhold every sack from the miller. Then
        // deliver the same crop and measure the change under the building.
        static void CheckMillOrders(SurveyedIsland island)
        {
            Terrain bare = Watershed.Build(island.Seed, island.Land.Scale, 1, _ => { }, default);
            var land = Geology.Measure(bare, default);
            var atlas = island.Atlas;
            var inlets = Coast.Rank(bare, island.Region, default);
            var route = Labyrinth.World.Approach.Find(inlets, land, atlas.Plants, atlas.Animals)
                .Single(r => r.Inlet.Frame.North.Equals(island.Frame.North));
            var offer = route.ForSettlement(land, atlas.Regrowth, atlas.Wildlife, atlas.Ruins)
                .Single(o => o.Id == island.Site.Id);
            var early = new Plan(bare, island.Region, route.Inlet, inlets.Count, new System.Collections.Generic.List<string>());
            var original = BeforeTime.Raise(early, land, atlas.Plants, atlas.Animals, default);
            AfterTime.Age(early, land, atlas.Plants, atlas.Animals, original, default);
            var plan = early.Settle(offer);
            var town = new TownSurvey(plan, land, atlas.Regrowth, atlas.Wildlife, atlas.Ancients, atlas.Ruins);
            var drive = Settlement.FirstHarvest(town, default);
            var seat = town.MillSeat;
            Require(!Settlement.CommissionMill(town, drive, 0) && plan.Drive.Radius == 0 &&
                    plan.Plots.All(p => p.Use != Trade.Mill) && town.Sites.All(s => s.Kind != Feature.Mill) &&
                    town.Jobs.All(j => j.Job != Livelihood.Miller), "No orders but still built a mill");
            Require(plan.Farm.Crop.Equals(island.Farm.Crop) && town.Well.Equals(island.Port.Well) &&
                    seat.Equals(island.Plots[0]), "Withholding grain changed an earlier decision");
            float[] Heights() => (from x in Enumerable.Range(-3, 7) from z in Enumerable.Range(-3, 7)
                                select plan.Sample(seat.Walls.Center + new Point(x, z)).Y).ToArray();
            var before = Heights();
            Require(Settlement.CommissionMill(town, drive, TownEconomy.Grain(town)) &&
                    plan.Drive.Equals(((ISettlement)island).Drive) && !before.SequenceEqual(Heights()),
                    "Grinding the harvest failed to produce the fitted wheel and a bank foundation");
            int wheel = town.Cell(offer.Wheel), source = wheel, outlet = wheel;
            for (int i = 0; i < Length; ++i)
            {
                var a = land[i];
                var b = atlas.Land[i];
                Require(a.Downstream == b.Downstream && a.Catchment == b.Catchment && a.BedCm == b.BedCm &&
                        a.WaterCm == b.WaterCm && a.Current.Equals(b.Current) && a.Form == b.Form &&
                        a.Moisture == b.Moisture, $"The port changed the natural drainage of cell {i}");
            }
            for (int visit = 0; visit < Length; ++visit)
            {
                int feeder = -1;
                foreach (int step in Drainage.Edges)
                {
                    int k = source + step;
                    if (land[k].Downstream == source && land[k].Depth > 0 &&
                        (feeder < 0 || land[k].Catchment > land[feeder].Catchment)) feeder = k;
                }
                if (feeder < 0) break;
                source = feeder;
            }
            for (int step = 0; step < Length && land[outlet].Downstream >= 0; ++step)
            {
                int next = land[outlet].Downstream;
                Require(land[next].Depth > 0 && land[next].WaterCm <= land[outlet].WaterCm, "Mill stream ran uphill");
                outlet = next;
            }
            Require(land[wheel].Catchment >= 360 && land[wheel].Current.Squared > 0 &&
                    land[outlet].Catchment == 0 && land[wheel].WaterCm > land[outlet].WaterCm, "No usable fall to salt water");
            Console.WriteLine($"  Orders {island.Seed} · withheld then delivered, source {source}, wheel {wheel}, " +
                              $"outlet {outlet}, {Length} identical natural cells, drive 0 → {offer.Power:F2} kW");
        }

        // Trace wet edges through quiet spillways too. A receiving lake
        // must not hide a dry gap between a headwater and the sea.
        static void CheckHeadwaters(Terrain land, LayerMap<LandCell> map, Terrain season)
        {
            int heads = 0, pools = 0, slower = 0, worst = 0, deepest = 0;
            int springs = 0, drier = 0;
            var traced = new bool[Length];
            for (int i = 0; i < Length; i++)
            {
                LandCell c = map[i];
                if ((c.Form & Landform.Channel) == 0) continue;
                bool incoming = false, pond = false;
                int feeder = -1;
                foreach (int step in Drainage.Edges)
                {
                    int n = i + step;
                    if (map[n].Downstream != i) continue;
                    if (map[n].Depth > 0)
                    {
                        incoming = true;
                        pond |= Still(map[n]);
                    }
                    if (feeder < 0 || map[n].Catchment > map[feeder].Catchment) feeder = n;
                }
                if (pond) pools++;
                if (!incoming)
                {
                    heads++;
                    int depth = c.WaterCm - c.BedCm;
                    if (depth > deepest) { deepest = depth; worst = i; }
                    Require(feeder >= 0 && depth <= 12 && map[feeder].BedCm >= c.WaterCm &&
                            map[feeder].Moisture >= season.Survey[feeder].Moisture,
                            $"Abrupt or unfed channel at {land.Seed}/{i}");
                    if ((c.Form & Landform.Spring) != 0) springs++;
                    if (map[feeder].Moisture > season.Survey[feeder].Moisture) drier++;
                    if (c.Current.Squared > season.Survey[i].Current.Squared) slower++;
                }
                for (int j = i; map[j].Downstream >= 0 && !traced[j]; j = map[j].Downstream)
                {
                    traced[j] = true;
                    int n = map[j].Downstream;
                    Require(map[j].Depth > 0 && map[j].WaterCm >= map[n].WaterCm && map[n].Depth > 0,
                            $"Dry or uphill spill at {land.Seed}/{j}");
                    Require(map[n].Downstream >= 0 || map[j].Catchment >= 360,
                            $"Runnel without a perennial catchment at {land.Seed}/{j}");
                    Point a = At(j), delta = At(n) - a;
                    for (int k = 1; k < 8; k++)
                        Require(land.Sample(a + delta * (k / 8f)).Depth > 0,
                                $"Detached channel facet at {land.Seed}/{j}");
                }
            }
            Require(heads + pools > 0 && (heads == 0 || slower > 0), "No source or rainfall response");
            Console.WriteLine($"  Sources {land.Seed} · {heads} heads ({springs} springs), {pools} pond-fed reaches, " +
                              $"deepest start {deepest} cm at {worst}, {slower} slower, {drier} drier feeders in half rain");
        }
    }
}
