using System.Collections.Generic;
using Labyrinth.Contracts;
using Unity.Collections;
using Unity.Mathematics;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        // One static collider for a house, including the floor, bed and
        // lintel. Reuse the ground mesh cooker and its lifetime rules.
        void FittedHouse(Plot plot, Interior room)
        {
            var walls = plot.Walls;
            var blocks = new List<(Block Span, float Base)>(21);
            float foot = room.Sill - .36f;
            foreach (Block b in room.Solids(walls)) blocks.Add((b, foot));
            blocks.AddRange(room.Headers(walls.Top, treads: false));
            blocks.Add((room.Boards, foot));
            blocks.Add((room.Threshold, foot));
            if (room.Furnished) blocks.Add((room.Bedding, room.Floor));
            int flight = blocks.Count;
            if (room.Loft.Built) blocks.Add((room.Loft.Stair, foot));
            var vertices = new NativeArray<float3>(blocks.Count * 8, Allocator.Temp);
            var faces = new NativeArray<int3>(blocks.Count * 12, Allocator.Temp);
            try
            {
                for (int i = 0; i < blocks.Count; i++)
                {
                    var (b, low) = blocks[i];
                    int v = i * 8, f = i * 12;
                    for (int j = 0; j < 8; j++)
                    {
                        Point offset = new Point((j & 1) == 0 ? -b.Half.X : b.Half.X,
                                                 (j & 2) == 0 ? -b.Half.Z : b.Half.Z);
                        // Connect the fourteen nosings as one continuous
                        // pitch. A capsule meets no vertical riser faces.
                        float top = i == flight ? room.Floor +
                            ((offset.Dot(room.Loft.Inward) > 0) ? InnLoft.Rise : 0) : b.Top;
                        vertices[v + j] = At(b.Center - walls.Center + offset, j < 4 ? low : top);
                    }
                    faces[f] = new int3(v, v + 1, v + 2);
                    faces[f + 1] = new int3(v + 2, v + 1, v + 3);
                    faces[f + 2] = new int3(v + 4, v + 6, v + 5);
                    faces[f + 3] = new int3(v + 6, v + 7, v + 5);
                    for (int j = 0; j < 4; j++)
                    {
                        // Walk the bottom perimeter. The top goes in
                        // reverse so that every normal points outwards.
                        int a = v + (j < 2 ? j : 5 - j);
                        int k = (j + 1) % 4;
                        int b1 = v + (k < 2 ? k : 5 - k);
                        faces[f + 4 + j * 2] = new int3(a, a + 4, b1);
                        faces[f + 5 + j * 2] = new int3(b1, a + 4, b1 + 4);
                    }
                }
                var filter = Filter(Masonry);
                var material = SurfaceMaterial(GroundFriction);
                GroundMesh.Create(ref vertices, ref faces, ref filter, ref material, out var mesh);
                Static(mesh, At(walls.Center, 0), Support.Other);
            }
            finally
            {
                faces.Dispose();
                vertices.Dispose();
            }
        }
    }
}
