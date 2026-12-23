using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Hedges, climbers and roots on the graphics card: solid faces and bark in
    // one mesh for each block of courts, leaves in the next, the sprigs that
    // only show from close by in a third, and coarse hedges for all of it from afar.
    internal sealed partial class DistrictMeshes
    {
        internal static readonly VertexAttributeDescriptor[] GrownLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4)
        };

        // Metres. The shader has thinned the last sprig out by then.
        const float SprigReach = 39;
        // Frames in which every block of courts is looked at again, and the
        // step of the eye after which all of them are at once.
        const int Round = 8;
        const float Leap = 3;
        Material grownSolid, grownLeaves;
        readonly List<(MeshRenderer Solid, MeshRenderer Leaves, MeshRenderer Sprigs, MeshRenderer Distant, Bounds Box)> grown =
            new List<(MeshRenderer, MeshRenderer, MeshRenderer, MeshRenderer, Bounds)>();
        // What was built in each block, in the same order.
        readonly List<Court> courts = new List<Court>();
        sealed class Court
        {
            public readonly List<Sighted> Large = new List<Sighted>(), Small = new List<Sighted>();
        }
        MantleSight sight;
        WallSight walls;
        internal WallSight Walls => walls;
        int settling;
        MantleSight.Part[] seen;
        Vector3 lookedFrom;
        int lookAt;

        internal static Material Growth(bool leaves)
        {
            var growth = DistrictView.MakeMaterial("LabyrinthMantle");
            growth.name = leaves ? "Climbing leaves" : "Hedge and root";
            growth.SetInt("_Cull", (int)(leaves ? CullMode.Off : CullMode.Back));
            growth.SetInt("_Coverage", leaves ? 1 : 0);
            // A closed hedge comes before all else that is solid. It hides the
            // wall it grows on, which then isn't worked out for nothing.
            growth.renderQueue = leaves ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry - 1;
            if (leaves) growth.EnableKeyword("_CUT");
            return growth;
        }

        public void Place(Fittings.Bed bed, Transform parent, Vector3 origin)
        {
            if (!grownSolid)
            {
                grownSolid = Growth(false);
                grownLeaves = Growth(true);
            }
            MeshRenderer Put(string name, Mantle part, Material material, bool casts)
            {
                var mesh = (Mesh)Models?.Take(part);
                if (!mesh)
                {
                    if (part.Empty) return null;
                    mesh = Send(part);
                }
                mesh.name = name;
                owned.Add(mesh);
                Triangles += (int)mesh.GetIndexCount(0) / 3;
                return Node(mesh, parent, origin, material, casts);
            }
            var solid = Put("Hedge and root", bed.Solid, grownSolid, true);
            // The wall behind them already throws their shadow.
            var leaves = Put("Climbing leaves", bed.Cards, grownLeaves, false);
            var sprigs = Put("Sprigs", bed.Close, grownLeaves, false);
            var distant = Put("Distant hedges", bed.Distant, grownSolid, false);
            if (distant) distant.enabled = false;
            grown.Add((solid, leaves, sprigs, distant, sprigs ? sprigs.bounds : default));
            foreach (var part in new[] { bed.Solid, bed.Cards, bed.Close, bed.Distant }) part.LetGo();
        }

        public void PlaceCourt(Fittings.Bed bed, Transform parent, Vector3 origin)
        {
            var one = new Court();
            bool Stands(Fittings part) => part.Indices.Count > 0 || Models != null && Models.Holds(part);
            if (Stands(bed.Core)) Place("Maze court", bed.Core, parent, origin, true, one.Large);
            if (Stands(bed.Fine)) Place("Maze detail", bed.Fine, parent, origin, false, one.Small);
            courts.Add(one);
        }

        // Out of sight a court is not drawn. What stands higher than its walls
        // still throws its shadow over them.
        static void Hide(Court court, bool hidden, bool throws)
        {
            foreach (var part in court.Small) part.Walls(hidden, false);
            foreach (var part in court.Large) part.Walls(hidden, throws);
        }

        // The blocks in the order they were placed.
        public void Watch(MantleSight sight, WallSight walls)
        {
            this.sight = sight;
            this.walls = walls;
            seen = new MantleSight.Part[grown.Count];
            Array.Fill(seen, MantleSight.Part.Near);
            lookedFrom = Vector3.positiveInfinity;
        }

        // Before every picture. A block of courts that nobody can see from here
        // costs nothing, one far off little.
        public void ShowSprigs(Vector3 eye, Skyline land)
        {
            if (sight == null || grown.Count == 0) return;
            bool all = !((eye - lookedFrom).sqrMagnitude < Leap * Leap);
            lookedFrom = eye;
            var from = new System.Numerics.Vector3(eye.x, eye.y, eye.z);
            for (int i = all ? grown.Count : (grown.Count + Round - 1) / Round; i > 0; i--)
            {
                lookAt = (lookAt + 1) % grown.Count;
                seen[lookAt] = sight.At(lookAt, from, seen[lookAt], land);
                if (lookAt < courts.Count) Hide(courts[lookAt], !sight.Stands(lookAt, from), sight.Throws(lookAt));
            }
            for (int i = 0; i < grown.Count; i++)
            {
                var (solid, leaves, sprigs, distant, box) = grown[i];
                bool near = seen[i] == MantleSight.Part.Near;
                Show(solid, near);
                Show(leaves, near);
                Show(sprigs, near && box.SqrDistance(eye) < SprigReach * SprigReach);
                Show(distant, seen[i] == MantleSight.Part.Far);
            }
            void Show(MeshRenderer part, bool on) { if (part && part.enabled != on) part.enabled = on; }
        }

        // Before every picture, after the courts. Nothing that stands still is
        // drawn behind the walls of the maze, and its shadow only where it may
        // be seen. All of it is asked at once, so nothing comes late, and none
        // of it while the eye rests.
        public void ShowWalls(Vector3 eye, Vector3 toward, float reach)
        {
            if (walls == null) return;
            if (walls.Look(new System.Numerics.Vector3(eye.x, eye.y, eye.z), new System.Numerics.Vector3(toward.x, toward.y, toward.z), reach)) settling = Round;
            // The courts take a round to follow.
            else if (--settling < 0) return;
            for (int i = 0; i < sighted.Count; i++)
            {
                var one = sighted[i];
                one.Measure();
                bool hidden = walls.Hides(one.Low, one.High);
                one.Behind(hidden, !one.Casts || !hidden && !one.Walled || walls.Shades(one.Low, one.High));
            }
        }

        internal static Mesh Send(Mantle grown)
        {
            const MeshUpdateFlags trusted = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            int count = grown.Corners.Count;
            var mesh = new Mesh { indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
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
            return mesh;
        }

        void DropGrowth()
        {
            grown.Clear();
            courts.Clear();
            sight = null;
            walls = null;
            if (grownSolid) Object.Destroy(grownSolid);
            if (grownLeaves) Object.Destroy(grownLeaves);
        }
    }
}
