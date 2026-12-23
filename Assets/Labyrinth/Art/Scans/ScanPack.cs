using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Art
{
    // Twenty bytes, in the order the graphics layer declares them.
    // Position: four 16-bit shares of the part's box, the last always full.
    // Frame: octahedral normal then octahedral tangent, signed bytes. The
    // second tangent is Cross(normal, tangent) and points up the picture.
    // Colour: wind response, open sky, phase of the sway, light let through.
    // Place: 16-bit shares of the page, V upward.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct ScanCorner
    {
        public ushort X, Y, Z, W;
        public sbyte NormalX, NormalY, TangentX, TangentY;
        public byte Wind, Open, Phase, Thin;
        public ushort U, V;
        public const int Size = 20;
    }

    public sealed class ScanLevel
    {
        public readonly ScanCorner[] Corners;
        public readonly ushort[] Indices;
        // Largest distance between this level and the scan, in metres.
        public readonly float Error;
        internal ScanLevel(ScanCorner[] corners, ushort[] indices, float error)
        {
            Corners = corners; Indices = indices; Error = error;
        }
    }

    public sealed class ScanPart
    {
        public readonly int Page;
        public readonly ScanLevel[] Levels;
        internal ScanPart(int page, ScanLevel[] levels) { Page = page; Levels = levels; }
    }

    // Shapes come first, then two coded pictures for every page of paintings.
    // Nothing is allocated before its size has been checked against the bytes.
    public sealed class ScanPack
    {
        public const string Tag = "LABSCAN2";
        public const int Limit = 12 << 20, PartLimit = 128, PageLimit = 24, PageSize = 1024;
        readonly byte[] bytes;
        readonly int[] starts;
        readonly int shapes;           // where the last shape ends
        // Colour with coverage, then slope, roughness and open sky, like the
        // leaf pages.
        public readonly IReadOnlyList<IngredientSurface> Pages;
        public int Count => starts.Length;

        public ScanPack(byte[] bytes)
        {
            Check(bytes != null && bytes.Length > 32 && bytes.Length <= Limit);
            this.bytes = bytes;
            Check(Encoding.ASCII.GetString(bytes, 0, 8) == Tag);
            int pages = Int(8), parts = Int(12);
            Check(Int(16) == bytes.Length && pages > 0 && pages <= PageLimit && parts <= PartLimit && parts == Scans.Count);
            var all = new int[parts + 2 * pages + 1];
            int last = 20 + 4 * (all.Length - 1) - 1;
            for (int i = 0; i < all.Length; i++)
            {
                all[i] = i + 1 < all.Length ? Int(20 + 4 * i) : bytes.Length;
                Check(all[i] > last && all[i] <= bytes.Length);
                last = all[i];
            }
            starts = new int[parts];
            Array.Copy(all, starts, parts);
            shapes = all[parts];
            byte[] Picture(int index) => bytes.AsSpan(all[index], all[index + 1] - all[index]).ToArray();
            var list = new IngredientSurface[pages];
            for (int i = 0; i < pages; i++)
                list[i] = new IngredientSurface("scans-" + i, 0, new Vector3(.5f), Picture(parts + 2 * i), Picture(parts + 2 * i + 1));
            Pages = Array.AsReadOnly(list);
        }

        static void Check(bool condition)
        {
            if (!condition) throw new InvalidDataException("Invalid or damaged scan pack.");
        }

        int Int(int at)
        {
            Check(at >= 0 && at <= bytes.Length - 4);
            return bytes[at] | bytes[at + 1] << 8 | bytes[at + 2] << 16 | bytes[at + 3] << 24;
        }

        public ScanPart Part(int index)
        {
            int at = starts[index], end = index + 1 < starts.Length ? starts[index + 1] : shapes;
            ref readonly var scan = ref Scans.At(index);
            int page = Int(at), levels = Int(at + 4);
            Check(page >= 0 && page < Pages.Count && levels == scan.Levels);
            var result = new ScanLevel[levels];
            var input = new ScanCoder(bytes, at + 8 + 8 * levels, end);
            for (int l = 0; l < levels; l++)
            {
                int corners = Int(at + 8 + 8 * l);
                float error = Int(at + 12 + 8 * l) * 1e-6f;
                Check(corners >= 3 && corners <= 65535 && error >= 0);
                result[l] = new ScanLevel(Corners(input, corners), Triangles(input, 3 * scan.Triangles(l), corners), error);
            }
            Check(input.Finished);
            return new ScanPart(page, result);
        }

        // How many bits each field of a corner keeps: a box in 8192 steps, an
        // eighth of a texel, and what light and wind can show of the rest.
        internal static readonly int[] Kept = { 13, 13, 13, 13, 13, 8, 8, 6, 6, 5, 6, 5, 5 };

        // Every field is coded as the change from the corner before.
        static ScanCorner[] Corners(ScanCoder input, int count)
        {
            var result = new ScanCorner[count];
            var last = new int[Kept.Length];
            for (int i = 0; i < count; i++)
            {
                for (int f = 0; f < last.Length; f++)
                    last[f] = last[f] + input.Signed(f) & (1 << Kept[f]) - 1;
                ref var to = ref result[i];
                to.X = Share(last[0]); to.Y = Share(last[1]); to.Z = Share(last[2]); to.W = ushort.MaxValue;
                to.U = Share(last[3]); to.V = Share(last[4]);
                to.NormalX = (sbyte)last[5]; to.NormalY = (sbyte)last[6];
                to.TangentX = Turn(last[7]); to.TangentY = Turn(last[8]);
                to.Wind = Part(last[9], 5); to.Open = Part(last[10], 6); to.Phase = Part(last[11], 5); to.Thin = Part(last[12], 5);
            }
            return result;
        }

        static ushort Share(int v) => (ushort)(v << 3 | v >> 10);
        static byte Part(int v, int bits) => (byte)(v << 8 - bits | v >> 2 * bits - 8);
        static sbyte Turn(int v) => (sbyte)Math.Max(-127, (v << 26 >> 26) * 4);

        // Counted down from the next unseen corner. Zero introduces it.
        static ushort[] Triangles(ScanCoder input, int count, int corners)
        {
            var result = new ushort[count];
            int next = 0;
            for (int i = 0; i < count; i++)
            {
                int back = input.Number(Kept.Length), at = next - back;
                Check(at >= 0 && at < corners);
                if (back == 0) next++;
                result[i] = (ushort)at;
            }
            Check(next == corners);
            return result;
        }
    }
}
