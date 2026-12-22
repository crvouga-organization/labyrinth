using System;
using System.Collections.Generic;
using System.Diagnostics;
using Labyrinth.Art;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // The scanned materials or the leaf pages on the graphics card, as two
    // arrays with the same slices. A small pair is there almost at once. The
    // full pair grows beside it within the time each frame can spare, then
    // takes its place. With BC7 the full pair is 1024 texels wide and takes
    // 2.8 MB a slice, without it 512 texels and 2.8 MB a slice too.
    public sealed class SurfaceArrays : IDisposable
    {
        const int Early = 128;
        readonly IReadOnlyList<IngredientSurface> slices;
        readonly bool blocks;
        readonly IEnumerator<bool> work;
        readonly Stopwatch clock = new Stopwatch();
        Texture2DArray growing;

        // Colour with height or coverage, then slope, roughness or light let
        // through, and open sky. Both change once, when Step says so.
        public Texture2DArray Colour { get; private set; }
        public Texture2DArray Relief { get; private set; }
        // Metres across one repeat of each slice, and its mean linear colour.
        public readonly Vector4[] Scales;
        public bool Complete { get; private set; }
        public float Milliseconds { get; private set; }

        public SurfaceArrays(IReadOnlyList<IngredientSurface> slices)
        {
            this.slices = slices;
            blocks = SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
            Scales = new Vector4[slices.Count];
            for (int i = 0; i < Scales.Length; ++i)
                Scales[i] = new Vector4(slices[i].Mean.X, slices[i].Mean.Y, slices[i].Mean.Z, slices[i].Metres);
            work = Fill().GetEnumerator();
        }

        // Work for about this long. True when the textures changed and the
        // materials have to be bound again.
        public bool Step(double milliseconds)
        {
            if (Complete) return false;
            clock.Restart();
            bool changed = false;
            do
            {
                if (!work.MoveNext()) { Complete = true; break; }
                if (!work.Current) continue;
                changed = true;
                break;
            }
            while (clock.Elapsed.TotalMilliseconds < milliseconds);
            Milliseconds += (float)clock.Elapsed.TotalMilliseconds;
            return changed;
        }

        IEnumerable<bool> Fill()
        {
            foreach (int size in new[] { Early, blocks ? 1024 : 512 })
            {
                Texture2DArray first = null;
                for (int map = 0; map < 2; ++map)
                {
                    growing = Make(size, map == 1);
                    var mips = new SurfaceMips(blocks, size);
                    for (int slice = 0; slice < slices.Count; ++slice)
                        foreach (bool ready in mips.Run(slices[slice], map == 1))
                        {
                            if (ready) growing.SetPixelData(mips.Bytes, mips.Level, slice);
                            yield return false;
                        }
                    // One upload to a frame. The copy in memory goes with it.
                    growing.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                    if (map == 0) { first = growing; growing = null; waiting = first; }
                    yield return false;
                }
                Release(Colour); Release(Relief);
                Colour = first; Relief = growing;
                waiting = growing = null;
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
                wrapMode = slices[0].Cutout ? TextureWrapMode.Clamp : TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = slices[0].Cutout ? 1 : 4
            };
        }

        static void Release(Texture2DArray texture)
        {
            if (texture) Object.Destroy(texture);
        }

        public void Dispose()
        {
            work.Dispose();
            Release(Colour); Release(Relief); Release(growing); Release(waiting);
            Complete = true;
        }
    }
}
