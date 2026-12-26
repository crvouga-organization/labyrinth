using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Draws WaterMarks: one mesh for whatever never moves, one that goes with
    // the launch, and one written anew when something has touched the water.
    internal sealed class WaterTrails
    {
        const MeshUpdateFlags Trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4)
        };
        static readonly Bounds Everywhere = new Bounds(new Vector3(0, Harbor.Sea, 0), new Vector3(20000, 2000, 20000));
        readonly Mesh live;
        public readonly WaterMarks Marks;

        public WaterTrails(IIsland island, WaterDrawing drawing, Transform root, Transform boat, List<Object> owned)
        {
            var spray = DistrictView.MakeMaterial("LabyrinthSpray");
            owned.Add(spray);
            Marks = new WaterMarks(island, drawing.Cold);
            drawing.Lay(Marks);
            Place("Foam and spray", drawing.Hems, drawing.HemFaces, root, spray, owned);
            var corners = new List<MarkCorner>();
            var faces = new List<int>();
            if (!island.Port.Harbor.Davits) WaterMarks.Launch(corners, faces);
            Place("Foam round the launch", corners, faces, boat, spray, owned);
            faces.Clear();
            for (int i = 0; i < WaterMarks.Most; i++) WaterMarks.Card(faces, 4 * i);
            corners.Clear();
            corners.AddRange(Marks.Corners);
            live = Place("Marks on the water", corners, faces, root, spray, owned);
        }

        static Mesh Place(string name, List<MarkCorner> corners, List<int> faces, Transform parent, Material material, List<Object> owned)
        {
            if (faces.Count == 0) return null;
            var mesh = new Mesh { name = name };
            owned.Add(mesh);
            mesh.SetVertexBufferParams(corners.Count, Layout);
            mesh.SetVertexBufferData(corners, 0, 0, corners.Count, 0, Trusted);
            mesh.SetIndices(faces, MeshTopology.Triangles, 0, false);
            mesh.bounds = Everywhere;
            var node = new GameObject(name);
            node.transform.SetParent(parent, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mesh;
        }

        public void Show()
        {
            if (Marks.Take()) live.SetVertexBufferData(Marks.Corners, 0, 0, Marks.Corners.Length, 0, Trusted);
        }
    }
}
