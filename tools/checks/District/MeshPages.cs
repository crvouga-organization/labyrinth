using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static void CheckWallPages(IIsland island)
        {
            var shop = new Workshop(island);
            // Pairs of samples on a seam can agree in position and differ
            // in water height. Only the unused seabed should disappear.
            var a = new Vertex(V.Zero, V.UnitY, 0x315243, 7);
            var b = new Vertex(V.UnitZ, V.UnitY, 0x315243, 7);
            var c = new Vertex(V.UnitX, V.UnitY, 0x315243, 7);
            var packed = shop.Seam(new[] { a, b, b, c, a }, new[] { 4,2,3, 0,2,3 });
            Require(Same(packed, new Chunk(0, new[] { a,b,c,a }, new[] { 3,1,2, 0,1,2 })) &&
                    packed.Waterline.SequenceEqual(new byte[] { 128,160,176,192 }),
                "ground compaction moved a seam, a bank sounding or a triangle");
            var plain = new Vertex(V.Zero, V.UnitY, 0x315243, 0);
            var corners = new[]
            {
                plain, new Vertex(V.UnitZ, V.UnitY, 0x315243, 0), new Vertex(V.UnitX, V.UnitY, 0x315243, 0),
                new Vertex(plain, V.UnitX), new Vertex(V.Zero, V.UnitY, 0x315243, 1),
                new Vertex(V.Zero, V.UnitY, 0x315244, 0), plain,
                new Vertex(new V(BitConverter.Int32BitsToSingle(int.MinValue), 0, 0), V.UnitY, 0x315243, 0)
            };
            var weights = new byte[] { 0, 1, 2, 0, 0, 0, 3, 0 };
            var faces = new[] { 0,1,2, 3,1,2, 4,1,2, 5,1,2, 6,1,2, 7,1,2 };
            // First visit, across index and browser frame boundaries, then
            // one panel again with the larger scratch pages still in use.
            foreach (int repeats in new[] { 1, 2000, 1 })
            {
                var indices = Enumerable.Repeat(faces, repeats).SelectMany(f => f).ToArray();
                var expected = new Chunk(0, corners, indices, weights);
                shop.IndependentCorners(expected);
                var steps = shop.WeldWalls().ToArray();
                Require(steps.Length > 1 && steps.Take(steps.Length - 1).All(c => c == null) &&
                        Same(expected, steps.Last()), "interrupted masonry changed a corner, seam or wind weight");
                shop.IndependentCorners(expected);
                Require(Same(expected, shop.Take()), "continuous masonry changed the first owner");
            }
        }

        static void CheckRoadCorners(IslandAtlas source)
        {
            var frame = new Geography(default, new Point(0, 1));
            var road = new SiteRecord { Kind = Feature.Road, Direction = frame.North, Radius = 1, Height = 1, Parent = 1 };
            var old = new LayerMap<AncientCell>(source.Ancients.Cells.ToArray(), new[] { road });
            var soil = source.Ruins.Cells.ToArray();
            Chunk Ground(params SiteRecord[] sites)
            {
                var atlas = new IslandAtlas(source.Land, source.Plants, source.Animals, old,
                    new LayerMap<RuinCell>(soil, sites), source.Regrowth, source.Wildlife, source.Town);
                var points = new[] { V.Zero, V.UnitZ, V.UnitX, new V(3, 0, 3) };
                var mesh = new Chunk(0, points.Select(p => new Vertex(p, V.UnitY, 0x325142, 7)).ToArray(),
                    new[] { 0,1,2, 2,1,3 });
                var axis = new float[] { -5,-4,4,5 };
                var edges = new int[16];
                edges[6] = 6;
                new Workshop.GroundGrid(mesh, axis, axis, edges, null, null).RoadBed(atlas, frame);
                return mesh;
            }
            var faint = road;
            faint.Height = .25f;
            var away = road;
            away.At = new Point(32, 32);
            var lots = Enumerable.Repeat(away, 256).ToArray();
            lots[0] = faint;
            lots[255] = road;
            var full = Ground(road);
            var weak = Ground(faint);
            Require(Same(full, Ground(lots)) && Same(full, Ground(road, faint)) && !Same(full, weak) &&
                    full.Vertices[3].Equals(weak.Vertices[3]) && full.Vertices[3].R == 50 / 255f, "a shared corner lost the stronger road after 255 sites");
        }
    }
}

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal Chunk Seam(Vertex[] points, int[] triangles)
        {
            stages = new MeshPages<float>();
            foreach (var point in points)
            {
                stages.Add(vertices.Count * .25f);
                vertices.Add(point);
            }
            foreach (int i in triangles) indices.Add(i);
            var ground = TakeGround();
            stages = null;
            return ground;
        }

        internal void IndependentCorners(Chunk source)
        {
            foreach (int i in source.Indices)
            {
                indices.Add(vertices.Count);
                vertices.Add(source.Vertices[i]);
                flex.Add(source.LeafFlex[i]);
            }
        }
    }
}
