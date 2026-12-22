using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Hedges, climbers and roots on the graphics card: solid faces and bark in
    // one mesh for each block of courts, leaves in the next, and the sprigs
    // that only show from close by in a third.
    internal sealed partial class DistrictMeshes
    {
        static readonly VertexAttributeDescriptor[] GrownLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4)
        };

        // Metres. The shader has thinned the last sprig out by then.
        const float SprigReach = 39;
        Material grownSolid, grownLeaves;
        readonly List<(MeshRenderer Renderer, Bounds Box)> sprigs = new List<(MeshRenderer, Bounds)>();

        public void Place(Fittings.Bed bed, Transform parent, Vector3 origin)
        {
            if (!grownSolid)
            {
                grownSolid = DistrictView.MakeMaterial("LabyrinthMantle");
                grownSolid.name = "Hedge and root";
                grownSolid.SetInt("_Cull", (int)CullMode.Back);
                grownSolid.SetInt("_Coverage", 0);
                grownSolid.renderQueue = (int)RenderQueue.Geometry;
                grownLeaves = new Material(grownSolid) { name = "Climbing leaves", renderQueue = (int)RenderQueue.AlphaTest };
                grownLeaves.EnableKeyword("_CUT");
                grownLeaves.SetInt("_Cull", (int)CullMode.Off);
                grownLeaves.SetInt("_Coverage", 1);
            }
            if (!bed.Solid.Empty) Node(Upload("Hedge and root", bed.Solid), parent, origin, grownSolid, true);
            // The wall behind them already throws their shadow.
            if (!bed.Cards.Empty) Node(Upload("Climbing leaves", bed.Cards), parent, origin, grownLeaves, false);
            if (bed.Close.Empty) return;
            var mesh = Upload("Sprigs", bed.Close);
            var box = mesh.bounds;
            box.center += origin;
            sprigs.Add((Node(mesh, parent, origin, grownLeaves, false), box));
        }

        // Before every picture. A block of courts out of reach costs nothing.
        public void ShowSprigs(Vector3 eye)
        {
            foreach (var (renderer, box) in sprigs)
            {
                bool near = box.SqrDistance(eye) < SprigReach * SprigReach;
                if (renderer.enabled != near) renderer.enabled = near;
            }
        }

        Mesh Upload(string name, Mantle grown)
        {
            const MeshUpdateFlags trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            int count = grown.Corners.Count;
            var mesh = new Mesh { name = name, indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            owned.Add(mesh);
            mesh.SetVertexBufferParams(count, GrownLayout);
            mesh.SetVertexBufferData(grown.Corners, 0, 0, count, 0, trusted);
            mesh.SetIndices(grown.Faces, MeshTopology.Triangles, 0, false);
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            foreach (var corner in grown.Corners)
            {
                var at = new Vector3(corner.Position.X, corner.Position.Y, corner.Position.Z);
                low = Vector3.Min(low, at);
                high = Vector3.Max(high, at);
            }
            var box = new Bounds();
            box.SetMinMax(low, high);
            box.Expand(.3f);
            mesh.bounds = box;
            mesh.UploadMeshData(true);
            Triangles += grown.Faces.Count / 3;
            return mesh;
        }

        void DropGrowth()
        {
            sprigs.Clear();
            if (grownSolid) Object.Destroy(grownSolid);
            if (grownLeaves) Object.Destroy(grownLeaves);
        }
    }
}
