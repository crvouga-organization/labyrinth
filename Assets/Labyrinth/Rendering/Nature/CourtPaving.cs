using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // A blade can stand well to one side of its tuft. The half-metre
    // meadow decides how much grows. The cut flags veto individual roots.
    // One bit per 1/16 m square, eight across and four deep per texel.
    internal sealed class CourtPaving
    {
        const int Scale = 16;
        public readonly Point Low;
        public readonly int Width, Height;
        public readonly byte[] Stones;

        // A road may run well beyond the outer court. Size this upload
        // once, to the surviving faces of both generations of masonry.
        public CourtPaving(IReadOnlyList<(Point Near, Point Far)> slabs, IReadOnlyList<Chunk> chunks)
        {
            float x0 = float.MaxValue, z0 = x0, x1 = float.MinValue, z1 = x1;
            void Enclose(Point p)
            {
                x0 = Min(x0, p.X); x1 = Max(x1, p.X);
                z0 = Min(z0, p.Z); z1 = Max(z1, p.Z);
            }
            for (int i = 0; i < slabs.Count; i++) { Enclose(slabs[i].Near); Enclose(slabs[i].Far); }
            for (int i = 0; i < chunks.Count; i++)
            {
                var faces = chunks[i].Flagstones;
                if (faces == null) continue;
                for (int f = 0; f < faces.Count; f++)
                {
                    var (a, b, c) = faces[f];
                    Enclose(a); Enclose(b); Enclose(c);
                }
            }
            Low = x1 < x0 ? default : new Point(Floor(x0), Floor(z0));
            Width = (int)Max(1, Ceiling(x1 * (Scale / 8)) - Low.X * (Scale / 8));
            Height = (int)Max(1, Ceiling(z1 * (Scale / 4)) - Low.Z * (Scale / 4));
            Stones = new byte[Width * Height * 4];

            for (int i = 0; i < slabs.Count; i++)
            {
                var (near, far) = slabs[i];
                int left = Edge(near.X), right = Edge(far.X), end = Edge(far.Z);
                for (int z = Edge(near.Z); z < end; z++) Course(z, left, right);
            }
            for (int i = 0; i < chunks.Count; i++)
            {
                var faces = chunks[i].Flagstones;
                if (faces == null) continue;
                for (int f = 0; f < faces.Count; f++)
                {
                    var (a, b, c) = faces[f];
                    Lay(a, b, c);
                }
            }
        }

        // The first cell whose centre lies on or past this edge.
        static int Edge(float x) => (int)Ceiling(x * Scale - .5f);

        void Course(int z, int x0, int x1)
        {
            // Round in world coordinates first. Adding an older, more
            // distant road must never shift the last bit of a joint.
            int offset = (int)Low.X * Scale;
            x0 -= offset; x1 -= offset;
            z -= (int)Low.Z * Scale;
            int row = (z >> 2) * Width * 4 + (z & 3);
            for (int x = x0; x < x1;)
            {
                int first = x & 7, count = System.Math.Min(x1 - x, 8 - first);
                Stones[row + (x >> 3) * 4] |= (byte)(((1 << count) - 1) << first);
                x += count;
            }
        }

        // The older roads cross a court at any angle. Horizontal edges
        // fall outside the half-open span of rows they would cover.
        void Lay(Point a, Point b, Point c)
        {
            if (a.Z > b.Z) (a, b) = (b, a);
            if (b.Z > c.Z) (b, c) = (c, b);
            if (a.Z > b.Z) (a, b) = (b, a);
            static float At(Point p, Point q, float z) => p.X + (q.X - p.X) * ((z - p.Z) / (q.Z - p.Z));
            int end = Edge(c.Z);
            for (int z = Edge(a.Z); z < end; z++)
            {
                float row = (z + .5f) / Scale;
                float left = At(a, c, row), right = row < b.Z ? At(a, b, row) : At(b, c, row);
                Course(z, Edge(Min(left, right)), Edge(Max(left, right)));
            }
        }
    }
}
