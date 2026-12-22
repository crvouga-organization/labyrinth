using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Scanned parts on the graphics card: a mesh for every level and two
    // texture arrays. Draw with Graphics.RenderMeshInstanced, one call for each
    // part and level. Positions are shares of the part's box, so each call
    // needs the block that Describe fills. LabyrinthScan.hlsl reads both.
    internal sealed class ScanMeshes : IDisposable
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2)
        };
        static readonly int Low = Shader.PropertyToID("_ScanLow"), Span = Shader.PropertyToID("_ScanSpan");
        static readonly int ColourMap = Shader.PropertyToID("_ScanColour"), SlopeMap = Shader.PropertyToID("_ScanSlope");
        readonly Mesh[][] meshes = new Mesh[Scans.Count][];
        readonly int[] pages = new int[Scans.Count];
        Texture2DArray colour, slope;
        public bool Ready { get; private set; }

        public Mesh At(int part, int level) => meshes[part][level];

        // Advance this once a frame while the island loads. Each step uploads
        // one part or one mip, and the last step hands the textures over.
        public IEnumerator<object> Load(ScanPack pack)
        {
            const MeshUpdateFlags trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            for (int i = 0; i < pack.Count; i++)
            {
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
                yield return null;
            }
            bool blocks = SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
            // Without BC7 the pages arrive opened, at half the side.
            int skip = blocks ? 0 : 1, side = pack.PageSize >> skip, mips = pack.Mips - skip;
            Texture2DArray Make(string name, bool linear) => new Texture2DArray(side, side, pack.Pages,
                blocks ? TextureFormat.BC7 : TextureFormat.RGBA32, mips, linear)
                { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            colour = Make("Scanned colour", false);
            slope = Make("Scanned slope", true);
            for (int map = 0; map < 2; map++)
            {
                var into = map == 0 ? colour : slope;
                for (int page = 0; page < pack.Pages; page++)
                    for (int mip = 0; mip < mips; mip++)
                    {
                        if (blocks) into.SetPixelData(pack.Bytes, mip, page, pack.Blocks(map, page, mip));
                        else
                        {
                            int rows = (side >> mip) / 4;
                            var rgba = new byte[rows * rows * 64];
                            for (int row = 0; row < rows; row += 16)
                            {
                                pack.Unpack(map, page, mip + skip, row, Math.Min(16, rows - row), rgba);
                                yield return null;
                            }
                            into.SetPixelData(rgba, mip, page);
                        }
                        if (mip == 0) yield return null;
                    }
                into.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                yield return null;
            }
            Ready = true;
        }

        public void Bind(Material material)
        {
            material.SetTexture(ColourMap, colour);
            material.SetTexture(SlopeMap, slope);
        }

        public void Describe(int part, MaterialPropertyBlock block)
        {
            ref readonly var s = ref Scans.At(part);
            block.SetVector(Low, new Vector4(s.MinX, s.MinY, s.MinZ, pages[part]));
            block.SetVector(Span, new Vector4(s.MaxX - s.MinX, s.MaxY - s.MinY, s.MaxZ - s.MinZ, s.Cutout ? 1 : 0));
        }

        public void Dispose()
        {
            Ready = false;
            foreach (var levels in meshes)
                if (levels != null) foreach (var mesh in levels) if (mesh) Object.Destroy(mesh);
            if (colour) Object.Destroy(colour);
            if (slope) Object.Destroy(slope);
        }
    }
}
