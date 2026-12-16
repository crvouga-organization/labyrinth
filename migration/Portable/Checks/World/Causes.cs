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
            var s = island.Site;
            var wheel = island.Natural(s.Wheel);
            var low = dry.Sample(island.Frame, s.Wheel);
            float reduced = s.Power * low.Flow.Length / wheel.Flow.Length;
            var site = new Offer(s.Frame, s.Landing, s.Wheel, s.Bridge, s.Id, s.Score, s.Fisheries, s.Shelter, reduced, s.Gap);
            var plan = new Plan(dry, island.Region, site, island.Offers, new System.Collections.Generic.List<string>())
            {
                Farm = island.Farm
            };
            Settlement.History(plan);
            int before = island.History.Sum(c => c.Grain), after = plan.History.Sum(c => c.Grain);
            int families = island.History.Sum(c => c.Occupied), now = plan.History.Sum(c => c.Occupied);
            Console.WriteLine($"Seasonal fork {island.Seed} rain={wet.Climate.RainMm}/{dry.Climate.RainMm}mm, " +
                $"wheel={s.Power:F2}/{reduced:F2}kW, grain={before}/{after} sacks, occupied seasons={families}/{now}.");
            Require(reduced < s.Power && after < before && families != now, "Missing supply or livelihood response");
        }
    }
}
