using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Compare every instance, its part and the level chosen from the
        // same eye. Tile insertion order can change after a return trip.
        static void CheckCoverStream(IIsland island, RunPlan plan, Stones stones)
        {
            static List<Strewn>[] Bins() =>
                Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
            CoverScatter New() => new CoverScatter(island, new CoverSurvey(island,plan),stones);
            V Eye(Point p) => new V(p.X,island.Sample(p).Y + 1.6f,p.Z);
            Func<V,float,bool> around = (_,_) => true;
            static (int Bin, Strewn Item)[] Snapshot(List<Strewn>[] bins) =>
                bins.SelectMany((b,k) => b.Select(t => (Bin:k, Item:t))).OrderBy(p => p.Bin)
                    .ThenBy(p => p.Item.At.X).ThenBy(p => p.Item.At.Z).ThenBy(p => p.Item.At.Y)
                    .ThenBy(p => p.Item.Size).ThenBy(p => p.Item.Yaw).ToArray();

            Point landing = island.Port.Landing, road = island.Road[island.Road.Count / 2];
            var full = New();
            var sorted = Bins();
            Require(full.Follow(landing,int.MaxValue),"The landing did not settle in one unlimited pass");
            var laid = full.All.ToArray();
            full.Choose(Eye(landing),around,sorted);
            var home = Snapshot(sorted);
            full = New();
            Require(full.Follow(road,int.MaxValue),"The road did not settle in one unlimited pass");
            full.Choose(Eye(road),around,sorted);
            var away = Snapshot(sorted);

            int peak = 0;
            foreach (int budget in new[] { 95, 96, 97, 192, 1024, 4096 })
            {
                var scatter = New();
                bool Step(Point p)
                {
                    bool done = scatter.Follow(p,budget);
                    peak = Math.Max(peak,scatter.Retained);
                    Require(peak <= 49,"A moving eye left unfinished ground cover behind");
                    return done;
                }
                void Settle(Point p, (int Bin, Strewn Item)[] expected)
                {
                    int n = 0;
                    while (!Step(p)) Require(++n < 350,$"Cover stalled on {island.Seed} at {p} with {budget} cells");
                    V eye = Eye(p);
                    scatter.Choose(eye,around,sorted);
                    Require(expected.SequenceEqual(Snapshot(sorted)),
                            $"The stream changed visible ground cover on {island.Seed} at {p} with {budget} cells");
                    int capacity = sorted.Sum(list => list.Capacity);
                    void Rest()
                    {
                        for (int frame = 0; frame < 32; frame++)
                        {
                            Require(scatter.Follow(p,budget),"Resting disturbed a settled bed");
                            scatter.Choose(eye,around,sorted);
                        }
                    }
                    Rest();
                    long bytes = MeasuredBytes(Rest);
                    Require(bytes == 0 && sorted.Sum(list => list.Capacity) == capacity &&
                            expected.SequenceEqual(Snapshot(sorted)),
                            $"Resting changed the cover or allocated {bytes} bytes on {island.Seed} with {budget} cells");
                }

                Settle(landing,home);
                Require(laid.SequenceEqual(scatter.All),
                        $"Some growth repeated underfoot on {island.Seed} with {budget} cells");
                for (int i = 1; i < 150; i++) Step(landing + (road - landing) * (i / 150f));
                Settle(road,away);
                // Repeated interruptions with no chance to finish a ring.
                // Cross enough distinct tiles to exceed the cache budget.
                for (int i = 0; i < 55; i++)
                {
                    int x = (13 * i) % SurveyGrid.Chunks, z = (7 * i + i / SurveyGrid.Chunks) % SurveyGrid.Chunks;
                    Step(island.Frame.ToWorld(SurveyGrid.Corner(x + z * SurveyGrid.Chunks)));
                }
                Settle(landing,home);
            }
            Console.WriteLine($"island {island.Seed}: 95/96/97/192/1024/4096 cells matched unlimited planting " +
                              $"at landing ({home.Length}), road ({away.Length}) and return, peak {peak} tiles, no idle allocations");
        }
    }
}
