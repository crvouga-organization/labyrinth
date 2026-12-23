using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // A browser makes the graphics card's program for a shader at the first
    // thing drawn with it, and the page stands still meanwhile. All of them at
    // the first picture of an island took 5.8 seconds on the reference Mac. So
    // while the player waits anyway, each is drawn once behind the loading page,
    // one to a frame: three corners in one place, which cover no pixel. The
    // card makes a program over for other corners, other blending or another
    // number of samples, so all of that comes from where the island takes it.
    // Dispose before the island is put up. It leaves only the programs.
    public sealed class Rehearsal : IDisposable
    {
        [Flags] public enum Role { Seen = 1, Shade = 2, Copies = 4 }

        sealed class Part
        {
            public string Name;
            public Func<Material> Dress;
            public VertexAttributeDescriptor[] Layout;
            public Role Role;
        }

        const string Shade = "ShadowCaster";
        static readonly string[] Passes = { Shade, SceneDepth.Tag, "UniversalForwardOnly" }, Once = { "" };
        static readonly ShaderTagId Mode = new ShaderTagId("LightMode");
        static readonly VertexAttributeDescriptor[] Bare =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3)
        };

        readonly Camera camera;
        readonly UniversalRenderPipelineAsset pipeline;
        readonly float scale, metres;
        readonly int samples, map, cascades;
        readonly Vector2 split;
        readonly Light before;
        readonly List<Part> parts = new List<Part>();
        readonly Matrix4x4[] places = { Matrix4x4.identity, Matrix4x4.identity };
        readonly IEnumerator<string> work;
        GameObject root;
        Material built;
        Mesh corner;
        SceneDepth depth;
        // For the log: what took longest, in seconds.
        string now, longest;
        double began, took, most, all;
        int steps;

        // Whether this frame has a program to make. Every other one has none.
        public bool Busy { get; private set; }

        public Rehearsal(Camera camera, int level)
        {
            this.camera = camera;
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (!pipeline) throw new InvalidOperationException("Missing render pipeline.");
            scale = pipeline.renderScale; samples = pipeline.msaaSampleCount; map = pipeline.mainLightShadowmapResolution;
            metres = pipeline.shadowDistance; cascades = pipeline.shadowCascadeCount; split = pipeline.cascade3Split;
            before = RenderSettings.sun;
            work = Work().GetEnumerator();
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            try
            {
                var quality = SceneQuality.At(level);
                DistrictView.Shadows(pipeline, quality);
                pipeline.msaaSampleCount = quality.Samples;
                pipeline.mainLightShadowmapResolution = quality.ShadowMap;
                pipeline.renderScale = Mathf.Min(scale, SceneResolution.Scale(camera.pixelWidth, camera.pixelHeight, quality.Pixels));
                root = new GameObject("Rehearsal");
                var sun = new GameObject("Sun and moon").AddComponent<Light>();
                sun.transform.SetParent(root.transform, false);
                sun.transform.localRotation = Quaternion.Euler(50, 30, 0);
                DistrictView.Shadows(sun);
                RenderSettings.sun = sun;
                depth = new SceneDepth(camera);
                built = DistrictView.Surface();
                corner = Corner(DistrictMeshes.Layout);
            }
            catch
            {
                Dispose();
                throw;
            }

            const Role seen = Role.Seen, solid = Role.Seen | Role.Shade, copies = Role.Copies;
            Add("built", () => new Material(built), DistrictMeshes.Layout, solid);
            Add("plain", () => DistrictMeshes.Simple(built), DistrictMeshes.Layout, solid);
            Add("leaves", () => DistrictMeshes.Leafy(built), DistrictMeshes.Layout, solid);
            Add("land", "LabyrinthGround", DistrictMeshes.Layout, solid);
            Add("hedge", () => DistrictMeshes.Growth(false), DistrictMeshes.GrownLayout, solid);
            Add("climber", () => DistrictMeshes.Growth(true), DistrictMeshes.GrownLayout, seen);
            Add("tree", () => ForestView.Trees(true, false), TreeShelf.Layout, solid | copies);
            Add("tree shade", () => ForestView.Trees(true, true), TreeShelf.Layout, Role.Shade | copies);
            Add("far tree", "LabyrinthFarTree", ForestView.FarLayout, solid);
            Add("grass", () => CoverView.Grass(false), CoverView.Layout, seen | copies);
            Add("tuft", () => CoverView.Grass(true), CoverView.Layout, seen | copies);
            Add("plant", CoverView.Green, CoverView.PlantLayout, solid | copies);
            Add("rock", () => CoverView.Rock(false), ScanMeshes.Layout, solid | copies);
            Add("litter", () => CoverView.Rock(true), ScanMeshes.Layout, solid | copies);
            Add("animal", AnimalView.Skin, AnimalView.Layout, solid | copies);
            Add("sea", "LabyrinthSea", Bare, seen);
            Add("brook", "LabyrinthStream", WaterMeshes.Water, seen);
            Add("cobble", "LabyrinthCobble", WaterMeshes.Stone, solid);
            Add("spray", "LabyrinthSpray", WaterTrails.Layout, seen);
            Add("dust", "LabyrinthDust", WaterTrails.Layout, seen);
            Add("rain", "LabyrinthFall", Bare, seen);
        }

        void Add(string name, string material, VertexAttributeDescriptor[] layout, Role role) =>
            Add(name, () => DistrictView.MakeMaterial(material), layout, role);

        // For whoever draws with a shader or with corners of their own. Before the first step.
        public void Add(string name, Func<Material> dress, VertexAttributeDescriptor[] layout, Role role) =>
            parts.Add(new Part { Name = name, Dress = dress, Layout = layout, Role = role });

        // Once a frame, before it is drawn. True after the last one. The card goes
        // on with a program once it has drawn with it, for up to half a second, and
        // whoever asks it anything then has to wait. So the next frame asks nothing,
        // and other work of the loading page fills the time.
        public bool Step()
        {
            if (Busy) { Busy = false; return false; }
            Note();
            double from = Time.realtimeSinceStartupAsDouble;
            var eye = camera.transform;
            root.transform.SetPositionAndRotation(eye.position + 3 * eye.forward, eye.rotation);
            if (!work.MoveNext()) return true;
            now = work.Current;
            Busy = true;
            steps++;
            // Without something to throw a shadow the light has none, and a
            // program without shadows is another program.
            Draw(built, corner, ShadowCastingMode.ShadowsOnly, false);
            took += Time.realtimeSinceStartupAsDouble - from;
            return false;
        }

        IEnumerable<string> Work()
        {
            yield return "shadows";
            foreach (var part in parts)
            {
                var skin = part.Dress();
                var mesh = Corner(part.Layout);
                try
                {
                    foreach (string pass in Asked(skin, part.Role))
                        // Of all that lays its depth first, only the trees do it with the corners of what is lit.
                        foreach (string kind in pass == Shade || pass == SceneDepth.Tag && part.Name != "tree" ? Once : LitPrograms.Kinds(skin.shader))
                        {
                            foreach (string other in Passes) skin.SetShaderPassEnabled(other, other == pass);
                            Draw(skin, mesh, pass == Shade ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off, (part.Role & Role.Copies) != 0);
                            yield return part.Name + " " + pass + kind;
                        }
                }
                finally
                {
                    Object.Destroy(skin);
                    Object.Destroy(mesh);
                }
            }

            // Whoever hunts in the maze is bent by the engine, on the card too.
            var foe = Foe(out var body);
            try { foreach (string kind in LitPrograms.Kinds(built.shader)) yield return "foe" + kind; }
            finally { Object.Destroy(foe); Object.Destroy(body); }

            var dome = DistrictView.MakeMaterial("LabyrinthDome");
            var bowl = new RenderTexture(8, 3, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var paint = new CommandBuffer { name = "Rehearsal" };
            try
            {
                paint.SetRenderTarget(bowl);
                paint.DrawProcedural(Matrix4x4.identity, dome, 0, MeshTopology.Triangles, 3);
                Graphics.ExecuteCommandBuffer(paint);
                yield return "dome";
            }
            finally { paint.Release(); bowl.Release(); Object.Destroy(bowl); Object.Destroy(dome); }

            // The one that does cover the picture, under the loading page.
            var sky = DistrictView.MakeMaterial("LabyrinthSky");
            var clear = camera.clearFlags;
            var above = RenderSettings.skybox;
            try
            {
                camera.clearFlags = CameraClearFlags.Skybox;
                RenderSettings.skybox = sky;
                yield return "sky";
            }
            finally { camera.clearFlags = clear; RenderSettings.skybox = above; Object.Destroy(sky); }
        }

        // The passes it is drawn with on the island, as its material has them.
        static List<string> Asked(Material skin, Role role)
        {
            var asked = new List<string>();
            foreach (string pass in Passes)
            {
                if ((role & (pass == Shade ? Role.Shade : Role.Seen)) == 0 || !skin.GetShaderPassEnabled(pass)) continue;
                var tag = new ShaderTagId(pass);
                for (int i = 0; i < skin.shader.passCount; i++)
                    if (skin.shader.FindPassTagValue(i, Mode) == tag) { asked.Add(pass); break; }
            }
            return asked;
        }

        void Draw(Material skin, Mesh mesh, ShadowCastingMode shade, bool copies)
        {
            var look = new RenderParams(skin)
            {
                camera = camera, worldBounds = new Bounds(root.transform.position, Vector3.one), receiveShadows = true, shadowCastingMode = shade,
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            if (copies) Graphics.RenderMeshInstanced(look, mesh, 0, places, places.Length);
            else Graphics.RenderMesh(look, mesh, 0, Matrix4x4.identity);
        }

        static Mesh Corner(VertexAttributeDescriptor[] layout)
        {
            var mesh = new Mesh { name = "Rehearsal" };
            mesh.SetVertexBufferParams(3, layout);
            for (int i = 0; i < mesh.vertexBufferCount; i++)
            {
                var nothing = new byte[3 * mesh.GetVertexBufferStride(i)];
                mesh.SetVertexBufferData(nothing, 0, 0, nothing.Length, i);
            }
            mesh.SetIndices(new ushort[] { 0, 1, 2 }, MeshTopology.Triangles, 0, false);
            return mesh;
        }

        // As HuntScene cuts and dresses them.
        GameObject Foe(out Mesh body)
        {
            body = new Mesh { name = "Rehearsal" };
            body.vertices = new Vector3[3];
            body.normals = new[] { Vector3.up, Vector3.up, Vector3.up };
            body.colors32 = new Color32[3];
            body.SetUVs(0, new Vector4[3]);
            body.triangles = new[] { 0, 1, 2 };
            body.bindposes = new[] { Matrix4x4.identity, Matrix4x4.identity };
            var weight = new BoneWeight { boneIndex0 = 0, weight0 = .5f, boneIndex1 = 1, weight1 = .5f };
            body.boneWeights = new[] { weight, weight, weight };
            var node = new GameObject("Rehearsed foe");
            node.transform.SetParent(root.transform, false);
            var joints = new Transform[2];
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i] = new GameObject("Joint").transform;
                joints[i].SetParent(node.transform, false);
            }
            var skin = node.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = body;
            skin.sharedMaterial = built;
            skin.bones = joints;
            skin.rootBone = node.transform;
            skin.quality = SkinQuality.Bone2;
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one);
            skin.receiveShadows = true;
            skin.lightProbeUsage = LightProbeUsage.Off;
            skin.reflectionProbeUsage = ReflectionProbeUsage.Off;
            skin.skinnedMotionVectors = false;
            return node;
        }

        void Begin(ScriptableRenderContext context, Camera next) { if (next == camera) began = Time.realtimeSinceStartupAsDouble; }
        void End(ScriptableRenderContext context, Camera next) { if (next == camera) took += Time.realtimeSinceStartupAsDouble - began; }

        // The step before this one, now that its picture has been drawn too.
        void Note()
        {
            if (now == null) return;
            all += took;
            if (took > most) { most = took; longest = now; }
            took = 0;
            now = null;
        }

        public string Tell() => steps + " steps, " + (int)(1000 * all) + " ms, the longest " + (int)(1000 * most) + " ms for " + longest;

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            work.Dispose();
            depth?.Dispose();
            depth = null;
            RenderSettings.sun = before;
            LitPrograms.Burning(false);
            if (root) Object.Destroy(root);
            if (built) Object.Destroy(built);
            if (corner) Object.Destroy(corner);
            pipeline.renderScale = scale; pipeline.msaaSampleCount = samples; pipeline.mainLightShadowmapResolution = map;
            pipeline.shadowDistance = metres; pipeline.shadowCascadeCount = cascades; pipeline.cascade3Split = split;
        }
    }
}
