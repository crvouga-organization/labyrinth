using System;
using System.Collections.Generic;

namespace Labyrinth.Art
{
    // What a picture is unpacked in: about seven bytes for each texel of its
    // finest level. Kept from one picture to the next, because a browser
    // collects only between frames and its memory never shrinks again.
    public sealed class SurfaceRoom
    {
        internal const int Strip = 32;
        internal readonly uint[] Table = new uint[SurfaceStream.Contexts << SurfaceStream.TableBits];
        // Every other level has its turn in the same set. The finest level goes
        // through a strip of its own, so the first set holds the level before
        // it and the second the one before that.
        internal readonly short[][][] Means = { new short[4][], new short[4][] };
        // How large each difference is, times two, and one more below zero.
        internal readonly byte[][][] Bands = { new byte[12][], new byte[12][] };
        // The few that a byte is too small for, in the order they came.
        internal readonly List<int> FarAt = new List<int>(), Far = new List<int>();
        // Lines of the level that is being put together.
        internal readonly short[][] Rows = new short[4][], Over = new short[4][];
        internal short[] Under, Cross, Top0, Top1, Side0, Side1;
        internal byte[] Texels = Array.Empty<byte>();
        int side;

        internal void Fit(int full, bool strips)
        {
            int texels = 4 * full * (strips ? Math.Min(full, Strip) : full);
            if (Texels.Length < texels) Texels = new byte[texels];
            if (side >= full) return;
            side = full;
            for (int turn = 0; turn < 2; turn++)
            {
                int wide = Math.Max(1, full >> 1 + turn);
                for (int p = 0; p < 4; p++) Means[turn][p] = new short[wide * wide];
                for (int i = 0; i < 12; i++) Bands[turn][i] = new byte[wide * wide];
            }
            for (int p = 0; p < 4; p++) { Rows[p] = new short[Math.Min(full, Strip) * full]; Over[p] = new short[3 * full]; }
            Under = new short[full]; Cross = new short[full];
            Top0 = new short[full]; Top1 = new short[full]; Side0 = new short[full]; Side1 = new short[full];
        }
    }
}
