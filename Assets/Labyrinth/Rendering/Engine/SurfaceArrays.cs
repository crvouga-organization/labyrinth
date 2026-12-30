using System;
using System.Collections.Generic;
using System.Diagnostics;
using Labyrinth.Art;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // The scanned materials or the leaf pages on the graphics card, as two
    // arrays with the same slices. A replacement grows beside the last within
    // the time a frame can spare. With BC7 the full pair is 1024 wide and takes
    // 2.8 MB a slice, without it 512 texels and 2.8 MB a slice too.
    public sealed class SurfaceArrays : IDisposable
    {
        IReadOnlyList<IngredientSurface> slices;
        readonly bool blocks, resizes;
        IEnumerator<bool> work;
        readonly Stopwatch clock = new Stopwatch();
        Texture2DArray growing, waiting;
        SurfaceCrew crew;
        bool closed, resting, behind;

        // Colour with height or coverage, then slope, roughness or light let
        // through, and open sky. Both change once, when Step says so.
        public Texture2DArray Colour { get; private set; }
        public Texture2DArray Relief { get; private set; }
        // The player's quality may ask for less at any time, or for more again,
        // if this was made for it. Then the coded slices have to stay.
        public int Widest
        {
            get => widest;
            set
            {
                if (!resizes || widest == value) return;
                int prior = Goal;
                widest = value;
                // Keep the two displayed arrays until both replacements are ready.
                if (prior != Goal && work != null) Cancel();
            }
        }
        int widest = 1024;
        int Goal => Math.Min(widest, blocks ? 1024 : 512);
        public bool Complete => closed || Width == Goal;
        public int Width => Colour ? Colour.width : 0;
        public float Milliseconds { get; private set; }

        public SurfaceArrays(IReadOnlyList<IngredientSurface> slices, bool resizes = false)
        {
            this.slices = slices;
            this.resizes = resizes;
            blocks = SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
        }

        // Work for about this long. True when the textures changed and the
        // materials have to be bound again.
        public bool Step(double milliseconds, bool hidden = false)
        {
            if (Complete) return false;
            clock.Restart();
            behind = hidden;
            work ??= Fill().GetEnumerator();
            bool changed = false;
            do
            {
                resting = false;
                work.MoveNext();
                changed = work.Current;
            }
            while (!changed && !resting && clock.Elapsed.TotalMilliseconds < milliseconds);
            if (changed) Cancel();
            Milliseconds += (float)clock.Elapsed.TotalMilliseconds;
            return changed;
        }

        IEnumerable<bool> Fill()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Every smaller mip is already part of a full array.
            int size = Goal;
            crew = SurfaceCrew.For(slices, size, blocks);
#else
            int size = Width == 0 ? 256 : Math.Min(Width * 2, Goal);
#endif
            SurfaceMips mips = null;
            for (int map = 0; map < 2; ++map)
            {
                growing = Make(size, map == 1);
                int levels = growing.mipmapCount;
                for (int slice = 0; slice < slices.Count; ++slice)
                {
                    var found = SurfaceCrew.State.Lost;
                    while (crew != null && (found = crew.Next(behind)) == SurfaceCrew.State.Waiting)
                    {
                        // Only another browser turn can deliver a message.
                        resting = true;
                        yield return false;
                    }
                    if (found == SurfaceCrew.State.Here)
                    {
                        for (int level = 0; level < levels; level++)
                            growing.SetPixelData(crew.Bytes, level, slice, SurfaceCrew.Start(size, level, blocks));
                        yield return false;
                        continue;
                    }
                    // No worker, a failed job, or a platform without page workers.
                    mips ??= new SurfaceMips(blocks);
                    int remaining = levels;
                    foreach (bool ready in mips.Run(slices[slice], map == 1, size))
                    {
                        if (ready)
                        {
                            if (mips.Level != --remaining) throw new InvalidOperationException("Unexpected material mip level.");
                            growing.SetPixelData(mips.Bytes, mips.Level, slice);
                        }
                        yield return false;
                    }
                    if (remaining != 0) throw new InvalidOperationException("Incomplete material slice.");
                }
                growing.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                if (map == 0) { waiting = growing; growing = null; }
                resting = true;
                yield return false;
            }
            Release(Colour); Release(Relief);
            Colour = waiting; Relief = growing;
            waiting = growing = null;
            if (!resizes && size == Goal) slices = null;
            yield return true;
        }

        void Cancel()
        {
            work?.Dispose();
            work = null;
            crew?.Dispose();
            crew = null;
            Release(growing); Release(waiting);
            growing = waiting = null;
        }

        Texture2DArray Make(int size, bool linear)
        {
            // Fill writes every mip of every slice before Apply. Avoid
            // uploading a second array's worth of zeroes on construction.
            return new Texture2DArray(size, size, slices.Count, blocks ? TextureFormat.BC7 : TextureFormat.RGBA32,
                mipChain: true, linear: linear, createUninitialized: true)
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

        static void Release(Texture2DArray texture)
        {
            if (texture) Object.Destroy(texture);
        }

        public void Dispose()
        {
            Cancel();
            Release(Colour); Release(Relief);
            closed = true;
        }
    }
}
