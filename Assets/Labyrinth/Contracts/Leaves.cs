using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public enum LeafKind : byte
    {
        Oak, Beech, Alder, Fir, Pine, Fern, Bracken, Palm, Ivy, Hedge, Grass, Reed, Shrub, Flower, Litter, Count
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
            "oak", "beech", "alder", "conifer", "fern", "palm", "climber", "grass", "reed", "shrub", "flower", "litter"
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
            new LeafCell("litter-needles", LeafKind.Litter, 11, 512, 512, 512, 512, .4f)
        };

        public static IReadOnlyList<LeafCell> All => Table;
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
