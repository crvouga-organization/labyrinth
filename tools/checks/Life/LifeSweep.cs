using System;
using System.Diagnostics;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // These vary the population and weather on the same measured fixture,
        // not the coastline or a collection of compiled Unity charts.
        static void LifeSweep(JsonElement reference)
        {
            int total = 0, failures = 0, latest = 0;
            ulong worst = 0;
            int fewest = int.MaxValue;
            void Watch(ulong seed)
            {
                var map = new FieldIsland(reference, seed: seed);
                var v = new Village(map);
                var crew = new[] { LifeWitness(map, new Harbor(map.Port.Landing).Seat(0)) };
                var rest = new bool[v.Sheep.Length];
                var beds = new int[v.Residents.Length];
                var worked = new bool[beds.Length];
                int feed = 0, harvest = 0, mill = 0, incidents = 0, last = 0, staffed = 0;
                int missed = 0, ate = 0, watered = 0, deliveries = 0;
                do
                {
                    LifeTick(map, v, crew);
                    foreach (var e in v.Events)
                    {
                        if (e.Cue == LifeCue.Rack) feed = (int)e.Tick;
                        if (e.Cue == LifeCue.Cut) harvest = (int)e.Tick;
                        if (e.Cue == LifeCue.Deliver)
                        {
                            deliveries++;
                            if (e.Id == v.Farmer && e.Goods == Goods.Grain && mill == 0) mill = (int)e.Tick;
                        }
                        if (e.Cue == LifeCue.Blocked || e.Cue == LifeCue.Miss) incidents++;
                    }
                    foreach (var r in v.Residents)
                    {
                        if (r.Job == Job.Tend && v.Clock < Rules.Dusk)
                        {
                            worked[r.Id] = true;
                            if (r.Id == v.Attendant && r.Position.Distance(map.Port.Seller) < 0.2f) staffed++;
                        }
                        if (r.InBed && v.Clock >= Rules.Dusk && beds[r.Id] == 0)
                            beds[r.Id] = last = (int)v.Tick;
                    }
                    if (v.Clock >= Rules.Dusk)
                        foreach (var s in v.Sheep)
                            if (s.Pose == SheepPose.Rest && s.Position.Distance(s.Bed) < 0.15f) rest[s.Id] = true;
                } while (v.Clock != 0 && v.Tick < 3 * Rules.Day);
                foreach (var r in v.Residents)
                {
                    missed += r.Misses;
                    if (r.Meals > 0) ate++;
                }
                int hay = 0;
                foreach (var s in v.Sheep) { watered += s.Drinks; hay += s.FedGrams; }
                bool ok = v.Clock == 0 && feed > 0 && harvest > feed && mill > harvest && v.Meals > 0 &&
                          Array.TrueForAll(rest, x => x) && Array.TrueForAll(beds, t => t > 0 && t <= Rules.Night) &&
                          Array.TrueForAll(worked, x => x) && staffed >= Rules.Hz && watered > 0 && hay > 0;
                Console.WriteLine($"population {seed} fed {feed} cut {harvest} mill {mill} deliveries {deliveries} " +
                    $"incidents {incidents} misses {missed} ate {ate} watered {watered} rack {hay} g last bed {last} ok {ok}");
                if (!ok)
                {
                    failures++;
                    foreach (var r in v.Residents)
                        if (beds[r.Id] == 0 || beds[r.Id] > Rules.Night || !worked[r.Id])
                            Console.WriteLine($"  worker {r.Id} {r.Position} {r.Job} {r.Errand} for {r.Destination}, " +
                                              $"load {r.LoadKg}, worked {worked[r.Id]}, bed {beds[r.Id]}, delayed {r.DelayedTicks}");
                    foreach (var s in v.Sheep)
                        if (!rest[s.Id]) Console.WriteLine($"  sheep {s.Id} {s.Position} {s.Pose} for {s.Destination}");
                }
                total++;
                if (last > latest) { latest = last; worst = seed; }
                fewest = Math.Min(fewest, deliveries);
            }
            for (ulong i = 0; i <= 33; i++) Watch(i);
            Watch(ulong.MaxValue);
            Watch(11701942689014703371UL);
            Watch(8855171543200642651UL);
            Console.WriteLine($"synthetic census sweep {total} runs, fewest {fewest} deliveries, latest bed {latest} " +
                              $"on {worst}, failures {failures}");
            Require(failures == 0, "synthetic population sweep failures");

            // On this river bend three workers accepted journeys that looked
            // short across the water, then missed nightfall by up to 1,775 ticks.
            var bend = Surveyor.Survey(28, 1, null, default);
            Require(WatchVillage(bend, replayAfternoon: true), "river crossings kept workers from reaching home");
        }

        static void LifeProfile(IIsland map)
        {
            var v = new Village(map);
            var ground = new Ground(map, v.Farmer >= 0);
            Sailor Stand(Point at)
            {
                Point p = ground.Stand(at, map.Port.Center - at, 0.335f, 2);
                var witness = LifeWitness(map, p);
                witness.Y = ground.Height(p);
                return witness;
            }
            var crew = new[] { Stand(map.Port.Market + new Point(0, 1.40f)),
                               Stand(map.Port.Well + new Point(1.4f, 0)),
                               Stand(v.Farmer >= 0 ? map.Farm.Pasture + new Point(3, 1) : map.Port.Landing),
                               Stand(map.Port.Exit + new Point(2.2f, 1.4f)) };
            const int warmup = 15 * Rules.Hz;
            var samples = new long[5 * 60 * Rules.Hz];
            for (int i = 0; i < warmup; i++) LifeTick(map, v, crew);
            int missed = 0, aboveFrame = 0, slow = 0;
            long alloc = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < samples.Length; i++)
            {
                long start = Stopwatch.GetTimestamp();
                LifeTick(map, v, crew);
                samples[i] = Stopwatch.GetTimestamp() - start;
                if (samples[i] > Stopwatch.Frequency / 60) aboveFrame++;
                if (samples[i] > Stopwatch.Frequency / Rules.Hz) missed++;
                if (samples[i] > samples[slow]) slow = i;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - alloc;
            Array.Sort(samples);
            double Ms(int percentile) => samples[(samples.Length - 1) * percentile / 100] * 1000d / Stopwatch.Frequency;
            Console.WriteLine($"offscreen Life only, island {map.Seed}, four simulated seats, " +
                $"{warmup} warm ticks, {samples.Length} ticks, " +
                $"p50/p95/p99/max {Ms(50):F3}/{Ms(95):F3}/{Ms(99):F3}/{Ms(100):F3} ms, " +
                $"slowest tick {slow + warmup + 1}, {aboveFrame} over 16.67 ms, {missed} over 33.33 ms, {bytes} B managed");
            Require(Ms(99) < 1000d / Rules.Hz, "headless population exceeded the entire server tick at p99");
        }
    }
}
