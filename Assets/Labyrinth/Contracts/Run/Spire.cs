using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // The tower over the heart. Its builders wanted ships to see it, so its
    // height comes from the hills and woods between it and the anchorage. It
    // rises out of the places where the walls of four courts already meet,
    // and touches nothing that anybody can reach.
    public sealed class Spire
    {
        public const float Least = 84, Most = 225, Canopy = 12;
        public readonly Point At;
        public readonly float Floor;    // lowest ground under its feet
        public readonly float Bearing;  // top of the highest wall it stands in
        public readonly float Height;   // above the floor
        public readonly IReadOnlyList<Point> Feet; // from the middle
        public float Top => Floor + Height;

        Spire(Point at, float floor, float bearing, float height, Point[] feet)
        {
            At = at; Floor = floor; Bearing = bearing; Height = height; Feet = Array.AsReadOnly(feet);
        }

        // How high a point has to be to show over the ground between, with
        // or without a wood standing on it.
        public static float Horizon(IIsland island, Point eye, float y, Point at, float canopy = 0)
        {
            float distance = eye.Distance(at), steepest = -1;
            Point step = (at - eye) * (1 / distance);
            for (float s = 20; s < distance - 40; s += 4)
            {
                var ground = island.Sample(eye + step * s);
                float top = ground.Y + (ground.Depth > .05f ? 0 : canopy);
                steepest = MathF.Max(steepest, (top - y) / s);
            }
            return y + steepest * distance;
        }

        internal static Spire For(IIsland island, IReadOnlyList<MazeBay> bays)
        {
            var walls = island.FittedWalls();
            var joints = new Dictionary<Point, float>();
            float Stone(Point joint)
            {
                if (joints.TryGetValue(joint, out float top)) return top;
                top = float.NegativeInfinity;
                foreach (var wall in walls) if (wall.Contains(joint, .05f)) top = MathF.Max(top, wall.Top);
                joints.Add(joint, top);
                return top;
            }
            // The four courts nearest the coffer that share enough stone:
            // every outer corner, and most of the joints between them.
            Point chest = island.Works.Chest;
            Spire best = null;
            float near = float.PositiveInfinity;
            var feet = new List<Point>();
            foreach (var bay in bays)
            {
                Point middle = bay.At + new Point(Maze.Pitch / 2, Maze.Pitch / 2);
                float gap = middle.Distance(chest);
                if (bay.Ring < Ring.Stone || gap >= near) continue;
                float high = float.NegativeInfinity, low = float.PositiveInfinity;
                feet.Clear();
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    if (x == 0 && z == 0) continue;
                    Point foot = new Point(x, z) * Maze.Pitch;
                    float top = Stone(middle + foot);
                    if (float.IsNegativeInfinity(top)) continue;
                    feet.Add(foot);
                    high = MathF.Max(high, top);
                    low = MathF.Min(low, island.Sample(middle + foot).Y);
                }
                int corners = 0;
                foreach (var foot in feet) if (foot.X != 0 && foot.Z != 0) corners++;
                if (corners < 4 || feet.Count < 6) continue;
                near = gap;
                best = new Spire(middle, low, high, 0, feet.ToArray());
            }
            if (best == null) return null;
            // Clear of the ridge and its trees, and then some five degrees more.
            Point ship = new Harbor(island.Port.Landing).Ship;
            float seen = Horizon(island, ship, Harbor.Deck + 1.65f, best.At, Canopy) + .095f * ship.Distance(best.At);
            float height = MathF.Max(MathF.Max(seen, best.Bearing + 40) - best.Floor, Least);
            return new Spire(best.At, best.Floor, best.Bearing, MathF.Min(height, Most), new List<Point>(best.Feet).ToArray());
        }
    }
}
