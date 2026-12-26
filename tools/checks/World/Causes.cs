using System;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void RetainingCourses()
        {
            DistrictChecks.UpperCourses();
            // Raise one bank by three metres, keeping both returns and
            // the same two bays of shelter. The exposed edge stays broken.
            float level = Masonry.RetainedHeight(24, 2, 14, 14);
            float bank = Masonry.RetainedHeight(24, 2, 14, 17);
            Require(level == 12 && bank - level == 3 &&
                    Masonry.RetainedHeight(24, 2, 17, 14) == bank &&
                    Masonry.RetainedHeight(0, 2, 14, 14) == 0 &&
                    Masonry.RetainedHeight(0, 2, 14, 17) == 0,
                    "Bank step lost or carried into an exposed wall");
            Require(Masonry.RetainedHeight(12, 2, 14, 17) < bank &&
                    Masonry.RetainedHeight(24, 1, 14, 17) < bank &&
                    Masonry.RetainedHeight(36, 2, 14, 17) == Masonry.RetainedHeight(60, 2, 14, 17),
                    "Unbounded or unsupported stone");

            float cap = Masonry.BondedCap(36, 2, 255);
            Require(cap == 1.30f && Masonry.BondedCap(60, 2, 255) == cap &&
                    Masonry.BondedCap(24, 2, 255) < cap && Masonry.BondedCap(0, 2, 255) == 0 &&
                    Masonry.BondedCap(36, 1, 255) == 0 && Masonry.BondedCap(36, 0, 255) == 0 &&
                    Masonry.BondedCap(36, 2, 0) == 0 && Masonry.BondedCap(36, 2, 128) > 0 &&
                    Masonry.BondedCap(36, 2, 128) < cap, "Unsupported or unweathered cap course");
        }

        // Five square bands have a known seven-bay approach to the outer
        // crossing. Remove a belt except for two three-bay gaps. The outer
        // edge is identical in both measurements.
        static void Crossings()
        {
            var land = new Terrain(0, 0, new Climate(100, 0, 12, 0.6f, 18), new Point(1, 0));
            int middle = Reservation.Side * (Reservation.Side / 2) + Reservation.Side / 2;
            float Join(bool cut)
            {
                var bays = new System.Collections.Generic.List<Bay>();
                for (int radius = 0; radius <= 12; radius++)
                for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) != radius) continue;
                    if (cut && radius == 7 && Math.Abs(x) > 1) continue;
                    byte band = (byte)Math.Max(1, 5 - Math.Max(0, radius - 1) / 2);
                    bays.Add(new Bay(middle + z * Reservation.Side + x, band, 1, (ushort)(8 * radius)));
                }
                return new Reservation(land, Reservation.Center(middle), bays.ToArray()).Join;
            }
            float intact = Join(false), cut = Join(true);
            Require(MathF.Abs(intact - 54.4f) < 0.001f && MathF.Abs(cut - 22.4f) < 0.001f,
                    $"Allocation bottleneck ignored an interior cut ({intact} m, {cut} m)");
        }

        static void Cancel(Chart existing)
        {
            byte[] original = existing.Encode();
            foreach (string stop in new[] { "", "Weathering", "2/2", "Sealing" })
            {
                using var cancel = new CancellationTokenSource();
                if (stop.Length == 0) cancel.Cancel();
                bool stopped = false;
                try
                {
                    Surveyor.Create(existing.First.Seed, phase =>
                    {
                        Require(!cancel.IsCancellationRequested, "Progress reported after cancellation");
                        if (phase.Contains(stop)) cancel.Cancel();
                    }, cancel.Token);
                }
                catch (OperationCanceledException e) when (e.CancellationToken == cancel.Token)
                {
                    stopped = true;
                }
                Require(stopped && existing.Encode().SequenceEqual(original), "Uncancelled or partial chart at " + stop);
            }
            Console.WriteLine("Cancellation before, during each survey and before sealing preserved the prior chart.");
        }

        // One seasonal change, fixed alignment, catchment, fields, addresses
        // and number of days. Reuse the actual yield and succession rules.
        static void Rainfall(SurveyedIsland island)
        {
            var wet = island.Land;
            var dry = Watershed.Build(island.Seed, wet.Scale, 0.5f, _ => { }, CancellationToken.None);
            double sum = 0, changed = 0;
            int drier = 0;
            for (int k = 0; k < Terrain.Length; k++)
            {
                var a = wet.Cells[k];
                var b = dry.Cells[k];
                Require(a.Rock == b.Rock && a.Resistance == b.Resistance && a.Bed == b.Bed &&
                        a.Stage == b.Stage && a.Catchment == b.Catchment && a.Exposure == b.Exposure,
                        "Seasonal rain moved the watershed");
                if (a.Moisture > b.Moisture) drier++;
                sum += a.Current.Length;
                changed += b.Current.Length;
            }
            Require(sum > changed && changed > 0 && drier > 100, "No response to reduced rain");
            // Mounted charts keep the finished deck, which can be wider
            // and higher than the original crossing. Recover the actual
            // inlet and bank proposal before replaying either harvest.
            var atlas = island.Atlas;
            var offers = Coast.Rank(wet, island.Region, default);
            var route = Labyrinth.World.Approach.Find(offers, atlas.Land, atlas.Plants, atlas.Animals)
                .Single(r => r.Inlet.Frame.North.Equals(island.Frame.North));
            var s = route.ForSettlement(atlas.Land, atlas.Regrowth, atlas.Wildlife, atlas.Ruins)
                .Single(o => o.Id == island.Site.Id);
            // A dry season can reduce the current and the harvest. Keep
            // the charter flood lines, soil and bank diagonals in place.
            // Rebuilding them can admit a previously flooded foundation.
            Terrain Season(float rain)
            {
                var c = wet.Climate;
                var climate = new Climate(rain, c.Latitude, c.DaylightHours, c.Humidity, c.HeatC);
                var land = new Terrain(wet.Seed, wet.Scale, climate, wet.Wind);
                Array.Copy(wet.Cells, land.Cells, Terrain.Length);
                if (wet.ChannelBanks) land.FitBanks(atlas.Land.Cells.ToArray());
                for (int i = 0; i < Terrain.Length; ++i)
                {
                    land.Cells[i].Vx = dry.Cells[i].Vx;
                    land.Cells[i].Vz = dry.Cells[i].Vz;
                }
                return land;
            }
            var season = Season(dry.Climate.RainMm);
            var wheel = island.Natural(s.Wheel);
            var low = season.Sample(island.Frame, s.Wheel);
            float reduced = s.Power * low.Flow.Length / wheel.Flow.Length;
            var site = new Offer(s.Frame, s.Landing, s.Wheel, s.Bridge, s.Id, s.Score, s.Fisheries, s.Shelter, reduced, s.Gap, s.Harbor.Bays, s.Harbor.Davits);
            // A bad harvest happens after the old road was cut. Hold its
            // bearing, the established soil and the existing jobs' resource
            // sites constant. Replay the same founding rules as the worker.
            var early = new Plan(wet, island.Region, route.Inlet, offers.Count, new System.Collections.Generic.List<string>());
            var built = BeforeTime.Raise(early, atlas.Land, atlas.Plants, atlas.Animals, default);
            AfterTime.Age(early, atlas.Land, atlas.Plants, atlas.Animals, built, default);
            var control = early.Settle(s);
            var charter = new TownSurvey(control, atlas.Land, atlas.Regrowth, atlas.Wildlife, atlas.Ancients, atlas.Ruins);
            Settlement.Found(charter, default);
            Require(control.Plots.SequenceEqual(island.Plots) && control.Farm.Crop.Equals(island.Farm.Crop) &&
                    control.Port.Bridge.Equals(island.Port.Bridge) && control.Port.Well.Equals(island.Port.Well) &&
                    control.History.SequenceEqual(island.History),
                    "The original shore did not reproduce the town before the seasonal change");
            TownSurvey Harvest(Terrain weather)
            {
                var plan = new Plan(weather, island.Region, site, offers.Count, early.Failures, early.Settle(site).Ground)
                { Works = early.Works };
                plan.Walls.AddRange(early.Walls);
                var town = new TownSurvey(plan, atlas.Land, atlas.Regrowth, atlas.Wildlife, atlas.Ancients, atlas.Ruins);
                Settlement.Found(town, default);
                Require(plan.Farm.Crop.Equals(island.Farm.Crop) && plan.Plots.Take(6).SequenceEqual(island.Plots.Take(6)) &&
                        town.Garden.Equals(charter.Garden) && plan.Port.Bridge.Equals(control.Port.Bridge) &&
                        plan.Port.Well.Equals(island.Port.Well) && town.Sites.Single(x => x.Kind == Feature.Well)
                            .Equals(charter.Sites.Single(x => x.Kind == Feature.Well)) &&
                        town.Harvest == charter.Harvest && plan.History.Count == island.History.Count,
                        "An isolated harvest change moved the charter, well, garden, bridge or field");
                return town;
            }
            var harvest = Harvest(season);
            // A single farmer can gather five sacks. Both crops can exceed
            // that limit. Remove local rain at the same upstream flow as a
            // separate control that must reduce the actual sacks booked.
            var failed = Harvest(Season(0));
            float Crop(Terrain weather) => charter.Harvest * 36 * MathF.Min(1.15f, weather.Climate.RainMm / 150f);
            int Sacks(TownSurvey town)
            {
                var plan = town.Plan;
                float kitchen = MathF.Min(3, town.Crop(town.Garden) * 7);
                float milled = MathF.Min(Crop(plan.Land), 4 + plan.Site.Power * 1.5f);
                foreach (var census in plan.History)
                {
                    var hands = town.Jobs.Take(census.Occupied);
                    float picked = MathF.Min(milled, hands.Count(x => x.Job == Livelihood.Farmer) * 5);
                    int gardens = hands.Count(x => x.Job == Livelihood.Gardener);
                    Require(census.Grain == Geometry.Round(picked + gardens * kitchen),
                            "The recorded sacks did not follow the crop, mill and available labour");
                }
                return plan.History.Sum(c => c.Grain);
            }
            int before = Sacks(charter), after = Sacks(harvest), loss = Sacks(failed);
            int families = island.History.Sum(c => c.Occupied), now = harvest.Plan.History.Sum(c => c.Occupied);
            Console.WriteLine($"Seasonal fork {island.Seed} rain={wet.Climate.RainMm}/{dry.Climate.RainMm}mm, " +
                $"wheel={s.Power:F2}/{reduced:F2}kW, well={island.Port.Well} fixed, " +
                $"field={Crop(wet):F2}/{Crop(season):F2} sacks before labour, grain={before}/{after} sacks, " +
                $"no local rain={loss}, occupied seasons={families}/{now}.");
            Require(reduced < s.Power && Crop(season) < Crop(wet) && after <= before && loss < after,
                    "Missing seasonal response in power or food");
            var second = Surveyor.Survey(island.Seed, 1, null, CancellationToken.None, 0.5f);
            var aTown = (ISettlement)island;
            var bTown = (ISettlement)second;
            Require(aTown.Farm.Farmer == bTown.Farm.Farmer, "Rain reassigned the farmer's identity");
            int common = Math.Min(aTown.Homes.Count, bTown.Homes.Count);
            if (common == 0)
            {
                // Residents can leave. The charter buildings and the sea
                // connection must still exist for the returning player.
                ISettlement vacant = aTown.Homes.Count == 0 ? aTown : bTown;
                Require(vacant.Plots.Count >= 6 && vacant.Port.Abandoned &&
                        vacant.Port.Supplier == Supplier.TradingBoat && vacant.Port.Stock > 0 &&
                        vacant.Attendant < 0 && vacant.Port.Harbor.Ship.Finite,
                        "A collapsed town lost shelter or remaining trade");
            }
            int moved = 0;
            for (int id = 0; id < common; id++)
            {
                var a = aTown.Homes[id];
                var b = bTown.Homes[id];
                Require(a.Plot == b.Plot && (id >= 6 || a.Work == b.Work), "Address or charter reordered");
                if (aTown.Frame.ToGeographic(a.Door).Distance(bTown.Frame.ToGeographic(b.Door)) > 0.01f) moved++;
            }
            var roots = island.Trees.ToDictionary(t => t.Identity, t => island.Frame.ToGeographic(t.At));
            int retained = 0;
            foreach (var tree in second.Trees)
            {
                if (!roots.TryGetValue(tree.Identity, out var at)) continue;
                Require(second.Frame.ToGeographic(tree.At).Distance(at) < 0.001f, "Reroll of a surviving stem");
                retained++;
            }
            Console.WriteLine($"Occupied fork {island.Seed} keeps {retained} stem identities in place, " +
                $"moves {moved}/{common} addresses, occupied homes {aTown.Homes.Count} to {bTown.Homes.Count}.");
            Require(retained > 0 && (moved > 0 || aTown.Homes.Count != bTown.Homes.Count),
                    "Reduced rain had no local effect or rerolled the population");
        }
    }
}
