using Labyrinth.Contracts;
using Unity.Collections;
using Unity.Mathematics;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        void TowerGeometry(QuayFitting tower)
        {
            InstallStair(tower.Center, tower.Datum, LightStation.Stair);
        }

        void InstallWatch(GateWatch watch)
        {
            foreach (var wall in watch.Walls)
                Slab(wall.Center, new Point(wall.Half.Z, wall.Half.X), wall.Top, wall.Top - wall.Bottom,
                    Support.Other, Masonry, wall.Along.Yaw);
            float h = watch.Top - watch.Base;
            Static(Cylinder(WindingStair.Core, h, Masonry), At(watch.Center, watch.Base + h * .5f), Support.Other);
            for (int i = 0; i < 5; i++)
                Static(Cylinder(GateWatch.Post, GateWatch.Guard, Masonry),
                    At(watch.Rail(i), watch.Top - GateWatch.Guard * .5f), Support.Other);
            var floor = watch.Plinth;
            Slab(floor.Center, floor.Half, floor.Top, floor.Top - floor.Bottom, Support.Ground, Masonry);
            InstallStair(watch.Center, 0, watch.Stair, false);
        }

        void InstallStair(Point center, float datum, WindingStair stair, bool roundBase = true)
        {
            // A continuous walking surface connects the nosings.
            // Split it at the walking line so the tight inside edge does
            // not make the outer half of a tread too steep for a capsule.
            if (roundBase)
                Static(Cylinder(WindingStair.Rim, .28f, Masonry),
                       At(center, datum + stair.Floor - .14f), Support.Ground);
            const int bands = 2;
            int flight = stair.End;
            var vertices = new NativeArray<float3>((flight + 1) * (bands + 1) * 2, Allocator.Temp);
            var faces = new NativeArray<int3>((flight * (bands + 1) + bands) * 4, Allocator.Temp);
            try
            {
                int n = 0;
                const int stride = (bands + 1) * 2;
                for (int i = 0; i <= flight; ++i)
                {
                    var ray = stair.Radial(i);
                    float h = stair.Nosing(i - 1);
                    for (int j = 0; j <= bands; ++j)
                    {
                        int k = i * stride + j * 2;
                        var point = ray * (j == 0 ? WindingStair.Core : j == bands ? WindingStair.Rim : WindingStair.Pace);
                        vertices[k] = At(point, h);
                        vertices[k+1] = At(point, h - stair.Slab);
                        if (i < flight)
                        {
                            if (j < bands)
                            {
                                Quad(k, k + stride, k + stride + 2, k + 2);
                                Quad(k + 1, k + 3, k + stride + 3, k + stride + 1);
                            }
                            if (j == 0) Quad(k, k + 1, k + stride + 1, k + stride);
                            if (j == bands) Quad(k, k + stride, k + stride + 1, k + 1);
                        }
                        if (j >= bands) continue;
                        if (i == 0) Quad(k, k + 2, k + 3, k + 1);
                        if (i == flight) Quad(k, k + 1, k + 3, k + 2);
                    }
                }
                void Quad(int a, int b, int c, int d)
                {
                    faces[n++] = new int3(a,b,c);
                    faces[n++] = new int3(c,d,a);
                }
                var filter = Filter(Masonry);
                var material = SurfaceMaterial(GroundFriction);
                GroundMesh.Create(ref vertices, ref faces, ref filter, ref material, out var mesh);
                Static(mesh, At(center, datum), Support.Ground);
            }
            finally
            {
                faces.Dispose();
                vertices.Dispose();
            }
        }
    }
}
