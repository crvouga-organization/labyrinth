using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The survey gives us one sea level. Use the flood margin as a
        // proxy for recent run-up, with coarser fragments on exposed banks.
        static float HighWater(float flood, float district, float edge) => .28f+.38f*flood+.32f*district+.24f*edge;

        static int Beach(int land, Surface soil, V normal, float edge, float district)
        {
            float tide = soil.Y-Harbor.Sea;
            float swash = HighWater(soil.Flood,district,edge);
            float marine = Rules.Ease((Harbor.Sea+.28f-soil.Water)*4.2f);
            float shingle = Rules.Ease((1-normal.Y)*12+district*.65f-.23f);
            float sand = Rules.Ease((swash+.54f+.32f*edge-tide)*1.46f);
            float dry = Rules.Ease((tide+.1f-.29f*edge)*3.2f);
            int wet = Mix(0x886a41,0x605948,soil.Flood);
            int shell = Mix(0xeac385,0x8b8170,shingle);
            int beach = Mix(wet,shell,dry);
            float weed = Rules.Ease(1-Abs(swash-tide)*4.2f)*Rules.Ease((edge-.26f)*2.2f);
            beach = Mix(beach,0x635937,weed*.81f);
            return Mix(land,beach,sand*marine);
        }

        readonly List<(V Foot,V Up,ulong Key,float Vigour,float Height)> brush =
            new List<(V,V,ulong,float,float)>();

        // Intersect each survey edge with the tide. Project its transverse
        // span onto the contour so an oblique shore gets the same deposits
        // per metre as one aligned with the grid. This also works on an
        // uneven shelf and along the far bank of an inlet.
        void Strand(GroundGrid grid, float[] x, float[] z, Surface[] samples)
        {
            void Crossing(int i, int j, Point a, Point step)
            {
                float d = samples[i].Y-Harbor.Sea, e = samples[j].Y-Harbor.Sea;
                if ((d < 0) == (e < 0)) return;
                var p = a+step*(d/(d-e));
                Surface margin = island.Sample(p);
                if (p.Distance(harbor.Landing) > 126 || margin.Water > Harbor.Sea+.085f ||
                    !grid.Bearing(p,out _,out V normal)) return;
                var grade = new Point(normal.X,normal.Z);
                if (grade.Squared < .0001f) return;
                Point down = grade.Unit;
                Point t = down.Right;
                float edge = Colony(p,.243f), district = Colony(p,.044f);
                float length = Abs(down.Dot(step));
                ulong key = Rules.Stream(BlockKey(p),0x53414c54);
                float rock = Rules.Ease((1-normal.Y)*12+.9f*district-.28f);
                if (Rules.Unit(key,1) < length*(.05f+.68f*rock*edge))
                {
                    // The outermost rocks straddle the waterline. Detached
                    // fragments diminish inland and salt the wet sand.
                    float span = .43f+(1.47f*rock+.39f)*Rules.Unit(key,2);
                    for (int k = 0; k < 4; k++)
                    {
                        ulong id = Rules.Stream(key,(ulong)k+12);
                        var site = p+t*((Rules.Unit(id,1)-.5f)*1.74f*k)-down*(.29f*k-1.13f*Rules.Unit(id,2));
                        if (!grid.Bearing(site,out V foot,out V up) ||
                            foot.Y < Harbor.Sea-.55f || foot.Y > Harbor.Sea+.72f) continue;
                        Surface root = island.Sample(site);
                        if (root.Wear > .18f || root.Water > Harbor.Sea+.085f || Abs(root.Y-foot.Y) > .13f)
                            continue;
                        float size = span*(.58f+.56f*Rules.Unit(id,3))/(1+.67f*k);
                        if (foot.Y > Harbor.Sea+.02f) size = Min(size,.34f);
                        if (size > .62f) Reef(grid,site,foot,down,id,size,root);
                        else Skerry(foot,up,id,size,root);
                    }
                }

                float rise = grade.Length/Max(.3f,normal.Y);
                float run = Min(11,HighWater(margin.Flood,district,edge)/Max(.075f,rise));
                if (Rules.Unit(key,3) < length*(.16f+edge*.79f))
                {
                    for (int k = 0; k < 7; k++)
                    {
                        ulong id = Rules.Stream(key,(ulong)k+23);
                        var site = p-down*(run+.76f*(Rules.Unit(id,2)-.5f))+t*((Rules.Unit(id,1)-.5f)*1.3f);
                        if (!grid.Bearing(site,out V foot,out V up) || up.Y < .85f ||
                            foot.Y < Harbor.Sea+.17f || foot.Y > Harbor.Sea+1.3f) continue;
                        Surface soil = island.Sample(site);
                        bool branch = k == 0 && Rules.Unit(id,5) < .23f;
                        float size = branch ? .38f+.48f*Rules.Unit(id,3) : .056f+.168f*Rules.Unit(id,3);
                        if (soil.Wear > .17f || Abs(soil.Y-foot.Y) > .11f || !ClearVerge(site,size,soil.Wear) ||
                            !Claim(site,size)) continue;
                        if (branch || Rules.Unit(id,6) < edge*edge)
                            Wrack(foot,up,id,size,branch);
                        else Grit(foot,up,id,size,.74f*edge);
                    }
                }

                // Salt-tolerant scrub takes hold beyond the high water line.
                // A plant can settle only in the remaining unworn pockets.
                if (Rules.Unit(key,4) > length*(.19f+.67f*district)) return;
                float reachInland = 2.3f+16*Rules.Unit(key,45);
                for (int k = 0; k < 13; k++)
                {
                    ulong id = Rules.Stream(key,(ulong)k+32);
                    var site = p-down*(run+reachInland+6*(Rules.Unit(id,3)-.5f))+t*((Rules.Unit(id,4)-.5f)*4.1f);
                    Surface soil = island.Sample(site);
                    if (soil.Y < Harbor.Sea+.84f || soil.Y > Harbor.Sea+7 || soil.Depth > 0 ||
                        soil.Wear > .18f || !grid.Bearing(site,out V foot,out V up) ||
                        up.Y < .88f || Abs(soil.Y-foot.Y) > .12f) continue;
                    float clump = Colony(site,.123f);
                    if (Rules.Unit(id,6) > clump*1.5f) continue;
                    float green = Vigour(soil,clump);
                    float height = (.25f+.82f*Rules.Unit(id,7))*(.49f+.65f*clump);
                    float reach = HerbRadius(1,height);
                    if (LaneDistance(site,4) < 1.55f+reach || !ClearVerge(site,reach,soil.Wear) ||
                        !Claim(site,reach,height*.19f)) continue;
                    brush.Add((foot,up,id,green,height));
                }
            }

            int stride = x.Length;
            for (int j = 1; j+2 < z.Length; j++)
            for (int k = 1; k+2 < stride; k++)
            {
                var p = new Point(x[k],z[j]);
                if (p.Distance(harbor.Landing) > 142) continue;
                int i = j*stride+k;
                Crossing(i,i+1,p,new Point(x[k+1]-p.X,0));
                Crossing(i,i+stride,p,new Point(0,z[j+1]-p.Z));
            }
        }

        // The fragments of a sea ledge share one reserve and dip in
        // roughly the same direction. Re-seat each fractured section on
        // the bed and keep the crest low as the shelf emerges onto land.
        void Reef(GroundGrid grid, Point center, V bed, Point down, ulong key, float radius, Surface soil)
        {
            if (!ClearVerge(center,radius,soil.Wear) || !Claim(center,radius)) return;
            float yaw = down.Yaw+.97f*(Rules.Unit(key,80)-.5f);
            V strike = V.Cross(Y,Rad(yaw))*(Rules.Unit(key,81) < .5f ? -1 : 1);
            int stone = Mix(0x887860,0x303c3c,.17f+.81f*soil.Flood);
            float height = Min(.74f,radius*(.33f+.39f*Rules.Unit(key,79)));
            for (int k = 0; k < 3; k++)
            {
                ulong id = Rules.Stream(key,(ulong)k+83);
                var part = parts.Outcrops[Rules.Stream(id,1)%(ulong)parts.Outcrops.Length];
                V p = bed+radius*(k == 0 ? strike*(-.15f) :
                                 k == 1 ? strike*.42f : Rad(yaw)*.44f+strike*.14f);
                if (!grid.Bearing(new Point(p.X,p.Z),out V footing,out _)) continue;
                float y = footing.Y;
                float crest = height*(k == 0 ? 1 : .31f+.47f*Rules.Unit(id,3));
                crest = Min(crest,.16f+Rules.Ease((Harbor.Sea-y)*4.23f)*.48f);
                if (y+crest < Harbor.Sea-.04f) continue;
                p.Y = y + Rules.Clamp(Harbor.Sea-y,-.067f,crest*.29f);
                float span = radius*(k == 0 ? .62f : .36f);
                V forward = Rad(yaw+.46f*(Rules.Unit(id,4)-.5f));
                V x = V.Cross(Y,forward)*(span/Max(-part.Min.X,part.Max.X));
                V z = forward*(span*(.39f+.29f*Rules.Unit(id,5))/Max(-part.Min.Z,part.Max.Z));
                V tilt = (Y+strike*(.19f*(Rules.Unit(id,6)-.5f)))*((y+crest-p.Y)/part.Max.Y);
                Place(part,p,x,tilt,z,stone,.28f+.19f*Rules.Unit(id,2));
            }
        }

        void Wrack(V foot, V up, ulong key, float radius, bool branch)
        {
            var fall = new Point(up.X,up.Z);
            V ray = Rad(fall.Yaw+.76f*(Rules.Unit(key,1)-.5f));
            V along = V.Normalize(V.Cross(ray,up));
            V across = V.Cross(along,up);
            V a = foot-along*(.87f*radius), b = foot+along*(.88f*radius);
            if (branch)
            {
                float r = radius*.066f;
                int wood = Mix(0x675444,0xc0a174,Rules.Unit(key,2));
                var knot = foot+up*r+across*(radius*.09f);
                Spar(a,knot,r,r*.73f,wood,Wood,5);
                Spar(knot,b,r*.73f,r*.5f,wood,Wood,4);
                Spar(knot,V.Lerp(knot,b,.37f)-across*(radius*.31f),r*.56f,r*.2f,wood,Wood,4);
                return;
            }
            int frond = Mix(0x574024,0x504b22,Rules.Unit(key,7));
            for (int i = 0; i < 3; i++)
            {
                V p = a+across*(radius*.24f*i);
                V tip = V.Lerp(p,b,.56f+.44f*Rules.Unit(key,(ulong)i+9));
                V rib = V.Lerp(p,tip,.48f)+up*(radius*.15f)+across*(radius*(.35f-.31f*i));
                V side = across*(radius*.125f);
                Tri(p,rib-side,rib+side,up,frond,Matte,Tint(frond,1.52f));
                Tri(tip,rib+side,rib-side,up,frond,Matte,Tint(frond,1.38f));
            }
        }
    }
}
