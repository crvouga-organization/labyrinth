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
            foreach (var (vine,runner,n,blades) in forest.WallVines())
            {
                string name = $"Wall vine {seed} cell {vine.Sample}";
                Require(seen.Add(vine.Sample),name+" repeated in another tile");
                if (runner == null) { ++missing; continue; }
                CheckMesh(runner);
                float height = runner.Vertices[runner.Vertices.Length-1].Y-runner.Vertices[0].Y;
                int stations = (int)Round(height/.145f);
                Require(stations > 0 && stations*.145f <= vine.Site.Height+.0001f,name+" height");
                if ((stations+1)*.145f > vine.Site.Height) ++full;
                Require(blades != null,name+" leafless stem");
                CheckMesh(blades);
                CheckSprays(forest,walls,runner,blades,n,name);
                leaves += blades.Vertices.Length/4;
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

        // Work backwards from the emitted corners. Test both triangles
        // against the installed masonry, including the ends of beams,
        // at rest and with the free edge bent into or away from the wall.
        static void CheckSprays(Workshop forest, Chunk wall, Chunk runner, Chunk leaves, V n, string name)
        {
            static bool Pierces(V a, V b, V x, V y, V z)
            {
                V axis = V.Cross(y-x,z-x);
                float start = V.Dot(a-x,axis), end = V.Dot(b-x,axis);
                if (start*end >= 0) return false;
                V p = a+(b-a)*(start/(start-end));
                return V.Dot(V.Cross(y-x,p-x),axis) >= 0 && V.Dot(V.Cross(z-y,p-y),axis) >= 0 &&
                       V.Dot(V.Cross(x-z,p-z),axis) >= 0;
            }
            static bool Cross(V a, V b, V c, V x, V y, V z) =>
                Pierces(a,b,x,y,z) || Pierces(b,c,x,y,z) || Pierces(c,a,x,y,z) ||
                Pierces(x,y,a,b,c) || Pierces(y,z,a,b,c) || Pierces(z,x,a,b,c);

            int slot = 2;
            var stem = runner.Vertices;
            var v = leaves.Vertices;
            for (int i = 0; i < v.Length; i += 4)
            {
                V a = At(v[i]), b = At(v[i+1]), c = At(v[i+2]), d = At(v[i+3]);
                V heel = (a+b)*.5f;
                while (slot < stem.Length &&
                       V.DistanceSquared((At(stem[slot])+At(stem[slot+1]))*.5f,heel) > 1e-7f) slot += 2;
                Require(slot < stem.Length,name+" detached spray");

                V shift = n*(.111f*leaves.LeafFlex[i+2]/255);
                V margin = V.Abs(shift);
                V lo = V.Min(V.Min(a,b),V.Min(c,d)-margin);
                V hi = V.Max(V.Max(a,b),V.Max(c,d)+margin);
                void Read(List<int> local)
                {
                    if (local == null) return;
                    foreach (int j in local)
                    {
                        V x = At(wall.Vertices[wall.Indices[j]]);
                        V y = At(wall.Vertices[wall.Indices[j+1]]);
                        V z = At(wall.Vertices[wall.Indices[j+2]]);
                        V left = V.Min(x,V.Min(y,z)), right = V.Max(x,V.Max(y,z));
                        if (right.X < lo.X || right.Y < lo.Y || right.Z < lo.Z ||
                            left.X > hi.X || left.Y > hi.Y || left.Z > hi.Z) continue;
                        bool Hit(V f) => Cross(a,b,c+f,x,y,z) || Cross(a,c+f,d+f,x,y,z);
                        if (Hit(V.Zero) || Hit(shift) || Hit(-shift))
                            throw new InvalidOperationException(name+" leaf through wall");
                    }
                }
                Require(hi.X-lo.X < 1.5f && hi.Z-lo.Z < 1.5f,name+" oversized spray");
                var one = forest.WallFacets(lo);
                var two = forest.WallFacets(hi);
                Read(one);
                if (two == one) continue;
                Read(two);
                var west = forest.WallFacets(new V(lo.X,0,hi.Z));
                var east = forest.WallFacets(new V(hi.X,0,lo.Z));
                if (west != one && west != two) Read(west);
                if (east != one && east != two) Read(east);
            }
        }
    }
}

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal List<int> WallFacets(V p) => wallSurface.At(p);

        internal IEnumerable<(PlantObservation Plant, Chunk Stem, V Outward, Chunk Sprays)> WallVines()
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
                    var stem = HasMesh ? new Chunk(0,vertices.Take(),indices.Take(),
                        castsShadow:false,plantDetail:true) : null;
                    foreach (var leaf in smallLeaves) leaf.Open(this);
                    smallLeaves.Clear();
                    yield return (vine,stem,At(WorkAxis(s.Direction),0),HasMesh ? TakeCards(false) : null);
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
            // Move a free tip towards a beam. First the gust is
            // constrained, then the actual growing direction.
            V face = root+n*.067f, lowEdge = face-Y*.25f, highEdge = face+Y*.25f;
            Panel(lowEdge-side,lowEdge+side,highEdge+side,highEdge-side,n,0x777777);
            var beam = new WallSurface(Take());
            foreach (float length in new[] { .035f, .055f, .15f })
            {
                V head = root+n*length, edge = Y*.067f;
                Require(beam.Fit(root,n,-Y,ref head,ref edge,out float response),"Lost a viable blade");
                bool turned = V.DistanceSquared(head,root+n*length) > 1e-8f;
                Require(turned == (length > .067f) && (response < .19f) == (length > .035f),
                        "Unresponsive blade at beam");
                Require(V.Dot(head-root,n)+.111f*response < .067f,"Gust crosses beam");
            }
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
                WallVine(root,n,.59f,.9f,1,0x727272,.8f,.2f,0);
                Require(smallLeaves.Count == (gap ? 1 : 4),gap ? "Crossed hole" : "Lost supported shoot");
                var stem = new Chunk(0,vertices.Take(),indices.Take());
                Require(gap || stem.Indices.Length >= 7*6,"Missing turns at a raised joint");
                smallLeaves.Clear();
            }

            // Same support and primary runner. Supply more moisture,
            // then change the rise from grade to the initial grip.
            Block(-.25f,4.1f,0,0);
            wallSurface = new WallSurface(Take());
            (int Count, Vertex[] Stem) Profile(float moisture, float rise)
            {
                WallVine(root,n,3.6f,.9f,.5f,0x727272,moisture,.2f,rise);
                int count = smallLeaves.Count;
                smallLeaves.Clear();
                indices.Take();
                return (count,vertices.Take());
            }
            var dry = Profile(.11f,0);
            var wet = Profile(.9f,0);
            var high = Profile(.9f,.2f);
            Require(wet.Count > dry.Count && high.Count != wet.Count,"Unresponsive side shoots");
            Require(wet.Stem.Length == dry.Stem.Length && high.Stem.Length == dry.Stem.Length,
                    "A side shoot changed the runner");
            for (int i = 0; i < dry.Stem.Length; ++i)
            {
                V Foot(Vertex v) => new V(v.X,v.Y,v.Z);
                Require(Foot(wet.Stem[i]) == Foot(dry.Stem[i]) && Foot(high.Stem[i]) == Foot(dry.Stem[i]),
                        "A side shoot moved the runner");
            }
        }
    }
}
