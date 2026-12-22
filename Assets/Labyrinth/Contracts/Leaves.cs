using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public enum LeafKind : byte
    {
        Oak, Beech, Alder, Fir, Pine, Fern, Bracken, Palm, Ivy, Hedge, Grass, Reed, Shrub, Flower, Litter,
        Holm, Twig, Clipped, Count
    }

    // One cutout on the foliage pages and how large it is in life. A card of
    // Width by Height metres carries the whole cell. The part grows from the
    // middle of the lower edge, except litter, which lies flat round its middle.
    public readonly struct LeafCell
    {
        public const int Page = 1024;
        public readonly string Name;
        public readonly LeafKind Kind;
        // Page in the array, then the cell in texels of a 1024 page, row 0 lowest.
        public readonly byte Slice;
        public readonly short X, Y, Wide, High;
        public readonly float Width, Height;

        internal LeafCell(string name, LeafKind kind, int slice, int x, int y, int wide, int high, float height)
        {
            Name = name; Kind = kind; Slice = (byte)slice;
            X = (short)x; Y = (short)y; Wide = (short)wide; High = (short)high;
            Height = height; Width = height * wide / high;
        }

        public float U0 => X / (float)Page;
        public float V0 => Y / (float)Page;
        public float U1 => (X + Wide) / (float)Page;
        public float V1 => (Y + High) / (float)Page;
    }

    // Authored here and painted by tools/ingredients/Materials from the same
    // table, so a card, its picture and its reach agree. Append new pages.
    public static class Leaves
    {
        public static readonly string[] Pages =
        {
            "oak", "beech", "alder", "conifer", "fern", "palm", "climber", "grass", "reed", "shrub", "flower", "litter",
            "holm", "clipped"
        };

        static readonly LeafCell[] Table =
        {
            new LeafCell("oak-0", LeafKind.Oak, 0, 0, 0, 512, 512, .72f),
            new LeafCell("oak-1", LeafKind.Oak, 0, 512, 0, 512, 512, .72f),
            new LeafCell("oak-2", LeafKind.Oak, 0, 0, 512, 512, 512, .72f),
            new LeafCell("oak-3", LeafKind.Oak, 0, 512, 512, 512, 512, .72f),
            new LeafCell("beech-0", LeafKind.Beech, 1, 0, 0, 512, 512, .66f),
            new LeafCell("beech-1", LeafKind.Beech, 1, 512, 0, 512, 512, .66f),
            new LeafCell("beech-2", LeafKind.Beech, 1, 0, 512, 512, 512, .66f),
            new LeafCell("beech-3", LeafKind.Beech, 1, 512, 512, 512, 512, .66f),
            new LeafCell("alder-0", LeafKind.Alder, 2, 0, 0, 512, 512, .6f),
            new LeafCell("alder-1", LeafKind.Alder, 2, 512, 0, 512, 512, .6f),
            new LeafCell("alder-2", LeafKind.Alder, 2, 0, 512, 512, 512, .6f),
            new LeafCell("alder-3", LeafKind.Alder, 2, 512, 512, 512, 512, .6f),
            new LeafCell("fir-0", LeafKind.Fir, 3, 0, 0, 512, 512, .8f),
            new LeafCell("fir-1", LeafKind.Fir, 3, 512, 0, 512, 512, .8f),
            new LeafCell("pine-0", LeafKind.Pine, 3, 0, 512, 512, 512, .7f),
            new LeafCell("pine-1", LeafKind.Pine, 3, 512, 512, 512, 512, .7f),
            new LeafCell("fern-0", LeafKind.Fern, 4, 0, 0, 256, 1024, .8f),
            new LeafCell("fern-1", LeafKind.Fern, 4, 256, 0, 256, 1024, .8f),
            new LeafCell("bracken-0", LeafKind.Bracken, 4, 512, 0, 512, 1024, 1.2f),
            new LeafCell("palm-0", LeafKind.Palm, 5, 0, 0, 512, 1024, 2.4f),
            new LeafCell("palm-1", LeafKind.Palm, 5, 512, 0, 512, 1024, 2.4f),
            new LeafCell("ivy-0", LeafKind.Ivy, 6, 0, 0, 512, 512, .7f),
            new LeafCell("ivy-1", LeafKind.Ivy, 6, 512, 0, 512, 512, .7f),
            new LeafCell("hedge-0", LeafKind.Hedge, 6, 0, 512, 512, 512, .4f),
            new LeafCell("hedge-1", LeafKind.Hedge, 6, 512, 512, 512, 512, .4f),
            new LeafCell("grass-lush", LeafKind.Grass, 7, 0, 0, 512, 512, .42f),
            new LeafCell("grass-seed", LeafKind.Grass, 7, 512, 0, 512, 512, .7f),
            new LeafCell("grass-dry", LeafKind.Grass, 7, 0, 512, 512, 512, .5f),
            new LeafCell("grass-dune", LeafKind.Grass, 7, 512, 512, 512, 512, .85f),
            new LeafCell("reed-0", LeafKind.Reed, 8, 0, 0, 512, 1024, 2.2f),
            new LeafCell("reed-1", LeafKind.Reed, 8, 512, 0, 256, 1024, 2f),
            new LeafCell("rush-0", LeafKind.Reed, 8, 768, 0, 256, 1024, 1.2f),
            new LeafCell("shrub-broad", LeafKind.Shrub, 9, 0, 0, 512, 512, .7f),
            new LeafCell("shrub-laurel", LeafKind.Shrub, 9, 512, 0, 512, 512, .6f),
            new LeafCell("shrub-willow", LeafKind.Shrub, 9, 0, 512, 512, 512, .6f),
            new LeafCell("shrub-berry", LeafKind.Shrub, 9, 512, 512, 512, 512, .5f),
            new LeafCell("dandelion", LeafKind.Flower, 10, 0, 0, 256, 512, .34f),
            new LeafCell("celandine", LeafKind.Flower, 10, 256, 0, 256, 512, .26f),
            new LeafCell("daisy", LeafKind.Flower, 10, 512, 0, 256, 512, .5f),
            new LeafCell("thrift", LeafKind.Flower, 10, 768, 0, 256, 512, .28f),
            new LeafCell("periwinkle", LeafKind.Flower, 10, 0, 512, 256, 512, .36f),
            new LeafCell("sorrel", LeafKind.Flower, 10, 256, 512, 256, 512, .24f),
            new LeafCell("nettle", LeafKind.Flower, 10, 512, 512, 256, 512, .7f),
            new LeafCell("dock", LeafKind.Flower, 10, 768, 512, 256, 512, .6f),
            new LeafCell("litter-oak", LeafKind.Litter, 11, 0, 0, 512, 512, .6f),
            new LeafCell("litter-beech", LeafKind.Litter, 11, 512, 0, 512, 512, .5f),
            new LeafCell("litter-mixed", LeafKind.Litter, 11, 0, 512, 512, 512, .6f),
            new LeafCell("litter-needles", LeafKind.Litter, 11, 512, 512, 512, 512, .4f),
            new LeafCell("holm-0", LeafKind.Holm, 12, 0, 0, 512, 512, .5f),
            new LeafCell("holm-1", LeafKind.Holm, 12, 512, 0, 512, 512, .5f),
            new LeafCell("twig-0", LeafKind.Twig, 12, 0, 512, 512, 512, .8f),
            new LeafCell("twig-1", LeafKind.Twig, 12, 512, 512, 512, 512, .8f),
            new LeafCell("clipped", LeafKind.Clipped, 13, 0, 0, 1024, 1024, 1f)
        };

        // Corners of a tight outline of each cell, x then y in 255ths of the
        // cell, counterclockwise. Measured from the pages with
        // Materials outline, so that no card draws the empty part of a cell.
        static readonly byte[][] Outlines =
        {
            // <outlines>
            new byte[] { 97, 0, 130, 0, 189, 56, 217, 128, 172, 200, 114, 238, 14, 191, 8, 59 }, // oak-0
            new byte[] { 62, 45, 106, 0, 169, 0, 253, 124, 226, 227, 51, 244, 23, 219, 12, 105 }, // oak-1
            new byte[] { 32, 80, 86, 0, 176, 0, 238, 77, 244, 181, 180, 238, 23, 228, 17, 146 }, // oak-2
            new byte[] { 28, 128, 113, 0, 129, 0, 229, 50, 244, 198, 224, 228, 58, 241, 28, 191 }, // oak-3
            new byte[] { 63, 59, 95, 0, 130, 0, 165, 41, 218, 144, 212, 238, 47, 245, 26, 225 }, // beech-0
            new byte[] { 120, 0, 131, 0, 204, 75, 232, 138, 247, 222, 107, 242, 37, 219, 27, 73 }, // beech-1
            new byte[] { 45, 47, 100, 0, 134, 0, 218, 103, 214, 216, 139, 242, 29, 228, 17, 180 }, // beech-2
            new byte[] { 106, 0, 129, 0, 240, 88, 249, 201, 186, 232, 120, 227, 63, 162, 56, 114 }, // beech-3
            new byte[] { 58, 38, 125, 0, 153, 0, 219, 91, 235, 193, 177, 238, 32, 241, 11, 101 }, // alder-0
            new byte[] { 123, 0, 159, 0, 227, 61, 248, 193, 221, 215, 98, 245, 53, 202, 15, 139 }, // alder-1
            new byte[] { 51, 53, 125, 0, 168, 0, 210, 64, 235, 133, 221, 222, 122, 239, 13, 212 }, // alder-2
            new byte[] { 101, 0, 136, 0, 191, 27, 233, 109, 246, 210, 123, 235, 45, 223, 40, 98 }, // alder-3
            new byte[] { 69, 17, 125, 0, 130, 0, 211, 27, 210, 79, 135, 255, 88, 255, 47, 76 }, // fir-0
            new byte[] { 71, 24, 125, 0, 129, 0, 204, 39, 187, 249, 169, 255, 143, 253, 44, 63 }, // fir-1
            new byte[] { 83, 59, 125, 0, 129, 0, 202, 74, 203, 192, 156, 235, 97, 187, 61, 118 }, // pine-0
            new byte[] { 58, 81, 126, 0, 130, 0, 205, 70, 161, 177, 129, 224, 67, 232, 47, 134 }, // pine-1
            new byte[] { 22, 26, 124, 0, 170, 0, 188, 109, 170, 239, 141, 246, 81, 179, 12, 80 }, // fern-0
            new byte[] { 113, 0, 181, 0, 219, 42, 212, 124, 198, 160, 153, 215, 72, 246, 12, 10 }, // fern-1
            new byte[] { 0, 57, 124, 0, 131, 0, 255, 67, 255, 89, 156, 243, 104, 238, 0, 98 }, // bracken-0
            new byte[] { 7, 55, 125, 0, 131, 0, 219, 62, 230, 165, 171, 244, 90, 245, 7, 200 }, // palm-0
            new byte[] { 33, 66, 124, 0, 131, 0, 243, 54, 250, 185, 155, 247, 60, 240, 25, 144 }, // palm-1
            new byte[] { 0, 134, 20, 0, 227, 0, 255, 126, 255, 182, 165, 241, 43, 252, 0, 210 }, // ivy-0
            new byte[] { 205, 0, 222, 35, 232, 222, 192, 255, 68, 247, 53, 221, 37, 118, 34, 0 }, // ivy-1
            new byte[] { 125, 0, 132, 0, 215, 92, 182, 165, 117, 255, 82, 255, 65, 188, 40, 80 }, // hedge-0
            new byte[] { 125, 0, 131, 0, 208, 77, 202, 132, 124, 255, 82, 255, 53, 151, 48, 63 }, // hedge-1
            new byte[] { 76, 0, 180, 0, 224, 88, 239, 135, 191, 217, 114, 235, 17, 171, 5, 133 }, // grass-lush
            new byte[] { 37, 44, 75, 0, 180, 0, 234, 61, 220, 214, 107, 241, 105, 241, 22, 146 }, // grass-seed
            new byte[] { 0, 78, 69, 0, 210, 0, 255, 87, 255, 117, 216, 214, 111, 245, 0, 212 }, // grass-dry
            new byte[] { 10, 41, 74, 0, 175, 0, 255, 104, 255, 173, 141, 245, 82, 244, 4, 112 }, // grass-dune
            new byte[] { 62, 0, 170, 0, 250, 45, 255, 157, 243, 242, 66, 231, 2, 178, 0, 159 }, // reed-0
            new byte[] { 0, 36, 110, 0, 154, 0, 255, 37, 255, 181, 234, 232, 48, 226, 0, 210 }, // reed-1
            new byte[] { 0, 89, 90, 0, 163, 0, 255, 113, 255, 202, 234, 235, 81, 242, 0, 199 }, // rush-0
            new byte[] { 16, 50, 81, 0, 193, 0, 253, 69, 209, 184, 122, 243, 74, 233, 13, 170 }, // shrub-broad
            new byte[] { 74, 37, 125, 0, 163, 0, 222, 48, 236, 148, 221, 221, 66, 226, 20, 151 }, // shrub-laurel
            new byte[] { 73, 35, 126, 0, 130, 0, 174, 17, 214, 132, 171, 229, 55, 236, 19, 209 }, // shrub-willow
            new byte[] { 97, 0, 156, 0, 240, 79, 241, 160, 222, 244, 66, 227, 34, 194, 30, 65 }, // shrub-berry
            new byte[] { 0, 24, 89, 0, 162, 0, 255, 42, 255, 82, 217, 187, 17, 227, 0, 73 }, // dandelion
            new byte[] { 0, 24, 101, 0, 158, 0, 255, 16, 255, 109, 198, 185, 142, 186, 0, 140 }, // celandine
            new byte[] { 0, 133, 33, 19, 108, 0, 156, 0, 230, 87, 253, 131, 232, 203, 0, 170 }, // daisy
            new byte[] { 160, 0, 255, 11, 255, 54, 227, 143, 186, 177, 33, 177, 3, 116, 0, 0 }, // thrift
            new byte[] { 0, 42, 113, 0, 142, 0, 255, 35, 255, 191, 97, 243, 23, 241, 0, 152 }, // periwinkle
            new byte[] { 0, 52, 92, 0, 158, 0, 255, 46, 255, 149, 201, 234, 141, 229, 0, 162 }, // sorrel
            new byte[] { 0, 98, 29, 42, 109, 0, 147, 0, 231, 32, 251, 185, 159, 217, 0, 240 }, // nettle
            new byte[] { 57, 19, 109, 0, 157, 0, 255, 31, 255, 193, 246, 255, 84, 255, 13, 55 }, // dock
            new byte[] { 6, 81, 68, 8, 248, 17, 239, 142, 195, 247, 73, 255, 36, 253, 0, 123 }, // litter-oak
            new byte[] { 30, 18, 168, 0, 216, 49, 255, 145, 192, 237, 123, 255, 21, 218, 2, 141 }, // litter-beech
            new byte[] { 61, 15, 206, 10, 249, 119, 238, 166, 184, 244, 97, 251, 43, 225, 8, 72 }, // litter-mixed
            new byte[] { 0, 40, 101, 0, 181, 5, 255, 69, 255, 188, 181, 255, 62, 255, 0, 199 }, // litter-needles
            new byte[] { 36, 120, 112, 0, 140, 0, 245, 101, 226, 211, 171, 241, 67, 229, 17, 190 }, // holm-0
            new byte[] { 71, 0, 130, 0, 209, 45, 245, 101, 228, 216, 154, 236, 59, 242, 17, 105 }, // holm-1
            new byte[] { 53, 90, 125, 0, 130, 0, 203, 40, 224, 200, 199, 245, 87, 249, 23, 154 }, // twig-0
            new byte[] { 70, 156, 81, 67, 125, 0, 130, 0, 247, 91, 245, 141, 195, 248, 64, 247 }, // twig-1
            new byte[] { 0, 0, 255, 0, 255, 255, 0, 255 }, // clipped
            // </outlines>
        };

        public static IReadOnlyList<LeafCell> All => Table;
        // The face of a clipped hedge meets itself on all sides, so one card
        // may carry it many times over.
        public static bool Tiles(int page) => page == 13;
        // Five to eight corners. The first one is not special, a fan from it
        // covers the outline.
        public static ReadOnlySpan<byte> Outline(int index) => Outlines[index];
        public static int Count => Table.Length;
        public static ref readonly LeafCell At(int index) => ref Table[index];

        public static int Find(string name)
        {
            for (int i = 0; i < Table.Length; i++) if (Table[i].Name == name) return i;
            throw new KeyNotFoundException(name);
        }

        // Cells of one kind lie together.
        public static (int First, int Count) Of(LeafKind kind)
        {
            int first = 0;
            while (first < Table.Length && Table[first].Kind != kind) first++;
            int count = 0;
            while (first + count < Table.Length && Table[first + count].Kind == kind) count++;
            return (first, count);
        }

        // The same draw always picks the same cell.
        public static int Pick(LeafKind kind, uint draw)
        {
            var (first, count) = Of(kind);
            if (count == 0) throw new ArgumentOutOfRangeException(nameof(kind));
            return first + (int)(draw % (uint)count);
        }
    }
}
