using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The height of the land as it is drawn. Its faces only follow the survey
    // to within a few centimetres, which is as high as cropped grass. Whatever
    // is set down for the eye alone stands on this, so that a hollow does not
    // swallow it. What anyone walks on is the survey's.
    internal sealed class DrawnGround
    {
        // The points that CoverMap reads, in pages. Only dry land has any.
        public const float Texel = CoverMap.Texel;
        const int Cells = 32, Wide = 176, Half = Wide / 2;
        const float Low = Harbor.Sea - 1.5f, Steps = 256, Trust = .16f;
        readonly ushort[][] pages = new ushort[Wide * Wide][];

        public int Pages { get; private set; }

        public static DrawnGround Of(IReadOnlyList<Chunk> prepared)
        {
            var ground = new DrawnGround();
            foreach (var chunk in prepared) if (chunk != null && chunk.Waterline.Length > 0) ground.Lay(chunk);
            return ground;
        }

        public void Lay(Chunk chunk)
        {
            var f = chunk.Indices;
            var v = chunk.Vertices;
            for (int j = 0; j < f.Length; j += 3) Lay(v[f[j]], v[f[j + 1]], v[f[j + 2]]);
        }

        void Lay(in Vertex a, in Vertex b, in Vertex c)
        {
            if (a.Y < Low && b.Y < Low && c.Y < Low) return;
            // The apron out to the horizon is no land.
            const float edge = Half * Cells * Texel;
            if (Max(Abs(a.X), Abs(a.Z)) >= edge || Max(Abs(b.X), Abs(b.Z)) >= edge || Max(Abs(c.X), Abs(c.Z)) >= edge) return;
            float x = a.X / Texel - .5f, z = a.Z / Texel - .5f;
            float bx = (b.X - a.X) / Texel, bz = (b.Z - a.Z) / Texel, cx = (c.X - a.X) / Texel, cz = (c.Z - a.Z) / Texel;
            float area = bx * cz - bz * cx;
            if (Abs(area) < 1e-6f) return;
            int left = (int)Ceiling(x + Min(0, Min(bx, cx)) - .001f), right = (int)Floor(x + Max(0, Max(bx, cx)) + .001f);
            int bottom = (int)Ceiling(z + Min(0, Min(bz, cz)) - .001f), top = (int)Floor(z + Max(0, Max(bz, cz)) + .001f);
            float inverse = 1 / area;
            for (int row = bottom; row <= top; row++)
            for (int col = left; col <= right; col++)
            {
                float u = ((col - x) * cz - (row - z) * cx) * inverse, v = ((row - z) * bx - (col - x) * bz) * inverse;
                if (u < -.001f || v < -.001f || u + v > 1.001f) continue;
                float y = (a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y) - Low) * Steps;
                if (y < 1 || y > 65534) continue;
                int page = (Math.DivRem(row + Half * Cells, Cells, out int j)) * Wide + Math.DivRem(col + Half * Cells, Cells, out int i);
                if ((uint)page >= (uint)pages.Length) continue;
                var into = pages[page];
                if (into == null) { into = pages[page] = new ushort[Cells * Cells]; Pages++; }
                ushort level = (ushort)(y + .5f);
                // Where a bank folds over itself one sees the upper side.
                if (level > into[j * Cells + i]) into[j * Cells + i] = level;
            }
        }

        // Zero where nothing is drawn.
        int Raw(int col, int row)
        {
            col += Half * Cells; row += Half * Cells;
            if ((uint)col >= Wide * Cells || (uint)row >= Wide * Cells) return 0;
            var page = pages[row / Cells * Wide + col / Cells];
            return page == null ? 0 : page[row % Cells * Cells + col % Cells];
        }

        // The drawn height at a place where the survey has the ground at y. On
        // a wall or a fold the points lie too far apart and the survey knows better.
        public float At(Point p, float y)
        {
            float x = p.X / Texel - .5f, z = p.Z / Texel - .5f, sum = 0;
            int col = (int)Floor(x), row = (int)Floor(z);
            x -= col; z -= row;
            for (int k = 0; k < 4; k++)
            {
                float share = ((k & 1) == 0 ? 1 - x : x) * ((k & 2) == 0 ? 1 - z : z);
                if (share < .001f) continue;
                int raw = Raw(col + (k & 1), row + (k >> 1));
                if (raw == 0) return y;
                sum += share * raw;
            }
            float seen = sum / Steps + Low;
            return Abs(seen - y) < Trust ? seen : y;
        }
    }
}
