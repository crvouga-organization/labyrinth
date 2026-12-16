using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Persistence;
using static Labyrinth.Checks.Banks;
using static Labyrinth.Persistence.SurveyField;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland
    {
        // The archived inlet has a sparse rank table for wet vertices and a
        // separate two-metre collision bank with the village earthworks.
        const int Header = 96, Index = Header + 5 * Vertices;
        const int Water = Index + (Vertices + 31) / 32 * 6, InletPage = Water + 32768 * 6;
        const int HavenPage = 48 + 2 * 129 * 129 + 3 * 45 * 45;

        static float Height(ushort code) => Harbor.Sea + (code - 2250) * 0.002f;

        static SurveyVertex Vertex(ReadOnlySpan<byte> raw, int i, float ground)
        {
            var at = raw[(Header + i * 5)..];
            float y = Height(BinaryPrimitives.ReadUInt16LittleEndian(at));
            uint soil = BinaryPrimitives.ReadUInt32LittleEndian(at[2..]) & 0xffffff;
            var group = raw[(Index + (i / 32) * 6)..];
            uint mask = BinaryPrimitives.ReadUInt32LittleEndian(group);
            uint bit = 1u << (i % 32);
            if ((mask & bit) == 0) return new SurveyVertex(y, ground, soil, null, 0, 0);
            int rank = BinaryPrimitives.ReadUInt16LittleEndian(group[4..]) + BitOperations.PopCount(mask & (bit - 1));
            if (rank >= 32768) throw new InvalidDataException("Invalid river station.");
            var water = new Cursor(raw[(Water + rank * 6)..]);
            return new SurveyVertex(y, ground, soil, Height(water.U16()), water.I16(), water.I16());
        }

        static float Bank(ReadOnlySpan<byte> raw, int i) =>
            BinaryPrimitives.ReadInt16LittleEndian(raw[(3 * i)..]) * 0.001f;

        static float PondBed(ReadOnlySpan<byte> raw, Point delta, float ground)
        {
            if (MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Z)) >= 44) return ground;
            float x = (delta.X + 44) / 2, z = (delta.Z + 44) / 2;
            int i = Math.Min(43, (int)x), j = Math.Min(43, (int)z);
            float u = x - i, v = z - j;
            int k = j * 45 + i;
            float a = Bank(raw, k) * (1 - u) + Bank(raw, k + 1) * u;
            float b = Bank(raw, k + 45) * (1 - u) + Bank(raw, k + 46) * u;
            return ground + (a * (1 - v) + b * v);
        }

        // Compiled into half-metre heights at import time. Preserve the fine
        // perimeter, whose inward weight is zero against the two-metre mesh.
        static float Hill(float x, float z)
        {
            float S(float q) => Rules.Ease(q);
            float inward = S((28 - MathF.Abs(x)) / 4) * S((z + 38) / 6) * S((8 - z) / 6);
            float flank = S((MathF.Abs(x) - 3) / 14);
            float crest = z + 13 + 2.25f * MathF.Sin(x * 0.29f) + 0.7f * MathF.Cos(x * 0.59f);
            float knoll = 3.18f * S((crest + 15) / 15) * (1 - S(crest / 18));
            float hollow = -0.68f * S((z + 35) / 7) * (1 - S((z + 28) / 8));
            float shelves = flank * (1.08f + 0.78f * MathF.Sin(0.27f * x + 0.19f * z)
                                        + 0.64f * MathF.Cos(z * 0.3f - x * 0.18f));
            float path = MathF.Sin((z + 38) / 46 * MathF.Tau) * (0.65f + 0.39f * MathF.Sin(z * 0.26f));
            float worn = S(MathF.Abs(x - path) / 1.23f);
            return inward * (knoll + hollow + shelves + 0.09f * MathF.Sin(x * 0.71f + z * 0.5f)
                + worn * (0.14f + 0.063f * MathF.Sin(x * 1.29f - z * 0.94f)));
        }

        SurveyField ReadField(int index, Footway[] paths)
        {
            var basin = new Cursor(Page(source.Basin, index, 8 + Vertices * 6).Span[8..]);
            var header = new Cursor(source.Haven);
            if (header.U16() != source.Seeds.Length || !header.Take(6).SequenceEqual(new byte[] {129, 4, 45, 2, 0, 0}))
                throw new InvalidDataException("Incompatible haven grid.");
            var haven = new Cursor(Page(source.Haven, index, HavenPage, 8).Span[8..]);
            Point pond = haven.Point();
            float pondY = haven.F32(), pondReach = haven.F32() * 1.30f;
            haven.Take(24 + 2 * 129 * 129);
            var bank = haven.Take(3 * 45 * 45);
            var terrain = new SurveyVertex[Vertices];
            for (int i = 0; i < Vertices; i++)
            {
                Point p = new Point((i % Side - 288) * 2, (i / Side - 288) * 2);
                float y = PondBed(bank, p - pond, basin.F32());
                basin.Take(2);
                terrain[i] = Vertex(inlet.Span, i, y);
            }
            var page = new Cursor(town.Span[TownGrid..]);
            var heights = new float[TownWidth * TownHeight];
            for (int i = 0; i < heights.Length; ++i) heights[i] = page.F32();
            byte[] wear = page.Take(heights.Length).ToArray();
            float bed = terrain[269 * Side + 288].Natural;
            var court = new float[CourtWidth * CourtRows];
            for (int i = 0; i < court.Length; ++i)
                court[i] = bed + Hill(i % CourtWidth * 0.5f - 28, i / CourtWidth * 0.5f - 38);
            var yard = new float[YardWidth * YardRows];
            for (int i = 0; i < yard.Length; ++i)
                yard[i] = bed + Rules.Clamp(i / YardWidth * 0.5f - 2, 0, 14) * 0.2f;
            return new SurveyField(Port.Center, pond, pondY, pondReach, terrain, heights, wear, court, yard, paths);
        }
    }
}
