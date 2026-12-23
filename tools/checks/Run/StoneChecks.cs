using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Each area of the maze has stone of its own. The shader finds it in a
        // map, and whoever fights under the king has to find the wall where
        // the rules put it.
        static void CheckStone(IIsland island, RunPlan plan, IReadOnlyList<Labyrinth.Rendering.Fittings.Bed> beds)
        {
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

            CheckFlags(island, plan);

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

        static string CheckFlags(IIsland island, RunPlan plan)
        {
            // Boots stand on the ground and not on the drawing of a floor.
            float proud = 0, sunk = 0;
            int paved = 0, asked = 0, wrong = 0;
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
                // An edge is cut as deep as what lies beside it, so the floor is
                // asked on both sides of every edge and at its corners. It has
                // to answer as if it had gone through all of its flags.
                void Ask(float a, float b)
                {
                    float found = floor.Ground(a, b);
                    foreach (var flag in floor.Flags) if (flag.Holds(a, b)) { found = flag.Top(a, b); break; }
                    asked++;
                    if (floor.Over(a, b) != found) wrong++;
                }
                foreach (var flag in floor.Flags)
                    foreach (float off in new[] { -.03f, -.004f, 0, .004f, .03f })
                        foreach (float t in new[] { 0, .37f, 1 })
                        {
                            float a = flag.A0 + (flag.A1 - flag.A0) * t, b = flag.B0 + (flag.B1 - flag.B0) * t;
                            Ask(flag.A0 + off, b); Ask(flag.A1 + off, b); Ask(a, flag.B0 + off); Ask(a, flag.B1 + off);
                        }
            }
            Require(proud <= .0405f && sunk >= -.02f, $"seed {island.Seed} draws the flags of {paved} courts up to {proud * 100:F1} cm over the ground and {-sunk * 100:F1} cm under it");
            Require(wrong == 0, $"seed {island.Seed} finds the wrong flag at {wrong} of {asked} places");
            return $"seed {island.Seed} ({plan.Theme}): {paved} paved courts, asked at {asked} places";
        }
    }
}
