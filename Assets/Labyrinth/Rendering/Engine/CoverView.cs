using System;
using System.Collections.Generic;
using Labyrinth.Art;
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
        const int Spots = 1500, Batch = 511;
        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4)
        };
        internal static readonly VertexAttributeDescriptor[] PlantLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2)
        };
        static readonly int Lay = Shader.PropertyToID("_LabLay"), Facts = Shader.PropertyToID("_LabFacts"), Sward = Shader.PropertyToID("_LabSward");
        static readonly int Pixel = Shader.PropertyToID("_CoverView"), Press = Shader.PropertyToID("_CoverPress"), Gather = Shader.PropertyToID("_CoverGather"), Grain = Shader.PropertyToID("_RockGrain");
        readonly CoverSurvey survey;
        readonly CoverMap map;
        readonly CoverScatter scatter;
        readonly Texture2D lay, facts, sward;
        readonly Material grass, tuft, stone, leaves, green;
        readonly Mesh[] blades = new Mesh[CoverBlades.Levels], tufts = new Mesh[CoverBlades.TuftLevels];
        readonly List<V>[] tiles = new List<V>[CoverBlades.Levels];
        readonly Mesh[] plants = new Mesh[CoverPlants.Levels * CoverPlants.Count];
        readonly List<Strewn>[] things = new List<Strewn>[3 * Strewn.Kinds];
        readonly MaterialPropertyBlock[] parts = new MaterialPropertyBlock[Scans.Count];
        readonly Matrix4x4[] places = new Matrix4x4[Batch];
        readonly Vector4[] presses = new Vector4[ContactShade.Most];
        readonly Plane[] frustum = new Plane[6];
        readonly Func<V, V, bool> box;
        Skyline hills;
        WallSight walls;
        readonly Func<V, float, bool> ball;
        readonly ScanMeshes scans;
        bool described;

        // Its meshes come with Steps.
        public CoverView(IIsland island, RunPlan plan, IngredientLibrary ingredients)
        {
            survey = new CoverSurvey(island, plan);
            map = new CoverMap(survey);
            scatter = new CoverScatter(island, survey, Stones.For(island, plan));
            box = (low, high) =>
            {
                var bounds = new Bounds();
                bounds.SetMinMax(new Vector3(low.X, low.Y, low.Z), new Vector3(high.X, high.Y, high.Z));
                return GeometryUtility.TestPlanesAABB(frustum, bounds) && !hills.Hides(low, high) && !(walls?.Hides(low, high) ?? false);
            };
            ball = (at, reach) => GeometryUtility.TestPlanesAABB(frustum, new Bounds(new Vector3(at.X, at.Y, at.Z), Vector3.one * (2 * reach)));
            try
            {
                grass = Grass(false);
                tuft = Grass(true);
                stone = Rock(false);
                leaves = Rock(true);
                green = Green();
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

        internal static Material Grass(bool tufts)
        {
            var grass = DistrictView.MakeMaterial("LabyrinthCover");
            grass.enableInstancing = true;
            if (!tufts) return grass;
            grass.EnableKeyword("_TUFTS");
            grass.SetInt("_Mask", 1);
            grass.renderQueue = (int)RenderQueue.AlphaTest;
            return grass;
        }

        internal static Material Rock(bool leaves)
        {
            var rock = DistrictView.MakeMaterial("LabyrinthRock");
            rock.enableInstancing = true;
            if (!leaves) return rock;
            rock.EnableKeyword("_LEAVES");
            rock.SetInt("_Cull", (int)CullMode.Off);
            rock.SetInt("_Mask", 1);
            rock.renderQueue = (int)RenderQueue.AlphaTest;
            return rock;
        }

        internal static Material Green()
        {
            var green = DistrictView.MakeMaterial("LabyrinthPlant");
            green.enableInstancing = true;
            return green;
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

        // Behind the loading page, once it is known where the first view stands
        // and looks. Nobody sees the land there grow. Far out at sea it is done at once.
        public IEnumerable<object> Fill(Point eye, Point ahead)
        {
            if (survey.Ashore(eye, CoverMap.Metres / 2, 0))
            {
                while (!map.Follow(eye, 4 * Spots, out _)) yield return "undergrowth";
                Upload();
                yield return "undergrowth";
            }
            foreach (bool _ in scatter.Fill(eye, ahead)) yield return "undergrowth";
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
        // hills and the walls of the maze have been looked at from here.
        public void Show(Camera camera, ContactShade contacts, Skyline land, WallSight walls)
        {
            hills = land;
            this.walls = walls;
            var at = camera.transform.position;
            var eye = new V(at.x, at.y, at.z);
            var ground = new Point(at.x, at.z);
            bool whole = map.Follow(ground, Spots, out bool changed);
            if (changed) Upload();
            // One of the two a frame. The land underfoot comes first.
            if (whole && !changed) scatter.Follow(ground);
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);

            float pixel = 2 * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Max(1, camera.scaledPixelHeight);
            grass.SetVector(Pixel, new Vector4(pixel, 0, 0, 0));
            for (int i = 0; i < presses.Length; i++)
            {
                var p = i < contacts.Weights ? contacts.Loads[i] : new System.Numerics.Vector4(0, -999, 0, .5f);
                presses[i] = new Vector4(p.X, p.Y, p.Z, p.W);
            }
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            for (int i = 0; i < Mathf.Min(presses.Length, contacts.Weights); i++)
            {
                Vector3 reach = Vector3.one * (1.3f * presses[i].w);
                low = Vector3.Min(low, (Vector3)presses[i] - reach); high = Vector3.Max(high, (Vector3)presses[i] + reach);
            }
            Vector4 gather = contacts.Weights == 0 ? new Vector4(0, -999, 0, 0) : (low + high) / 2;
            if (contacts.Weights > 0) gather.w = (high - low).magnitude / 2 + 1.2f;
            foreach (var material in new[] { grass, tuft, green })
            {
                material.SetVector(Gather, gather);
                material.SetVectorArray(Press, presses);
            }
            CoverBlades.Choose(eye, map, box, tiles);
            for (int l = 0; l < blades.Length; l++)
            {
                Spread(grass, blades[l], tiles[l]);
                if (l < tufts.Length) Spread(tuft, tufts[l], tiles[l]);
            }
            if (scans.Ready && !described) Describe();
            scatter.Choose(eye, ball, things);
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
                    places[n++] = Matrix4x4.TRS(new Vector3(t.At.X, t.At.Y, t.At.Z), Quaternion.AngleAxis(t.Yaw * Mathf.Rad2Deg, Vector3.up), Vector3.one * t.Size);
                    if (n == Batch) { Draw(solid, mesh, n); n = 0; }
                }
                if (n > 0) Draw(solid, mesh, n);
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
            foreach (var item in new Object[] { lay, facts, sward, grass, tuft, stone, leaves, green }) if (item) Object.Destroy(item);
        }
    }
}
