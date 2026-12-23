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
    // Scanned parts on the graphics card: a mesh for every level, and their
    // painted pages bound for every shader. Draw with
    // Graphics.RenderMeshInstanced, one call for each part and level. Positions
    // are shares of the part's box, so each call needs the block that Describe
    // fills. LabyrinthScan.hlsl reads both.
    public sealed class ScanMeshes : IDisposable
    {
        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2)
        };
        static readonly int Low = Shader.PropertyToID("_ScanLow"), Span = Shader.PropertyToID("_ScanSpan");
        static readonly int Paint = Shader.PropertyToID("_ScanColour"), Slope = Shader.PropertyToID("_ScanSlope");
        static ScanMeshes shared;
        static IngredientLibrary source;
        readonly Mesh[][] meshes = new Mesh[Scans.Count][];
        readonly int[] pages = new int[Scans.Count];
        // Until every part is made from it.
        ScanPack pack;
        readonly SurfaceArrays arrays;
        readonly int count;
        readonly Stopwatch clock = new Stopwatch(), round = new Stopwatch();
        int made;
        bool turn;

        public ScanMeshes(ScanPack pack)
        {
            this.pack = pack;
            count = pack.Count;
            arrays = new SurfaceArrays(pack.Pages);
        }

        // The parts belong to the game content and not to an island, so they
        // outlive a run and the player may start on them behind the title.
        public static ScanMeshes For(IngredientLibrary library)
        {
            if (shared != null && source == library) return shared;
            shared?.Dispose();
            shared = new ScanMeshes(new ScanPack(library.Load("scans").Scans));
            source = library;
            return shared;
        }

        // Ready once every part can be drawn, with small pages at first.
        // Complete once the full pages have taken their place.
        public bool Ready => made == count && arrays.Colour;
        public bool Complete => made == count && arrays.Complete;

        public Mesh At(int part, int level) => meshes[part][level];

        // Work for about this long: behind the loading page for longer, in play
        // for the little a frame can spare.
        public void Step(double milliseconds, bool hidden)
        {
            if (Complete) return;
            clock.Restart();
            while (made < count)
            {
                Make(made++);
                if (made == count)
                {
                    pack = null;
                    if (shared == this) source.Forget("scans");
                }
                if (clock.Elapsed.TotalMilliseconds >= milliseconds) return;
            }
            while (arrays.Step(milliseconds - clock.Elapsed.TotalMilliseconds, hidden))
            {
                Shader.SetGlobalTexture(Paint, arrays.Colour);
                Shader.SetGlobalTexture(Slope, arrays.Relief);
                if (!hidden || clock.Elapsed.TotalMilliseconds >= milliseconds) return;
            }
        }

        // Parts may arrive after the land, but not stay blurred for long.
        public IEnumerable<bool> Need()
        {
            while (arrays.Width > 0 && arrays.Blurred) { Step(50, false); yield return false; }
        }

        // Materials and parts take turns, so that rocks need not wait until
        // every floor is sharp. While workers unpack there is time for both.
        public void Share(ScanTextures materials, double milliseconds, bool hidden)
        {
            turn = !turn;
            round.Restart();
            bool parts = materials.Complete || turn && !Complete;
            for (int i = 0; i < 2; i++, parts = !parts)
            {
                double left = milliseconds - round.Elapsed.TotalMilliseconds;
                if (left <= 0) return;
                if (parts) Step(left, hidden); else materials.Step(left, hidden);
            }
        }

        void Make(int i)
        {
            const MeshUpdateFlags trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var part = pack.Part(i);
            var scan = Scans.At(i);
            var box = new Bounds();
            box.SetMinMax(new Vector3(scan.MinX, scan.MinY, scan.MinZ), new Vector3(scan.MaxX, scan.MaxY, scan.MaxZ));
            pages[i] = part.Page;
            meshes[i] = new Mesh[part.Levels.Length];
            for (int l = 0; l < part.Levels.Length; l++)
            {
                var level = part.Levels[l];
                var mesh = meshes[i][l] = new Mesh { name = scan.Name + " " + l };
                mesh.SetVertexBufferParams(level.Corners.Length, Layout);
                mesh.SetVertexBufferData(level.Corners, 0, 0, level.Corners.Length, 0, trusted);
                mesh.SetIndexBufferParams(level.Indices.Length, IndexFormat.UInt16);
                mesh.SetIndexBufferData(level.Indices, 0, 0, level.Indices.Length, trusted);
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, level.Indices.Length) { bounds = box, vertexCount = level.Corners.Length }, trusted);
                mesh.bounds = box;
                mesh.UploadMeshData(true);
            }
        }

        public void Describe(int part, MaterialPropertyBlock block)
        {
            ref readonly var s = ref Scans.At(part);
            block.SetVector(Low, new Vector4(s.MinX, s.MinY, s.MinZ, pages[part]));
            block.SetVector(Span, new Vector4(s.MaxX - s.MinX, s.MaxY - s.MinY, s.MaxZ - s.MinZ, s.Cutout ? 1 : 0));
        }

        public void Dispose()
        {
            foreach (var levels in meshes)
                if (levels != null) foreach (var mesh in levels) if (mesh) Object.Destroy(mesh);
            arrays.Dispose();
        }
    }
}
