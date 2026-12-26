using System;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.World
{
    internal static partial class Settlement
    {
        // The height is the sum of two planes on every piece of the
        // overlay. Its extrema (also those of water minus ground) are at
        // the vertices. Visit both sets of nodes and their edge crossings
        // instead of hoping a finer rectangular probe hits a narrow ridge.
        internal static bool Footprint(Geography frame, Point center, Point half, Func<Point, bool> seat)
        {
            Point lo = center - half, hi = center + half;
            // Clip all three directions of the metre grid to the pad.
            // The two outside cuts in each direction complete the boundary.
            if (!X(lo.X) || !X(hi.X) || !Z(lo.Z) || !Z(hi.Z)) return false;
            for (float x = Ceiling(lo.X); x < hi.X; x++)
            {
                if (!X(x)) return false;
                for (float z = Ceiling(lo.Z); z < hi.Z; z++)
                    if (!seat(new Point(x, z))) return false;
            }
            for (float z = Ceiling(lo.Z); z < hi.Z; z++)
                if (!Z(z)) return false;
            for (float d = Ceiling(lo.X - hi.Z); d < hi.X - lo.Z; d++)
            {
                float a = Max(lo.X, lo.Z + d), b = Min(hi.X, hi.Z + d);
                if (!Cut(new Point(a, a - d), new Point(b, b - d))) return false;
            }
            Point mid = frame.ToGeographic(center);
            float radius = half.Length;
            const int pitch = Terrain.Step;
            for (float x = Ceiling((mid.X - radius) / pitch) * pitch; x <= mid.X + radius; x += pitch)
            for (float z = Ceiling((mid.Z - radius) / pitch) * pitch; z <= mid.Z + radius; z += pitch)
            {
                Point p = frame.ToWorld(new Point(x, z));
                if (p.X >= lo.X && p.X <= hi.X && p.Z >= lo.Z && p.Z <= hi.Z && !seat(p)) return false;
            }
            return true;

            bool X(float x) => Cut(new Point(x, lo.Z), new Point(x, hi.Z));
            bool Z(float z) => Cut(new Point(lo.X, z), new Point(hi.X, z));
            bool Cut(Point a, Point b)
            {
                if (!seat(a) || !seat(b)) return false;
                Point u = frame.ToGeographic(a), v = frame.ToGeographic(b);
                // Include both diagonals. A bank may reverse the usual
                // triangulation where a reach turns a corner.
                return Along(u.X, v.X) && Along(u.Z, v.Z) &&
                       Along(u.X + u.Z, v.X + v.Z) && Along(u.X - u.Z, v.X - v.Z);

                bool Along(float from, float to)
                {
                    float start = (Floor(Min(from, to) / pitch) + 1) * pitch;
                    for (float r = start; r < Max(from, to); r += pitch)
                        if (!seat(a + (b - a) * ((r - from) / (to - from)))) return false;
                    return true;
                }
            }
        }
    }
}
