using System;
using System.Collections.Generic;
using System.Diagnostics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Every tree build on the graphics card: meshes, the sheet of boughs and
    // the sheet of far trees. The same on every island, so like the scans it
    // outlives a run, and the player may start on it behind the title.
    public sealed class TreeShelf : IDisposable
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2)
        };
        static TreeShelf shared;
        readonly IngredientLibrary library;
        // Until every build and both sheets are made from it.
        IngredientFamily baked;
        int asking;
        readonly Mesh[,] meshes = new Mesh[TreeSpecies.Count, 3];
        readonly Stopwatch clock = new Stopwatch();
        readonly IEnumerator<bool> work;
        readonly bool blocks = SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
        // Being filled, and waiting for its other half. Held so that leaving
        // halfway frees them too.
        Texture2D growing, waiting;

        internal TreeStock Stock { get; }
        internal Texture2D Bough { get; private set; }
        internal Texture2D BoughLie { get; private set; }
        internal Texture2D Plate { get; private set; }
        internal Texture2D PlateLie { get; private set; }
        internal Mesh At(int build, int level) => meshes[build, level];
        // Counts the times the sheets grew sharper and have to be bound again.
        internal int Sharpened { get; private set; }
        public bool Complete { get; private set; }
        public float Milliseconds { get; private set; }

        TreeShelf(IngredientLibrary library)
        {
            this.library = library;
            baked = library.Load("trees");
            Stock = Forest.MountedStock(run => baked.Runs[run]);
            work = Fill().GetEnumerator();
        }

        public static TreeShelf For(IngredientLibrary library)
        {
            if (shared != null && shared.library == library) return shared;
            shared?.Dispose();
            return shared = new TreeShelf(library);
        }

        // Work for about this long. The steps are a millisecond or two each.
        public void Step(double milliseconds)
        {
            if (Complete) return;
            clock.Restart();
            do if (!work.MoveNext()) Complete = true;
            while (!Complete && clock.Elapsed.TotalMilliseconds < milliseconds);
            Milliseconds += (float)clock.Elapsed.TotalMilliseconds;
            LetGo();
        }

        // An island may not open without the builds that stand on it and small
        // sheets. Usually there is nothing left to do here.
        internal IEnumerable<bool> Need(Woods woods)
        {
            asking++;
            try
            {
                while (!Plate) { work.MoveNext(); yield return false; }
                foreach (bool _ in Build(Forest.Wanted(woods))) yield return false;
            }
            finally { asking--; }
            LetGo();
        }

        // An island that is still opening may be halfway through a build.
        void LetGo()
        {
            if (!Complete || asking > 0 || baked == null) return;
            baked = null;
            library.Forget("trees");
        }

        IEnumerable<bool> Fill()
        {
            var mips = new SurfaceMips(blocks);
            for (int coarse = 2; coarse >= 0; coarse -= 2)
            {
                // Without blocks a sheet takes four times the room, so it stays
                // at half the side.
                int finest = coarse + (blocks ? 0 : 1);
                for (int sheet = 0; sheet < 2; sheet++)
                {
                    var from = baked.Surfaces[sheet];
                    int side = sheet == 0 ? TreeLeaf.Sheet : TreeStock.Sheet, lie = sheet == 0 ? side : TreeStock.LieSheet;
                    // The smallest copy still has four texels to a cell.
                    int least = 4 * side / (sheet == 0 ? TreeLeaf.Cell : TreeStock.Cell);
                    foreach (bool _ in Grow(mips, from, false, side >> finest, least)) yield return false;
                    waiting = growing; growing = null;
                    foreach (bool _ in Grow(mips, from, true, lie >> finest, least)) yield return false;
                    if (sheet == 0) { Release(Bough); Release(BoughLie); Bough = waiting; BoughLie = growing; }
                    else { Release(Plate); Release(PlateLie); Plate = waiting; PlateLie = growing; }
                    waiting = growing = null;
                    Sharpened++;
                    yield return false;
                }
                if (coarse == 0) { mips = null; yield break; }
                var all = new int[TreeSpecies.Count];
                for (int i = 0; i < all.Length; i++) all[i] = i;
                foreach (bool _ in Build(all)) yield return false;
            }
        }

        IEnumerable<bool> Build(IReadOnlyList<int> wanted)
        {
            foreach (int done in Stock.Prepare(wanted))
            {
                if (done >= 0) Send(done);
                yield return false;
            }
        }

        IEnumerable<bool> Grow(SurfaceMips mips, IngredientSurface from, bool lie, int size, int least)
        {
            int levels = 1;
            while (size >> levels >= least) levels++;
            growing = new Texture2D(size, size, blocks ? TextureFormat.BC7 : TextureFormat.RGBA32,
                                    levels, lie, createUninitialized: true)
            {
                name = from.Name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 1
            };
            foreach (bool ready in mips.Run(from, lie, size))
            {
                if (ready && mips.Level < levels) growing.SetPixelData(mips.Bytes, mips.Level);
                yield return false;
            }
            growing.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        }

        void Send(int build)
        {
            const MeshUpdateFlags trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var from = Stock[build];
            // Two may have asked for it.
            if (meshes[build, 0]) { from.Levels = null; return; }
            // Wind may carry a leaf a little way out of the box.
            var box = new Bounds();
            box.SetMinMax(new Vector3(-from.Wide - 1, from.Low - 1, -from.Wide - 1), new Vector3(from.Wide + 1, from.Tall + 1, from.Wide + 1));
            for (int l = 0; l < 3; l++)
            {
                var shape = from.Levels[l];
                var corners = shape.Corners.ToArray();
                var mesh = meshes[build, l] = new Mesh { name = from.Habit.Kind + " " + build % TreeSpecies.Forms + " " + l };
                mesh.SetVertexBufferParams(corners.Length, Layout);
                mesh.SetVertexBufferData(corners, 0, 0, corners.Length, 0, trusted);
                if (corners.Length > ushort.MaxValue) throw new InvalidOperationException("A tree has too many corners.");
                var faces = new ushort[shape.Faces.Count];
                for (int i = 0; i < faces.Length; i++) faces[i] = (ushort)shape.Faces[i];
                mesh.SetIndexBufferParams(faces.Length, IndexFormat.UInt16);
                mesh.SetIndexBufferData(faces, 0, 0, faces.Length, trusted);
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, faces.Length) { bounds = box, vertexCount = corners.Length }, trusted);
                mesh.bounds = box;
                mesh.UploadMeshData(true);
            }
            from.Levels = null;
        }

        static void Release(Object item) { if (item) Object.Destroy(item); }

        public void Dispose()
        {
            work.Dispose();
            Complete = true;
            foreach (var mesh in meshes) Release(mesh);
            Release(Bough); Release(BoughLie); Release(Plate); Release(PlateLie); Release(growing); Release(waiting);
            if (shared == this) shared = null;
        }
    }
}
