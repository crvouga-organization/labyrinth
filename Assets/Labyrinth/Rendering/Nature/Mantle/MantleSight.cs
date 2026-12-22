using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // What somebody can make out of the growth on the maze from where they
    // stand. Leaves are drawn as far as they can be told from a painted wall,
    // hedges in a coarse cut beyond that, and a block of courts that lies
    // behind walls not at all.
    internal sealed class MantleSight
    {
        public enum Part : byte { Nothing, Far, Near }

        // Metres to the box of a block. The shader has thinned the leaves out by
        // then. Coming back it changes a little earlier.
        public const float Whole = Mantle.Thin, Hold = 5;
        // Metres that may be missing from the rim of a wall, and leaves over it.
        const float Crumbled = 1;
        // One look for the highest and the lowest growth in each square of so many.
        const float Square = 4;

        sealed class Block { public Vector3 Low, High; public Vector3[] Looks; }

        readonly Block[] blocks;
        // The closed walls: how high they stand on the far side of each court
        // along X and along Z. Nothing where light gets through.
        readonly float[] east, north;
        readonly int wide, deep;
        readonly float left, near;

        public MantleSight(RunPlan plan, IIsland island, IReadOnlyList<Fittings.Bed> beds, IReadOnlyList<FaceOpening> openings)
        {
            var bays = plan.Maze.Bays;
            Point low = bays[0].At, high = low;
            foreach (var bay in bays) { low = new Point(MathF.Min(low.X, bay.At.X), MathF.Min(low.Z, bay.At.Z)); high = new Point(MathF.Max(high.X, bay.At.X), MathF.Max(high.Z, bay.At.Z)); }
            // One row more on the near sides, for the walls that have no court behind them.
            left = low.X - Maze.Pitch * 1.5f; near = low.Z - Maze.Pitch * 1.5f;
            wide = (int)MathF.Round((high.X - low.X) / Maze.Pitch) + 2; deep = (int)MathF.Round((high.Z - low.Z) / Maze.Pitch) + 2;
            east = new float[wide * deep]; north = new float[wide * deep];
            Array.Fill(east, float.MinValue); Array.Fill(north, float.MinValue);
            var pierced = new HashSet<int>();
            foreach (var o in openings) pierced.Add(o.Face);
            var by = new List<Contracts.Block>();
            for (int i = 0; i < bays.Count; i++)
            {
                var bay = bays[i];
                by.Clear();
                foreach (var wall in island.Walls) if (wall.Contains(bay.At, Maze.Pitch)) by.Add(wall);
                for (int way = 0; way < 4; way++)
                {
                    int other = plan.Maze.Beside(i, way);
                    if (((bay.Links | bay.Gates | bay.Gaps) & 1 << way) != 0 || pierced.Contains(i * 4 + way) || other >= 0 && pierced.Contains(other * 4 + (way + 2 & 3))) continue;
                    Point edge = bay.At + Maze.Ways[way] * (Maze.Pitch / 2), along = Maze.Ways[way].Right;
                    if (Falls(plan, edge)) continue;
                    // It hides something only if it stands from end to end.
                    float top = float.MaxValue;
                    for (int k = -5; k <= 5 && top > float.MinValue; k++)
                    {
                        float here = float.MinValue;
                        foreach (var wall in by) if (wall.Contains(edge + along * (k * 1.1f), .1f)) here = MathF.Max(here, wall.Top);
                        top = MathF.Min(top, here);
                    }
                    if (top == float.MinValue) continue;
                    int x = (int)MathF.Floor((bay.At.X - left) / Maze.Pitch) - (way == 2 ? 1 : 0), z = (int)MathF.Floor((bay.At.Z - near) / Maze.Pitch) - (way == 3 ? 1 : 0);
                    ref float kept = ref ((way & 1) == 0 ? east : north)[x + wide * z];
                    kept = kept == float.MinValue ? top : MathF.Min(kept, top);
                }
            }
            blocks = new Block[beds.Count];
            for (int i = 0; i < blocks.Length; i++) blocks[i] = Measure(beds[i]);
        }

        static bool Falls(RunPlan plan, Point edge)
        {
            foreach (var fall in plan.Falls) if (fall.At.Distance(edge) < Maze.Pitch * .6f) return true;
            return false;
        }

        static Block Measure(Fittings.Bed bed)
        {
            var one = new Block { Low = new Vector3(float.MaxValue), High = new Vector3(float.MinValue) };
            var squares = new Dictionary<(int, int), (Vector3 Low, Vector3 High)>();
            foreach (var part in new[] { bed.Solid, bed.Cards })
                foreach (var corner in part.Corners)
                {
                    var p = corner.Position;
                    one.Low = Vector3.Min(one.Low, p); one.High = Vector3.Max(one.High, p);
                    var key = ((int)MathF.Floor(p.X / Square), (int)MathF.Floor(p.Z / Square));
                    if (!squares.TryGetValue(key, out var span)) span = (p, p);
                    squares[key] = (p.Y < span.Low.Y ? p : span.Low, p.Y > span.High.Y ? p : span.High);
                }
            one.Looks = new Vector3[2 * squares.Count];
            int n = 0;
            foreach (var span in squares.Values) { one.Looks[n++] = bed.Origin + span.High; one.Looks[n++] = bed.Origin + span.Low; }
            one.Low += bed.Origin; one.High += bed.Origin;
            return one;
        }

        public int Count => blocks.Length;

        public Part At(int block, Vector3 eye, Part now)
        {
            var b = blocks[block];
            if (b.Looks.Length == 0) return Part.Nothing;
            float metres = Vector3.Distance(eye, Vector3.Clamp(eye, b.Low, b.High));
            if (metres > 0 && !Seen(b, eye)) return Part.Nothing;
            return metres < (now == Part.Far ? Whole - Hold : Whole) ? Part.Near : Part.Far;
        }

        bool Seen(Block b, Vector3 eye)
        {
            foreach (var look in b.Looks) if (!Hidden(eye, look)) return true;
            return false;
        }

        // Whether a closed wall stands between the two.
        internal bool Hidden(Vector3 eye, Vector3 at) => Across(eye.X, eye.Z, eye.Y, at.X, at.Z, at.Y, left, near, east, 1, wide, wide, deep) ||
                                                         Across(eye.Z, eye.X, eye.Y, at.Z, at.X, at.Y, near, left, north, wide, 1, deep, wide);

        // One family of walls, those that stand across u. Every one the line
        // crosses is asked how high it stands there.
        static bool Across(float u, float v, float y, float toU, float toV, float toY, float fromU, float fromV, float[] tops, int stepU, int stepV, int countU, int countV)
        {
            float a = (u - fromU) / Maze.Pitch, b = (toU - fromU) / Maze.Pitch;
            if (a == b) return false;
            int first = Math.Max(1, (int)MathF.Ceiling(MathF.Min(a, b))), last = Math.Min(countU, (int)MathF.Floor(MathF.Max(a, b)));
            for (int k = first; k <= last; k++)
            {
                float t = (k - a) / (b - a), across = (v + (toV - v) * t - fromV) / Maze.Pitch;
                int row = (int)MathF.Floor(across);
                if (row < 0 || row >= countV) continue;
                float top = tops[(k - 1) * stepU + row * stepV];
                if (top != float.MinValue && y + (toY - y) * t < top - Crumbled) return true;
            }
            return false;
        }
    }
}
