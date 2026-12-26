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
        internal static void Houses(IngredientLibrary stock)
        {
            var site = new Yard();
            var art = new Workshop(site,new DistrictParts(stock));
            var bank = art.Landscape().First();
            HouseBank(art,bank,stock);
            V shoe = new V(67.31f,2.84f,40.72f);
            art.Shoe(shoe,0xb38a64);
            var support = art.Take();
            CheckMesh(support);
            float bottom = support.Vertices.Min(v => v.Y);
            float bearing = float.MaxValue;
            foreach (int s in new[] { -1,1 })
            foreach (int r in new[] { -1,1 })
            {
                V corner = shoe+new V(.138f*s,0,.138f*r);
                bearing = MathF.Min(bearing,BedHeight(bank,corner));
            }
            Require(MathF.Abs(bearing-bottom-.12f) < .001f &&
                    MathF.Abs(support.Vertices.Max(v => v.Y)-shoe.Y-.3795f) < .0001f,
                    "the timber shoe missed the sloping bank or the post");
            V heel = new V(67.31f,6,40.72f);
            V mouth = default;
            Chunk Rain(V at, V run)
            {
                var lip = art.Gutter(at,at+V.UnitZ*.423f,V.UnitZ,run,2.7f);
                Require(lip.HasValue,"rain left the surveyed outlet");
                mouth = lip.Value;
                return art.Take();
            }
            var drain = Rain(heel,V.UnitX);
            var raised = Rain(heel+V.UnitY*.53f,-V.UnitX);
            CheckMesh(drain);
            Require(Same(drain,Rain(heel,-V.UnitX)) &&
                    drain.Vertices.Length == raised.Vertices.Length &&
                    drain.Indices.AsSpan().SequenceEqual(raised.Indices),
                    "the gutter fell away from the lower end");
            var outlet = drain.Vertices.OrderBy(v => v.Y).First();
            V toe = heel-V.UnitX*(2.7f-.213f)+V.UnitZ*.138f;
            float clearance = outlet.Y-BedHeight(bank,toe);
            Require(MathF.Abs(outlet.X-toe.X) < .07f && clearance > .075f && clearance < .164f &&
                    MathF.Abs(outlet.Y-raised.Vertices.Min(v => v.Y)) < .0001f &&
                    MathF.Abs(raised.Vertices.Max(v => v.Y)-drain.Vertices.Max(v => v.Y)-.53f) < .0001f,
                    "raising the gutter pulled the shoe away from the ground");
            // The upper cover can grow without moving the outlet or
            // stretching its stone shoe clear of the sloping triangle.
            Chunk Discharge(float area)
            {
                art.RainShoe(mouth,V.UnitZ,area);
                var apron = art.Take();
                CheckMesh(apron);
                float lowest = 0, highest = 0;
                foreach (V corner in apron.Vertices.Select(v => At(v)).Distinct())
                {
                    float height = corner.Y-BedHeight(bank,corner);
                    lowest = MathF.Min(lowest,height);
                    highest = MathF.Max(highest,height);
                }
                Require(apron.Indices.Length <= 50*3 && lowest > -.018f && lowest < -.014f &&
                        highest > .027f && highest < .031f,"unseated or projecting splash apron");
                return apron;
            }
            var small = Discharge(9);
            var broad = Discharge(49);
            float Width(Chunk c) => c.Vertices.Max(v => v.X)-c.Vertices.Min(v => v.X);
            Require(Width(broad) > Width(small)+.07f &&
                    MathF.Abs(small.Vertices.Min(v => v.Z)-broad.Vertices.Min(v => v.Z)) < .001f &&
                    MathF.Abs(mouth.X-toe.X) < .001f && MathF.Abs(mouth.Z-toe.Z) < .001f,
                    "a heavier roof moved the discharge instead of widening its stone");
            var stockHouse = stock.Load("houses");
            int triangles = new[] { "casement","left-leaf","right-leaf" }
                .Sum(part => stockHouse.Model(part).Geometry.Indices.Length/3);
            Require(triangles <= 234 && stockHouse.Model("shutter").Geometry.Indices.Length <= 210*3 &&
                    stockHouse.Model("loft").Geometry.Indices.Length <= 122*3,"house sash budget");
            var north = new V(site.Frame.North.X,0,site.Frame.North.Z);
            float sunny = art.ShutterAngle(shoe,-north,1), dark = art.ShutterAngle(shoe,north,1);
            Require(dark >= 0 && sunny > dark && sunny <= .472f,"the shutter stay ignored its exposure");
            Frontages(site,stock);
            MillSeat(site);
            RoofHips(art);
        }

        // The island 8 garden roof split at its hip near x = 511 m.
        // Moving the entire roof must leave its triangles and single
        // point of convergence intact, even as the colour and depth vary.
        static void RoofHips(Workshop art)
        {
            Chunk Roof(V peak)
            {
                V foot = peak-new V(0,1.753521f,2.05168f);
                V edge = V.UnitX*4.0355f;
                art.Covering(peak,peak,foot-edge,foot+edge,-V.UnitZ,RoofCover.Thatch,0xa47762,54);
                var mesh = art.Take();
                CheckMesh(mesh);
                float head = mesh.Vertices.Max(v => v.Y);
                Require(mesh.Vertices.Where(v => v.Y > head-.044f)
                            .All(v => v.X == peak.X && v.Z == peak.Z),
                        "reed course split at a hip");
                return mesh;
            }
            Chunk local = Roof(new V(0,6.875102f,0));
            Chunk far = Roof(new V(511,6.875102f,-364.27432f));
            Require(local.Indices.AsSpan().SequenceEqual(far.Indices),
                    "reed roof triangulation depended on map coordinates");

            // The inn on 15 had the same fault at its first slate.
            // Every cut piece in that course must be a whole triangle.
            foreach (var cover in new[] { RoofCover.Slate,RoofCover.Shake,RoofCover.Clay })
            {
                Chunk Hip(V peak)
                {
                    V foot = peak+new V(3.02142f,-2.329001f,0);
                    V edge = V.UnitZ*6.45682f;
                    art.Covering(peak,peak,foot+edge,foot-edge,V.UnitX,cover,0x534f4c,4411097158905113412UL);
                    var mesh = art.Take();
                    CheckMesh(mesh);
                    return mesh;
                }
                Chunk here = Hip(new V(0,12.26532f,0));
                Chunk there = Hip(new V(-176.99542f,12.26532f,-467));
                Require(here.Indices.AsSpan().SequenceEqual(there.Indices),
                        $"{cover} roof triangulation depended on map coordinates");
            }
        }

        static void MillSeat(Yard site)
        {
            var room = new Block(default,new Point(3.3f,3.2f),6);
            Point along = new Point(0,-1);
            Residence Home(Point normal, float floor, ushort trips = 3, ushort income = 2)
            {
                Point door = normal*(normal.X == 0 ? 3.2f : 3.3f);
                return new Residence(0,door+normal*.78f,door,normal,door-normal*2,
                    floor-.028f,floor,Trade.Mill,new Point(5,.37f),1,1,8,income,0,1,trips);
            }
            V start = new V(6,1.284f,.37f), end = new V(0,1.284f,.37f);
            V Tip(Workshop art, Residence home) => art.MillBearing(start,end,-V.UnitX,home,room);
            var old = Home(along,.23f);
            var art = new Workshop(site);
            V tip = Tip(art,old);
            var stand = art.Take();
            CheckMesh(stand);
            Require(MathF.Abs(tip.X-2.489f) < .0001f && tip.Y == end.Y && tip.Z == end.Z &&
                    MathF.Abs(stand.Vertices.Min(v => v.Y)-old.Floor) < .0001f &&
                    stand.Vertices.Min(v => v.X) >= 2.489f,"bearing missed the floor, axle or clear passage");
            var low = Home(along,-.04f);
            Require(Tip(art,low) == tip && MathF.Abs(art.Take().Vertices.Min(v => v.Y)-low.Floor) < .0001f,
                    "lowering the floor moved the shaft");
            var blocked = Home(new Point(1,0),.23f);
            Require(Tip(art,blocked).X > room.Half.X && !art.HasMesh,
                    "shaft entered an obstructed doorway");
            var busy = Home(along,.23f,11);
            var lane = site.Sample(old.Approach);
            Require(Workshop.Traffic(old,lane) < Workshop.Traffic(busy,lane) &&
                    Workshop.Scouring(old,false) == Workshop.Scouring(busy,false) &&
                    Workshop.Scouring(old,false) > Workshop.Scouring(Home(along,.23f,3,8),false) &&
                    Workshop.Scouring(old,true) > Workshop.Scouring(old,false),
                    "visits, upkeep and vacancy did not act independently");
        }
    }
}
