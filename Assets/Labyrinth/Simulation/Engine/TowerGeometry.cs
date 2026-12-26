using Labyrinth.Contracts;
using Unity.Collections;
using Unity.Mathematics;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        void TowerGeometry(QuayFitting tower)
        {
            // A continuous walking surface connects the iron nosings.
            // Split it at the walking line so the tight inside edge does
            // not make the outer half of a tread too steep for a capsule.
            Static(Cylinder(LightStation.Rim, .28f, Masonry),
                   At(tower.Center, tower.Datum + LightStation.Floor - .14f), Support.Ground);
            const int bands = 2, flight = LightStation.Steps + LightStation.Landing;
            var vertices = new NativeArray<float3>((flight + 1) * (bands + 1) * 2, Allocator.Temp);
            var faces = new NativeArray<int3>((flight * (bands + 1) + bands) * 4, Allocator.Temp);
            try
            {
                int n = 0;
                const int stride = (bands + 1) * 2;
                for (int i = 0; i <= flight; ++i)
                {
                    var ray = LightStation.Radial(i);
                    float h = LightStation.Nosing(i - 1);
                    for (int j = 0; j <= bands; ++j)
                    {
                        int k = i * stride + j * 2;
                        var point = ray * (j == 0 ? LightStation.Core : j == bands ? LightStation.Rim : LightStation.Pace);
                        vertices[k] = At(point, h);
                        vertices[k+1] = At(point, h - LightStation.Slab);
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
                Static(mesh, At(tower.Center, tower.Datum), Support.Ground);
            }
            finally
            {
                faces.Dispose();
                vertices.Dispose();
            }
        }
    }
}
