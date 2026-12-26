using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class CoverSurvey
    {
        // Static footprints are a property of the island and its run.
        // A boot can strike outside the camera, before the scatterer has
        // ever visited that tile. Only the cover layer adds loose stones.
        internal sealed class GroundSpace
        {
            static readonly ConditionalWeakTable<RunPlan, GroundSpace> runs = new ConditionalWeakTable<RunPlan, GroundSpace>();
            internal static GroundSpace For(IIsland island, RunPlan plan)
            {
                if (plan == null) return new GroundSpace(island, null);
                if (!runs.TryGetValue(plan, out var space)) return Load(island, plan);
                return ReferenceEquals(space.island, island) ? space : new GroundSpace(island, plan);
            }

            static GroundSpace Load(IIsland island, RunPlan plan) =>
                runs.GetValue(plan, key => new GroundSpace(island, key));

            readonly IIsland island;
            readonly Harbor harbor;
            readonly IslandRelief relief;
            readonly Maze maze;
            internal readonly Footpaths Paths;
            readonly Dictionary<long, List<(Block Wall, float Pad)>> walls = new Dictionary<long, List<(Block, float)>>();
            readonly Dictionary<long, List<(Point At, float Radius)>> discs = new Dictionary<long, List<(Point, float)>>();

            GroundSpace(IIsland island, RunPlan plan)
            {
                this.island = island;
                harbor = island.Port.Harbor;
                relief = IslandRelief.For(island);
                maze = Maze.For(island);
                foreach (var plot in island.Plots)
                {
                    Mark(plot.Walls, .10f);
                    Mark(plot.Door, .75f);
                }
                foreach (var wall in island.Walls) Mark(wall, .04f);
                var port = island.Port;
                Mark(port.Bridge, .2f);
                Mark(port.Well, Wellhead.Apron); Mark(port.Beacon, 2.2f); Mark(port.Market, 1.6f); Mark(port.Wheel, 1.4f);
                foreach (var rock in relief.Rocks) Mark(rock.Center, rock.Radius * .8f);
                // Freestanding plinths do not appear in the maze wall index.
                // Clear only the measured foundation and the last worn steps.
                foreach (var slab in relief.Masonry)
                    if (slab.Pier) Mark(new Block(slab.Center, slab.Half, slab.Top), .11f);
                if (relief.Watch is GateWatch watch)
                {
                    void Tread(Point a, Point b)
                    {
                        int count = 1 + (int)(a.Distance(b) / .25f);
                        for (int i = 0; i <= count; i++) Mark(a + (b - a) * (i / (float)count), GateWatch.Jamb);
                    }
                    Tread(watch.SillAt, watch.Entry);
                    Tread(watch.Entry, watch.RoadEnd);
                }
                foreach (var tree in Woods.For(island, plan).Trunks) Mark(tree.At, tree.Radius * 1.2f);
                if (plan == null) return;
                SetDown(plan);
                Paths = new Footpaths(plan);
            }

            // What a run builds and lays out. A trap, a chest or a puzzle is
            // never lost in the grass.
            void SetDown(RunPlan plan)
            {
                foreach (var b in plan.Built.All)
                    if (b.Kind != BuiltKind.Raft) Mark(new Block(b.At, b.Half, b.Top), .02f);
                foreach (var s in plan.Spots) Mark(s.At, Max(.35f, s.Solid));
                foreach (var s in plan.Spikes) Mark(s.At, Spikes.Half + .2f);
                foreach (var h in plan.Hazards) Mark(h.At, Rules.Clamp(h.Reach, .6f, 2.4f));
                foreach (var mire in plan.Pools) Mark(mire.At, mire.Radius);
            }

            void Mark(Block wall, float pad)
            {
                Point reach = wall.Half + new Point(pad + 1, pad + 1);
                Cover(wall.Center - reach, wall.Center + reach, key => Listed(walls, key).Add((wall, pad)));
            }

            void Mark(Point at, float radius) => Reserve(discs, at, radius);

            // 1 in the open, falling to 0 within a hand of what stands there.
            internal float Room(Point p) => Room(p, Key(p));
            internal float Room(Point p, long key)
            {
                float room = 1;
                if (walls.TryGetValue(key, out var solid))
                    foreach (var (wall, pad) in solid)
                    {
                        float gap = Max(Abs(p.X - wall.Center.X) - wall.Half.X, Abs(p.Z - wall.Center.Z) - wall.Half.Z) - pad;
                        room = Min(room, gap * 3);
                    }
                if (discs.TryGetValue(key, out var round))
                    foreach (var (at, radius) in round) room = Min(room, (at.Distance(p) - radius) * 3);
                return Max(0, room);
            }

            internal bool Built(Point p) =>
                PlantSupport.OnTimber(harbor, p, .1f) || Farmstead.Cultivated(island.Farm, p, .3f) ||
                relief.OnTimber(p, out _) || relief.Cut(p, out _);

            internal float Underfoot(Point p, in Surface ground, float lane)
            {
                float use = Paths?.At(island, p, ground, lane) ?? 0;
                if (use <= 0 || Room(p) <= 0 || Built(p) || maze != null && maze.Contains(p)) return 0;
                return use;
            }
        }
    }
}
