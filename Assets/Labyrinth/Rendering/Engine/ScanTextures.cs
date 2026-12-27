using System;
using System.Collections.Generic;
using Labyrinth.Art;
using UnityEngine;

namespace Labyrinth.Rendering
{
    // The scanned materials and leaf pages, bound once for every shader. They
    // belong to the game content and not to an island, so they outlive a run
    // and the player may start on them behind the title.
    public sealed class ScanTextures : IDisposable
    {
        static readonly int Skin = Shader.PropertyToID("_LabSkin"), Grain = Shader.PropertyToID("_LabGrain");
        static readonly int Leaf = Shader.PropertyToID("_LabPage"), Vein = Shader.PropertyToID("_LabVein");
        static readonly int Macro = Shader.PropertyToID("_LabMacro"), Marks = Shader.PropertyToID("_LabMarks");
        static readonly int Lattice = Shader.PropertyToID("_LabLattice");
        static ScanTextures shared;
        readonly IngredientLibrary library;
        readonly SurfaceArrays skins, leaves;
        Texture2D macro, marks, lattice;

        ScanTextures(IngredientLibrary library)
        {
            this.library = library;
            skins = new SurfaceArrays(library.Load("surfaces").Surfaces, resizes: true);
            leaves = new SurfaceArrays(library.Load("foliage").Surfaces);
        }

        public static ScanTextures For(IngredientLibrary library)
        {
            if (shared != null && shared.library == library) return shared;
            shared?.Dispose();
            return shared = new ScanTextures(library);
        }

        // Texels along a scanned material. Leaves keep theirs: their edges show.
        public int Widest { set => skins.Widest = value; }
        public bool Complete => skins.Complete && leaves.Complete;
        // Time spent so far, for the frame meter.
        public float Milliseconds => skins.Milliseconds + leaves.Milliseconds;

        // Materials and leaves take turns, so that both grow sharp together.
        public void Step(double milliseconds)
        {
            if (Complete) return;
            var next = !skins.Complete && (leaves.Complete || skins.Width <= leaves.Width) ? skins : leaves;
            if (!next.Step(milliseconds)) return;
            Bind();
            if (leaves.Complete) library.Forget("foliage");
        }

        // A scene may not open on empty textures. Usually there is nothing
        // left to do here.
        public IEnumerable<bool> Need()
        {
            if (!lattice)
            {
                const int side = SurfaceNoise.Side;
                lattice = new Texture2D(side, side, TextureFormat.R8, false, true)
                { name = "Surface noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                lattice.SetPixelData(SurfaceNoise.Table(), 0);
                lattice.Apply(false, true);
                yield return false;
            }
            while (!skins.Colour) { skins.Step(50); yield return false; }
            while (!leaves.Colour) { leaves.Step(50); yield return false; }
            if (!macro)
            {
                var broad = library.Load("weather").Surfaces[1];
                macro = Wide(broad, false);
                yield return false;
                marks = Wide(broad, true);
            }
            Bind();
        }

        // One tile of slow change, 512 texels, with the mips it came with.
        static Texture2D Wide(IngredientSurface from, bool second)
        {
            var texture = new Texture2D(512, 512, TextureFormat.RGBA32, true, true)
                { name = "Broad variation", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            var mips = new SurfaceMips(false);
            foreach (bool ready in mips.Run(from, second))
                if (ready) texture.SetPixelData(mips.Bytes, mips.Level);
            texture.Apply(false, true);
            return texture;
        }

        void Bind()
        {
            if (lattice) Shader.SetGlobalTexture(Lattice, lattice);
            if (macro) { Shader.SetGlobalTexture(Macro, macro); Shader.SetGlobalTexture(Marks, marks); }
            if (skins.Colour) { Shader.SetGlobalTexture(Skin, skins.Colour); Shader.SetGlobalTexture(Grain, skins.Relief); }
            if (leaves.Colour) { Shader.SetGlobalTexture(Leaf, leaves.Colour); Shader.SetGlobalTexture(Vein, leaves.Relief); }
        }

        public void Dispose()
        {
            skins.Dispose();
            leaves.Dispose();
            if (macro) UnityEngine.Object.Destroy(macro);
            if (marks) UnityEngine.Object.Destroy(marks);
            if (lattice) UnityEngine.Object.Destroy(lattice);
            if (shared == this) shared = null;
        }
    }
}
