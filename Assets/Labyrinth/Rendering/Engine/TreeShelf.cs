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
        readonly Mesh[,] meshes = new Mesh[TreeSpecies.Count, 3];
        readonly Stopwatch clock = new Stopwatch();
        readonly IEnumerator<bool> work;
        IReadOnlyList<IngredientSurface> foliage;
        int painted;                 // builds on the far sheet as it was last sent

        internal TreeStock Stock { get; }
        internal Texture2D Bough { get; private set; }
        internal Texture2D BoughLie { get; private set; }
        internal Texture2D Plate { get; private set; }
        internal Texture2D PlateLie { get; private set; }
        internal Mesh At(int build, int level) => meshes[build, level];
        public bool Complete { get; private set; }
        public float Milliseconds { get; private set; }

        TreeShelf(IngredientLibrary library)
        {
            this.library = library;
            Stock = new TreeStock(Page);
            var all = new int[TreeSpecies.Count];
            for (int i = 0; i < all.Length; i++) all[i] = i;
            work = Fill(all).GetEnumerator();
        }

        public static TreeShelf For(IngredientLibrary library)
        {
            if (shared != null && shared.library == library) return shared;
            shared?.Dispose();
            return shared = new TreeShelf(library);
        }

        LeafSheet Page(int slice)
        {
            foliage ??= library.Load("foliage").Surfaces;
            return LeafSheet.Read(foliage[slice].Colour, foliage[slice].Relief, 256);
        }

        // Work for about this long. One step may take a quarter of a second,
        // so this belongs behind a page and not in play.
        public void Step(double milliseconds)
        {
            if (Complete) return;
            clock.Restart();
            do if (!work.MoveNext()) Complete = true;
            while (!Complete && clock.Elapsed.TotalMilliseconds < milliseconds);
            Milliseconds += (float)clock.Elapsed.TotalMilliseconds;
        }

        // An island may not open without the builds that stand on it. Usually
        // there is nothing left to do here.
        internal void Need(Woods woods)
        {
            foreach (bool _ in Fill(Forest.Wanted(woods))) { }
        }

        IEnumerable<bool> Fill(IReadOnlyList<int> wanted)
        {
            foreach (int done in Stock.Prepare(wanted))
            {
                if (done >= 0) Send(done);
                yield return false;
            }
            if (!Bough)
            {
                foreach (var made in Pack(Stock.Boughs, TreeLeaf.Levels, TreeLeaf.Cell, "Boughs"))
                {
                    if (made.Item1) { Bough = made.Item1; BoughLie = made.Item2; }
                    yield return false;
                }
            }
            int have = 0;
            for (int i = 0; i < TreeSpecies.Count; i++) if (Stock[i] != null) have++;
            if (have == painted) yield break;
            Stock.Plate.Bleed();
            yield return false;
            foreach (var made in Pack(Stock.Plate, TreeStock.Levels, TreeStock.Cell, "Far trees"))
            {
                if (made.Item1)
                {
                    Release(Plate); Release(PlateLie);
                    Plate = made.Item1; PlateLie = made.Item2;
                    painted = have;
                }
                yield return false;
            }
        }

        void Send(int build)
        {
            const MeshUpdateFlags trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var from = Stock[build];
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

        // Both pictures of a sheet, in blocks where the card reads them.
        static IEnumerable<(Texture2D, Texture2D)> Pack(LeafSheet sheet, int levels, int cell, string name)
        {
            bool blocks = SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
            var (light, lie) = sheet.Levelled(levels, cell);
            yield return default;
            // Without blocks the sheet stays open, at half the side.
            int skip = blocks ? 0 : 1;
            var made = new Texture2D[2];
            var rows = new int[4];
            for (int map = 0; map < 2; map++)
            {
                byte[] texels = map == 0 ? light : lie;
                var into = made[map] = new Texture2D(sheet.Size >> skip, sheet.Size >> skip, blocks ? TextureFormat.BC7 : TextureFormat.RGBA32, levels - skip, map == 1)
                {
                    name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 1
                };
                var packer = map == 0 ? new SurfaceBlocks(.6f, 1, .4f, .6f) : new SurfaceBlocks(1, 1, .7f, .45f);
                for (int m = 0, from = 0; m < levels; m++)
                {
                    int wide = sheet.Size >> m, bytes = wide * wide * 4;
                    if (m >= skip)
                    {
                        var data = new byte[blocks ? wide * wide : bytes];
                        if (!blocks) Array.Copy(texels, from, data, 0, bytes);
                        else
                            for (int y = 0; y < wide; y += 4)
                            {
                                for (int x = 0; x < wide; x += 4)
                                {
                                    for (int k = 0; k < 4; k++) rows[k] = from + 4 * ((y + k) * wide + x);
                                    packer.Pack(texels, rows, data, y * wide + 4 * x);
                                }
                                if ((y & 60) == 60) yield return default;
                            }
                        into.SetPixelData(data, m - skip);
                    }
                    from += bytes;
                }
                into.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                if (map == 0) yield return default;
            }
            yield return (made[0], made[1]);
        }

        static void Release(Object item) { if (item) Object.Destroy(item); }

        public void Dispose()
        {
            work.Dispose();
            Complete = true;
            foreach (var mesh in meshes) Release(mesh);
            Release(Bough); Release(BoughLie); Release(Plate); Release(PlateLie);
            if (shared == this) shared = null;
        }
    }
}
