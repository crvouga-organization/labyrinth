using System;
using System.Collections.Generic;
using Labyrinth.Art;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // One native renderer per spatial chunk. Unity culls its world bounds for
    // each camera and each shadow cascade, so a tree behind the camera can still
    // cast a shadow into view. Moving groups inherit the parent transform.
    internal sealed class DistrictMeshes : IDisposable
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4)
        };

        readonly List<Mesh> owned = new List<Mesh>();
        readonly Material material;
        // Reuse one 512 KiB page across all chunks, including the largest ground mesh.
        DistrictCorner[] page = new DistrictCorner[16384];
        PigmentRows pigments;
        readonly List<(Light Source, float Power)> lanterns = new List<(Light, float)>();
        float brightness = -1;
        public int Count => owned.Count;
        public long Triangles { get; private set; }

        public DistrictMeshes(Material material, in DistrictTiles tiles)
        {
            this.material = material;
            pigments = new PigmentRows(tiles);
        }

        public Mesh Upload(Chunk chunk, Transform parent, Vector3 origin)
        {
            byte[] flex = chunk.LeafFlex;
            if (flex.Length != 0 && flex.Length != chunk.Vertices.Length)
                throw new ArgumentException("Incomplete leaf attachments", nameof(chunk));
            var mesh = Begin("District " + Count, chunk.Vertices.Length, chunk.Indices.Length);
            var extent = new DistrictExtent();
            Lantern lamp = default;
            for (int start = 0; start < chunk.Vertices.Length; start += page.Length)
            {
                int count = Math.Min(page.Length, chunk.Vertices.Length - start);
                for (int i = 0; i < count; ++i)
                {
                    int index = start + i;
                    byte bend = flex.Length == 0 ? (byte)0 : flex[index];
                    page[i] = new DistrictCorner(chunk.Vertices[index], pigments, bend, chunk.Group == 3);
                    ref readonly var v = ref page[i];
                    extent.Include(v.Position);
                    if (lamp.Lit && (v.Material != 5 || !lamp.Accepts(v.Position)))
                    {
                        PlaceLight(lamp, parent, origin);
                        lamp = default;
                    }
                    if (v.Material == 5) lamp.Extend(v.Position);
                }
                mesh.SetVertexBufferData(page, 0, start, count);
            }
            if (lamp.Lit) PlaceLight(lamp, parent, origin);
            mesh.SetIndices(chunk.Indices, MeshTopology.Triangles, 0, false);
            return Complete(mesh, extent);
        }

        void PlaceLight(Lantern glass, Transform parent, Vector3 origin)
        {
            if (glass.Radius < 0.04f) return;
            var lamp = new GameObject("Lantern").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            var center = glass.Center;
            lamp.transform.localPosition = origin + new Vector3(center.X, center.Y, center.Z);
            lamp.type = LightType.Point;
            lamp.shadows = LightShadows.None;
            lamp.color = new Color(1, 0.69f, 0.32f);
            lamp.range = glass.Range;
            lanterns.Add((lamp, glass.Strength));
        }

        public void LightLanterns(float amount)
        {
            if (Mathf.Abs(amount - brightness) < 0.002f) return;
            brightness = amount;
            foreach (var lamp in lanterns)
            {
                lamp.Source.enabled = amount > 0.005f;
                lamp.Source.intensity = lamp.Power * amount;
            }
        }

        public Mesh Upload(string name, Fittings part)
        {
            var mesh = Begin(name, part.Vertices.Count, part.Indices.Count);
            var extent = new DistrictExtent();
            for (int start = 0; start < part.Vertices.Count; start += page.Length)
            {
                int count = Math.Min(page.Length, part.Vertices.Count - start);
                for (int i = 0; i < count; ++i)
                {
                    page[i] = new DistrictCorner(part.Vertices[start + i], pigments);
                    extent.Include(page[i].Position);
                }
                mesh.SetVertexBufferData(page, 0, start, count);
            }
            mesh.SetIndices(part.Indices, MeshTopology.Triangles, 0, false);
            return Complete(mesh, extent);
        }

        Mesh Begin(string name, int vertices, int indices)
        {
            if (indices == 0 || indices % 3 != 0 || vertices < 3)
                throw new ArgumentException("Incomplete district mesh " + name);
            var mesh = new Mesh();
            owned.Add(mesh);
            mesh.name = name;
            mesh.indexFormat = MeshPolicy.Wide(vertices) ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertexBufferParams(vertices, Layout);
            Triangles += indices / 3;
            return mesh;
        }

        static Mesh Complete(Mesh mesh, in DistrictExtent extent)
        {
            // World batches share an origin far from the ship. Preserve the
            // entire local extent across all upload pages before dropping CPU data.
            var lo = extent.Min;
            var hi = extent.Max;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(lo.X, lo.Y, lo.Z), new Vector3(hi.X, hi.Y, hi.Z));
            bounds.Expand(0.54f);
            var section = mesh.GetSubMesh(0);
            section.bounds = bounds;
            section.firstVertex = 0;
            section.vertexCount = mesh.vertexCount;
            mesh.SetSubMesh(0, section, MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        public Transform Place(Mesh mesh, Transform parent, Vector3 local, bool water = false, bool shadows = true)
        {
            var node = new GameObject(mesh.name);
            node.transform.SetParent(parent, false);
            node.transform.localPosition = local;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = water || !shadows ? ShadowCastingMode.Off : ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return node.transform;
        }

        public void Finish()
        {
            page = null;
            pigments = null;
        }

        public void Dispose()
        {
            Finish();
            foreach (var mesh in owned) if (mesh) Object.Destroy(mesh);
            owned.Clear();
            lanterns.Clear();
        }
    }
}
