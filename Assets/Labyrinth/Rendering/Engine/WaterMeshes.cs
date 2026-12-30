using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Uploads a WaterDrawing: one mesh for each stretch of brook, one for the
    // stones in it, and the slopes and heights of the wind sea.
    internal static class WaterMeshes
    {
        static readonly int Waves = Shader.PropertyToID("_LabWaves"), Heaves = Shader.PropertyToID("_LabHeaves");
        static readonly VertexAttributeDescriptor[] Water =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4)
        };
        static readonly VertexAttributeDescriptor[] Stone =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4)
        };
        static Texture2DArray waves;
        static Texture3D heaves;

        static Texture2DArray Slopes(ushort[] texels)
        {
            const int side = WaterTiles.Side, frames = WaterTiles.Frames;
            var loop = new Texture2DArray(side, side, frames, TextureFormat.RGHalf,
                                          mipChain: true, linear: true, createUninitialized: true)
            {
                name = "Wind sea", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            for (int i = 0; i < frames; i++) loop.SetPixelData(texels, 0, i, i * side * side * 2);
            loop.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return loop;
        }

        static Texture3D Loop(string name, ushort[] texels)
        {
            // Every frame is supplied below. A blank upload would send the
            // entire volume, including its mips, across WebGL twice.
            var loop = new Texture3D(WaterTiles.Side, WaterTiles.Side, WaterTiles.Frames,
                                     TextureFormat.RGHalf, mipChain: true, createUninitialized: true)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            loop.SetPixelData(texels, 0);
            loop.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return loop;
        }

        public static IEnumerable<object> Open(WaterDrawing drawing, Transform root, Material stream, Material cobble,
                                               List<Object> owned, DistrictMeshes meshes)
        {
            if (drawing.Waves != null)
            {
                if (waves) Object.Destroy(waves);
                if (heaves) Object.Destroy(heaves);
                // Kept for the next island, which has the same wind.
                waves = Slopes(drawing.Waves);
                yield return null;
                heaves = Loop("Wind sea heights", drawing.Heaves);
                WaterDrawing.Kept = true;
            }
            if (!waves || !heaves) throw new InvalidOperationException("Missing wind sea.");
            Shader.SetGlobalTexture(Waves, waves);
            Shader.SetGlobalTexture(Heaves, heaves);
            yield return null;
            var node = new GameObject("Brooks").transform;
            node.SetParent(root, false);
            for (int i = 0; i < drawing.Pieces.Count; i++)
            {
                var piece = drawing.Pieces[i];
                var box = Box(piece);
                // The water moves inside a fixed box. The same hills that hide the
                // banks hide the channel, leaving visible stone shadows in play.
                if (piece.Faces.Length != 0)
                    meshes.Still(Place("Brook " + i, piece.Corners, piece.Faces, Water, box, node, stream, owned));
                if (piece.CobbleFaces.Length != 0)
                    meshes.Still(Place("Stones " + i, piece.Cobbles, piece.CobbleFaces, Stone, box, node, cobble, owned, ShadowCastingMode.On));
                yield return null;
            }
        }

        static Bounds Box(WaterBrook.Piece piece)
        {
            var low = piece.DrawLow;
            var high = piece.DrawHigh;
            var box = new Bounds();
            box.SetMinMax(new Vector3(low.X, low.Y, low.Z), new Vector3(high.X, high.Y, high.Z));
            return box;
        }

        // One stretch of water by itself, for whoever moves it.
        public static Mesh Upload(string name, WaterBrook.Piece piece) =>
            Upload(name, piece.Corners, piece.Faces, Water, Box(piece));

        static Mesh Upload<T>(string name, T[] corners, ushort[] faces, VertexAttributeDescriptor[] layout, Bounds box) where T : struct
        {
            const MeshUpdateFlags trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var mesh = new Mesh { name = name };
            mesh.SetVertexBufferParams(corners.Length, layout);
            mesh.SetVertexBufferData(corners, 0, 0, corners.Length, 0, trusted);
            mesh.SetIndexBufferParams(faces.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(faces, 0, 0, faces.Length, trusted);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, faces.Length) { bounds = box, vertexCount = corners.Length }, trusted);
            mesh.bounds = box;
            mesh.UploadMeshData(true);
            return mesh;
        }

        static Transform Place<T>(string name, T[] corners, ushort[] faces, VertexAttributeDescriptor[] layout, Bounds box,
                             Transform parent, Material material, List<Object> owned, ShadowCastingMode casts = ShadowCastingMode.Off) where T : struct
        {
            var mesh = Upload(name, corners, faces, layout, box);
            owned.Add(mesh);
            var node = new GameObject(name);
            node.transform.SetParent(parent, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = casts;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return node.transform;
        }
    }
}
