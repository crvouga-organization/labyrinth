using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // A low-frequency view of fixed ground for reflections. The terrain
    // triangles have already been seated and tinted. Use those exact faces
    // so the reflection ends where the bank meets the tide, including on
    // never-before-seen islands. Do not reflect people or puzzle state.
    internal sealed class DistrictCoast
    {
        public const int Size = 512;
        public const float Range = 63.75f; // alpha holds quarter metres above the sea
        public readonly byte[] Rgba = new byte[4 * Size * Size];
        public readonly Point Scale, Offset;

        DistrictCoast(Point low, Point high)
        {
            Scale = new Point(1 / Max(128, high.X - low.X + 16), 1 / Max(128, high.Z - low.Z + 16));
            Offset = new Point(.5f - .5f * (low.X + high.X) * Scale.X,
                               .5f - .5f * (low.Z + high.Z) * Scale.Z);
        }

        static bool Ground(Chunk chunk) => chunk.Vertices.Length > 0 && chunk.Vertices[0].Material == 7;

        public static DistrictCoast Fit(IReadOnlyList<Chunk> prepared)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (int i = 0; i < prepared.Count; i++)
            {
                var chunk = prepared[i];
                if (!Ground(chunk)) continue;
                foreach (ref readonly var v in chunk.Vertices.AsSpan())
                {
                    x0 = Min(x0, v.X); z0 = Min(z0, v.Z);
                    x1 = Max(x1, v.X); z1 = Max(z1, v.Z);
                }
            }
            if (x0 > x1) return new DistrictCoast(default, default);
            var map = new DistrictCoast(new Point(x0, z0), new Point(x1, z1));
            for (int i = 0; i < prepared.Count; i++)
            {
                var chunk = prepared[i];
                if (!Ground(chunk)) continue;
                var f = chunk.Indices;
                var v = chunk.Vertices;
                for (int j = 0; j < f.Length; j += 3)
                    map.Bank(v[f[j]], v[f[j + 1]], v[f[j + 2]]);
            }
            return map;
        }

        void Bank(in Vertex a, in Vertex b, in Vertex c)
        {
            if (a.Y <= Harbor.Sea && b.Y <= Harbor.Sea && c.Y <= Harbor.Sea) return;
            float x = (a.X * Scale.X + Offset.X) * Size - .5f;
            float z = (a.Z * Scale.Z + Offset.Z) * Size - .5f;
            float bx = (b.X - a.X) * (Scale.X * Size), bz = (b.Z - a.Z) * (Scale.Z * Size);
            float cx = (c.X - a.X) * (Scale.X * Size), cz = (c.Z - a.Z) * (Scale.Z * Size);
            float area = bx * cz - bz * cx;
            if (Abs(area) < 1e-8f) return;
            // Clamp samples to the transparent border beyond the survey.
            int left = Math.Max(1, (int)Ceiling(x + Min(0, Min(bx, cx))));
            int right = Math.Min(Size - 2, (int)(x + Max(0, Max(bx, cx))));
            int bottom = Math.Max(1, (int)Ceiling(z + Min(0, Min(bz, cz))));
            int top = Math.Min(Size - 2, (int)(z + Max(0, Max(bz, cz))));
            float inverse = 1 / area;
            for (int row = bottom; row <= top; row++)
            for (int col = left; col <= right; col++)
            {
                float u = ((col - x) * cz - (row - z) * cx) * inverse;
                float v = ((row - z) * bx - (col - x) * bz) * inverse;
                float w = 1 - u - v;
                if (u < -.0001f || v < -.0001f || w < -.0001f) continue;
                float height = a.Y * w + b.Y * u + c.Y * v - Harbor.Sea;
                int at = (row * Size + col) * 4;
                byte level = MeshPolicy.Channel(height / Range);
                if (level <= Rgba[at + 3]) continue;
                Rgba[at] = MeshPolicy.Channel(a.R * w + b.R * u + c.R * v);
                Rgba[at + 1] = MeshPolicy.Channel(a.G * w + b.G * u + c.G * v);
                Rgba[at + 2] = MeshPolicy.Channel(a.B * w + b.B * u + c.B * v);
                Rgba[at + 3] = level;
            }
        }
    }
}
