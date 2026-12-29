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
        static void CheckLaneDistance(IIsland island)
        {
            var road = island.Road;
            var bed = RoadBed.For(island);
            Require(road.Count > 9, "road fixture needs more than one group of bends");
            // Include group boundaries, the ends and points just inside
            // and outside both a close verge and a long terrain query.
            foreach (float limit in new[] { 3f, RoadBed.Shoulder, 29f, 141f })
            for (int i = 1; i < road.Count; i++)
            {
                Point leg = road[i]-road[i-1];
                if (leg.Squared == 0) continue;
                foreach (float offset in new[] { -limit-.01f, -limit, 0, limit-.01f, limit+.01f })
                {
                    Point p = road[i]+leg.Unit.Right*offset;
                    float best = limit*limit;
                    for (int j = 1; j < road.Count; j++)
                    {
                        var span = road[j]-road[j-1];
                        var rel = p-road[j-1];
                        var d = rel-span*Rules.Clamp(rel.Dot(span)/MathF.Max(.00001f,span.Squared),0,1);
                        best = MathF.Min(best,d.Squared);
                    }
                    Require(bed.Distance(p,limit) == MathF.Sqrt(best), "road grouping missed a nearer leg");
                    if (limit == RoadBed.Shoulder)
                        Require(bed.Lane(p, out _) == MathF.Sqrt(best), "road tile missed the nearest leg");
                }
            }
        }

        static void CheckWallPages(IIsland island)
        {
            CheckLaneDistance(island);
            var pages = new MeshPages<int>();
            const int count = 65537;
            for (int i = 0; i < count; i++) pages.Add(i);
            try
            {
                pages.Retain(0);
                throw new System.IO.InvalidDataException("Released a mesh while filling it.");
            }
            catch (InvalidOperationException) { }
            var original = pages.Take();
            pages.Retain(2049);
            Require(pages.Capacity >= 2049 && pages.Capacity < count && pages.Count == 0,
                "kept the subdivided terrain in the workshop");
            for (int i = 0; i < count; i++) pages.Add(count - i);
            var second = pages.Take();
            for (int i = 0; i < count; i++)
                Require(original[i] == i && second[i] == count - i, "an old mesh changed as pages grew back");
            pages.Retain(0);
            Require(pages.Capacity == 0, "a released workshop still owns its pages");
            pages.Add(17);
            Require(pages.Take().Single() == 17, "reuse after releasing every page");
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
                var steps = shop.WeldSteps().ToArray();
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
                var grid = new Workshop.GroundGrid(mesh, axis, axis, edges, null, null);
                foreach (var step in grid.RoadSteps(atlas, frame))
                    Require(step == null, "a road exposed a partial ground mesh");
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
        Chunk TakeGround()
        {
            var parts = GroundSteps(0).ToArray();
            if (parts.Length < 2 || parts.Last() == null || parts.Take(parts.Length - 1).Any(p => p != null))
                throw new InvalidOperationException("An unfinished ground mesh escaped a loading step");
            return parts.Last();
        }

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
