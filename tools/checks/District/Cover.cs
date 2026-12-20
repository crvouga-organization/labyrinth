using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Every edge in open water must still have its opposite even
        // where the vertex shader displaces the fine and coarse patches.
        static void CheckWater(IIsland chart, Chunk water)
        {
            var harbor = new Harbor(chart.Port.Landing);
            var edges = new HashSet<(int,int)>();
            var incident = new int[water.Vertices.Length];
            var faces = water.Indices;
            for (int i = 0; i < faces.Length; i += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = faces[i+k], b = faces[i+(k+1)%3];
                incident[a]++;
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
                if (incident[i] < 16) continue;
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
                        (!chunk.CastsShadow || corners[i] == 1),"wrong foliage mask or tier");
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

        // Change the rainfall alone, leaving the terrain and measured stems
        // in place. Dry ground still supports seed heads, but no soft ferns.
        static void SeasonalCover(Yard yard, Chunk[] wet, Chunk[] dry)
        {
            static int Count(Chunk[] chunks, int mask) => chunks.Where(c => !c.CastsShadow)
                .Sum(c => c.LeafCorners.Count(m => m == mask));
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
