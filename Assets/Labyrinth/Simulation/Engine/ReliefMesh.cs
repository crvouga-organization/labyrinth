using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Unity.Collections;
using Unity.Mathematics;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        // A cave can touch several tiles. A loose rock stays intact and is
        // streamed by its root. Ordinary tiles use just the regular lattice.
        readonly Dictionary<int2, ReliefPatch> reliefPatches = new Dictionary<int2, ReliefPatch>();

        void InstallRelief()
        {
            var relief = IslandRelief.For(island);
            foreach (var log in relief.Timber) InstallTimber(log);
            foreach (var s in relief.Masonry)
            {
                if (s.Watch != null) { InstallWatch(s.Watch); continue; }
                bool bridge = s.Kind == Feature.Bridge;
                Slab(s.Center, new Point(s.Half.Z, s.Half.X), s.Top, s.Top - s.Bottom,
                    bridge ? Support.Bridge : Support.Other, bridge ? Deck : Masonry, s.Along.Yaw);
            }
            foreach (var rock in relief.Rocks) Patch(Tile(rock.Center)).Rocks.Add(rock);
            foreach (var cave in relief.Caves)
            {
                float span = (cave.Depth + cave.Apron) * .5f;
                Point center = cave.Rear - cave.Inward * span;
                Point extent = new Point(MathF.Abs(cave.Inward.X), MathF.Abs(cave.Inward.Z));
                Point half = extent * span + new Point(extent.Z, extent.X) * cave.Radius;
                int2 lo = Tile(center - half), hi = Tile(center + half);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                    Patch(new int2(x, z)).Cuts.Add(cave);
            }

            ReliefPatch Patch(int2 key)
            {
                if (!reliefPatches.TryGetValue(key, out var patch))
                    reliefPatches.Add(key, patch = new ReliefPatch());
                return patch;
            }
        }

        sealed class ReliefPatch
        {
            internal readonly List<Cavern> Cuts = new List<Cavern>();
            internal readonly List<RockProfile> Rocks = new List<RockProfile>();
        }

        // Reuse temporary buffers across visits. No survey or geometry
        // generation runs while walking within the resident window.
        readonly JointMesh joints = new JointMesh();

        sealed class JointMesh : ICaveMesh
        {
            readonly List<float3> points = new List<float3>();
            readonly List<int3> triangles = new List<int3>();
            Point origin;
            ReliefPatch patch;
            int next;

            internal void Refine(Point at, ReliefPatch shape, IIsland island,
                ref NativeArray<float3> vertices, ref NativeArray<int3> faces)
            {
                origin = at;
                patch = shape;
                points.Clear();
                triangles.Clear();
                for (int i = 0; i < vertices.Length; i++) points.Add(vertices[i]);
                if (patch.Cuts.Count == 0)
                {
                    for (int i = 0; i < faces.Length; i++) triangles.Add(faces[i]);
                }
                else
                {
                    // Match the northwest to southeast split in the fitted
                    // bank. The same cut returns its floor, arch and lining.
                    for (int z = 0; z < Cells; z++)
                    for (int x = 0; x < Cells; x++)
                    {
                        int a = x + z * Stride;
                        Split(a, a + Stride, a + 1, 0);
                        Split(a + 1, a + Stride, a + Stride + 1, 0);
                    }
                }
                foreach (var rock in patch.Rocks) Stone(rock, island);
                patch = null;
                faces.Dispose();
                vertices.Dispose();
                vertices = new NativeArray<float3>(points.Count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < vertices.Length; i++) vertices[i] = points[i];
                faces = new NativeArray<int3>(triangles.Count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < faces.Length; i++) faces[i] = triangles[i];
            }

            Point World(float3 p) => origin + new Point(p.x, p.z);

            void Split(int a, int b, int c, int start)
            {
                var u = points[a];
                var v = points[b];
                var w = points[c];
                Point pa = World(u), pb = World(v), pc = World(w);
                for (int i = start; i < patch.Cuts.Count; i++)
                {
                    var cut = patch.Cuts[i];
                    float distance = cut.Along(pa);
                    float pad = MathF.Max(pa.Distance(pb), pa.Distance(pc));
                    if (MathF.Abs(cut.Across(pa)) > cut.Radius + pad ||
                        distance < -cut.Apron - pad || distance > cut.Depth + pad) continue;
                    int previous = next;
                    next = i + 1;
                    cut.Cut(pa, u.y, pb, v.y, pc, w.y, this);
                    next = previous;
                    return;
                }
                triangles.Add(new int3(a, b, c));
            }

            public void Face(CaveFace kind, CavePoint a, CavePoint b, CavePoint c)
            {
                int i = points.Count;
                float3 p = At(a.At - origin, a.Y), q = At(b.At - origin, b.Y), r = At(c.At - origin, c.Y);
                if (math.lengthsq(math.cross(q - p, r - p)) < 1e-14f) return;
                points.Add(p); points.Add(q); points.Add(r);
                if (kind == CaveFace.Bank && next < patch.Cuts.Count)
                    Split(i, i + 1, i + 2, next);
                else triangles.Add(new int3(i, i + 1, i + 2));
            }

            void Stone(RockProfile rock, IIsland island)
            {
                int center = points.Count;
                if (rock.Joints is JointBlock joints)
                {
                    for (int i = 0; i < joints.Count; i++)
                    {
                        var v = joints[i];
                        points.Add(At(v.At - origin, v.Y));
                    }
                    for (int i = 0; i < joints.Triangles * 3; i += 3)
                        triangles.Add(new int3(center + joints.Index(i), center + joints.Index(i + 1),
                                               center + joints.Index(i + 2)));
                    return;
                }
                points.Add(At(rock.Center - origin, rock.Top));
                float foot = rock.Base;
                for (int corner = 0; corner < 8; corner++)
                    foot = MathF.Min(foot, island.Sample(rock.Edge(corner)).Y);
                for (int band = 0; band < 4; band++)
                {
                    float reach = band == 0 ? rock.Crown : band == 1 ? rock.Shoulder : 1;
                    int start = points.Count;
                    for (int i = 0; i < 8; i++)
                    {
                        Point edge = rock.Edge(i, reach);
                        points.Add(At(edge - origin, band == 3 ? foot - .35f : rock.Roof(edge)));
                        int a = start + i, b = start + ((i + 1) & 7);
                        if (band == 0) triangles.Add(new int3(center, a, b));
                        else
                        {
                            triangles.Add(new int3(a - 8, a, b));
                            triangles.Add(new int3(a - 8, b, b - 8));
                        }
                    }
                }
            }
        }
    }
}
