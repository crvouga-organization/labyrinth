using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Metres of fitted ground above the still sea, on one map. Water reads
    // its depth here, so foam ends where the bank the crew walks on begins.
    internal sealed class GroundHeights
    {
        public const int Size = 1024;
        public const float Deepest = -24;
        public readonly float[] Metres = new float[Size * Size];
        public readonly Point Scale, Offset;

        GroundHeights(Point low, Point high)
        {
            Array.Fill(Metres, Deepest);
            Scale = new Point(1 / Max(128, high.X - low.X + 16), 1 / Max(128, high.Z - low.Z + 16));
            Offset = new Point(.5f - .5f * (low.X + high.X) * Scale.X, .5f - .5f * (low.Z + high.Z) * Scale.Z);
        }

        public static GroundHeights Fit(IReadOnlyList<Chunk> prepared)
        {
            GroundHeights map = null;
            foreach (var grown in Steps(prepared)) map = grown;
            return map;
        }

        // The same map after every chunk. The last time it is whole.
        public static IEnumerable<GroundHeights> Steps(IReadOnlyList<Chunk> prepared)
        {
            var map = Empty(prepared);
            yield return map;
            foreach (var chunk in prepared)
            {
                if (chunk.Waterline.Length == 0) continue;
                map.Lay(chunk);
                yield return map;
            }
        }

        // For whoever reads it off piece by piece, before each is let go of.
        // The whole ground says how far the map has to reach.
        public static GroundHeights Over(Chunk ground) => Empty(new[] { ground });

        static GroundHeights Empty(IReadOnlyList<Chunk> prepared)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var chunk in prepared)
            {
                if (chunk.Waterline.Length == 0) continue;
                foreach (ref readonly var v in chunk.Vertices.AsSpan())
                {
                    // The outermost apron runs to the horizon.
                    if (v.Y < Harbor.Sea + Deepest || Abs(v.X) > 1300 || Abs(v.Z) > 1300) continue;
                    x0 = Min(x0, v.X); z0 = Min(z0, v.Z);
                    x1 = Max(x1, v.X); z1 = Max(z1, v.Z);
                }
            }
            return x0 > x1 ? new GroundHeights(default, default) : new GroundHeights(new Point(x0, z0), new Point(x1, z1));
        }

        public void Lay(Chunk chunk)
        {
            var f = chunk.Indices;
            var v = chunk.Vertices;
            for (int j = 0; j < f.Length; j += 3) Lay(v[f[j]], v[f[j + 1]], v[f[j + 2]]);
        }

        void Lay(in Vertex a, in Vertex b, in Vertex c)
        {
            float x = (a.X * Scale.X + Offset.X) * Size - .5f, z = (a.Z * Scale.Z + Offset.Z) * Size - .5f;
            float bx = (b.X - a.X) * (Scale.X * Size), bz = (b.Z - a.Z) * (Scale.Z * Size);
            float cx = (c.X - a.X) * (Scale.X * Size), cz = (c.Z - a.Z) * (Scale.Z * Size);
            float area = bx * cz - bz * cx;
            if (Abs(area) < 1e-9f) return;
            int left = Math.Max(0, (int)Ceiling(x + Min(0, Min(bx, cx)))), right = Math.Min(Size - 1, (int)Floor(x + Max(0, Max(bx, cx))));
            int bottom = Math.Max(0, (int)Ceiling(z + Min(0, Min(bz, cz)))), top = Math.Min(Size - 1, (int)Floor(z + Max(0, Max(bz, cz))));
            float inverse = 1 / area;
            for (int row = bottom; row <= top; row++)
            for (int col = left; col <= right; col++)
            {
                float u = ((col - x) * cz - (row - z) * cx) * inverse, v = ((row - z) * bx - (col - x) * bz) * inverse, w = 1 - u - v;
                if (u < -.0001f || v < -.0001f || w < -.0001f) continue;
                Metres[row * Size + col] = Max(Deepest, a.Y * w + b.Y * u + c.Y * v - Harbor.Sea);
            }
        }
    }
}
