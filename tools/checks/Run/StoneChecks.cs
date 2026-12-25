using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Matrix = System.Numerics.Matrix4x4;
using Court = Labyrinth.Rendering.Fittings;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Work each inlet from empty. Watch the other wheels, then mount
        // the settled state as a guest would. No replayed hand on the valve.
        static void CheckFloat(IIsland island, RunPlan plan, int index)
        {
            var p = plan.Puzzles[index];
            var stage = new PuzzleStage(plan, index, island);
            var parts = new List<(PuzzleMesh Mesh, int Kind, Matrix At)>();
            var cue = new List<PuzzleCue>();
            Matrix[] Show(PuzzleLive live)
            {
                parts.Clear();
                stage.Pose(plan, live, 0, 0, parts);
                return parts.Where(x => x.Mesh == PuzzleMesh.Valve).Select(x => x.At).ToArray();
            }
            for (int i = 0; i < Puzzles.Valves; i++)
            {
                if (Puzzles.Pour(p, i) <= 0) continue;
                var live = new PuzzleLive(p);
                stage.Settle(live);
                var still = Show(live);
                float dry = parts.Single(x => x.Mesh == PuzzleMesh.Float).At.M42;
                Puzzles.Use(p, live, i, cue);
                stage.Follow(live, .01f);
                stage.Follow(live, .18f);
                var moving = Show(live);
                Require(moving.Length == Puzzles.Valves && Enumerable.Range(0, moving.Length)
                    .All(k => (moving[k] != still[k]) == (k == i)), $"seed {island.Seed} moved the wrong valve for {i}");
                stage.Settle(live);
                Require(Show(live).SequenceEqual(still), "A resumed basin replayed the last stroke");
                var surface = parts.Single(x => x.Mesh == PuzzleMesh.Water).At;
                Require(surface == parts.Single(x => x.Mesh == PuzzleMesh.Float).At &&
                    MathF.Abs(surface.M42 - dry - Court.Hand * Puzzles.Pour(p, i)) < .0001f,
                    $"seed {island.Seed} has a float detached from the water");
            }
        }

        static void CheckCourtDetails(IIsland island, RunPlan plan)
        {
            for (int i = 0; i < plan.Puzzles.Count; i++)
                if (plan.Puzzles[i].Kind == PuzzleKind.Basin) CheckFloat(island, plan, i);
            Point entry = plan.Maze.Bays[plan.Maze.Entry].At;
            float floor = island.Sample(entry).Y;
            Require(!Court.LintelClear(island, entry, Maze.Ways[0], 1.5f, floor + 2) &&
                    Court.LintelClear(island, entry, Maze.Ways[0], 1.5f, floor + 4) &&
                    island.Sample(entry).Y == floor, $"seed {plan.Seed} misread lintel clearance");
            foreach (var b in plan.Built.All)
            {
                if (b.Kind != BuiltKind.Ruin) continue;
                float width = 2 * MathF.Max(b.Half.X, b.Half.Z);
                if (width < 1.3f) continue;
                ulong seed = Court.Seeded(plan, b.Bay);
                for (ulong i = 0; i < 8; i++)
                {
                    ulong key = Rules.Stream(seed, i);
                    var left = Court.Spall(width, -width / 2, key);
                    var right = Court.Spall(width, width / 2, key);
                    Require(left.Along < right.Along && left.Size == right.Size && left.Away == right.Away &&
                            left.Along - left.Size >= -width / 2 - .0001f && right.Along + right.Size <= width / 2 + .0001f &&
                            left.Away + left.Size <= .2001f && left.Size * .57f < .081f,
                        $"seed {plan.Seed} spills a collapsed jamb into the opening in court {b.Bay}");
                }
            }
            foreach (int teeth in new[] { 14, 18 })
            {
                float angle = Rules.Unit(plan.Seed, (ulong)teeth) * MathF.PI;
                var a = Court.Pinion(1, teeth, 9, angle);
                var b = Court.Pinion(1, teeth, 9, angle + .4f);
                Require(a.Offset == b.Offset && a.Radius == b.Radius && MathF.Abs(b.Turn - a.Turn - .4f) < .0001f &&
                        MathF.Abs(a.Radius * teeth - 9) < .0001f && a.Offset < 1 + a.Radius &&
                        a.Offset > 1 + a.Radius * (1 - 1.6f / 9) &&
                        MathF.Abs(a.Turn + 1.5f * MathF.PI / 9 - angle - MathF.PI) < .0001f,
                    $"seed {plan.Seed} misses the socket on a {teeth}-tooth wheel");
            }

            var rims = new Dictionary<Point, BrookCorner>();
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var bay = plan.Maze.Bays[i];
                if (bay.Depth < 0 || plan.AreaOf(i) != AreaKind.Flood) continue;
                var water = Court.Torrent(plan, i, island);
                float Y(float x, float z) => island.Sample(bay.At + new Point(x, z)).Y;
                Point down = new Point(Y(-1, 0) - Y(1, 0), Y(0, -1) - Y(0, 1));
                Point push = down.Squared < .002f ? Maze.Ways[i & 3] : down.Unit;
                foreach (var c in water.Corners)
                {
                    Point off = new Point(c.Position.X, c.Position.Z);
                    if (off.Squared == 0)
                        Require(new Point(c.WayX - 128, c.WayZ - 128).Unit.Dot(push) > .999f &&
                                MathF.Abs(c.Position.Y + bay.Y + c.Deep - Y(0, 0) - RunRules.SurgeDeep) < .0001f,
                            $"seed {plan.Seed} draws a different flood from the push in court {i}");
                    if (MathF.Max(MathF.Abs(off.X), MathF.Abs(off.Z)) < Maze.Pitch / 2) continue;
                    Point p = bay.At + off;
                    if (rims.TryGetValue(p, out var other))
                        Require(MathF.Abs(other.Travel - c.Travel) < .0001f && MathF.Abs(other.Across - c.Across) < .0001f &&
                                c.WayX == other.WayX && c.WayZ == other.WayZ, $"seed {plan.Seed} breaks the current at {p}");
                    rims[p] = c;
                }
            }
        }

        // Each area of the maze has stone of its own. The shader finds it in a
        // map, and whoever fights under the king has to find the wall where
        // the rules put it.
        static void CheckStone(IIsland island, RunPlan plan, IReadOnlyList<Labyrinth.Rendering.Fittings.Bed> beds)
        {
            CheckCourtDetails(island, plan);
            byte[] map = MazeStone.Map(plan, island);
            var rocks = MazeStone.Beds(plan, island);
            int known = 0;
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var bay = plan.Maze.Bays[i];
                int at = 4 * ((int)MathF.Floor(bay.At.Z / Maze.Pitch + .5f + MazeStone.Side / 2) * MazeStone.Side + (int)MathF.Floor(bay.At.X / Maze.Pitch + .5f + MazeStone.Side / 2));
                float floor = map[at + 1] + map[at + 2] / 256f - 16;
                Require((map[at] & 15) == (int)plan.AreaOf(i) && (map[at + 3] & 135) == 128 + (int)rocks[map[at] & 15] && MathF.Abs(floor - bay.Y) < .005f,
                    $"seed {island.Seed} reads court {i} as {(AreaKind)(map[at] & 15)} with its floor at {floor:F2} instead of {bay.Y:F2}");
                known++;
            }
            Require(Enumerable.Range(0, map.Length / 4).Count(i => map[4 * i + 3] != 0) == known, $"seed {island.Seed} has stone where nobody built");
            // A court is dim where the survey left a roof on it, and nowhere else.
            int roofed = 0;
            foreach (var slab in IslandRelief.For(island).Masonry)
            {
                if (slab.Kind != Feature.Roof) continue;
                int i = plan.Maze.Find(slab.Center);
                if (i < 0) continue;
                Point p = plan.Maze.Bays[i].At;
                int at = 4 * ((int)MathF.Floor(p.Z / Maze.Pitch + .5f + MazeStone.Side / 2) * MazeStone.Side + (int)MathF.Floor(p.X / Maze.Pitch + .5f + MazeStone.Side / 2));
                Require((map[at + 3] & 8) != 0 && slab.Center.Distance(p) < .1f && MathF.Abs(slab.Half.X - Maze.Pitch / 2) < .01f,
                    $"seed {island.Seed} lights court {i} as if it had no roof");
                float hangs = 3.2f + .4f * (map[at] >> 4), soffit = slab.Bottom - plan.Maze.Bays[i].Y;
                Require(hangs > soffit - .01f && hangs < soffit + .41f, $"seed {island.Seed} hangs the roof of court {i} at {hangs:F2} m instead of {soffit:F2}");
                roofed++;
            }
            Require(Enumerable.Range(0, map.Length / 4).Count(i => (map[4 * i + 3] & 8) != 0) == roofed, $"seed {island.Seed} keeps the light out of a court without a roof");
            Require(rocks[(int)AreaKind.Halls] is Lithology.Limestone or Lithology.Sandstone or Lithology.Tuff, $"seed {island.Seed} sawed {rocks[(int)AreaKind.Halls]} for its halls");

            // Boots stand on the ground and not on the drawing of a floor.
            float proud = 0, sunk = 0;
            int paved = 0;
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var floor = Labyrinth.Rendering.Fittings.Levelled(plan, island, i);
                if (floor == null) continue;
                paved++;
                for (float x = -5.4f; x <= 5.4f; x += .137f)
                for (float z = -5.4f; z <= 5.4f; z += .137f)
                {
                    var at = plan.Maze.Bays[i].At + new Point(x, z);
                    float over = floor.Over(at) - island.Sample(at).Y;
                    proud = MathF.Max(proud, over); sunk = MathF.Min(sunk, over);
                }
            }
            Require(proud <= .0405f && sunk >= -.02f, $"seed {island.Seed} draws the flags of {paved} courts up to {proud * 100:F1} cm over the ground and {-sunk * 100:F1} cm under it");

            // Up to six metres over the ground nothing in his court stands
            // further out than a hand is wide, and his crown hangs over seven.
            float reach = float.MaxValue, crown = float.MaxValue, relief = 0;
            foreach (var bed in beds)
            foreach (var f in new[] { bed.Core, bed.Fine })
            foreach (var v in f.Vertices)
            {
                var at = new Point(v.Position.X + bed.At.X, v.Position.Z + bed.At.Z);
                int i = plan.Maze.Find(at);
                if (i < 0 || plan.AreaOf(i) != AreaKind.Heart) continue;
                // The gear of his gate hangs on the piers that carry it, and a lamp over its lever.
                if (at.Distance(island.Works.Latch) < .8f) continue;
                var gate = at - island.Works.Sluice.Center;
                if (gate.Dot(island.Works.Sluice.Outward) < 1.8f && MathF.Abs(gate.Dot(island.Works.Sluice.Outward.Right)) < 2.7f) continue;
                var off = at - plan.Maze.Bays[i].At;
                float side = MathF.Max(MathF.Abs(off.X), MathF.Abs(off.Z)), over = v.Position.Y + bed.Y - island.Sample(at).Y;
                if (over < 2.2f) continue;
                if (side < 5.2f) reach = MathF.Min(reach, over);
                if (side < 4) crown = MathF.Min(crown, over);
                if (over > 3 && over < 6 && side < 5.34f) relief = MathF.Max(relief, 5.34f - side);
            }
            Require(reach >= 6 && relief <= .12f, $"seed {island.Seed} hangs stone {reach:F2} m over the king's court and cuts it {relief:F2} m deep below that");
            Require(crown >= 7, $"seed {island.Seed} hangs the crown {crown:F2} m over the king's court");
        }
    }
}
