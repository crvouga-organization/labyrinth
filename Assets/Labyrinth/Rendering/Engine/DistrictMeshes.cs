using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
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
        readonly Pennants pennants;
        readonly ILayeredIsland water;
        readonly HashSet<Mesh> cutouts = new HashSet<Mesh>();
        readonly HashSet<Mesh> plain = new HashSet<Mesh>();
        readonly HashSet<Mesh> detail = new HashSet<Mesh>();
        readonly List<(MeshRenderer Renderer, Vector3 Center, Vector3 Half, bool Visible)> meadow =
            new List<(MeshRenderer, Vector3, Vector3, bool)>();
        public Material Foliage { get; }
        public Material Plain { get; }
        // Land and running water have shaders of their own.
        public Material Ground, Stream;
        readonly HashSet<Mesh> ground = new HashSet<Mesh>();
        // Reuse one 512 KiB page across all chunks, including the largest ground mesh.
        DistrictCorner[] page = new DistrictCorner[16384];
        PigmentRows pigments;
        readonly List<(Light Source, float Power)> lanterns = new List<(Light, float)>();
        float brightness = -1;
        public int Count => owned.Count;
        public int Lamps => lanterns.Count;
        public long Triangles { get; private set; }

        public DistrictMeshes(Material material, in DistrictTiles tiles, in Pennants pennants,
                              ILayeredIsland water = null)
        {
            this.material = material;
            this.pennants = pennants;
            this.water = water;
            // Keep alpha testing out of the opaque shader variant, especially
            // in the depth and shadow passes on tile-based GPUs.
            if (material)
            {
                Foliage = new Material(material) { name = "Leaves and seed heads" };
                Foliage.EnableKeyword("_FOLIAGE");
                Foliage.SetInt("_Cull", (int)CullMode.Off);
                Foliage.SetInt("_Coverage", 1);
                Foliage.SetShaderPassEnabled(SceneDepth.Tag, false);
                Plain = new Material(material) { name = "Ground, stone and timber" };
                Plain.EnableKeyword("_PLAIN");
            }
            pigments = new PigmentRows(tiles);
        }

        public Mesh Upload(Chunk chunk, Transform parent, Vector3 origin)
        {
            byte[] flex = chunk.LeafFlex;
            if (flex.Length != 0 && flex.Length != chunk.Vertices.Length)
                throw new ArgumentException("Incomplete leaf attachments", nameof(chunk));
            var mesh = Begin("District " + Count, chunk.Vertices.Length, chunk.Indices.Length);
            var corners = chunk.LeafCorners;
            var panels = DistrictPanels.Fit(chunk);
            var cuts = Finishes.Cuts(chunk, panels);
            if (corners.Length != 0) cutouts.Add(mesh);
            if (chunk.PlantDetail) detail.Add(mesh);
            if (chunk.Vertices[0].Material == 7) ground.Add(mesh);
            var extent = new DistrictExtent();
            bool simple = true;
            Lantern lamp = default;
            for (int start = 0; start < chunk.Vertices.Length; start += page.Length)
            {
                int count = Math.Min(page.Length, chunk.Vertices.Length - start);
                for (int i = 0; i < count; ++i)
                {
                    int index = start + i;
                    byte bend = flex.Length == 0 ? (byte)0 : flex[index];
                    byte tip = corners.Length == 0 ? (byte)0 : corners[index];
                    ref readonly var source = ref chunk.Vertices[index];
                    byte hem = source.Material == 3 ? pennants.Flex(source, chunk.Group) : (byte)0;
                    page[i] = new DistrictCorner(source, pigments, bend, chunk.Group == 3, tip,
                        chunk.Bark, !chunk.CastsShadow, panels.Length == 0 ? (byte)0 : panels[index], hem, water,
                        cuts.Length == 0 ? (byte)0 : cuts[index]);
                    ref readonly var v = ref page[i];
                    extent.Include(v.Position);
                    simple &= v.Plain;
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
            if (simple) plain.Add(mesh);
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

        // Repeat the lamps placed since a mark beside a repeated mesh.
        public void RepeatLamps(int from, int to, Transform parent, Vector3 shift)
        {
            for (int i = from; i < to; ++i)
            {
                var (source, power) = lanterns[i];
                var lamp = Object.Instantiate(source, parent, false);
                lamp.transform.localPosition = source.transform.localPosition + shift;
                lanterns.Add((lamp, power));
            }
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

        public Mesh Upload(string name, Fittings part, bool leaves = false)
        {
            var mesh = Begin(name, part.Vertices.Count, part.Indices.Count);
            if (leaves) cutouts.Add(mesh);
            var extent = new DistrictExtent();
            bool simple = true;
            for (int start = 0; start < part.Vertices.Count; start += page.Length)
            {
                int count = Math.Min(page.Length, part.Vertices.Count - start);
                for (int i = 0; i < count; ++i)
                {
                    page[i] = new DistrictCorner(part.Vertices[start + i], pigments);
                    extent.Include(page[i].Position);
                    simple &= page[i].Plain;
                }
                mesh.SetVertexBufferData(page, 0, start, count);
            }
            if (simple) plain.Add(mesh);
            mesh.SetIndices(part.Indices, MeshTopology.Triangles, 0, false);
            return Complete(mesh, extent);
        }

        // One that somebody else has filled.
        public void Own(Mesh mesh) { owned.Add(mesh); Triangles += mesh.GetIndexCount(0) / 3; }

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
            bool leaves = cutouts.Contains(mesh);
            renderer.sharedMaterial = water && Stream ? Stream : Ground && ground.Contains(mesh) ? Ground : leaves ? Foliage : plain.Contains(mesh) ? Plain : material;
            renderer.shadowCastingMode = water || !shadows ? ShadowCastingMode.Off : ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            // During assembly the district root is still inactive. The
            // meadow never moves after it is placed.
            if (detail.Contains(mesh))
            {
                var box = mesh.bounds;
                meadow.Add((renderer, box.center + local, box.extents, true));
            }
            return node.transform;
        }

        // Test each immutable box in managed memory. Only a crossing
        // needs a renderer call, including for opaque, close-range detail.
        public void ShowMeadow(Vector3 eye)
        {
            for (int i = 0; i < meadow.Count; i++)
            {
                var patch = meadow[i];
                var d = patch.Center - eye;
                bool near = MeshPolicy.NearPlants(d.x, d.y, d.z, patch.Half.x, patch.Half.y, patch.Half.z);
                if (near == patch.Visible) continue;
                patch.Renderer.enabled = near;
                patch.Visible = near;
                meadow[i] = patch;
            }
        }

        public void Finish()
        {
            cutouts.Clear();
            plain.Clear();
            detail.Clear();
            ground.Clear();
            page = null;
            pigments = null;
        }

        public void Dispose()
        {
            Finish();
            if (Foliage) Object.Destroy(Foliage);
            if (Plain) Object.Destroy(Plain);
            meadow.Clear();
            foreach (var mesh in owned) if (mesh) Object.Destroy(mesh);
            owned.Clear();
            lanterns.Clear();
        }
    }
}
