using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;
using V4 = System.Numerics.Vector4;

namespace Labyrinth.Rendering
{
    // Draws the trees of one island. Every frame ForestPicker lists those in
    // view and those that throw a shadow into it. One instanced call takes all
    // trees of a build and level, and carries what a tree needs in its matrix.
    internal sealed class ForestView : IDisposable
    {
        internal static readonly VertexAttributeDescriptor[] FarLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2)
        };
        static readonly int Draw = Shader.PropertyToID("_TreeDraw");
#if UNITY_WEBGL && !UNITY_EDITOR
        // Before the browser makes the first program of a tree, see TreeWeb.jslib.
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void LabyrinthTreesAgree();
#endif
        readonly Forest forest;
        readonly ForestPicker picker;
        readonly TreeShelf shelf;
        readonly Material trees, solid, plates;
        readonly Mesh far;
        readonly int farTriangles;
        readonly MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[ForestPicker.Lists];
        readonly V4[] planes = new V4[4];
        Matrix4x4[] placed = new Matrix4x4[1024];
        int bound;

        // Drawn in the last frame, with three shadow maps and without the depth
        // that goes ahead.
        public int Triangles { get; private set; }
        public int Calls { get; private set; }

        // Laid: SceneDepth draws the depth of the trees before their colour.
        public ForestView(IIsland island, Woods woods, IngredientLibrary library, bool laid)
        {
            shelf = TreeShelf.For(library);
            foreach (bool _ in shelf.Need(woods)) { }
            forest = new Forest(woods, shelf.Stock, p => island.Sample(p).Y);
            picker = new ForestPicker(forest);
            for (int i = 0; i < blocks.Length; i++) blocks[i] = new MaterialPropertyBlock();
            trees = Trees(laid, false);
            solid = Trees(laid, true);
            plates = DistrictView.MakeMaterial("LabyrinthFarTree");
            Bind();
            var corners = forest.Plates(out int[] faces);
            farTriangles = faces.Length / 3;
            far = new Mesh { name = "Far trees" };
            far.SetVertexBufferParams(corners.Length, FarLayout);
            far.SetVertexBufferData(corners, 0, 0, corners.Length);
            far.indexFormat = IndexFormat.UInt32;
            far.SetIndices(faces, MeshTopology.Triangles, 0, false);
            far.bounds = new Bounds(Vector3.zero, Vector3.one * 4000);
            far.UploadMeshData(true);
        }

        // Solid: those that throw a shadow from so far off that no leaf shows in it.
        internal static Material Trees(bool laid, bool solid)
        {
            var trees = DistrictView.MakeMaterial("LabyrinthTree");
            if (laid)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                LabyrinthTreesAgree();
#endif
                // The colour then lights only what the depth has left. All of
                // this goes together: without the depth no tree would show.
                trees.EnableKeyword("_LAID");
                trees.SetFloat("_TreeTest", (float)CompareFunction.Equal);
                trees.SetFloat("_TreeWrite", 0);
                trees.SetFloat("_TreeMask", 0);
            }
            if (solid) { trees.name = "Solid casters"; trees.EnableKeyword("_SOLID"); }
            return trees;
        }

        void Bind()
        {
            trees.SetTexture("_LabBough", shelf.Bough);
            trees.SetTexture("_LabBoughLie", shelf.BoughLie);
            plates.SetTexture("_LabPlate", shelf.Plate);
            plates.SetTexture("_LabPlateLie", shelf.PlateLie);
            bound = shelf.Sharpened;
        }

        // The full sheets may still be on their way. False when they are here.
        public bool Settle(double milliseconds)
        {
            if (shelf.Complete) return false;
            shelf.Step(milliseconds);
            if (bound != shelf.Sharpened) Bind();
            return true;
        }

        static V Read(Vector3 v) => new V(v.x, v.y, v.z);

        // The four sides of what a camera sees, pointing inwards.
        public static void Sides(Camera camera, Span<System.Numerics.Vector4> planes)
        {
            var m = camera.projectionMatrix * camera.worldToCameraMatrix;
            ForestPicker.Planes(new System.Numerics.Matrix4x4(m.m00, m.m10, m.m20, m.m30, m.m01, m.m11, m.m21, m.m31,
                m.m02, m.m12, m.m22, m.m32, m.m03, m.m13, m.m23, m.m33), planes);
        }

        // After the camera has moved. Toward points at the light that casts the
        // shadows, reach and splits are those of the shadow maps.
        public void Show(Camera camera, Vector3 toward, float reach, float first, float second)
        {
            V eye = Read(camera.transform.position), ahead = Read(camera.transform.forward), light = Read(toward);
            picker.Begin();
            Sides(camera, planes);
            picker.See(eye, planes);
            float up = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f), slope = up * Mathf.Sqrt(1 + camera.aspect * camera.aspect);
            float a = ForestPicker.Ball(eye, ahead, slope, camera.nearClipPlane, reach * first, out V near);
            float b = ForestPicker.Ball(eye, ahead, slope, reach * first, reach * second, out V middle);
            float c = ForestPicker.Ball(eye, ahead, slope, reach * second, reach, out _);
            picker.Cast(0, near, a * 1.08f, light, eye);
            picker.Cast(1, middle, b * 1.08f, light, eye);
            int many = picker.End();
            if (placed.Length < many) placed = new Matrix4x4[Math.Max(many, placed.Length * 2)];
            for (int i = 0; i < many; i++) placed[i] = Place(picker.Placed, 8 * i);

            // The engine offers a caster to every map that its box can shade. A map is
            // known by its scale, one over its half width, and takes its own list only.
            float inner = 1 / Mathf.Sqrt(a * b), outer = 1 / Mathf.Sqrt(b * c);
            for (int l = 0; l < 3; l++) blocks[l].SetVector(Draw, new Vector4(l, 0, 1e9f, 0));
            for (int l = 3; l < blocks.Length; l++)
                blocks[l].SetVector(Draw, ForestPicker.Map(l) == 0 ? new Vector4(-1, inner, 1e9f, 0) : new Vector4(-1, outer, inner, 0));

            Triangles = Calls = 0;
            var look = new RenderParams(trees)
            {
                camera = camera, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            Vector3 at = camera.transform.position, on = camera.transform.forward;
            foreach (var d in picker.Draws)
            {
                bool cast = d.List >= 3;
                look.matProps = blocks[d.List];
                look.material = cast && d.Level == 2 ? solid : trees;
                look.shadowCastingMode = cast ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off;
                var mesh = shelf.At(d.Build, d.Level);
                for (int k = 0; k < d.Count; k += 500)
                {
                    int some = Math.Min(500, d.Count - k);
                    // The true box, so that a map nobody shades here is spared the
                    // draw. The wind moves the tips of a tree over its edge.
                    var box = Copies.Box(mesh, placed, d.From + k, some);
                    if (cast) box.Expand(4);
                    look.worldBounds = box;
                    Graphics.RenderMeshInstanced(look, mesh, 0, placed, some, d.From + k);
                    Calls++;
                }
                Triangles += d.Count * forest.Stock[d.Build].Triangles[d.Level];
            }
            look.material = plates;
            look.matProps = null;
            look.shadowCastingMode = ShadowCastingMode.Off;
            look.worldBounds = new Bounds(at + on * 160, Vector3.one * 4000);
            Graphics.RenderMesh(look, far, 0, Matrix4x4.identity);
            look.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            Graphics.RenderMesh(look, far, 0, Matrix4x4.identity);
            Triangles += 4 * farTriangles;
            Calls += 4;
        }

        // Turned about its stem and scaled, with the free draw of the tree in a
        // place that a turn about the vertical leaves empty.
        static Matrix4x4 Place(float[] from, int i)
        {
            float size = from[i + 3], sine = from[i + 4] * size, cosine = from[i + 5] * size;
            var m = new Matrix4x4();
            m.m00 = cosine; m.m02 = sine; m.m03 = from[i];
            m.m10 = from[i + 7] * .01f; m.m11 = size; m.m13 = from[i + 1];
            m.m20 = -sine; m.m22 = cosine; m.m23 = from[i + 2];
            m.m33 = 1;
            return m;
        }

        public void Dispose()
        {
            if (trees) Object.Destroy(trees);
            if (solid) Object.Destroy(solid);
            if (plates) Object.Destroy(plates);
            if (far) Object.Destroy(far);
        }
    }
}
