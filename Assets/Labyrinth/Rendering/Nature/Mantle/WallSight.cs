using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // What the walls of the maze hide from an eye, and whose shadow falls where
    // that eye can see it. Both are worked out for whole squares of the maze,
    // anew for every picture in which the eye has moved, so nothing comes late.
    // Where it is in doubt a square counts as seen.
    internal sealed class WallSight
    {
        // Squares round the maze in which something may stand or be shaded.
        const int Round = 6;
        // Directions told apart in each quarter of the view beyond the squares.
        const int Rays = 64;
        // Metres that may be missing from the rim of a wall, and by which a
        // thing may stand out of its box.
        const float Crumbled = 1, Loose = .3f;
        // Nobody's body lets them so close to the middle of a wall. An eye that
        // gets there all the same is as good as in it, and sees out through its back.
        const float Close = Stonework.Thickness / 2 + .15f;
        const float None = float.MinValue;

        // How high the wall stands on the far side of each square, along X and
        // along Z. A side of a court is walled from end to end or open.
        readonly float[] east, north;
        readonly int wide, deep;
        readonly float left, near;
        // The lowest that a shadow can fall on in each square.
        readonly float[] floor;
        // How steeply a line has to rise from the eye to come over the walls to
        // anything in a square, and to anything beyond them all.
        readonly float[] rise, beyond = new float[4 * Rays];
        // Of each edge a row of squares looks through: the directions in which
        // nothing stands in the way yet, and the rise over what does in the rest.
        readonly float[] lows, highs, rises;
        // For each square how high something must stand for its shadow to be seen
        // in that square, or past its far edge along X or along Z. As high as the
        // same ray of light is at the zero of the map.
        struct Lit { public float Here, X, Z; public float Least => MathF.Min(Here, MathF.Min(X, Z)); }
        readonly Lit[] lit;
        Vector3 eye = new Vector3(float.NaN), sun;
        float fallX, fallZ, fall;
        bool inside, shaded;

        public WallSight(RunPlan plan, IIsland island)
        {
            var bays = plan.Maze.Bays;
            Point low = bays[0].At, high = low;
            foreach (var bay in bays) { low = new Point(MathF.Min(low.X, bay.At.X), MathF.Min(low.Z, bay.At.Z)); high = new Point(MathF.Max(high.X, bay.At.X), MathF.Max(high.Z, bay.At.Z)); }
            left = low.X - Maze.Pitch * (Round + .5f); near = low.Z - Maze.Pitch * (Round + .5f);
            wide = (int)MathF.Round((high.X - low.X) / Maze.Pitch) + 1 + 2 * Round; deep = (int)MathF.Round((high.Z - low.Z) / Maze.Pitch) + 1 + 2 * Round;
            east = new float[wide * deep]; north = new float[wide * deep];
            floor = new float[wide * deep]; rise = new float[wide * deep]; lit = new Lit[wide * deep];
            lows = new float[wide]; highs = new float[wide]; rises = new float[wide];
            for (int i = 0; i < east.Length; i++)
            {
                east[i] = north[i] = None;
                Point at = new Point(left + (i % wide + .5f) * Maze.Pitch, near + (i / wide + .5f) * Maze.Pitch);
                float bed = island.Sample(at).Y;
                for (int k = 0; k < 4; k++) bed = MathF.Min(bed, island.Sample(at + new Point((k & 1) * 10 - 5, (k & 2) * 5 - 5)).Y);
                floor[i] = bed - 1;
            }
            var by = new List<Block>();
            foreach (var bay in bays)
            {
                by.Clear();
                foreach (var wall in island.Walls) if (wall.Contains(bay.At, Maze.Pitch)) by.Add(wall);
                int x = (int)((bay.At.X - left) / Maze.Pitch), z = (int)((bay.At.Z - near) / Maze.Pitch);
                floor[x + wide * z] = MathF.Min(floor[x + wide * z], bay.Y - 1);
                for (int way = 0; way < 4; way++)
                {
                    // What may be opened or falls counts as open from the start.
                    Point edge = bay.At + Maze.Ways[way] * (Maze.Pitch / 2);
                    if (((bay.Links | bay.Gates | bay.Gaps) & 1 << way) != 0 || Falls(plan, edge)) continue;
                    ((way & 1) == 0 ? east : north)[x - (way == 2 ? 1 : 0) + wide * (z - (way == 3 ? 1 : 0))] = Rim(by, edge, Maze.Ways[way].Right);
                }
            }
        }

        // The lowest that a wall stands anywhere from end to end, if it does.
        // It is made of blocks. Between any two of their ends it is one height.
        static float Rim(List<Block> by, Point edge, Point along)
        {
            const float half = Maze.Pitch / 2, crack = .02f;
            var ends = new List<float> { -half, half };
            foreach (var one in by)
                foreach (int side in new[] { -1, 1 })
                {
                    float end = (one.Center - edge).Dot(along) + side * MathF.Abs(one.Half.Dot(along));
                    if (end > -half && end < half) ends.Add(end);
                }
            ends.Sort();
            float top = float.MaxValue;
            for (int i = 1; i < ends.Count && top != None; i++)
            {
                if (ends[i] - ends[i - 1] < crack) continue;
                float here = None;
                foreach (var one in by) if (one.Contains(edge + along * ((ends[i] + ends[i - 1]) / 2))) here = MathF.Max(here, one.Top);
                top = MathF.Min(top, here);
            }
            return top;
        }

        static bool Falls(RunPlan plan, Point edge)
        {
            foreach (var fall in plan.Falls) if (fall.At.Distance(edge) < Maze.Pitch * .6f) return true;
            return false;
        }

        // A court may go down deeper than the land round it.
        public void Deepen((Vector3 Low, Vector3 High) court)
        {
            var (low, high) = court;
            if (low.X > high.X) return;
            for (int z = Row(low.Z); z <= Row(high.Z); z++)
            for (int x = Column(low.X); x <= Column(high.X); x++)
                if (x >= 0 && z >= 0 && x < wide && z < deep) floor[x + wide * z] = MathF.Min(floor[x + wide * z], low.Y - .2f);
        }

        int Column(float x) => (int)MathF.Floor((x - left) / Maze.Pitch);
        int Row(float z) => (int)MathF.Floor((z - near) / Maze.Pitch);

        // Before every picture. True if anything may look different from before.
        // toward: the sun. reach: metres from the eye that have shadows.
        public bool Look(Vector3 now, Vector3 toward, float reach)
        {
            if (now == eye && Vector3.Dot(toward, sun) > .9999995f) return false;
            eye = now; sun = toward;
            int x = Column(eye.X), z = Row(eye.Z);
            // Somebody far from the maze has it asked once more, and then no longer.
            bool before = inside;
            inside = x >= 0 && z >= 0 && x < wide && z < deep && !Within(x, z);
            if (!inside) return before;
            Array.Fill(rise, float.MaxValue); Array.Fill(beyond, float.MaxValue);
            for (int quarter = 0; quarter < 4; quarter++) See(quarter, x, z);
            Shade(reach);
            return true;
        }

        // Whether the eye is in a wall, or all but. Then nothing at all is hidden.
        bool Within(int startX, int startZ)
        {
            float ownX = eye.X - left - startX * Maze.Pitch, ownZ = eye.Z - near - startZ * Maze.Pitch;
            bool In(float[] walls, int x, int z) => x >= 0 && z >= 0 && x < wide && z < deep && eye.Y < walls[x + wide * z] + Close;
            // Of the square's own walls, and of those that go on from its corners.
            for (int line = 0; line < 2; line++)
            for (int next = -1; next < 2; next++)
            {
                if (Beside(ownX, line) && (next == 0 || Beside(ownZ, (next + 1) / 2)) && In(east, startX - 1 + line, startZ + next)) return true;
                if (Beside(ownZ, line) && (next == 0 || Beside(ownX, (next + 1) / 2)) && In(north, startX + next, startZ - 1 + line)) return true;
            }
            return false;
        }
        static bool Beside(float own, int line) => MathF.Abs(own - line * Maze.Pitch) < Close;

        // A direction within a quarter, 0 along X and 1 along Z.
        static float Turn(float x, float z) => z / (x + z);

        // One quarter of the view, square by square away from the eye. Lines
        // come into a square over its two near edges and leave by the far ones.
        void See(int quarter, int startX, int startZ)
        {
            int sx = (quarter & 1) == 0 ? 1 : -1, sz = (quarter & 2) == 0 ? 1 : -1;
            const float least = .01f;
            float ownX = eye.X - left - startX * Maze.Pitch, ownZ = eye.Z - near - startZ * Maze.Pitch;
            float firstX = MathF.Max(least, sx > 0 ? Maze.Pitch - ownX : ownX), firstZ = MathF.Max(least, sz > 0 ? Maze.Pitch - ownZ : ownZ);
            int columns = sx > 0 ? wide - startX : startX + 1, rows = sz > 0 ? deep - startZ : startZ + 1;
            for (int j = 0; j < rows; j++)
            {
                float z0 = j == 0 ? 0 : firstZ + (j - 1) * Maze.Pitch, z1 = firstZ + j * Maze.Pitch;
                int z = startZ + sz * j;
                float sideLow = 1, sideHigh = 0, sideRise = float.MaxValue;
                for (int i = 0; i < columns; i++)
                {
                    float x0 = i == 0 ? 0 : firstX + (i - 1) * Maze.Pitch, x1 = firstX + i * Maze.Pitch;
                    int x = startX + sx * i, at = x + wide * z;
                    float low = sideLow, high = sideHigh, over = sideRise;
                    if (i == 0 && j == 0) { low = 0; high = 1; }
                    else if (j > 0)
                    {
                        if (lows[i] < highs[i]) { if (low < high) { low = MathF.Min(low, lows[i]); high = MathF.Max(high, highs[i]); } else { low = lows[i]; high = highs[i]; } }
                        over = MathF.Min(over, rises[i]);
                    }
                    rise[at] = MathF.Min(rise[at], low < high ? None : over);

                    // On through the far edge along X, and the one along Z.
                    float corner = Turn(x1, z1), begin = Turn(x1, z0), end = Turn(x0, z1);
                    float d0 = MathF.Sqrt(x1 * x1 + z0 * z0), d1 = MathF.Sqrt(x1 * x1 + z1 * z1), d2 = MathF.Sqrt(x0 * x0 + z1 * z1);
                    bool lastX = i == columns - 1, lastZ = j == rows - 1;
                    sideLow = low; sideHigh = high; sideRise = over;
                    Pass(lastX ? None : east[at - (sx > 0 ? 0 : 1)], begin, corner, d0, d1, ref sideLow, ref sideHigh, ref sideRise);
                    if (lastX) Leave(quarter, begin, corner, sideLow, sideHigh, sideRise);
                    lows[i] = low; highs[i] = high; rises[i] = over;
                    Pass(lastZ ? None : north[at - (sz > 0 ? 0 : wide)], corner, end, d2, d1, ref lows[i], ref highs[i], ref rises[i]);
                    if (lastZ) Leave(quarter, corner, end, lows[i], highs[i], rises[i]);
                }
            }
        }

        // What of a square's lines gets past one of its edges, which goes from the
        // direction begin, so many metres off, to the direction end.
        void Pass(float wall, float begin, float end, float oneEnd, float other, ref float low, ref float high, ref float over)
        {
            low = MathF.Max(low, begin); high = MathF.Min(high, end);
            bool some = low < high, rest = !(low <= begin && high >= end);
            if (!rest) over = float.MaxValue;
            if (wall == None) return;
            float up = wall - Crumbled - eye.Y, steep = up / (up > 0 ? MathF.Max(oneEnd, other) : MathF.Min(oneEnd, other));
            over = MathF.Min(some ? steep : float.MaxValue, rest ? MathF.Max(over, steep) : float.MaxValue);
            low = 1; high = 0;
        }

        void Leave(int quarter, float begin, float end, float low, float high, float over)
        {
            for (int k = Ray(begin), last = Ray(end); k <= last; k++)
            {
                ref float kept = ref beyond[quarter * Rays + k];
                kept = MathF.Min(kept, over);
                if (low < high && k >= Ray(low) && k <= Ray(high)) kept = None;
            }
        }
        static int Ray(float turn) => Math.Min(Rays - 1, (int)(turn * Rays));

        // How high a line over the walls passes at so many metres, at the least.
        float Height(float steep, float closest, float furthest) => steep == None ? None : steep == float.MaxValue ? float.MaxValue : eye.Y + steep * (steep > 0 ? closest : furthest);

        // Light comes down in lines too. Each keeps its height at the zero of
        // the map, and that of the lowest one which still gets to a square that
        // is seen is handed back against the light. A closed wall takes the
        // light from what is lower than itself, so nothing else is missed there.
        void Shade(float reach)
        {
            float flat = MathF.Sqrt(sun.X * sun.X + sun.Z * sun.Z);
            shaded = sun.Y >= .02f && flat > .02f;
            if (!shaded) return;
            fallX = -sun.X / flat; fallZ = -sun.Z / flat; fall = sun.Y / flat;
            int sx = fallX > 0 ? 1 : -1, sz = fallZ > 0 ? 1 : -1;
            for (int j = 0; j < deep; j++)
            {
                int z = sz > 0 ? deep - 1 - j : j;
                float z0 = near + z * Maze.Pitch, dz = MathF.Max(0, MathF.Max(z0 - eye.Z, eye.Z - z0 - Maze.Pitch)), fz = MathF.Max(MathF.Abs(z0 - eye.Z), MathF.Abs(z0 + Maze.Pitch - eye.Z));
                for (int i = 0; i < wide; i++)
                {
                    int x = sx > 0 ? wide - 1 - i : i, at = x + wide * z;
                    float x0 = left + x * Maze.Pitch, dx = MathF.Max(0, MathF.Max(x0 - eye.X, eye.X - x0 - Maze.Pitch)), fx = MathF.Max(MathF.Abs(x0 - eye.X), MathF.Abs(x0 + Maze.Pitch - eye.X));
                    float closest = MathF.Sqrt(dx * dx + dz * dz);
                    // Where the light comes into the square first, and where it leaves it.
                    float first = Along(sx > 0 ? x0 : x0 + Maze.Pitch, sz > 0 ? z0 : z0 + Maze.Pitch);
                    var to = new Lit { Here = float.MaxValue };
                    if (closest < reach) to.Here = MathF.Max(floor[at], Height(rise[at], closest, MathF.Sqrt(fx * fx + fz * fz))) + first;
                    float outX = Along(sx > 0 ? x0 + Maze.Pitch : x0, sz > 0 ? z0 : z0 + Maze.Pitch), outZ = Along(sx > 0 ? x0 : x0 + Maze.Pitch, sz > 0 ? z0 + Maze.Pitch : z0);
                    to.X = Behind(i > 0, i > 0 ? lit[at + sx].Least : 0, i > 0 ? east[at - (sx > 0 ? 0 : 1)] : None, outX, floor[at], closest < reach);
                    to.Z = Behind(j > 0, j > 0 ? lit[at + sz * wide].Least : 0, j > 0 ? north[at - (sz > 0 ? 0 : wide)] : None, outZ, floor[at], closest < reach);
                    lit[at] = to;
                }
            }
        }
        float Along(float x, float z) => fall * (fallX * x + fallZ * z);
        static float Behind(bool within, float next, float wall, float edge, float floor, bool near) =>
            !within ? near ? floor + edge : float.MaxValue : wall == None ? next : MathF.Max(next, wall - Crumbled + edge);

        // Whether nothing in this box can be seen.
        public bool Hides(Vector3 low, Vector3 high)
        {
            if (!inside) return false;
            float x0 = low.X - Loose, x1 = high.X + Loose, z0 = low.Z - Loose, z1 = high.Z + Loose, top = high.Y + Loose;
            float dx = MathF.Max(0, MathF.Max(x0 - eye.X, eye.X - x1)), dz = MathF.Max(0, MathF.Max(z0 - eye.Z, eye.Z - z1));
            float fx = MathF.Max(MathF.Abs(x0 - eye.X), MathF.Abs(x1 - eye.X)), fz = MathF.Max(MathF.Abs(z0 - eye.Z), MathF.Abs(z1 - eye.Z));
            float closest = MathF.Sqrt(dx * dx + dz * dz), furthest = MathF.Sqrt(fx * fx + fz * fz);
            int c0 = Column(x0), c1 = Column(x1), r0 = Row(z0), r1 = Row(z1);
            float steep = float.MaxValue;
            for (int z = Math.Max(0, r0); z <= Math.Min(deep - 1, r1); z++)
            for (int x = Math.Max(0, c0); x <= Math.Min(wide - 1, c1); x++)
                steep = MathF.Min(steep, rise[x + wide * z]);
            if (c0 < 0 || r0 < 0 || c1 >= wide || r1 >= deep)
                for (int quarter = 0; quarter < 4; quarter++)
                {
                    float a0 = (quarter & 1) == 0 ? x0 - eye.X : eye.X - x1, a1 = (quarter & 1) == 0 ? x1 - eye.X : eye.X - x0;
                    float b0 = (quarter & 2) == 0 ? z0 - eye.Z : eye.Z - z1, b1 = (quarter & 2) == 0 ? z1 - eye.Z : eye.Z - z0;
                    if (a1 <= 0 || b1 <= 0) continue;
                    a0 = MathF.Max(0, a0); b0 = MathF.Max(0, b0);
                    for (int k = Ray(Turn(a1, b0)), last = Ray(Turn(a0, b1)); k <= last; k++) steep = MathF.Min(steep, beyond[quarter * Rays + k]);
                }
            return top < Height(steep, closest, furthest);
        }

        // Whether the shadow of something hidden may fall where it can be seen.
        public bool Shades(Vector3 low, Vector3 high)
        {
            if (!inside || !shaded) return true;
            int c0 = Column(low.X - Loose), c1 = Column(high.X + Loose), r0 = Row(low.Z - Loose), r1 = Row(high.Z + Loose);
            if (c0 < 0 || r0 < 0 || c1 >= wide || r1 >= deep) return true;
            float top = high.Y + Loose, x0 = fallX > 0 ? high.X + Loose : low.X - Loose, z0 = fallZ > 0 ? high.Z + Loose : low.Z - Loose, ray = top + Along(x0, z0);
            for (int z = r0; z <= r1; z++)
            for (int x = c0; x <= c1; x++)
            {
                ref readonly var to = ref lit[x + wide * z];
                if (ray >= to.Here) return true;
                // It has to get to the edge before it comes down to the ground.
                float over = top - floor[x + wide * z];
                float farX = left + (fallX > 0 ? x + 1 : x) * Maze.Pitch - x0, farZ = near + (fallZ > 0 ? z + 1 : z) * Maze.Pitch - z0;
                if (ray >= to.X && MathF.Max(0, fallX > 0 ? farX : -farX) * fall <= over * MathF.Abs(fallX)) return true;
                if (ray >= to.Z && MathF.Max(0, fallZ > 0 ? farZ : -farZ) * fall <= over * MathF.Abs(fallZ)) return true;
            }
            return false;
        }
    }
}
