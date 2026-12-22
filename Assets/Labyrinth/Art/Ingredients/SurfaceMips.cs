using System;
using System.Collections.Generic;

namespace Labyrinth.Art
{
    // Turns coded slices into the bytes a texture wants, a little at a time. A
    // browser has one thread for the game, so the caller decides after every
    // step whether this frame has room for another.
    public sealed class SurfaceMips
    {
        // Coverage and slopes matter more than the channels beside them.
        readonly SurfaceBlocks colour = new SurfaceBlocks(.6f, 1, .4f, .45f), cutout = new SurfaceBlocks(.6f, 1, .4f, 1.2f);
        readonly SurfaceBlocks relief = new SurfaceBlocks(1, 1, .7f, .45f);
        readonly int[] rows = new int[4];
        readonly byte[] small = new byte[64];
        readonly bool blocks;
        readonly int limit;

        // The level now ready, its bytes, and how many of them count.
        public int Level { get; private set; }
        public byte[] Bytes { get; private set; }
        public int Length { get; private set; }
        byte[] packed;

        // blocks writes BC7, otherwise RGBA with the lowest row first. Levels
        // count from the largest one that fits the limit.
        public SurfaceMips(bool blocks, int limit = int.MaxValue)
        {
            this.blocks = blocks;
            this.limit = limit;
        }

        // Yields false between steps and true with a finished level, the
        // coarsest first. Take the bytes before moving on.
        public IEnumerable<bool> Run(IngredientSurface slice, bool second)
        {
            var stream = new SurfaceStream(second ? slice.Relief : slice.Colour, 0, limit);
            var packer = second ? relief : slice.Cutout ? cutout : colour;
            foreach (bool ready in stream.Decode())
            {
                if (!ready) { yield return false; continue; }
                int size = stream.Size >> stream.Level;
                Level = stream.Level - stream.Finest;
                if (!blocks)
                {
                    Bytes = stream.Texels;
                    Length = 4 * size * size;
                    yield return true;
                    continue;
                }
                int across = Math.Max(1, size / 4);
                Length = 16 * across * across;
                if (packed == null || packed.Length < Length)
                    packed = new byte[Math.Max(Length, 16 * (stream.Size >> stream.Finest) * (stream.Size >> stream.Finest) / 16)];
                Bytes = packed;
                for (int y = 0; y < across; y++)
                {
                    if (y > 0 && (y & 7) == 0) yield return false;
                    for (int x = 0; x < across; x++) Block(packer, stream.Texels, size, x, y, 16 * (y * across + x));
                }
                yield return true;
            }
        }

        void Block(SurfaceBlocks packer, byte[] texels, int size, int x, int y, int to)
        {
            if (size >= 4)
            {
                for (int k = 0; k < 4; k++) rows[k] = 4 * ((4 * y + k) * size + 4 * x);
                packer.Pack(texels, rows, packed, to);
                return;
            }
            // A block still spans four texels at the last two levels.
            for (int i = 0; i < 16; i++)
                for (int c = 0; c < 4; c++) small[4 * i + c] = texels[4 * ((i / 4 % size) * size + i % 4 % size) + c];
            for (int k = 0; k < 4; k++) rows[k] = 16 * k;
            packer.Pack(small, rows, packed, to);
        }
    }
}
