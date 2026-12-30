using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Player
{
    // One dynamic draw across the surveyed colonies. Its skin and index
    // streams remain in place until the visible body plans change.
    internal sealed class WildlifeView : IDisposable
    {
        readonly WildBatch batch;
        readonly WildFeet feet = Rendering.ContactShade.NearFeet();
        public void Press(Rendering.ContactShade contacts) => contacts.Walkers(feet);
        readonly Camera camera;
        readonly GameObject node;
        readonly Mesh mesh;
        readonly VertexAttributeDescriptor[] layout;
        WildBuffers buffers;

        public WildlifeView(WildBatch batch, Material surface, VertexAttributeDescriptor[] layout, Camera camera)
        {
            this.batch = batch;
            this.camera = camera;
            this.layout = layout;
            mesh = new Mesh { name = "Wildlife" };
            mesh.MarkDynamic();
            node = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            node.SetActive(false);
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            node.GetComponent<MeshRenderer>().sharedMaterial = surface;
        }

        public void Show(in ViewFrame frame, Action<Point, float, ulong> rooting, Rendering.ApiaryFlight bees, Rendering.FlightCalls flights)
        {
            float height = Mathf.Tan(.5f * Mathf.Deg2Rad * camera.fieldOfView);
            float width = height * camera.aspect;
            float diagonal = .95f / Mathf.Sqrt(1 + height * height + width * width);
            batch.Show(frame.Eye, frame.Height, frame.Yaw, frame.Pitch, frame.Clock, (float)frame.Seconds,
                       diagonal, frame.Passage, Rendering.Swimmers.On(frame.Current.Island, frame.Wind, frame.Rain), feet, rooting, bees?.Visitors, flights?.Observe);
            if (batch.Count == 0)
            {
                if (node.activeSelf) node.SetActive(false);
                return;
            }
            var lo = batch.Minimum;
            var hi = batch.Maximum;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(lo.X, lo.Y, lo.Z), new Vector3(hi.X, hi.Y, hi.Z));
            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds;
            bool resized = buffers.Fit(batch.Count, batch.IndexCount, batch.Frames.Length, batch.Indices.Length);
            if (resized)
            {
                mesh.Clear(false);
                mesh.SetVertexBufferParams(buffers.Vertices, layout);
                mesh.SetIndexBufferParams(buffers.Indices, IndexFormat.UInt16);
            }
            mesh.SetVertexBufferData(batch.Frames, 0, 0, batch.Count, 0, flags);
            // Replacing the buffers loses even an unchanged coat and index list.
            if (resized || batch.Changed)
            {
                mesh.SetVertexBufferData(batch.Coats, 0, 0, batch.Count, 1, flags);
                mesh.SetIndexBufferData(batch.Indices, 0, 0, batch.IndexCount, flags);
            }
            var section = new SubMeshDescriptor(0, batch.IndexCount, MeshTopology.Triangles)
            {
                bounds = bounds, firstVertex = 0, vertexCount = batch.Count
            };
            mesh.SetSubMesh(0, section, flags | MeshUpdateFlags.DontValidateIndices);
            mesh.bounds = bounds;
            if (!node.activeSelf) node.SetActive(true);
        }

        public void Dispose()
        {
            node.SetActive(false);
            Object.Destroy(node);
            Object.Destroy(mesh);
        }
    }
}
