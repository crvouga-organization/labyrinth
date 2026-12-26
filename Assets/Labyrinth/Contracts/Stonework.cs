using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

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

        // The wall keeps its one surveyed address. Its top courses can
        // stop short of the exposed end. First lay the full bed, then only
        // the surviving upper run from that height to the original head.
        public readonly struct Crown
        {
            public readonly Block Bed, Upper;
            public readonly int Retreat;   // signed number of lost courses, + at the positive end
            public bool Stepped => Retreat != 0;
            public float Head(Point p, float radius = .001f) => Stepped && Upper.Contains(p, radius) ? Upper.Top : Bed.Top;

            internal Crown(Block wall, int retreat, Point axis, float? continuous = null)
            {
                Retreat = retreat;
                int lost = Math.Abs(retreat);
                Bed = lost == 0 ? wall : new Block(wall.Center, wall.Half, continuous ?? wall.Top - lost * Thickness);
                float cut = (lost + 1) * Thickness * .5f;
                Upper = lost == 0 ? default : new Block(wall.Center - axis * (Math.Sign(retreat) * cut),
                                                          wall.Half - axis * cut, wall.Top);
            }
        }

        sealed class Bank : ReadOnlyCollection<Block>
        {
            internal readonly Crown[] Courses;
            internal Bank(Block[] walls, Crown[] courses) : base(walls) => Courses = courses;
        }

        public static Crown Profile(this IReadOnlyList<Block> walls, int index)
        {
            if (walls is Bank stone && stone.Courses[index].Stepped) return stone.Courses[index];
            return new Crown(walls[index], 0, default);
        }

        // The full footprint below the step stays one solid. In
        // particular, a player sliding along the foot meets no new seam.
        public static IEnumerable<(Block Wall, float? Bottom)> MasonryBlocks(this IIsland island)
        {
            var walls = island.FittedWalls();
            for (int i = 0; i < walls.Count; i++)
            {
                var crown = walls.Profile(i);
                yield return (crown.Bed, null);
                if (crown.Stepped) yield return (crown.Upper, crown.Bed.Top);
            }
        }

        // Daylight and water test a union of screens. From the outside
        // their upper contour is the same whether or not the beds overlap.
        public static Block[] Screens(this IReadOnlyList<Block> walls, int extra = 0)
        {
            int count = walls.Count + extra;
            for (int i = 0; i < walls.Count; i++) if (walls.Profile(i).Stepped) ++count;
            var screens = new Block[count];
            for (int i = 0, j = 0; i < walls.Count; i++)
            {
                var crown = walls.Profile(i);
                screens[j++] = crown.Bed;
                if (crown.Stepped) screens[j++] = crown.Upper;
            }
            return screens;
        }

        public static IReadOnlyList<Block> Fit(IIsland island)
        {
            var walls = island.Walls;
            var arms = new Dictionary<(Point Joint, Point Direction), float>();
            static Point Axis(Block b) => b.Half.X > b.Half.Z ? new Point(1, 0) : new Point(0, 1);
            // Count each perpendicular return once, including both arms of
            // a T. A parallel neighbour cannot brace a wall against overturn.
            void Take(Point joint, Point direction, float top)
            {
                var key = (joint, direction);
                if (!arms.TryGetValue(key, out float old) || top > old) arms[key] = top;
            }
            foreach (var b in walls)
            {
                if (MathF.Min(b.Half.X, b.Half.Z) != Thickness / 2) continue;
                Point axis = Axis(b);
                Point end = axis * (b.Half.Dot(axis) - Thickness / 2);
                Take(b.Center - end, axis, b.Top);
                Take(b.Center + end, -axis, b.Top);
            }

            var fitted = new Block[walls.Count];
            var coursesAt = new Crown[walls.Count];
            var atlas = (island as ILayeredIsland)?.Atlas;
            bool weathered = atlas?.Ruins != null;
            int first = 0;
            if (weathered)
                while (first < atlas.Ruins.Sites.Count && atlas.Ruins.Sites[first].Kind != Feature.Ruin)
                    ++first;
            for (int i = 0; i < walls.Count; i++)
            {
                Block wall = fitted[i] = walls[i];
                Point along = Axis(wall);
                float length = wall.Half.Dot(along);
                if (MathF.Min(wall.Half.X, wall.Half.Z) != Thickness / 2) continue;
                if (length != (Bay + Thickness) / 2)
                {
                    if (!weathered) continue;
                    // A full return can still carry some of the stepped bank
                    // over a grille. Keep the upper fixing, the entire opening
                    // and a course below the adjoining undressed shoulder.
                    int Ties(Portal gate)
                    {
                        float run = Bay / 2 + Thickness / 2 - gate.HalfWidth;
                        if (MathF.Abs(2 * length - run) > .001f ||
                            wall.Top - gate.Base < 2 * GateSize.Grille.Height + Thickness) return 0;
                        Point side = along * Math.Sign((wall.Center - gate.Center).Dot(along));
                        if (MathF.Abs(side.Dot(gate.Outward.Right)) != 1 ||
                            (wall.Center - gate.Center - side * (length + gate.HalfWidth)).Squared > .000001f)
                            return 0;
                        Point seat = gate.Center + side * (Bay / 2);
                        float gap = 0;
                        if (arms.TryGetValue((seat, side.Right), out float a)) gap = MathF.Max(gap, a - wall.Top);
                        if (arms.TryGetValue((seat, -side.Right), out float b)) gap = MathF.Max(gap, b - wall.Top);
                        float backing = run - Thickness;
                        return (int)MathF.Floor(MathF.Min(MathF.Max(0, gap - Thickness), 2 * backing) / Thickness);
                    }
                    int ties = Math.Max(Ties(island.Works.Lock), Ties(island.Works.Shortcut));
                    if (ties > 0) fitted[i] = new Block(wall.Center, wall.Half, wall.Top + ties * Thickness);
                    continue;
                }
                int Returns(Point joint, Point outward, out float head)
                {
                    int n = 0;
                    head = float.NegativeInfinity;
                    if (arms.TryGetValue((joint, along.Right), out float a)) { head = a; ++n; }
                    if (arms.TryGetValue((joint, -along.Right), out float b)) { head = MathF.Max(head, b); ++n; }
                    if (arms.TryGetValue((joint, outward), out float c)) head = MathF.Max(head, c);
                    return n;
                }
                Point end = along * (Bay / 2);
                int left = Returns(wall.Center - end, -along, out float start);
                int right = Returns(wall.Center + end, along, out float finish);
                if (left + right < 2)
                {
                    // At a single return, two of the three half-bay
                    // lifts must still stand. One return can carry one
                    // course, never higher than the original head.
                    // Lose the last stones at the unbraced end.
                    if (!weathered || left + right == 0 || first + i >= atlas.Ruins.Sites.Count ||
                        float.IsNegativeInfinity(start) == float.IsNegativeInfinity(finish))
                        continue;
                    var ruin = atlas.Ruins.Sites[first + i];
                    if (ruin.Kind != Feature.Ruin || ruin.Height < Bay) continue;
                    float built = atlas.Ancients.Sites[ruin.Parent - 1].Height;
                    if (built < 3 * Bay / 2 || built - ruin.Height < Thickness) continue;
                    int free = float.IsNegativeInfinity(finish) ? 1 : -1;
                    Point tip = wall.Center + end * free;
                    // A split pier can miss a shared key by a fraction
                    // of a millimetre. It still bears at this corner.
                    bool supported = false;
                    for (int j = 0; j < walls.Count; ++j)
                        if (j != i && walls[j].Contains(tip)) { supported = true; break; }
                    if (supported) continue;
                    if (MathF.Max(start, finish) < wall.Top) continue;
                    fitted[i] = new Block(wall.Center, wall.Half, wall.Top + Thickness);
                    coursesAt[i] = new Crown(fitted[i], free, along, wall.Top);
                    continue;
                }

                // The sheltered works rise in three half-bay lifts. Only a
                // continuous high bank can carry an upper parapet. Allow one
                // thickness of bond per whole thickness above that bearing,
                // and never more than a further half bay.
                Point edge = along * length;
                float rock = MathF.Max(island.Sample(wall.Center).Y, MathF.Max(
                    island.Sample(wall.Center - edge).Y, island.Sample(wall.Center + edge).Y));
                float bearing = wall.Top - rock - 3 * Bay / 2;
                // A bay locked across both ends can key one further course
                // into each return. An adjoining run can carry that bond up
                // to a single coping above it. Read only the original bank
                // so one addition cannot lift the whole ridge in sequence.
                if (left > 0 && right > 0)
                {
                    float shoulder = MathF.Max(start, finish);
                    float tied = MathF.Min(bearing + 2 * Thickness, shoulder - wall.Top + Thickness);
                    bearing = MathF.Max(bearing, tied);
                }
                int courses = (int)MathF.Floor(MathF.Min(Bay / 2, bearing) / Thickness);
                if (courses > 0)
                    fitted[i] = new Block(wall.Center, wall.Half, wall.Top + courses * Thickness);
                if (!weathered || courses < 2) continue;
                // At an unequal joint the projecting ends are the first
                // stones lost. Keep the lowest tie, and the entire bank
                // beneath it. Never cut more than half the clear span.
                float gap = wall.Top - MathF.Min(start, finish);
                if (gap < 2 * Thickness || MathF.Abs(start - finish) < Thickness) continue;
                int lost = Math.Min(courses - 1, (int)MathF.Floor(MathF.Min(Bay / 2, gap) / Thickness) - 1);
                coursesAt[i] = new Crown(fitted[i], finish < start ? lost : -lost, along);
            }
            return new Bank(fitted, coursesAt);
        }
    }
}
