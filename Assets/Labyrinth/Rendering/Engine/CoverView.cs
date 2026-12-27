using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;
using V4 = System.Numerics.Vector4;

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
        static readonly VertexAttributeDescriptor[] PlantLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2)
        };
        static readonly int Lay = Shader.PropertyToID("_LabLay"), Facts = Shader.PropertyToID("_LabFacts"), Sward = Shader.PropertyToID("_LabSward");
        static readonly int Pixel = Shader.PropertyToID("_CoverView"), Press = Shader.PropertyToID("_CoverPress"), Gather = Shader.PropertyToID("_CoverGather"), Grain = Shader.PropertyToID("_RockGrain");
        readonly CoverMap map;
        readonly CoverScatter scatter;
        readonly Texture2D lay, facts, sward;
        Texture2D paving;
        Vector4 view;
        readonly Material grass, tuft, stone, leaves, green;
        readonly Mesh[] blades = new Mesh[CoverBlades.Levels], tufts = new Mesh[CoverBlades.TuftLevels];
        readonly List<V>[] tiles = new List<V>[CoverBlades.Levels];
        readonly Mesh[] plants = new Mesh[CoverPlants.Levels * CoverPlants.Count];
        readonly List<Strewn>[] things = new List<Strewn>[3 * Strewn.Kinds];
        readonly MaterialPropertyBlock[] parts = new MaterialPropertyBlock[Scans.Count];
        readonly Matrix4x4[] places = new Matrix4x4[Batch];
        readonly Vector4[] presses = new Vector4[ContactShade.Most];
        int pressing = -1;
        readonly Plane[] frustum = new Plane[6];
        readonly V4[] planes = new V4[6];
        readonly Func<V, V, bool> box;
        Skyline hills;
        readonly ScanMeshes scans;
        bool described;

        // Its meshes come with Steps.
        public CoverView(IIsland island, RunPlan plan, IngredientLibrary ingredients)
        {
            var survey = new CoverSurvey(island, plan);
            map = new CoverMap(survey);
            scatter = new CoverScatter(island, survey, Stones.For(island, plan));
            box = (low, high) => ForestPicker.Meets(planes, low, high) && !hills.Hides(low, high);
            try
            {
                grass = DistrictView.MakeMaterial("LabyrinthCover");
                tuft = DistrictView.MakeMaterial("LabyrinthCover");
                tuft.EnableKeyword("_TUFTS");
                tuft.SetInt("_Mask", 1);
                tuft.renderQueue = (int)RenderQueue.AlphaTest;
                stone = DistrictView.MakeMaterial("LabyrinthRock");
                leaves = DistrictView.MakeMaterial("LabyrinthRock");
                leaves.EnableKeyword("_LEAVES");
                leaves.SetInt("_Cull", (int)CullMode.Off);
                leaves.SetInt("_Mask", 1);
                leaves.renderQueue = (int)RenderQueue.AlphaTest;
                green = DistrictView.MakeMaterial("LabyrinthPlant");
                foreach (var material in new[] { grass, tuft, stone, leaves, green }) material.enableInstancing = true;
                lay = Map("Height round the eye", TextureFormat.RGBAHalf);
                facts = Map("Soil round the eye", TextureFormat.RGBA32);
                sward = Map("Sward round the eye", TextureFormat.RGBA32);
                Upload();
                Shader.SetGlobalTexture(Lay, lay);
                Shader.SetGlobalTexture(Facts, facts);
                Shader.SetGlobalTexture(Sward, sward);
                for (int i = 0; i < things.Length; i++) things[i] = new List<Strewn>();
                scans = ScanMeshes.For(ingredients);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Only the Web camera schedules LabyrinthSolid. Elsewhere each
        // plant still writes its own depth while drawing its leaves.
        public void LayDepth()
        {
            green.SetFloat("_PlantTest", (float)CompareFunction.Equal);
            green.SetFloat("_PlantWrite", 0);
        }

        public void Pave(CourtPaving flags)
        {
            paving = new Texture2D(flags.Width, flags.Height, TextureFormat.RGBA32, false, true)
            {
                name = "Courtyard paving", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
            };
            paving.SetPixelData(flags.Stones, 0);
            paving.Apply(false, true);
            grass.SetTexture("_LabPaving", paving);
            tuft.SetTexture("_LabPaving", paving);
            view = new Vector4(0, 1, flags.Low.X, flags.Low.Z);
        }

        public IEnumerable<object> Steps()
        {
            for (int l = 0; l < blades.Length; l++)
            {
                CoverBlades.Build(l, out var corners, out var faces);
                blades[l] = Tiled("Blades " + l, corners, faces);
                tiles[l] = new List<V>();
                yield return "grass";
            }
            for (int l = 0; l < tufts.Length; l++)
            {
                CoverBlades.BuildTufts(l, out var corners, out var faces);
                tufts[l] = Tiled("Tufts " + l, corners, faces);
                yield return "grass";
            }
            for (int i = 0; i < plants.Length; i++)
            {
                CoverPlants.Build((PlantKind)(i / CoverPlants.Levels), i % CoverPlants.Levels, out var corners, out var faces);
                var mesh = plants[i] = new Mesh { name = (PlantKind)(i / CoverPlants.Levels) + " " + i % CoverPlants.Levels };
                mesh.SetVertexBufferParams(corners.Length, PlantLayout);
                mesh.SetVertexBufferData(corners, 0, 0, corners.Length);
                mesh.SetIndices(faces, MeshTopology.Triangles, 0, false);
                mesh.bounds = new Bounds(Vector3.up, Vector3.one * 6);
                mesh.UploadMeshData(true);
                yield return "plants";
            }
        }

        static Mesh Tiled(string name, BladeCorner[] corners, ushort[] faces)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertexBufferParams(corners.Length, Layout);
            mesh.SetVertexBufferData(corners, 0, 0, corners.Length);
            mesh.SetIndices(faces, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(new Vector3(2, 1, 2), new Vector3(6, 8, 6));
            mesh.UploadMeshData(true);
            return mesh;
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

        // The scans arrive after the land. Until then only leaves grow.
        void Describe()
        {
            described = true;
            for (int i = 0; i < parts.Length; i++)
            {
                var (slice, moss) = CoverScatter.Grain(Scans.At(i).Kind);
                scans.Describe(i, parts[i] = new MaterialPropertyBlock());
                parts[i].SetVector(Grain, new Vector4(slice, moss, 0, 0));
            }
        }

        // Call once a frame, after everybody has set down their feet and the
        // hills have been looked at from here.
        public void Show(Camera camera, ContactShade contacts, Skyline land)
        {
            hills = land;
            var at = camera.transform.position;
            var eye = new V(at.x, at.y, at.z);
            var ground = new Point(at.x, at.z);
            bool whole = map.Follow(ground, Spots, out bool changed);
            if (changed) Upload();
            // One of the two a frame. The land underfoot comes first.
            if (whole && !changed) scatter.Follow(ground, Cells);
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            for (int i = 0; i < frustum.Length; ++i)
            {
                var normal = frustum[i].normal;
                planes[i] = new V4(normal.x, normal.y, normal.z, frustum[i].distance);
            }

            float pixel = 2 * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Max(1, camera.scaledPixelHeight);
            if (view.x != pixel)
            {
                view.x = pixel;
                grass.SetVector(Pixel, view);
                tuft.SetVector(Pixel, view);
            }
            Footprints(contacts);
            CoverBlades.Choose(eye, map, box, tiles);
            for (int l = 0; l < blades.Length; l++)
            {
                Spread(grass, blades[l], tiles[l]);
                if (l < tufts.Length) Spread(tuft, tufts[l], tiles[l]);
            }
            if (scans.Ready && !described) Describe();
            scatter.Choose(eye, planes, things);
            for (int i = 0; i < things.Length; i++)
            {
                if (things[i].Count == 0) continue;
                int part = i / 3;
                bool plant = part >= Scans.Count;
                if (!plant && !described) continue;
                bool cutout = !plant && Scans.At(part).Cutout;
                bool casts = plant ? CoverPlants.At((PlantKind)(part - Scans.Count)).Casts : Scans.At(part).MaxY > .25f;
                var mesh = plant ? plants[CoverPlants.Levels * (part - Scans.Count) + i % 3] : scans.At(part, i % 3);
                var solid = new RenderParams(plant ? green : cutout ? leaves : stone)
                {
                    receiveShadows = true, matProps = plant ? null : parts[part],
                    shadowCastingMode = casts ? ShadowCastingMode.On : ShadowCastingMode.Off
                };
                int n = 0;
                foreach (var t in things[i])
                {
                    // The same upright turn as Strewn.Place, in radians.
                    // No per-instance conversion to degrees or quaternion.
                    var side = Strewn.Turned(V.UnitX, t.Yaw) * t.Size;
                    places[n++] = new Matrix4x4(new Vector4(side.X, 0, side.Z, 0), new Vector4(0, t.Size, 0, 0),
                        new Vector4(-side.Z, 0, side.X, 0), new Vector4(t.At.X, t.At.Y, t.At.Z, 1));
                    if (n == Batch) { Draw(solid, mesh, n); n = 0; }
                }
                if (n > 0) Draw(solid, mesh, n);
            }
        }

        void Footprints(ContactShade contacts)
        {
            bool changed = pressing != contacts.Weights;
            for (int i = 0; i < contacts.Weights; i++)
            {
                var p = contacts.Loads[i];
                var load = new Vector4(p.X, p.Y, p.Z, p.W);
                changed |= !presses[i].Equals(load);
                presses[i] = load;
            }
            if (!changed) return;
            pressing = contacts.Weights;
            // All three shaders stop at the first unused slot.
            if (pressing < presses.Length) presses[pressing] = Vector4.zero;
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            for (int i = 0; i < pressing; i++)
            {
                Vector3 reach = Vector3.one * (1.3f * presses[i].w);
                low = Vector3.Min(low, (Vector3)presses[i] - reach); high = Vector3.Max(high, (Vector3)presses[i] + reach);
            }
            Vector4 gather = pressing == 0 ? new Vector4(0, -999, 0, 0) : (low + high) / 2;
            if (pressing > 0) gather.w = (high - low).magnitude / 2 + 1.2f;
            Bend(grass);
            Bend(tuft);
            Bend(green);
            void Bend(Material material)
            {
                material.SetVector(Gather, gather);
                material.SetVectorArray(Press, presses);
            }
        }

        void Draw(RenderParams look, Mesh mesh, int n)
        {
            look.worldBounds = Copies.Box(mesh, places, 0, n);
            Graphics.RenderMeshInstanced(look, mesh, 0, places, n);
        }

        void Spread(Material material, Mesh mesh, List<V> where)
        {
            var draw = new RenderParams(material) { receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off };
            int n = 0;
            foreach (var t in where)
            {
                places[n++] = Matrix4x4.Translate(new Vector3(t.X, t.Y, t.Z));
                if (n == Batch) { Draw(draw, mesh, n); n = 0; }
            }
            if (n > 0) Draw(draw, mesh, n);
        }

        public void Dispose()
        {
            foreach (var mesh in blades) if (mesh) Object.Destroy(mesh);
            foreach (var mesh in tufts) if (mesh) Object.Destroy(mesh);
            foreach (var mesh in plants) if (mesh) Object.Destroy(mesh);
            foreach (var item in new Object[] { lay, facts, sward, paving, grass, tuft, stone, leaves, green }) if (item) Object.Destroy(item);
        }
    }
}
