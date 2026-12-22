using System;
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

        // Area, floor in metres over Low in two parts, water over the lowest
        // flag in centimetres. Zero wherever nobody built a court.
        public static byte[] Map(RunPlan plan, IIsland island)
        {
            var map = new byte[Side * Side * 4];
            if (plan == null || plan.Edition < 2) return map;
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var bay = plan.Maze.Bays[i];
                int x = (int)MathF.Round(bay.At.X / Maze.Pitch) + Side / 2, z = (int)MathF.Round(bay.At.Z / Maze.Pitch) + Side / 2;
                if (x < 0 || z < 0 || x >= Side || z >= Side) continue;
                int at = 4 * (z * Side + x), high = (int)(Rules.Clamp(bay.Y - Low, 0, 255.9f) * 256);
                map[at] = (byte)plan.AreaOf(i);
                map[at + 1] = (byte)(high >> 8);
                map[at + 2] = (byte)high;
                map[at + 3] = 255;
            }
            return map;
        }
    }
}
