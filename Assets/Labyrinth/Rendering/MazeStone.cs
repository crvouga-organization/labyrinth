using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Each area of the maze was built for something else, by other people and
    // in other stone. The walls came with the island, the areas with the run,
    // so LabyrinthBuilt.hlsl looks up which court a face looks into: one texel
    // to a court, the middle of the island in the middle of the map.
    internal static class MazeStone
    {
        public const int Side = 64;
        const float Low = -16;      // the lowest floor a map can hold, in metres

        // Freshly cut, as a dye. LabyrinthBuilt.hlsl reads the same rocks from _LabRock.
        public static uint Fresh(Lithology rock) => rock switch
        {
            Lithology.Sandstone => 0xad9576, Lithology.Limestone => 0xb5ad99, Lithology.Shale => 0x656a6e, Lithology.Granite => 0x958e8a,
            Lithology.Basalt => 0x525456, Lithology.Tuff => 0xa28e73, _ => 0x9a8d78
        };

        // Metres of two courses, of the shortest stone and what the longest has
        // more, and how far a joint strays. MasonOf in LabyrinthBuilt.hlsl
        // keeps the same. The Heart has no broken wall that asks.
        public static Vector4 Set(AreaKind area) => area switch
        {
            AreaKind.Ruins => new Vector4(.64f, .40f, .42f, .40f), AreaKind.Halls => new Vector4(.90f, 1.02f, 0, .04f),
            AreaKind.Crypt => new Vector4(.50f, .46f, .22f, .30f), _ => new Vector4(.92f, .62f, .52f, .44f)
        };

        // The rock each area was built of. The oldest work was quarried where it
        // stands. For the long halls they wanted stone a saw goes through, and
        // took the kind that lies under most of the works.
        public static Lithology[] Beds(RunPlan plan, IIsland island)
        {
            const int kinds = 11, rocks = 8;
            var under = new int[kinds, rocks];
            var all = new int[rocks];
            if (island is ILayeredIsland layered)
                for (int i = 0; i < plan.Maze.Bays.Count; i++)
                {
                    int rock = (int)layered.Atlas.Land[SurveyGrid.Index(island.Frame.ToGeographic(plan.Maze.Bays[i].At))].Rock;
                    under[(int)plan.AreaOf(i), rock]++;
                    all[rock]++;
                }
            // Gravel and river mud are not stone.
            Lithology Most(Func<int, int> count, Lithology otherwise, params Lithology[] among)
            {
                int best = 0;
                foreach (var rock in among) if (count((int)rock) > best) { best = count((int)rock); otherwise = rock; }
                return otherwise;
            }
            var solid = new[] { Lithology.Limestone, Lithology.Sandstone, Lithology.Granite, Lithology.Shale, Lithology.Basalt, Lithology.Tuff };
            var most = Most(r => all[r], Lithology.Limestone, solid);
            var beds = new Lithology[kinds];
            for (int a = 0; a < kinds; a++)
                beds[a] = (AreaKind)a == AreaKind.Halls ? Most(r => all[r], Lithology.Limestone, Lithology.Limestone, Lithology.Sandstone, Lithology.Tuff)
                    : Most(r => under[a, r], most, solid);
            return beds;
        }

        // Which courts the survey left a roof on. 1 for a roof, 2 if the way
        // under it runs along Z, and 4 and 8 where the day comes in at its low
        // and its high end. Both sides are walls, or it would have come down.
        // It clears the highest corner of its floor by 3.2 m, so over the middle
        // it hangs higher than that, here in steps of 40 cm, rounded up.
        static byte[] Roofs(RunPlan plan, IIsland island, out byte[] over)
        {
            var maze = plan.Maze;
            var roofs = new byte[maze.Bays.Count];
            over = new byte[roofs.Length];
            if (island is not ILayeredIsland layered) return roofs;
            Point north = island.Frame.North;
            foreach (var s in layered.Atlas.Ruins.Sites)
            {
                if (s.Kind != Feature.Roof) continue;
                int bay = maze.Find(island.Frame.ToWorld(s.At));
                Point way = north.Right * s.Direction.X + north * s.Direction.Z;
                if (bay < 0) continue;
                roofs[bay] = (byte)(MathF.Abs(way.Z) > MathF.Abs(way.X) ? 3 : 1);
                over[bay] = (byte)Rules.Clamp(MathF.Ceiling((s.Y - maze.Bays[bay].Y - 3.2f) * 2.5f - .01f), 0, 15);
            }
            for (int i = 0; i < roofs.Length; i++)
            {
                if (roofs[i] == 0) continue;
                int up = (roofs[i] & 2) != 0 ? 1 : 0;       // Maze.Ways: X, Z and back again
                for (int end = 0; end < 2; end++)
                {
                    int d = end == 0 ? up + 2 : up, next = maze.Beside(i, d);
                    if (maze.Open(i, d) && (next < 0 || (roofs[next] & 3) != (roofs[i] & 3))) roofs[i] |= (byte)(4 << end);
                }
            }
            return roofs;
        }

        // Area with the height of the roof from the fifth bit on, floor in metres
        // over Low in two parts, then 128 and the rock it was built of, with the
        // roof from the fourth bit on. Zero wherever nobody built a court.
        public static byte[] Map(RunPlan plan, IIsland island)
        {
            var map = new byte[Side * Side * 4];
            if (plan == null || plan.Edition < 2) return map;
            var beds = Beds(plan, island);
            var roofs = Roofs(plan, island, out var over);
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var bay = plan.Maze.Bays[i];
                int x = (int)MathF.Round(bay.At.X / Maze.Pitch) + Side / 2, z = (int)MathF.Round(bay.At.Z / Maze.Pitch) + Side / 2;
                if (x < 0 || z < 0 || x >= Side || z >= Side) continue;
                int at = 4 * (z * Side + x), high = (int)(Rules.Clamp(bay.Y - Low, 0, 255.9f) * 256);
                int area = (int)plan.AreaOf(i);
                map[at] = (byte)(area + 16 * over[i]);
                map[at + 1] = (byte)(high >> 8);
                map[at + 2] = (byte)high;
                map[at + 3] = (byte)(128 + (int)beds[area] + 8 * roofs[i]);
            }
            return map;
        }
    }
}
