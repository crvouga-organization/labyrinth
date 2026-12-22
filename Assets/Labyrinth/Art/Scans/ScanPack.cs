using System;
using System.IO;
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

    // One file, read in steps. Shapes come first, then two coded pictures for
    // every page, which SurfaceStream opens. Nothing is allocated before its
    // size has been checked against the bytes at hand.
    public sealed class ScanPack
    {
        public const string Path = "Scans/scans.pack";
        public const string Tag = "LABSCAN2";
        public const int Limit = 16 << 20, PartLimit = 128, PageLimit = 24;
        const int Stored = 18;         // bytes of a corner in the file
        readonly byte[] bytes;
        readonly int[] starts, pictures;
        public readonly int Pages, PageSize, Mips;
        public int Count => starts.Length;

        public ScanPack(byte[] bytes)
        {
            Check(bytes != null && bytes.Length > 32 && bytes.Length <= Limit);
            this.bytes = bytes;
            Check(Encoding.ASCII.GetString(bytes, 0, 8) == Tag);
            Pages = Int(8); PageSize = Int(12); Mips = Int(16);
            int parts = Int(20);
            Check(Int(24) == bytes.Length && Pages > 0 && Pages <= PageLimit && (PageSize == 512 || PageSize == 1024 || PageSize == 2048));
            Check(Mips > 0 && PageSize >> Mips - 1 >= 4 && parts > 0 && parts <= PartLimit && parts == Scans.Count);
            starts = new int[parts]; pictures = new int[2 * Pages];
            int last = 28 + 4 * (parts + 2 * Pages) - 1;
            for (int i = 0; i < parts + 2 * Pages; i++)
            {
                int start = Int(28 + 4 * i);
                Check(start > last && start < bytes.Length);
                last = start;
                if (i < parts) starts[i] = start; else pictures[i - parts] = start;
            }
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

        // Map 0 is colour with alpha. Map 1 is the normal's X and Y, roughness
        // and open sky. A limit of half the page leaves the finest level coded.
        public SurfaceStream Open(int map, int page, int limit = int.MaxValue)
        {
            Check(map >= 0 && map < 2 && page >= 0 && page < Pages);
            var stream = new SurfaceStream(bytes, pictures[2 * page + map], limit);
            Check(stream.Size == PageSize);
            return stream;
        }

        public ScanPart Part(int index)
        {
            int at = starts[index], end = index + 1 < starts.Length ? starts[index + 1] : pictures[0];
            ref readonly var scan = ref Scans.At(index);
            int page = Int(at), levels = Int(at + 4);
            at += 8;
            Check(page >= 0 && page < Pages && levels == scan.Levels);
            var result = new ScanLevel[levels];
            for (int l = 0; l < levels; l++)
            {
                int corners = Int(at), indices = Int(at + 4);
                float error = Int(at + 8) * 1e-6f;
                at += 12;
                Check(corners >= 3 && corners <= 65535 && indices == 3 * scan.Triangles(l) && error >= 0);
                Check((long)at + corners * (long)Stored + 2L * indices <= end);
                result[l] = new ScanLevel(Corners(ref at, corners), Triangles(ref at, indices, corners), error);
            }
            Check(at == end);
            return new ScanPart(page, result);
        }

        // Each field is stored apart as the change from the corner before,
        // low bytes then high bytes, which packs to about half.
        ScanCorner[] Corners(ref int at, int count)
        {
            var result = new ScanCorner[count];
            int from = at;
            ushort x = 0, y = 0, z = 0, u = 0, v = 0;
            byte a = 0, b = 0, c = 0, d = 0, wind = 0, open = 0, phase = 0, thin = 0;
            for (int i = 0; i < count; i++)
            {
                int s = from + i;
                ushort Wide(int field) => (ushort)(bytes[s + field * count] | bytes[s + (field + 1) * count] << 8);
                byte Low(int field) => bytes[s + field * count];
                x += Step(Wide(0)); y += Step(Wide(2)); z += Step(Wide(4)); u += Step(Wide(6)); v += Step(Wide(8));
                a += Low(10); b += Low(11); c += Low(12); d += Low(13);
                wind += Low(14); open += Low(15); phase += Low(16); thin += Low(17);
                ref var to = ref result[i];
                to.X = x; to.Y = y; to.Z = z; to.W = ushort.MaxValue; to.U = u; to.V = v;
                to.NormalX = (sbyte)a; to.NormalY = (sbyte)b; to.TangentX = (sbyte)c; to.TangentY = (sbyte)d;
                to.Wind = wind; to.Open = open; to.Phase = phase; to.Thin = thin;
            }
            at += Stored * count;
            return result;
        }

        static ushort Step(ushort coded) => (ushort)(coded >> 1 ^ -(coded & 1));

        ushort[] Triangles(ref int at, int count, int corners)
        {
            var result = new ushort[count];
            ushort last = 0;
            for (int i = 0; i < count; i++)
            {
                last += Step((ushort)(bytes[at + i] | bytes[at + count + i] << 8));
                Check(last < corners);
                result[i] = last;
            }
            at += 2 * count;
            return result;
        }
    }
}
