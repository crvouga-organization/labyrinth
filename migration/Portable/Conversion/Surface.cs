using System;
using System.Buffers.Binary;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland
    {
        // The archived inlet has a 2 m grid with a sparse 32-bit rank directory for rivers.
        const int Side = 577, Cells = Side * Side, Header = 96, Index = Header + 5 * Cells;
        const int Water = Index + (Cells + 31) / 32 * 6, InletPage = Water + 32768 * 6;
        readonly ReadOnlyMemory<byte> inlet, town;

        readonly struct Triangle
        {
            public readonly int A, B, C;
            public readonly float U, V, W;
            public Triangle(float x, float z, int width, int height)
            {
                int col = Math.Clamp((int)MathF.Floor(x), 0, width - 2);
                int row = Math.Clamp((int)MathF.Floor(z), 0, height - 2);
                float u = x - col, v = z - row;
                A = row * width + col;
                B = A + (u > v ? 1 : width);
                C = A + width + 1;
                U = 1 - MathF.Max(u, v);
                V = MathF.Abs(u - v);
                W = MathF.Min(u, v);
            }
            public float Blend(float a, float b, float c) => a * U + b * V + c * W;
        }

        readonly struct Vertex
        {
            public readonly float Ground, River;
            public readonly Point Flow;
            public readonly uint Soil;
            static float Y(ReadOnlySpan<byte> src) =>
                Harbor.Sea + (BinaryPrimitives.ReadUInt16LittleEndian(src) - 2250) * 0.002f;

            public Vertex(ReadOnlySpan<byte> src, int i)
            {
                var at = src[(Header + i * 5)..];
                Ground = Y(at);
                Soil = BinaryPrimitives.ReadUInt32LittleEndian(at[2..]) & 0xffffff;
                var group = src[(Index + (i / 32) * 6)..];
                uint mask = BinaryPrimitives.ReadUInt32LittleEndian(group);
                uint bit = 1u << (i % 32);
                River = float.NaN;
                Flow = default;
                if ((mask & bit) == 0) return;
                int rank = BinaryPrimitives.ReadUInt16LittleEndian(group[4..]) +
                           BitOperations.PopCount(mask & (bit - 1));
                var water = src[(Water + rank * 6)..];
                River = Y(water);
                Flow = new Point(BinaryPrimitives.ReadInt16LittleEndian(water[2..]),
                    BinaryPrimitives.ReadInt16LittleEndian(water[4..])) * 0.001f;
            }
        }

        public Surface Sample(Point p)
        {
            if (!p.Finite) throw new ArgumentException("Nonfinite survey sample.");
            if (MathF.Abs(p.X) > 576 || MathF.Abs(p.Z) > 576)
                return new Surface(Harbor.Sea - 4.5f, Harbor.Sea, 0, 0, 0, 0, 0, default);
            var tri = new Triangle(p.X * 0.5f + 288, p.Z * 0.5f + 288, Side, Side);
            var a = new Vertex(inlet.Span, tri.A);
            var b = new Vertex(inlet.Span, tri.B);
            var c = new Vertex(inlet.Span, tri.C);
            float y = tri.Blend(a.Ground, b.Ground, c.Ground);
            float level = tri.Blend(tri.U > 0 ? a.River : 0, tri.V > 0 ? b.River : 0,
                                    tri.W > 0 ? c.River : 0);
            Point flow = level > y ? a.Flow * tri.U + b.Flow * tri.V + c.Flow * tri.W : default;
            float water = level > y ? MathF.Max(level, Harbor.Sea) : Harbor.Sea;
            float soil(int shift) => tri.Blend((a.Soil >> shift) & 63, (b.Soil >> shift) & 63,
                                              (c.Soil >> shift) & 63) / 63f;
            float wear = 0;
            Refine(p, ref y, ref wear);
            return new Surface(y, water, soil(0), soil(6), soil(12), soil(18), wear, flow);
        }
    }
}
