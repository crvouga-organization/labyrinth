using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // What somebody can make out of the maze from where they stand. Leaves are
    // drawn as far as they can be told from a painted wall, hedges in a coarse
    // cut beyond that, and a block of courts that lies behind walls not at all.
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

        // What grows there, and what was built there.
        Block[] blocks = Array.Empty<Block>(), courts = Array.Empty<Block>();
        // Blocks with something that stands higher than a wall round its court.
        // Its shadow comes over the wall where it is out of sight itself.
        bool[] tall = Array.Empty<bool>();
        // The closed walls: how high they stand on the far side of each court
        // along X and along Z. Nothing where light gets through.
        readonly float[] east, north;
        readonly int wide, deep;
        readonly float left, near;

        public MantleSight(RunPlan plan, IIsland island)
        {
            var bays = plan.Maze.Bays;
            Point low = bays[0].At, high = low;
            foreach (var bay in bays) { low = new Point(MathF.Min(low.X, bay.At.X), MathF.Min(low.Z, bay.At.Z)); high = new Point(MathF.Max(high.X, bay.At.X), MathF.Max(high.Z, bay.At.Z)); }
            // One row more on the near sides, for the walls that have no court behind them.
            left = low.X - Maze.Pitch * 1.5f; near = low.Z - Maze.Pitch * 1.5f;
            wide = (int)MathF.Round((high.X - low.X) / Maze.Pitch) + 2; deep = (int)MathF.Round((high.Z - low.Z) / Maze.Pitch) + 2;
            east = new float[wide * deep]; north = new float[wide * deep];
            Array.Fill(east, float.MinValue); Array.Fill(north, float.MinValue);
            var by = new List<Contracts.Block>();
            for (int i = 0; i < bays.Count; i++)
            {
                var bay = bays[i];
                by.Clear();
                foreach (var wall in island.Walls) if (wall.Contains(bay.At, Maze.Pitch)) by.Add(wall);
                for (int way = 0; way < 4; way++)
                {
                    // A window or a banner hangs before a wall that is whole.
                    if (((bay.Links | bay.Gates | bay.Gaps) & 1 << way) != 0) continue;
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
        }

        // What there is to see of a court, asked while it is still there, and
        // the room it takes up.
        readonly Dictionary<Fittings.Bed, (Block Court, bool Tall)> stood = new Dictionary<Fittings.Bed, (Block, bool)>();
        public (Vector3 Low, Vector3 High) Stand(Fittings.Bed bed)
        {
            bool over = false;
            foreach (var v in bed.Core.Vertices) if (over = Over(bed.Origin + v.Position)) break;
            var court = Measure(bed.Origin, Corners(bed.Core, bed.Fine));
            stood[bed] = (court, over);
            return (court.Low, court.High);
        }

        // The same for what has grown there.
        readonly Dictionary<Fittings.Bed, Block> green = new Dictionary<Fittings.Bed, Block>();
        public void Grow(Fittings.Bed bed) => green[bed] = Measure(bed.Origin, Corners(bed.Solid, bed.Cards));

        // From here on a court is known by its number.
        public void Learn(IReadOnlyList<Fittings.Bed> beds)
        {
            blocks = new Block[beds.Count];
            courts = new Block[beds.Count];
            tall = new bool[beds.Count];
            for (int i = 0; i < blocks.Length; i++)
            {
                if (!stood.ContainsKey(beds[i])) Stand(beds[i]);
                (courts[i], tall[i]) = stood[beds[i]];
                blocks[i] = green[beds[i]];
            }
            stood.Clear();
            green.Clear();
        }

        static IEnumerable<Vector3> Corners(Mantle a, Mantle b)
        {
            foreach (var c in a.Corners) yield return c.Position;
            foreach (var c in b.Corners) yield return c.Position;
        }

        static IEnumerable<Vector3> Corners(Fittings a, Fittings b)
        {
            foreach (var v in a.Vertices) yield return v.Position;
            foreach (var v in b.Vertices) yield return v.Position;
        }

        // Whether this rises above the lowest closed wall of its court.
        bool Over(Vector3 at)
        {
            int x = (int)MathF.Floor((at.X - left) / Maze.Pitch), z = (int)MathF.Floor((at.Z - near) / Maze.Pitch);
            if (x < 1 || z < 1 || x >= wide || z >= deep) return true;
            float rim = float.MaxValue;
            foreach (float top in stackalloc[] { east[x + wide * z], east[x - 1 + wide * z], north[x + wide * z], north[x + wide * (z - 1)] })
                if (top != float.MinValue) rim = MathF.Min(rim, top);
            return at.Y > rim + .3f;
        }

        static bool Falls(RunPlan plan, Point edge)
        {
            foreach (var fall in plan.Falls) if (fall.At.Distance(edge) < Maze.Pitch * .6f) return true;
            return false;
        }

        static Block Measure(Vector3 origin, IEnumerable<Vector3> corners)
        {
            // Squares round the origin of the block. What lies further out counts for the last one.
            const int half = 4 * Fittings.Bed.Side, side = 2 * half;
            var one = new Block { Low = new Vector3(float.MaxValue), High = new Vector3(float.MinValue) };
            var low = new Vector3[side * side]; var high = new Vector3[side * side];
            Array.Fill(low, one.Low); Array.Fill(high, one.High);
            foreach (var p in corners)
            {
                one.Low = Vector3.Min(one.Low, p); one.High = Vector3.Max(one.High, p);
                int x = (int)MathF.Floor(p.X / Square) + half, z = (int)MathF.Floor(p.Z / Square) + half;
                int at = Math.Min(side - 1, Math.Max(0, x)) + side * Math.Min(side - 1, Math.Max(0, z));
                if (p.Y < low[at].Y) low[at] = p;
                if (p.Y > high[at].Y) high[at] = p;
            }
            var looks = new List<Vector3>();
            for (int i = 0; i < low.Length; i++)
                if (high[i].Y >= low[i].Y) { looks.Add(origin + high[i]); looks.Add(origin + low[i]); }
            one.Looks = looks.ToArray();
            if (looks.Count == 0) return one;
            one.Low += origin; one.High += origin;
            return one;
        }

        public int Count => blocks.Length;

        // land: what the hills hide, looked at from the same eye. The coarse
        // cut of a block throws no shadow, so nothing of it is missed.
        public Part At(int block, Vector3 eye, Part now, Skyline land = null)
        {
            var b = blocks[block];
            if (b.Looks.Length == 0) return Part.Nothing;
            float metres = Vector3.Distance(eye, Vector3.Clamp(eye, b.Low, b.High));
            if (metres > 0 && !Seen(b, eye)) return Part.Nothing;
            if (metres < (now == Part.Far ? Whole - Hold : Whole)) return Part.Near;
            return land != null && land.Hides(b.Low, b.High) ? Part.Nothing : Part.Far;
        }

        // Whether anything built there can be seen from here.
        public bool Stands(int block, Vector3 eye)
        {
            var b = courts[block];
            return b.Looks.Length > 0 && (Vector3.Distance(eye, Vector3.Clamp(eye, b.Low, b.High)) == 0 || Seen(b, eye));
        }

        // Whether its shadow may be seen when it cannot.
        public bool Throws(int block) => tall[block];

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
