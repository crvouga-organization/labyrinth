using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // A gentler bank carries the beach farther out to sea. Hold the
        // landing and launch corridor fixed and inspect the strip of bed
        // that was below the waterline on the steep version.
        static void CheckStrand(IngredientLibrary library, Chunk[] steep)
        {
            var beach = new Yard(westGrade:.16f);
            var gentle = District.Build(beach,library).Take(6).ToArray();
            for (int i = 0; i < 3; i++)
                Require(Same(steep[i],gentle[i]),"western beach shifted a vessel or pier");
            CheckWater(beach,gentle[4]);
            static Vertex Sample(Chunk ground, int x) =>
                ground.Vertices.First(v => v.X == x && v.Z == -26);
            Vertex deep = Sample(steep[3],-30), sand = Sample(gentle[3],-30);
            // The shader lays sand by what the survey knows, which the world
            // checks hold to. Here no foot or plough may have marked it.
            Require(deep.Y < Harbor.Sea-.6f && sand.Y > Harbor.Sea+.3f &&
                    sand.R < .1f && sand.B == 0,"lost the exposed strand");
            Require(Sample(steep[3],30).Equals(Sample(gentle[3],30)),"distant bank moved");
            foreach (var v in gentle[5].Vertices)
            {
                var d = new Point(v.X,v.Z)-beach.Port.Landing;
                Require(d.Z > .38f || d.Z < -Harbor.PierLength || MathF.Abs(d.X) > Harbor.PierHalfWidth,
                        "debris on the pier");
            }
            var scrub = steep.Single(c => c.CastsShadow && c.LeafCorners.Length > 0 &&
                c.Vertices.Any(v => v.Z < -12 && MathF.Abs(v.X) < 30));
            int roots = 0;
            for (int i = 0; i < scrub.Vertices.Length; i += 4)
            {
                var p = (At(scrub.Vertices[i])+At(scrub.Vertices[i+1]))*.5f;
                var shore = new Point(p.X,p.Z);
                if (shore.Z >= -12 || MathF.Abs(shore.X) > 30) continue;
                Require(shore.Distance(beach.Port.Landing) > Harbor.PierHalfWidth &&
                        p.Y > Harbor.Sea+.79f,"scrub crossed the landing or swash line");
                if (roots++ < 10)
                    Require(MathF.Abs(p.Y+.022f-BedHeight(steep[3],p)) < .001f,"floating coastal shrub");
            }
            Require(roots > 10,"missing coastal scrub");
        }

        // Every edge in open water must still have its opposite even
        // where the vertex shader displaces the fine and coarse patches.
        static void CheckWater(IIsland chart, Chunk water)
        {
            var harbor = new Harbor(chart.Port.Landing);
            var edges = new HashSet<(int,int)>();
            var incident = new int[water.Vertices.Length];
            var leading = new int[water.Vertices.Length];
            var faces = water.Indices;
            for (int i = 0; i < faces.Length; i += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = faces[i+k], b = faces[i+(k+1)%3];
                incident[a]++;
                if (k == 0) leading[a]++;
                Require(edges.Remove((b,a)) || edges.Add((a,b)),"non-manifold water surface");
            }
            Point Position(int index)
            {
                var v = water.Vertices[index];
                return new Point(v.X,v.Z);
            }
            foreach (var edge in edges)
            {
                Point a = Position(edge.Item1), b = Position(edge.Item2);
                Point delta = a-chart.Port.Center;
                Require(MathF.Max(MathF.Abs(delta.X),MathF.Abs(delta.Z)) > 2000 ||
                        chart.Sample(a).Depth < .0011f || chart.Sample(b).Depth < .0011f,
                        "crack in the water sheet");
            }
            int fans = 0;
            for (int i = 0; i < incident.Length; i++)
            {
                // On an occupied chart the edge of a much finer bank can
                // meet a large transition fan. Only the open sea uses its
                // pivot first for every face of the eight by eight patch.
                if (incident[i] < 16 || chart is ILayeredIsland { Atlas: { } } &&
                    leading[i] != incident[i]) continue;
                Point p = Position(i);
                Require(chart.Sample(p).Depth >= 1.8f &&
                        (MathF.Abs(p.X-harbor.Landing.X) >= 24 || p.Z >= harbor.Landing.Z+8 ||
                         p.Z <= harbor.Ship.Z-Harbor.ShipHalfLength-18),"lost a launch or shoal sample");
                fans++;
            }
            Require(fans > 0,"open sea still pays for full shore tessellation");
        }

        static void CutoutMesh(Chunk chunk)
        {
            var corners = chunk.LeafCorners;
            var flex = chunk.LeafFlex;
            var indices = chunk.Indices;
            Require(chunk.Group == 0 && !chunk.Bark && corners.Length%4 == 0 &&
                    corners.Length == flex.Length && corners.Length == chunk.Vertices.Length &&
                    indices.Length == corners.Length/4*6,"incomplete foliage batch");
            for (int i = 0, j = 0; i < corners.Length; i += 4, j += 6)
            {
                Require(corners[i] >= 1 && corners[i] <= 13 && corners[i]%4 == 1 &&
                        (!chunk.CastsShadow || corners[i] == 1 || corners[i] == 13),"wrong foliage mask or tier");
                for (int k = 0; k < 4; k++)
                    Require(corners[i+k] == corners[i]+k && chunk.Vertices[i+k].Material == 4,
                            "leaf corner changed material or mask");
                Require(indices[j] == i && indices[j+1] == i+1 && indices[j+2] == i+2 &&
                        indices[j+3] == i && indices[j+4] == i+2 && indices[j+5] == i+3,
                        "cutout crossed a mask seam");
                Require(flex[i] == 0 && flex[i+1] == 0 && flex[i+2] > 0 && flex[i+2] == flex[i+3],
                        "gust detached a root or tore the upper edge");
            }
        }

        // Eight chipped edges meet at the crown of a worn sett. Compare
        // a live and empty port on the same ground. Loose gravel remains.
        static void CheckSetts(Chunk[] busy, Chunk[] empty)
        {
            int Setts(Chunk[] batches)
            {
                var slab = batches[5];
                int[] f = slab.Indices;
                int count = 0;
                for (int j = 0; j+23 < f.Length; j += 3)
                {
                    var stone = slab.Vertices[f[j]];
                    if (stone.Material != 0 || MathF.Abs(stone.X) > 1.3f || stone.Z > 17) continue;
                    int sides = 1;
                    while (sides < 8 && f[j+3*sides] == f[j]) sides++;
                    if (sides < 8) continue;
                    var crest = At(stone);
                    float level = crest.Y-BedHeight(batches[3],crest);
                    Require(level > .003f && level < .056f,"unseated or raised sett");
                    bool buried = false;
                    for (int i = 0; i < 8; i++)
                    {
                        var edge = At(slab.Vertices[f[j+3*i+1]]);
                        if (edge.Y < BedHeight(batches[3],edge)) { buried = true; break; }
                    }
                    Require(buried,"sett perimeter missed the lane");
                    j += 21;
                    count++;
                }
                return count;
            }
            Require(Setts(busy) > 0 && Setts(empty) == 0 && Same(busy[3],empty[3]),
                    "paving ignored occupancy or changed the terrain");
        }

        // Rain darkens the foot of the limewash and ages the roof tiles.
        // Compare the actual indexed corners so welding two equal colours
        // cannot hide a shift of a wall, door, window or roof.
        static void HouseWeather(Chunk wet, Chunk dry)
        {
            Require(wet.Group == dry.Group && wet.CastsShadow == dry.CastsShadow &&
                    wet.Indices.Length == dry.Indices.Length,"rain changed the settlement");
            int baseCoat = 0, roof = 0;
            for (int i = 0; i < wet.Indices.Length; i++)
            {
                int wi = wet.Indices[i], di = dry.Indices[i];
                ref readonly var a = ref wet.Vertices[wi];
                ref readonly var b = ref dry.Vertices[di];
                Require(At(a) == At(b) && Normal(a) == Normal(b) && a.Material == b.Material &&
                        (wet.LeafFlex.Length == 0 ? 0 : wet.LeafFlex[wi]) ==
                        (dry.LeafFlex.Length == 0 ? 0 : dry.LeafFlex[di]),"rain displaced a house fitting");
                if (a.R == b.R && a.G == b.G && a.B == b.B) continue;
                if (a.Material == 0 && a.Y < 1 && MathF.Abs(a.NY) < .16f && a.R+a.G+a.B < b.R+b.G+b.B)
                    baseCoat++;
                if (a.Y > 3 && a.NY > .2f) roof++;
            }
            Require(baseCoat > 0 && roof > 0,"rain lost its effect on limewash or roof tiles");
        }

        // Change the rainfall alone, leaving the terrain and measured stems
        // in place. Dry ground still supports seed heads, but no soft ferns.
        static void SeasonalCover(Yard yard, Chunk[] wet, Chunk[] dry)
        {
            static int Count(Chunk[] chunks, int mask) => chunks.Where(c => !c.CastsShadow)
                .Sum(c => c.LeafCorners.Count(m => m == mask));
            int Eaves(Chunk[] chunks)
            {
                int rooted = 0;
                foreach (var c in chunks.Where(c => !c.CastsShadow && c.LeafCorners.Length > 0))
                for (int i = 0; i < c.Vertices.Length; i += 4)
                {
                    var root = (At(c.Vertices[i])+At(c.Vertices[i+1]))*.5f;
                    var at = new Point(root.X,root.Z);
                    foreach (var plot in yard.Plots)
                        if (plot.Walls.Contains(at,1.31f) && !plot.Walls.Contains(at,.73f))
                            rooted++;
                }
                return rooted;
            }
            Require(Eaves(wet) > Eaves(dry),"wet eaves lost their sheltered herbs");
            Require(Count(wet,13) > 0 && Count(dry,13) == 0 && Count(wet,9) > 0 &&
                    Count(wet,5) > 0 && Count(dry,5) > 0,"seasonal understorey lost its cause");
            Require(wet[3].Vertices.All(v => v.Material == 7) && Same(wet[3],dry[3]),"rain moved a bearing");
            int supports = 0;
            foreach (Chunk tile in wet.Where(c => !c.CastsShadow && c.LeafCorners.Length > 0))
            {
                // First patch in each tile, including the sparse outer tiles.
                var p = (At(tile.Vertices[0])+At(tile.Vertices[1]))*.5f;
                Require(MathF.Abs(p.Y+.022f-BedHeight(wet[3],p)) < .001f,"floating field plant");
                supports++;
                for (int i = 0; i < tile.Vertices.Length; i += 4)
                {
                    if (tile.LeafCorners[i] != 5) continue;
                    V Root(int j) => (At(tile.Vertices[j])+At(tile.Vertices[j+1]))*.5f;
                    V Edge(int j) => V.Normalize(At(tile.Vertices[j+1])-At(tile.Vertices[j]));
                    int next = i+4;
                    Require(next < tile.Vertices.Length && tile.LeafCorners[next] == 5 &&
                            V.Distance(Root(i),Root(next)) < .001f &&
                            MathF.Abs(V.Dot(Edge(i),Edge(next))) < .89f,
                            "a grass stool collapsed to a single plane");
                    i = next;
                    if (i+4 < tile.Vertices.Length && V.Distance(Root(i),Root(i+4)) < .001f) i += 4;
                }
                for (int i = 0; i < tile.Vertices.Length; i++)
                {
                    var v = tile.Vertices[i];
                    if (i%4 == 0)
                    {
                        var center = (At(v)+At(tile.Vertices[i+1]))*.5f;
                        var sample = yard.Sample(new Point(center.X,center.Z));
                        Require(MathF.Abs(center.Y+.022f-sample.Y) < .321f,"cover grew across an eroded ledge");
                    }
                    var at = new Point(v.X,v.Z);
                    float wind = tile.LeafFlex[i]*.111f/255;
                    foreach (var plot in yard.Plots)
                        Require(!plot.Walls.Contains(at,wind) && at.Distance(plot.Door) >= .92f+wind,
                                "vegetation crossed a wall or doorstep");
                    var d = at-yard.Works.Entrance.Center;
                    Require(MathF.Abs(d.Z) > 1.15f+wind || MathF.Abs(d.X) > yard.Works.Entrance.HalfWidth+wind,
                            "plant crossed a gate at full sway");
                    for (int k = 1; k < yard.Road.Count; k++)
                    {
                        Point a = yard.Road[k-1], lane = yard.Road[k]-a;
                        float along = Rules.Clamp((at-a).Dot(lane.Unit),0,lane.Length);
                        Require(at.Distance(a+lane.Unit*along) > 1.53f+wind,"grass reached into the worn lane");
                    }
                }
            }
            Require(supports > 1,"field cover cannot cull by tile");
        }
    }
}
