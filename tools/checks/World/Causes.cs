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
            var wheel = island.Natural(s.Wheel);
            var low = dry.Sample(island.Frame, s.Wheel);
            float reduced = s.Power * low.Flow.Length / wheel.Flow.Length;
            var site = new Offer(s.Frame, s.Landing, s.Wheel, s.Bridge, s.Id, s.Score, s.Fisheries, s.Shelter, reduced, s.Gap);
            // A bad harvest happens after the old road was cut. Hold its
            // bearing, the established soil and the existing jobs' resource
            // sites constant. Replay the same founding rules as the worker.
            var early = new Plan(wet, island.Region, route.Inlet, offers.Count, new System.Collections.Generic.List<string>());
            var built = BeforeTime.Raise(early, atlas.Land, atlas.Plants, atlas.Animals, default);
            AfterTime.Age(early, atlas.Land, atlas.Plants, atlas.Animals, built, default);
            var control = early.Settle(s);
            Settlement.Found(new TownSurvey(control, atlas.Land, atlas.Regrowth, atlas.Wildlife,
                                             atlas.Ancients, atlas.Ruins), default);
            Require(control.Plots.SequenceEqual(island.Plots) && control.Farm.Crop.Equals(island.Farm.Crop) &&
                    control.Port.Bridge.Equals(island.Port.Bridge) && control.History.SequenceEqual(island.History),
                    "The original shore did not reproduce the town before the seasonal change");
            var plan = new Plan(dry, island.Region, site, offers.Count, early.Failures, early.Ground)
            { Works = early.Works };
            plan.Walls.AddRange(early.Walls);
            var town = new TownSurvey(plan, atlas.Land, atlas.Regrowth, atlas.Wildlife, atlas.Ancients, atlas.Ruins);
            Settlement.Found(town, default);
            Require(plan.Farm.Crop.Equals(island.Farm.Crop) && plan.Plots.Take(6).SequenceEqual(island.Plots.Take(6)),
                    "An isolated harvest change moved the charter addresses or planted field");
            int before = island.History.Sum(c => c.Grain), after = plan.History.Sum(c => c.Grain);
            int families = island.History.Sum(c => c.Occupied), now = plan.History.Sum(c => c.Occupied);
            Console.WriteLine($"Seasonal fork {island.Seed} rain={wet.Climate.RainMm}/{dry.Climate.RainMm}mm, " +
                $"wheel={s.Power:F2}/{reduced:F2}kW, grain={before}/{after} sacks, occupied seasons={families}/{now}.");
            // Imports can cover a short harvest without evicting a household.
            // Population is checked after the ecological fork below.
            Require(reduced < s.Power && after < before && plan.History.Count == island.History.Count,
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
                        vacant.Attendant < 0 && new Harbor(vacant.Port.Landing).Ship.Finite,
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
