using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Project onto the final render meshes independently of the terrain
        // fitter. A valid height in the chart alone cannot support a foot.
        sealed class CoastProbe
        {
            readonly Chunk mesh;
            readonly Dictionary<(int,int),List<int>> bins = new Dictionary<(int,int),List<int>>();
            static int Bin(float x) => (int)Floor(x*.25f);
            ref readonly Vertex Corner(int i) => ref mesh.Vertices[mesh.Indices[i]];

            internal CoastProbe(Chunk mesh, Point middle)
            {
                // Omit the horizon ring beyond the rotated survey.
                float radius = SurveyGrid.Span*Sqrt(2)+SurveyGrid.Step;
                int x0 = Bin(middle.X-radius), z0 = Bin(middle.Z-radius);
                int x1 = Bin(middle.X+radius), z1 = Bin(middle.Z+radius);
                this.mesh = mesh;
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    ref readonly var a = ref Corner(i);
                    ref readonly var b = ref Corner(i+1);
                    ref readonly var c = ref Corner(i+2);
                    int east = Math.Min(x1,Bin(Max(a.X,Max(b.X,c.X))));
                    int north = Math.Min(z1,Bin(Max(a.Z,Max(b.Z,c.Z))));
                    for (int x = Math.Max(x0,Bin(Min(a.X,Min(b.X,c.X)))); x <= east; x++)
                    for (int z = Math.Max(z0,Bin(Min(a.Z,Min(b.Z,c.Z)))); z <= north; z++)
                    {
                        if (!bins.TryGetValue((x,z),out var faces)) bins.Add((x,z),faces = new List<int>());
                        faces.Add(i);
                    }
                }
            }

            internal float Height(Point p)
            {
                if (bins.TryGetValue((Bin(p.X),Bin(p.Z)),out var faces))
                    foreach (int i in faces)
                    {
                        ref readonly var a = ref Corner(i);
                        ref readonly var b = ref Corner(i+1);
                        ref readonly var c = ref Corner(i+2);
                        double ux = b.X-a.X, uz = b.Z-a.Z, vx = c.X-a.X, vz = c.Z-a.Z;
                        double x = p.X-a.X, z = p.Z-a.Z, area = uz*vx-ux*vz;
                        if (area <= 0) continue;
                        double u = (z*vx-x*vz)/area, v = (uz*x-ux*z)/area;
                        if (u >= -1e-6 && v >= -1e-6 && u+v <= 1.000001)
                            return (float)(a.Y+u*(b.Y-a.Y)+v*(c.Y-a.Y));
                    }
                throw new InvalidOperationException($"no supporting face at {p}");
            }
        }

        static void Soundings(SurveyedIsland island, WildlifeRoutes routes, Chunk ground, Chunk water)
        {
            Point middle = island.Frame.ToWorld(default);
            var bed = new CoastProbe(ground,middle);
            var stage = new CoastProbe(water,middle);
            var land = island.Atlas.Land;
            int wet = 0, contacts = 0;
            float greatest = 0, gap = 0;
            void River(Point p)
            {
                Surface s = island.Sample(p);
                if (s.Depth < .03f) return;
                float y = bed.Height(p), top = stage.Height(p);
                float error = Max(Abs(s.Y-y),Abs(s.Water-top));
                if (!(top > y && error < .05f))
                    throw new InvalidOperationException(
                        $"seed {island.Seed} wet reach {p}, depth {top-y:F4}/{s.Depth:F4}, bed {y:F4}/{s.Y:F4}");
                greatest = Max(greatest,error);
                wet++;
            }
            for (int i = 0; i < land.Cells.Count; i++)
            {
                var here = land[i];
                if (here.Depth <= 0 || (here.Form & Landform.Sea) != 0) continue;
                Point a = island.Frame.ToWorld(SurveyGrid.At(i));
                River(a);
                if ((here.Form & Landform.Channel) == 0 || here.Downstream < 0 ||
                    land[here.Downstream].Depth <= 0) continue;
                Point b = island.Frame.ToWorld(SurveyGrid.At(here.Downstream));
                for (int j = 1; j <= 16; j++) River(a+(b-a)*(j/16f));
            }

            void Touch(TrailPoint step)
            {
                if (step.Support is not (WildSupport.Water or WildSupport.Ground)) return;
                float floor = bed.Height(step.At);
                float error = step.Support == WildSupport.Ground ? Abs(step.Y-floor) :
                    Max(0,Max(floor-step.Y,step.Y-stage.Height(step.At)));
                if (!(error < .05f))
                    throw new InvalidOperationException(
                        $"seed {island.Seed} wildlife {step.Support} at {step.At} misses by {error:F4} m");
                gap = Max(gap,error);
                contacts++;
            }
            void Walk(WildTrail path)
            {
                for (int k = 0; k < path.Count; k++)
                {
                    Touch(path[k]);
                    if (k == 0) continue;
                    for (int j = 1; j < 4; j++)
                    {
                        path.At(path[k-1].Along+(path[k].Along-path[k-1].Along)*(j*.25f),
                                out var step,out _,out _);
                        Touch(step);
                    }
                }
                if (path.Inbound != path) Walk(path.Inbound);
            }
            foreach (var range in routes.Ranges)
                if (range.HomeStatus == TrailEnd.Resource)
                {
                    Walk(range.Food);
                    Walk(range.Water);
                }
            Console.WriteLine($"Soundings {island.Seed}, {wet} wet sections within {greatest*1000:F2} mm, " +
                              $"{contacts} wildlife contacts within {gap*1000:F2} mm.");
        }
    }
}
