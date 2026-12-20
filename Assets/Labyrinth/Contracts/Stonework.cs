using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // The chart records the load-bearing walls. Fit their upper courses once
    // on mount. Keep the original bank for chart and checkpoint identities.
    public interface IStonework
    {
        IReadOnlyList<Block> FinishedWalls { get; }
    }

    public static class Stonework
    {
        public const int Bay = 12;
        public const float Thickness = 1.30f;

        public static IReadOnlyList<Block> FittedWalls(this IIsland island) =>
            island is IStonework fitted ? fitted.FinishedWalls : island.Walls;

        public static IReadOnlyList<Block> Fit(IIsland island)
        {
            var walls = island.Walls;
            var arms = new HashSet<(Point Joint, Point Direction)>();
            static Point Axis(Block b) => b.Half.X > b.Half.Z ? new Point(1, 0) : new Point(0, 1);
            // Count each perpendicular return once, including both arms of
            // a T. A parallel neighbour cannot brace a wall against overturn.
            foreach (var b in walls)
            {
                if (MathF.Min(b.Half.X, b.Half.Z) != Thickness / 2) continue;
                Point axis = Axis(b);
                Point end = axis * (b.Half.Dot(axis) - Thickness / 2);
                arms.Add((b.Center - end, axis));
                arms.Add((b.Center + end, -axis));
            }

            var fitted = new Block[walls.Count];
            for (int i = 0; i < walls.Count; i++)
            {
                Block wall = fitted[i] = walls[i];
                Point along = Axis(wall);
                float length = wall.Half.Dot(along);
                // Leave jambs, openings and unrelated structures untouched.
                if (length != (Bay + Thickness) / 2 || MathF.Min(wall.Half.X, wall.Half.Z) != Thickness / 2)
                    continue;
                int Returns(Point joint) => (arms.Contains((joint, along.Right)) ? 1 : 0) +
                                            (arms.Contains((joint, -along.Right)) ? 1 : 0);
                Point end = along * (Bay / 2);
                if (Returns(wall.Center - end) + Returns(wall.Center + end) < 2) continue;

                // The sheltered works rise in three half-bay lifts. Only a
                // continuous high bank can carry an upper parapet. Allow one
                // thickness of bond per whole thickness above that bearing,
                // and never more than a further half bay.
                Point edge = along * length;
                float rock = MathF.Max(island.Sample(wall.Center).Y, MathF.Max(
                    island.Sample(wall.Center - edge).Y, island.Sample(wall.Center + edge).Y));
                float bearing = wall.Top - rock - 3 * Bay / 2;
                int courses = (int)MathF.Floor(MathF.Min(Bay / 2, bearing) / Thickness);
                if (courses > 0)
                    fitted[i] = new Block(wall.Center, wall.Half, wall.Top + courses * Thickness);
            }
            return Array.AsReadOnly(fitted);
        }
    }
}
