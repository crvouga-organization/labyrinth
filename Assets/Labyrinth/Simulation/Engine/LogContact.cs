using Labyrinth.Contracts;
using Unity.Collections;
using Unity.Mathematics;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        // One closed mesh per lodged tree. Both the banks and the wet bed
        // still belong to the unmodified ground tiles below it.
        void InstallTimber(LogCrossing log)
        {
            const int sides = LogCrossing.Sides, last = LogCrossing.Runs * sides;
            var vertices = new NativeArray<float3>(last + sides, Allocator.Temp);
            var faces = new NativeArray<int3>((last + sides - 2) * 2, Allocator.Temp);
            try
            {
                int face = 0;
                for (int i = 0; i <= LogCrossing.Runs; ++i)
                for (int j = 0; j < sides; ++j)
                {
                    int a = i * sides + j, b = i * sides + (j + 1) % sides;
                    var p = log.Corner(i, j, out float y);
                    vertices[a] = At(p - log.Center, y - log.Crown);
                    if (i == LogCrossing.Runs) continue;
                    faces[face++] = new int3(a, a + sides, b);
                    faces[face++] = new int3(b, a + sides, b + sides);
                }
                for (int j = 1; j < sides - 1; ++j)
                {
                    faces[face++] = new int3(0, j, j + 1);
                    faces[face++] = new int3(last, last + j + 1, last + j);
                }
                var filter = Filter(Deck);
                var surface = SurfaceMaterial(.75f);
                GroundMesh.Create(ref vertices, ref faces, ref filter, ref surface, out var mesh);
                Static(mesh, At(log.Center, log.Crown), Support.Bridge);
            }
            finally
            {
                vertices.Dispose();
                faces.Dispose();
            }
        }
    }
}
