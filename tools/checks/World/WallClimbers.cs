using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static void CheckWallVines(Workshop forest, ulong seed)
        {
            forest.CheckJoint();
            forest.Masonry();
            if (!forest.HasMesh) return;
            var walls = forest.Take();
            forest.PlantWalls(walls);
            var seen = new HashSet<int>();
            int shoots = 0, spans = 0, leaves = 0, full = 0, missing = 0;
            foreach (var (vine,runner,n,buds) in forest.WallVines())
            {
                string name = $"Wall vine {seed} cell {vine.Sample}";
                Require(seen.Add(vine.Sample),name+" repeated in another tile");
                if (runner == null) { ++missing; continue; }
                CheckMesh(runner);
                Require(buds > 0 && buds*.145f <= vine.Site.Height+.0001f,name+" height");
                if ((buds+1)*.145f > vine.Site.Height) ++full;
                leaves += buds;
                ++shoots;
                spans += runner.Indices.Length/6;
                for (int j = 0; j < runner.Vertices.Length-2; j+=2)
                {
                    V a = At(runner.Vertices[j]), b = At(runner.Vertices[j+1]);
                    V d = At(runner.Vertices[j+2]), c = At(runner.Vertices[j+3]);
                    V from = (a+b)*.5f, tip = (c+d)*.5f;
                    Require(tip.Y > from.Y,name+" downward section");
                    var local = forest.WallFacets(from-n*.021f);
                    bool held = false;
                    foreach (int i in local)
                    {
                        V u = At(walls.Vertices[walls.Indices[i]]);
                        V v = At(walls.Vertices[walls.Indices[i+1]]);
                        V w = At(walls.Vertices[walls.Indices[i+2]]);
                        if (Min(u.Y,Min(v.Y,w.Y)) > tip.Y || Max(u.Y,Max(v.Y,w.Y)) < from.Y) continue;
                        V plane = V.Cross(v-u,w-u);
                        if (plane.LengthSquared() < 1e-13f) continue;
                        plane = V.Normalize(plane);
                        bool Inside(V p, float limit) =>
                            V.Dot(V.Cross(v-u,p-u),plane) >= limit &&
                            V.Dot(V.Cross(w-v,p-v),plane) >= limit &&
                            V.Dot(V.Cross(u-w,p-w),plane) >= limit;
                        bool Cuts(V start, V end)
                        {
                            float lo = V.Dot(start-u,plane), hi = V.Dot(end-u,plane);
                            return lo*hi < -1e-10f && Inside(start+(end-start)*(lo/(lo-hi)),0);
                        }
                        Require(!Cuts(from,tip) && !Cuts(a,d) && !Cuts(b,c),name+" crosses stone");
                        V grip = (from+tip)*.5f-n*.021f;
                        if (Abs(V.Dot(grip-u,plane)) < .0004f && Inside(grip,-.0005f)) held = true;
                    }
                    Require(held,name+" unsupported between joints");
                }
            }
            Console.WriteLine($"Wall vines {seed} rooted {seen.Count}, climbing {shoots}, " +
                $"shorter than one leaf {missing}, at potential {full}, {leaves} leaves on {spans} sections");
        }
    }
}

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal List<int> WallFacets(V p) => wallSurface.At(p);

        internal IEnumerable<(PlantObservation Plant, Chunk Stem, V Outward, int Buds)> WallVines()
        {
            for (int i = 0; i < SurveyGrid.Chunks*SurveyGrid.Chunks; ++i)
            {
                patch.Clear();
                stand.Read(i,patch,p => p.Site.Kind == Feature.Vine && p.Support == Rooting.Masonry ?
                    Attach(p) : null);
                foreach (var vine in patch)
                {
                    if (vine.Site.Kind != Feature.Vine || vine.Support != Rooting.Masonry) continue;
                    var s = vine.Site;
                    Require(SurveyGrid.Owner(s.At) == i,"Wall vine moved to a different owner");
                    Clinging(vine);
                    int count = smallLeaves.Count;
                    smallLeaves.Clear();
                    var stem = HasMesh ? new Chunk(0,vertices.Take(),indices.Take(),
                        castsShadow:false,plantDetail:true) : null;
                    yield return (vine,stem,At(WorkAxis(s.Direction),0),count);
                }
            }
        }

        // The first leaf crosses a sample boundary. A raised middle
        // course supports the second leaf even though the chord to
        // the next flat face would cut through its lip. Remove just
        // that course, leaving the upper block in exactly the same place.
        internal void CheckJoint()
        {
            V n = At(island.Frame.North,0), side = V.Cross(Y,n);
            V root = At(World(new Point(-2.02f,420)),0);
            void Block(float low, float high, float start, float end)
            {
                V a = root+n*start+Y*low, b = root+n*end+Y*high;
                Panel(a-side,a+side,b+side,b-side,n,0x777777);
            }
            foreach (bool gap in new[] { false, true })
            {
                Block(-.02f,.18f,0,0);
                if (!gap)
                {
                    Block(.18f,.21f,0,.047f);
                    Block(.21f,.25f,.047f,0);
                }
                Block(.25f,.64f,0,0);
                wallSurface = new WallSurface(Take());
                WallVine(root,n,.59f,.9f,1,0x727272);
                Require(smallLeaves.Count == (gap ? 1 : 4),gap ? "Crossed hole" : "Lost supported shoot");
                var stem = new Chunk(0,vertices.Take(),indices.Take());
                Require(gap || stem.Indices.Length >= 7*6,"Missing turns at a raised joint");
                smallLeaves.Clear();
            }
        }
    }
}
