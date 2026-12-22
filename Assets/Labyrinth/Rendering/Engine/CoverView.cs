using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Puts the grass, the undergrowth and the loose stones round the camera on
    // the graphics card. CoverMap, CoverBlades and CoverScatter decide what
    // stands where. They read a little of the survey each frame.
    internal sealed class CoverView : IDisposable
    {
        const int Spots = 1500, Cells = 96, Batch = 511;
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4)
        };
        static readonly int Lay = Shader.PropertyToID("_LabLay"), Facts = Shader.PropertyToID("_LabFacts"), Sward = Shader.PropertyToID("_LabSward");
        static readonly int Pixel = Shader.PropertyToID("_CoverView"), Press = Shader.PropertyToID("_CoverPress"), Grain = Shader.PropertyToID("_RockGrain");
        readonly CoverMap map;
        readonly CoverScatter scatter;
        readonly Texture2D lay, facts, sward;
        readonly Material grass, stone, leaves;
        readonly Mesh[] blades = new Mesh[CoverBlades.Levels];
        readonly List<V>[] tiles = new List<V>[CoverBlades.Levels];
        readonly List<Strewn>[] things = new List<Strewn>[3 * Scans.Count];
        readonly MaterialPropertyBlock[] parts = new MaterialPropertyBlock[Scans.Count];
        readonly Matrix4x4[] places = new Matrix4x4[Batch];
        readonly Vector4[] presses = new Vector4[ContactShade.Most];
        readonly Plane[] frustum = new Plane[6];
        readonly Func<V, V, bool> box;
        readonly Func<V, float, bool> ball;
        ScanMeshes scans;

        public CoverView(IIsland island, RunPlan plan)
        {
            var survey = new CoverSurvey(island);
            map = new CoverMap(survey);
            scatter = new CoverScatter(island, survey, Stones.For(island, plan));
            box = (low, high) =>
            {
                var bounds = new Bounds();
                bounds.SetMinMax(new Vector3(low.X, low.Y, low.Z), new Vector3(high.X, high.Y, high.Z));
                return GeometryUtility.TestPlanesAABB(frustum, bounds);
            };
            ball = (at, reach) => GeometryUtility.TestPlanesAABB(frustum, new Bounds(new Vector3(at.X, at.Y, at.Z), Vector3.one * (2 * reach)));
            try
            {
                grass = DistrictView.MakeMaterial("LabyrinthCover");
                stone = DistrictView.MakeMaterial("LabyrinthRock");
                leaves = DistrictView.MakeMaterial("LabyrinthRock");
                leaves.EnableKeyword("_LEAVES");
                leaves.SetInt("_Cull", (int)CullMode.Off);
                leaves.SetInt("_Mask", 1);
                leaves.renderQueue = (int)RenderQueue.AlphaTest;
                foreach (var material in new[] { grass, stone, leaves }) material.enableInstancing = true;
                lay = Map("Height round the eye", TextureFormat.RGBAHalf);
                facts = Map("Soil round the eye", TextureFormat.RGBA32);
                sward = Map("Sward round the eye", TextureFormat.RGBA32);
                Upload();
                Shader.SetGlobalTexture(Lay, lay);
                Shader.SetGlobalTexture(Facts, facts);
                Shader.SetGlobalTexture(Sward, sward);
                for (int l = 0; l < blades.Length; l++)
                {
                    CoverBlades.Build(l, out var corners, out var faces);
                    var mesh = blades[l] = new Mesh { name = "Blades " + l };
                    mesh.SetVertexBufferParams(corners.Length, Layout);
                    mesh.SetVertexBufferData(corners, 0, 0, corners.Length);
                    mesh.SetIndices(faces, MeshTopology.Triangles, 0, false);
                    mesh.bounds = new Bounds(new Vector3(2, 1, 2), new Vector3(6, 8, 6));
                    mesh.UploadMeshData(true);
                    tiles[l] = new List<V>();
                }
                for (int i = 0; i < things.Length; i++) things[i] = new List<Strewn>();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static Texture2D Map(string name, TextureFormat format) =>
            new Texture2D(CoverMap.Side, CoverMap.Side, format, mipChain: false, linear: true)
            { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };

        void Upload()
        {
            lay.SetPixelData(map.Lay, 0); lay.Apply(false);
            facts.SetPixelData(map.Facts, 0); facts.Apply(false);
            sward.SetPixelData(map.Sward, 0); sward.Apply(false);
        }

        // The scans arrive after the land. Until then only grass grows.
        public void Mount(ScanMeshes ready)
        {
            scans = ready;
            scans.Bind(stone);
            scans.Bind(leaves);
            for (int i = 0; i < parts.Length; i++)
            {
                var (slice, moss) = CoverScatter.Grain(Scans.At(i).Kind);
                scans.Describe(i, parts[i] = new MaterialPropertyBlock());
                parts[i].SetVector(Grain, new Vector4(slice, moss, 0, 0));
            }
        }

        // Call once a frame, after everybody has set down their feet.
        public void Show(Camera camera, ContactShade contacts)
        {
            var at = camera.transform.position;
            var eye = new V(at.x, at.y, at.z);
            var ground = new Point(at.x, at.z);
            bool whole = map.Follow(ground, Spots, out bool changed);
            if (changed) Upload();
            // One of the two a frame. The land underfoot comes first.
            if (whole && !changed) scatter.Follow(ground, Cells);
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);

            float pixel = 2 * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Max(1, camera.scaledPixelHeight);
            grass.SetVector(Pixel, new Vector4(pixel, 0, 0, 0));
            for (int i = 0; i < presses.Length; i++)
            {
                var p = i < contacts.Weights ? contacts.Loads[i] : new System.Numerics.Vector4(0, -999, 0, .5f);
                presses[i] = new Vector4(p.X, p.Y, p.Z, p.W);
            }
            grass.SetVectorArray(Press, presses);
            var around = new Bounds(at, Vector3.one * 300);
            CoverBlades.Choose(eye, map, box, tiles);
            var draw = new RenderParams(grass) { worldBounds = around, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off };
            for (int l = 0; l < blades.Length; l++)
            {
                int n = 0;
                foreach (var t in tiles[l])
                {
                    places[n++] = Matrix4x4.Translate(new Vector3(t.X, t.Y, t.Z));
                    if (n == Batch) { Graphics.RenderMeshInstanced(draw, blades[l], 0, places, n); n = 0; }
                }
                if (n > 0) Graphics.RenderMeshInstanced(draw, blades[l], 0, places, n);
            }
            if (scans == null || !scans.Ready) return;
            scatter.Choose(eye, ball, things);
            for (int i = 0; i < things.Length; i++)
            {
                if (things[i].Count == 0) continue;
                ref readonly var scan = ref Scans.At(i / 3);
                var mesh = scans.At(i / 3, i % 3);
                var solid = new RenderParams(scan.Cutout ? leaves : stone)
                {
                    worldBounds = around, receiveShadows = true, matProps = parts[i / 3],
                    shadowCastingMode = scan.MaxY > .25f ? ShadowCastingMode.On : ShadowCastingMode.Off
                };
                int n = 0;
                foreach (var t in things[i])
                {
                    places[n++] = Matrix4x4.TRS(new Vector3(t.At.X, t.At.Y, t.At.Z), Quaternion.AngleAxis(t.Yaw * Mathf.Rad2Deg, Vector3.up), Vector3.one * t.Size);
                    if (n == Batch) { Graphics.RenderMeshInstanced(solid, mesh, 0, places, n); n = 0; }
                }
                if (n > 0) Graphics.RenderMeshInstanced(solid, mesh, 0, places, n);
            }
        }

        public void Dispose()
        {
            foreach (var mesh in blades) if (mesh) Object.Destroy(mesh);
            foreach (var item in new Object[] { lay, facts, sward, grass, stone, leaves }) if (item) Object.Destroy(item);
        }
    }
}
