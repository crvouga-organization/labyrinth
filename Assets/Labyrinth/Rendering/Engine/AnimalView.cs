using System;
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
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4)
        };

        public readonly AnimalSheet Sheet = new AnimalSheet();
        readonly Camera camera;
        readonly Material material;
        readonly Texture2D joints;
        readonly Mesh[] meshes = new Mesh[AnimalSheet.Kinds * AnimalSheet.Levels];
        readonly Matrix4x4[] copies = new Matrix4x4[AnimalSheet.Rows];
        RenderParams plain, shadeless;

        public AnimalView(Camera camera)
        {
            this.camera = camera;
            var shader = Resources.Load<Shader>("LabyrinthAnimal");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("The shader for animals is missing.");
            material = new Material(shader) { name = "Animals", hideFlags = HideFlags.DontSave, enableInstancing = true };
            joints = new Texture2D(AnimalSheet.Wide, AnimalSheet.Rows, TextureFormat.RGBAFloat, false, true)
            {
                name = "Animal joints", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
            };
            material.SetTexture("_Beasts", joints);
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
            joints.SetPixelData(Sheet.Texels, 0);
            joints.Apply(false, false);
            for (int i = 0; i < meshes.Length; i++)
            {
                int count = Sheet.Count[i];
                if (count == 0) continue;
                var from = Sheet.Copies[i];
                for (int k = 0; k < count; k++) { copies[k].m03 = from[k].X; copies[k].m13 = from[k].Y; copies[k].m23 = from[k].Z; }
                var look = AnimalSheet.Shaded((AnimalKind)(i / AnimalSheet.Levels)) ? plain : shadeless;
                System.Numerics.Vector3 low = Sheet.Low[i], high = Sheet.High[i], middle = (low + high) / 2, size = high - low;
                look.worldBounds = new Bounds(new Vector3(middle.X, middle.Y, middle.Z), new Vector3(size.X, size.Y, size.Z));
                Graphics.RenderMeshInstanced(look, meshes[i], 0, copies, count);
            }
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
            if (joints) Object.Destroy(joints);
            if (material) Object.Destroy(material);
        }
    }
}
