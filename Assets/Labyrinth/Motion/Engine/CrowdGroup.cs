using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using N3 = System.Numerics.Vector3;

namespace Labyrinth.Motion
{
    internal sealed class CrowdGroup : IDisposable
    {
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        public readonly FigureGroup Figures = new FigureGroup();
        public bool Drawn => renderer.isVisible;

        public CrowdGroup(Material material)
        {
            var root = new GameObject("Distant residents");
            mesh = new Mesh { name = "Distant residents" };
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
        }

        public void Upload(ref FigureCorner[] corners, ref ushort[] indices)
        {
            if (Figures.Count == 0)
            {
                if (renderer.enabled) renderer.enabled = false;
                return;
            }
            if (Figures.Changed)
            {
                int count = Figures.Vertices, n = Figures.Indices;
                if (corners.Length < count) corners = new FigureCorner[Mathf.NextPowerOfTwo(count)];
                if (indices.Length < n) indices = new ushort[Mathf.NextPowerOfTwo(n)];
                Figures.Pack(corners, indices);
                mesh.SetVertexBufferParams(count, Crowd.Layout);
                mesh.SetVertexBufferData(corners, 0, 0, count, 0, Quiet);
                mesh.SetIndexBufferParams(n, IndexFormat.UInt16);
                mesh.SetIndexBufferData(indices, 0, 0, n, Quiet);
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, n) { vertexCount = count }, Quiet);
                renderer.enabled = true;
            }
            // Pose positions live in the sheet. Keep the bounds of the
            // combined renderer in step even between changes of clothes.
            Figures.Measure(out N3 low, out N3 high);
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(low.X, low.Y, low.Z), new Vector3(high.X, high.Y, high.Z));
            renderer.localBounds = bounds;
        }

        public void Dispose()
        {
            renderer.enabled = false;
            Object.Destroy(renderer.gameObject);
            Object.Destroy(mesh);
        }
    }
}
