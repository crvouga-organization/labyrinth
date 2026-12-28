using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckBayIndex(Maze maze)
        {
            // Read the original bay numbers independently of the grid.
            // A point exactly halfway between bays rounds to the even
            // coordinate, including on the negative side of the island.
            var bays = new Dictionary<(int, int), int>();
            for (int i = 0; i < maze.Bays.Count; i++)
            {
                var p = maze.Bays[i].At;
                bays.Add(((int)(p.X / Maze.Pitch), (int)(p.Z / Maze.Pitch)), i);
            }
            void Check(Point p)
            {
                var cell = ((int)MathF.Round(p.X / Maze.Pitch), (int)MathF.Round(p.Z / Maze.Pitch));
                bool inside = bays.TryGetValue(cell, out int bay);
                Require(maze.Find(p) == (inside ? bay : -1) && maze.Contains(p) == inside,
                    "the bay index changed a court or filled an empty square");
            }
            foreach (var bay in maze.Bays)
            {
                Check(bay.At);
                foreach (var way in Maze.Ways)
                {
                    var edge = bay.At + way * (Maze.Pitch / 2);
                    Check(edge); Check(edge - way * .001f); Check(edge + way * .001f);
                    Check(edge + way.Right * (Maze.Pitch / 2));
                }
            }
        }

        // Read the accepted walls directly. Every originally reachable
        // court still needs a path home, including the blind returns.
        static void CheckWaysHome(RunPlan plan, bool fallen)
        {
            var maze = plan.Maze;
            var shut = new HashSet<(int, int)>();
            if (fallen)
            {
                foreach (var wall in plan.Falls) shut.Add((wall.From, wall.To));
                foreach (var wall in plan.Risers) shut.Add((wall.From, wall.To));
            }
            var steps = new Dictionary<int, int> { [maze.Entry] = maze.Entry };
            var queue = new Queue<int>();
            queue.Enqueue(maze.Entry);
            while (queue.Count != 0)
            {
                int bay = queue.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    if (!maze.Open(bay, d)) continue;
                    int n = maze.Beside(bay, d);
                    if (shut.Contains((bay, n)) || shut.Contains((n, bay))) continue;
                    if (steps.TryAdd(n, bay)) queue.Enqueue(n);
                }
            }
            for (int i = 0; i < maze.Bays.Count; i++)
            {
                if (maze.Bays[i].Depth < 0) continue;
                Require(steps.ContainsKey(i), "a moving wall sealed a court");
                var path = plan.Route(i, maze.Entry, fallen: fallen);
                int at = i, k = 0;
                while (at != maze.Entry)
                {
                    Require(k < path.Length && path[k++] == at, "the way home changed at a fork");
                    at = steps[at];
                }
                Require(path.Length == k + 1 && path[k] == at, "the way home missed the entrance");
            }
        }

        static void CheckCourtRows()
        {
            const int side = RunPlan.Cells;
            var walls = new bool[side * side];
            var seen = new bool[walls.Length];
            var line = new int[walls.Length];
            int middle = side / 2;
            for (int row = 0; row < side; row++) walls[row * side + middle] = true;

            // A continuous wall must not let a walk wrap around a row.
            // A single opening at either end connects both halves.
            for (int gap = -1; gap < side; gap++)
            {
                if (gap >= 0) walls[gap * side + middle] = false;
                foreach (int start in new[] { 0, walls.Length - 1 })
                {
                    Array.Clear(seen, 0, seen.Length);
                    RunPlan.SpreadRows(walls, seen, start, line);
                    for (int i = 0; i < seen.Length; i++)
                    {
                        bool sameSide = (i % side < middle) == (start % side < middle);
                        Require(seen[i] == (!walls[i] && (gap >= 0 || sameSide)),
                            "a court row missed a doorway or crossed a wall");
                    }
                }
                if (gap >= 0) walls[gap * side + middle] = true;
            }
        }

        static void CheckPlanSteps(IIsland island)
        {
            var plan = RunPlan.For(island);
            using (var abandoned = RunPlan.Steps(island, 2).GetEnumerator())
                Require(abandoned.MoveNext() && abandoned.MoveNext(), "no pause in a new plan");
            Require(RunPlan.For(island) == plan, "an abandoned survey replaced the previous plan");

            // Mount a save between steps. Finishing the older request
            // must not replace the plan chosen by the returning crew.
            RunPlan saved;
            using (var late = RunPlan.Steps(island, 2).GetEnumerator())
            {
                Require(late.MoveNext(), "a cancelled plan was retained");
                saved = RunPlan.For(island, 0, RunPlan.First);
                while (late.MoveNext()) { }
            }
            Require(RunPlan.For(island, 0, RunPlan.First) == saved, "a late fit displaced a save");
            int steps = 0;
            foreach (var _ in RunPlan.Steps(island, 0))
            {
                steps++;
                Require(RunPlan.For(island, 0, RunPlan.First) == saved, "an unfinished plan became visible");
            }
            Require(steps > 1 && !RunPlan.Steps(island, 0).Any(), "completed survey did not stay mounted");
            var fitted = RunPlan.For(island);
            var a = plan.Creel;
            var b = fitted.Creel;
            Require(a == null ? b == null : b != null && a.Index == b.Index && a.Bank.Equals(b.Bank) &&
                    a.Wet.Equals(b.Wet) && a.Out.Equals(b.Out) && a.Foot == b.Foot && a.Bed == b.Bed &&
                    a.Water == b.Water && a.Pair == b.Pair && a.Walk.SequenceEqual(b.Walk),
                    "pausing changed the fishing site");
            Require(fitted.Seed == plan.Seed && fitted.Edition == plan.Edition &&
                    fitted.SalvageTrail == plan.SalvageTrail && fitted.WreckGrade.Equals(plan.WreckGrade) &&
                    fitted.Spots.SequenceEqual(plan.Spots) && fitted.Lairs.SequenceEqual(plan.Lairs) &&
                    fitted.Dens.SequenceEqual(plan.Dens) && fitted.Way.SequenceEqual(plan.Way) &&
                    fitted.Trails.Count == plan.Trails.Count, "pausing changed the next voyage");
            for (int i = 0; i < fitted.Trails.Count; i++)
                Require(fitted.Trails[i].SequenceEqual(plan.Trails[i]), "a trail moved between steps");
        }

        static void CheckPitchSurvey(IIsland island, RunPlan plan)
        {
            CheckPlanSteps(island);
            CheckBayIndex(plan.Maze);
            CheckWaysHome(plan, false);
            CheckWaysHome(plan, true);
            CheckCourtRows();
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
            Require(land.Road.Length == road.Count, "road changed length when mounted");
            for (int i = 0; i < road.Count; i++) Require(land.Road[i].Equals(road[i]), "road changed its bends");
            for (int x = -5; x <= 5; x++)
            for (int z = -5; z <= 5; z++)
            {
                var p = plan.Hut.At(.6f * x, .53f * z);
                var surface = island.Sample(p);
                Require(land.Level(p, out float water) == surface.Y && water == surface.Water,
                    "hut foundation disagrees with the surveyed ground or water");
            }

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
