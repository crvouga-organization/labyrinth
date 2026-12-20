using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // A fold is a face with almost no footprint and almost no upward normal:
        // a wall under 2 mm wide, hung beside an edge its neighbour keeps straight.
        // It shades black at any hour and the sun never reaches it. Before the
        // fit refused corners crowding an accepted edge, the surveyed ground of
        // seed 7 carried 87 of them on a 0.5 m patch diagonal alone; the rest
        // are bank soundings, which fit their own cuts.
        internal static void CheckGroundFolds(IReadOnlyList<Chunk> chunks)
        {
            var ground = chunks.First(c => c.Waterline.Length > 0);
            var corners = ground.Vertices;
            int[] faces = ground.Indices;
            int folds = 0;
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = corners[faces[i]]; var b = corners[faces[i+1]]; var c = corners[faces[i+2]];
                double x = (double)b.X-a.X, y = (double)b.Y-a.Y, z = (double)b.Z-a.Z;
                double u = (double)c.X-a.X, v = (double)c.Y-a.Y, w = (double)c.Z-a.Z;
                double nx = y*w-v*z, ny = z*u-w*x, nz = x*v-u*y, n = Math.Sqrt(nx*nx+ny*ny+nz*nz);
                if (n <= 1e-5) continue;
                double reach = Math.Max(Math.Sqrt(x*x+z*z),Math.Max(Math.Sqrt(u*u+w*w),
                    Math.Sqrt(((double)c.X-b.X)*((double)c.X-b.X)+((double)c.Z-b.Z)*((double)c.Z-b.Z))));
                if (reach > 1e-5 && Math.Abs(ny)/n < .02 && Math.Abs(ny)/reach < .002) folds++;
            }
            Require(folds <= 2,"folded sliver faces in the surveyed ground");
        }
    }
}
