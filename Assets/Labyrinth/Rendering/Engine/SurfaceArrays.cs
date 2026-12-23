using System;
using System.Collections.Generic;
using System.Diagnostics;
using Labyrinth.Art;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // The scanned materials or the leaf pages on the graphics card, as two
    // arrays with the same slices. A small pair is there almost at once. Each
    // larger pair grows beside the last within the time a frame can spare, then
    // takes its place. With BC7 the full pair is 1024 texels wide and takes
    // 2.8 MB a slice, without it 512 texels and 2.8 MB a slice too.
    public sealed class SurfaceArrays : IDisposable
    {
        IReadOnlyList<IngredientSurface> slices;
        readonly bool blocks, resizes;
        readonly IEnumerator<bool> work;
        readonly Stopwatch clock = new Stopwatch();
        Texture2DArray growing;
        SurfaceCrew crew;
        bool closed, resting;

        // Colour with height or coverage, then slope, roughness or light let
        // through, and open sky. Both change once, when Step says so.
        public Texture2DArray Colour { get; private set; }
        public Texture2DArray Relief { get; private set; }
        // The player's quality may ask for less at any time, or for more again,
        // if this was made for it. Then the coded slices have to stay.
        public int Widest { get => widest; set { if (resizes) { widest = value; if (Complete) Relieve(); } } }
        int widest = 1024;
        int Goal => Math.Min(widest, blocks ? 1024 : 512);
        public bool Complete => closed || Width == Goal;
        public int Width => Colour ? Colour.width : 0;
        // Nothing is there yet, or only the first small pair with the full one
        // begun. That takes long in play, so no island opens before it is done.
        public bool Blurred => !closed && (Width == 0 || Width == First && leaps && (growing || waiting));
        const int First = 256;
        bool behind, leaps;
        public float Milliseconds { get; private set; }

        public SurfaceArrays(IReadOnlyList<IngredientSurface> slices, bool resizes = false)
        {
            this.slices = slices;
            this.resizes = resizes;
            blocks = SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
            work = Fill().GetEnumerator();
        }

        // Work for about this long. True when the textures changed and the
        // materials have to be bound again. hidden: nobody sees them yet.
        public bool Step(double milliseconds, bool hidden)
        {
            if (Complete) return false;
            behind = hidden;
            clock.Restart();
            bool changed = false;
            do
            {
                resting = false;
                work.MoveNext();
                changed = work.Current;
            }
            while (!changed && !resting && clock.Elapsed.TotalMilliseconds < milliseconds);
            Milliseconds += (float)clock.Elapsed.TotalMilliseconds;
            return changed;
        }

        IEnumerable<bool> Fill()
        {
            // The middle size costs a quarter more work in all and looks
            // finished from a few steps away. Behind a loading page nobody
            // looks, so the first pair is followed by the full one.
            for (;;)
            {
                leaps = behind;
                int size = Width == 0 ? First : leaps ? Goal : Math.Min(Width * 2, Goal);
                Texture2DArray first = null;
                SurfaceMips mips = null;
                crew ??= SurfaceCrew.For(blocks);
                crew?.Begin(slices, size);
                for (int map = 0; map < 2; ++map)
                {
                    growing = Make(size, map == 1);
                    for (int slice = 0; slice < slices.Count; ++slice)
                    {
                        // Workers of the page have it, or it is unpacked here.
                        var found = SurfaceCrew.State.Lost;
                        while (crew != null && (found = crew.Next(behind)) == SurfaceCrew.State.Waiting) { resting = true; yield return false; }
                        if (found == SurfaceCrew.State.Here)
                        {
                            for (int level = 0; level < growing.mipmapCount; level++)
                                growing.SetPixelData(crew.Bytes, level, slice, SurfaceCrew.Start(size, level, blocks));
                            yield return false;
                            continue;
                        }
                        mips ??= new SurfaceMips(blocks);
                        foreach (bool ready in mips.Run(slices[slice], map == 1, size))
                        {
                            if (ready) growing.SetPixelData(mips.Bytes, mips.Level, slice);
                            yield return false;
                        }
                    }
                    // One upload to a frame. The copy in memory goes with it.
                    growing.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                    if (map == 0) { first = growing; growing = null; waiting = first; }
                    yield return false;
                }
                Release(Colour); Release(Relief);
                Colour = first; Relief = growing;
                waiting = growing = null;
                // This may rest here for good, and would hold on to it.
                mips = null;
                if (size == Goal) Relieve();
                if (!resizes && size == Goal) slices = null;
                yield return true;
            }
        }

        // Held so that leaving halfway frees it too.
        Texture2DArray waiting;

        Texture2DArray Make(int size, bool linear)
        {
            return new Texture2DArray(size, size, slices.Count, blocks ? TextureFormat.BC7 : TextureFormat.RGBA32, true, linear)
            {
                name = linear ? "Scanned relief" : "Scanned colour",
                // One of the leaf pages is the face of a hedge and repeats.
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                // Pixels are the bottleneck. The coarse levels of the second
                // map carry the lost relief as roughness, so it needs less.
                anisoLevel = slices[0].Cutout ? 1 : linear ? 2 : 4
            };
        }

        // The workers go with the last array that wants something.
        void Relieve()
        {
            crew?.Dispose();
            crew = null;
        }

        static void Release(Texture2DArray texture)
        {
            if (texture) Object.Destroy(texture);
        }

        public void Dispose()
        {
            work.Dispose();
            Relieve();
            Release(Colour); Release(Relief); Release(growing); Release(waiting);
            closed = true;
        }
    }
}
