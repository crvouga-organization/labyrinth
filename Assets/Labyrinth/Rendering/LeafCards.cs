using System;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Which part of a plant a card shows. One byte names a cell on the scanned
    // leaf pages, counted from one: eight to a page. The fragment shader reads
    // it back in LeafWindow. Zero is ivy.
    internal static class LeafCards
    {
        public static readonly byte[]
            Ivy = Codes("ivy-0", "ivy-1"),
            Hedge = Codes("hedge-0", "hedge-1"),
            Shrub = Codes("shrub-broad", "shrub-laurel", "shrub-willow", "shrub-berry"),
            Grass = Codes("grass-lush", "grass-seed"),
            Flowers = Codes("dandelion", "celandine", "daisy", "periwinkle", "sorrel", "nettle", "dock"),
            Fronds = Codes("bracken-0", "fern-0", "fern-1");

        static byte[] Codes(params string[] names)
        {
            var codes = new byte[names.Length];
            for (int i = 0; i < codes.Length; i++) codes[i] = Code(Leaves.At(Leaves.Find(names[i])));
            return codes;
        }

        internal static byte Code(in LeafCell cell)
        {
            int half = LeafCell.Page / 2, quarter = LeafCell.Page / 4;
            int at = cell.High == LeafCell.Page ? cell.X / quarter :
                cell.Wide == quarter ? cell.X / quarter + 4 * (cell.Y / half) : cell.X / half + 2 * (cell.Y / half);
            return (byte)(1 + 8 * cell.Slice + at);
        }

        // The same card always shows the same sprig.
        public static byte Pick(byte[] of, int card) => of[(int)((uint)card * 2654435761u >> 16) % of.Length];

        // A district card carries its corner and one of four sorts of growth.
        // What casts no shadow is ground cover, the rest climbs a wall.
        public static byte Of(byte corner, bool cover, int card) => corner == 0 ? (byte)0 : ((corner - 1) >> 2 & 3) switch
        {
            0 => Pick(cover ? Shrub : Ivy, card),
            1 => Pick(Grass, card),
            2 => Pick(Flowers, card),
            _ => Pick(Fronds, card)
        };
    }
}
