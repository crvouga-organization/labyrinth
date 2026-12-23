using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Draws whoever is on the sheet: one small texture of joints a frame, and
    // one draw for each kind and distance in view. A copy's matrix only says
    // which row is its own. Everything here is made before the first frame.
    public sealed class AnimalView : IDisposable
    {
        // In the order of AnimalCorner: the engine lays them one behind the other.
        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2)
        };

        static readonly int Joints = Shader.PropertyToID("_Beasts");

        public readonly AnimalSheet Sheet = new AnimalSheet();
        readonly Camera camera;
        readonly Material material;
        // Room for a few, for some and for all, so that a quiet view sends little to the graphics card.
        readonly Texture2D[] joints = { Rows(12), Rows(36), Rows(AnimalSheet.Rows) };
        Texture2D bound;
        readonly Mesh[] meshes = new Mesh[AnimalSheet.Kinds * AnimalSheet.Levels];
        readonly Matrix4x4[] copies = new Matrix4x4[AnimalSheet.Rows];
        RenderParams plain, shadeless;

        public AnimalView(Camera camera)
        {
            this.camera = camera;
            material = Skin();
            for (int i = 0; i < meshes.Length; i++)
            {
                var cut = AnimalSheet.Cut(i);
                var mesh = new Mesh { name = "Animal " + (AnimalKind)(i / AnimalSheet.Levels), hideFlags = HideFlags.DontSave };
                mesh.SetVertexBufferParams(cut.Corners.Length, Layout);
                mesh.SetVertexBufferData(cut.Corners, 0, 0, cut.Corners.Length);
                mesh.SetIndices(cut.Faces, MeshTopology.Triangles, 0, false);
                mesh.UploadMeshData(true);
                meshes[i] = mesh;
            }
            for (int i = 0; i < copies.Length; i++) copies[i] = Matrix4x4.identity;
            plain = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off };
            shadeless = plain;
            shadeless.shadowCastingMode = ShadowCastingMode.Off;
        }

        internal static Material Skin()
        {
            var shader = Resources.Load<Shader>("LabyrinthAnimal");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("The shader for animals is missing.");
            return new Material(shader) { name = "Animals", hideFlags = HideFlags.DontSave, enableInstancing = true };
        }

        static Texture2D Rows(int rows) => new Texture2D(AnimalSheet.Wide, rows, TextureFormat.RGBAFloat, false, true)
        {
            name = "Animal joints", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
        };

        public void Open()
        {
            var m = camera.projectionMatrix * camera.worldToCameraMatrix;
            var at = camera.transform.position;
            // The other library multiplies from the left.
            Sheet.Open(new System.Numerics.Vector3(at.x, at.y, at.z), new System.Numerics.Matrix4x4(
                m.m00, m.m10, m.m20, m.m30, m.m01, m.m11, m.m21, m.m31, m.m02, m.m12, m.m22, m.m32, m.m03, m.m13, m.m23, m.m33));
        }

        public void Draw(ContactShade shade = null)
        {
            Sheet.Close();
            if (shade != null) Sheet.Press(shade);
            if (Sheet.Used == 0) return;
            int room = 0;
            while (joints[room].height < Sheet.Used) room++;
            var sheet = joints[room];
            NativeArray<float>.Copy(Sheet.Texels, 0, sheet.GetRawTextureData<float>(), 0, Sheet.Used * AnimalSheet.Wide * 4);
            sheet.Apply(false, false);
            if (bound != sheet) material.SetTexture(Joints, bound = sheet);
            for (int i = 0; i < meshes.Length; i++)
            {
                int count = Sheet.Count[i];
                if (count == 0) continue;
                var from = Sheet.Copies[i];
                for (int k = 0; k < count; k++) { copies[k].m03 = from[k].X; copies[k].m13 = from[k].Y; copies[k].m23 = from[k].Z; }
                var look = Sheet.Casts(i) ? plain : shadeless;
                System.Numerics.Vector3 low = Sheet.Low[i], high = Sheet.High[i], middle = (low + high) / 2, size = high - low;
                look.worldBounds = new Bounds(new Vector3(middle.X, middle.Y, middle.Z), new Vector3(size.X, size.Y, size.Z));
                Graphics.RenderMeshInstanced(look, meshes[i], 0, copies, count);
            }
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
            foreach (var sheet in joints) if (sheet) Object.Destroy(sheet);
            if (material) Object.Destroy(material);
        }
    }
}
