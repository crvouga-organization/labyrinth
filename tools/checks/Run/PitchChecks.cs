using System;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckPitchSurvey(IIsland island, RunPlan plan)
        {
            // Cross an eight-metre tile corner in both directions. The
            // yard has one tree, no other obstruction near its trunk.
            foreach (int sign in new[] { -1, 1 })
            {
                var corner = new Point(24, -24) * sign;
                var diagonal = new Point(1, 1) * sign;
                var trunk = corner - diagonal * .25f;
                var yard = new Voyage.MeasuredIsland(7, trunk - new Point(11, 37), Supplier.Shop);
                var test = new Pitches(yard);
                Require(yard.Trees[0].At.Equals(trunk) && !test.Free(corner + diagonal * .125f, .3f)
                        && test.Free(corner + diagonal * .5f, .3f), "tree clearance changed across a tile corner");
            }

            var land = new Pitches(island);
            var road = island.Road;
            int TestRoad()
            {
                int clear = 0;
                for (int i = 1; i < road.Count; i++)
                {
                    var p = road[i];
                    if (land.Walk(road[i - 1], p) && land.RoadGap(p) < .001f) clear++;
                }
                return clear;
            }

            int count = TestRoad();
            long before = GC.GetAllocatedBytesForCurrentThread();
            int repeated = TestRoad();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(road.Count > 1 && repeated == count && allocated == 0,
                    $"seed {island.Seed} repeated road check found {repeated} of {count} clear segments and allocated {allocated} bytes");

            // Only reservations change while the pitches are assigned.
            var at = plan.Hut.Foot;
            float gap = land.RoadGap(at);
            bool open = land.Free(at, .3f);
            land.Keep(at, .6f);
            Require(open && !land.Free(at, .3f) && land.RoadGap(at) == gap && TestRoad() == count,
                    $"seed {island.Seed} reserving the hut approach changed the road or left a second pitch");

            // A slim traveller can use every surveyed cell that takes
            // the load. Both passes have to agree with the full surface.
            int measured = 0;
            foreach (int bay in new[] { plan.Maze.Entry, plan.Maze.Gate, plan.Maze.Heart })
            {
                Point centre = plan.Maze.Bays[bay].At;
                var court = new Pitches.Court(land, centre);
                for (int z = 0; z <= 30; z++)
                for (int x = 0; x <= 30; x++)
                {
                    var p = centre - new Point(6, 6) + new Point(x, z) * (Maze.Pitch / 30);
                    if (court.Taken(p, .98f, out float bed)) continue;
                    var surface = island.Sample(p);
                    Require(!court.Taken(p, .78f, out float slim) && slim == bed &&
                            bed == surface.Y && surface.Depth <= .3f, "court clearance disagrees with its survey");
                    measured++;
                }
            }
            Require(measured > 0, "no open court cells checked");
        }
    }
}
