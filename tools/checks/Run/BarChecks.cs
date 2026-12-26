using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Check the actual geometry at the earliest interpolated frame a
        // body can enter, including a release by the waking maze.
        static void CheckGrilles(IIsland island, RunPlan plan, bool log)
        {
            var poses = new List<(PuzzleMesh Mesh, int Kind, Matrix4x4 At)>();
            for (int i = 0; i < plan.Bars.Count; i++)
            {
                var bar = plan.Bars[i];
                var wall = bar.Wall;
                var p = plan.Puzzles[bar.Puzzle];
                var stage = new PuzzleStage(plan, bar.Puzzle, island);
                var run = new RunState(plan);
                var live = run.Puzzles[bar.Puzzle];
                int count = plan.Bars.Count(b => b.Puzzle == bar.Puzzle);
                Require(stage.Shapes().Contains((PuzzleMesh.DrawLine, 0)), "missing draw line mesh");
                Vector3 Stone()
                {
                    poses.Clear();
                    stage.Pose(plan, live, 0, 0, poses);
                    var stone = poses.Single(t => t.Mesh == PuzzleMesh.Stele).At;
                    var tails = poses.Where(t => t.Mesh == PuzzleMesh.DrawLine).ToList();
                    Require(tails.Count == count, "a bar has lost its draw line");
                    foreach (var tail in tails)
                    {
                        var delta = tail.At.Translation - stone.Translation;
                        Require(Math.Abs(delta.Y - .81f) < .001f && delta.Length() < .9f, "detached draw line");
                    }
                    return stone.Translation;
                }
                stage.Settle(live);
                Vector3 seated = Stone();
                float release = 1;
                foreach (bool wake in new[] { false, true })
                {
                    run = new RunState(plan);
                    live = run.Puzzles[bar.Puzzle];
                    live.Solved = !wake;
                    run.Awake = wake;
                    bool opened = false;
                    for (int tick = 0; tick < PuzzleLive.Settling; tick++)
                    {
                        float before = run.Sunk(i);
                        if (wake) run.AwakeTicks++; else live.Timer++;
                        stage.Settle(live);
                        Vector3 expected = seated + Vector3.UnitY * (wake ? 0 : Fittings.BarDrop * run.Sunk(i) / 4);
                        Require(Vector3.Distance(Stone(), expected) < .001f, $"counterweight drift on {island.Seed} at {tick}");
                        for (int j = 0; j < plan.Bars.Count; j++)
                            if (!wake && plan.Bars[j].Puzzle != bar.Puzzle)
                                Require(run.Barred(j), "unrelated lock released");
                        if (run.Barred(i) || opened) continue;
                        opened = true;
                        release = Math.Min(release, before);
                    }
                    Require(!run.Barred(i), "grille stuck");
                }

                var mesh = Fittings.Bars(wall, island);
                float high = 0, low = 0, worst = float.NegativeInfinity;
                foreach (var vertex in mesh.Vertices)
                {
                    var v = vertex.Position;
                    float ground = island.Sample(wall.At + new Point(v.X, v.Z)).Y - wall.Y;
                    high = Math.Max(high, ground);
                    low = Math.Min(low, ground);
                    worst = Math.Max(worst, v.Y - ground - release * Fittings.BarDrop);
                }
                Require(worst <= 0 && worst > -.18f, $"seed {island.Seed} {p.Kind} released tip {worst:F3} m");
                if (log)
                {
                    var slab = plan.Spots.Single(s => s.Link == bar.Puzzle && s.Kind == SpotKind.Riddle && s.Arg == 0);
                    Console.WriteLine($"{island.Seed} {p.Kind} court {p.At}, slab {slab.At} from {slab.At + slab.Facing * 2}, " +
                        $"bars {wall.At} from {wall.At - wall.Normal * 3}, grade span {high-low:F3} m, released tip {worst:F3} m");
                }
            }
        }
    }
}
