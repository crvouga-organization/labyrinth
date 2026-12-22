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
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2)
        };
        static readonly int Low = Shader.PropertyToID("_ScanLow"), Span = Shader.PropertyToID("_ScanSpan");
        static readonly int Paint = Shader.PropertyToID("_ScanColour"), Slope = Shader.PropertyToID("_ScanSlope");
        readonly Mesh[][] meshes = new Mesh[Scans.Count][];
        readonly int[] pages = new int[Scans.Count];
        readonly ScanPack pack;
        readonly SurfaceArrays arrays;
        readonly Stopwatch clock = new Stopwatch();
        int made;

        public ScanMeshes(ScanPack pack)
        {
            this.pack = pack;
            arrays = new SurfaceArrays(pack.Pages);
        }

        // Ready once every part can be drawn, with small pages at first.
        // Complete once the full pages have taken their place.
        public bool Ready => made == pack.Count && arrays.Colour;
        public bool Complete => made == pack.Count && arrays.Complete;

        public Mesh At(int part, int level) => meshes[part][level];

        // Work for about this long: behind the loading page for longer, in play
        // for the little a frame can spare.
        public void Step(double milliseconds)
        {
            clock.Restart();
            while (made < pack.Count)
            {
                Make(made++);
                if (clock.Elapsed.TotalMilliseconds >= milliseconds) return;
            }
            if (!arrays.Step(milliseconds - clock.Elapsed.TotalMilliseconds)) return;
            Shader.SetGlobalTexture(Paint, arrays.Colour);
            Shader.SetGlobalTexture(Slope, arrays.Relief);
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
