using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        readonly List<(V Foot,V Up,ulong Key)> chips = new List<(V,V,ulong)>();
        readonly Dictionary<int,ulong> loose = new Dictionary<int,ulong>();

        ulong BlockKey(Point p)
        {
            unchecked
            {
                ulong x = (uint)(int)Round(p.X*100), z = (uint)(int)Round(p.Z*100);
                return Rules.Stream(island.Seed ^ 0x524f434bUL, x << 32 | z);
            }
        }

        float WallDistance(Point p)
        {
            if (!courses.TryGetValue((Bay(p.X),Bay(p.Z)),out var list)) return 10;
            float nearest = 100;
            foreach (int index in list)
            {
                Block b = finishedWalls[index];
                Point delta = p - b.Center;
                float x = Max(0,Abs(delta.X)-b.Half.X), z = Max(0,Abs(delta.Z)-b.Half.Z);
                nearest = Min(nearest,x*x+z*z);
            }
            return Sqrt(nearest);
        }

        float GateDistance(Point p)
        {
            static float Threshold(Point at, Portal gate)
            {
                if (gate.HalfWidth <= 0) return 10;
                Point q = at-gate.Center;
                return Max(Abs(q.Dot(gate.Outward))-1.15f, Abs(q.Dot(gate.Outward.Right))-gate.HalfWidth);
            }
            var w = island.Works;
            return Min(Min(Threshold(p,w.Entrance),Threshold(p,w.Shortcut)),
                       Min(Threshold(p,w.Lock),Threshold(p,w.Sluice)));
        }

        float WorkDistance(Point p)
        {
            var w = island.Works;
            float swept = GateDistance(p);
            if (w.Lock.HalfWidth > 0)
            {
                Point rail = w.Pan-w.Ballast, offset = p-w.Ballast;
                float along = Rules.Clamp(offset.Dot(rail)/Max(rail.Squared,.001f),0,1);
                swept = Min(swept,Min(p.Distance(w.Pan)-Foundations.PanHalf-.21f,
                                      (offset-rail*along).Length-Foundations.RunnerHalf-.38f));
            }
            if (w.Sluice.HalfWidth > 0)
            {
                swept = Min(swept,Min(p.Distance(w.Plate)-Foundations.PlateHalf-.35f,p.Distance(w.Barrel)-.96f));
                swept = Min(swept,p.Distance(w.Chest)-Chest.Half.Length);
            }
            return swept;
        }

        // Debris gathers against the retaining walls. Handling and gate travel
        // scour those deposits out of the working beds and expose the gravel.
        int WeatheredGround(Point p, Surface ground, V up, int soil)
        {
            var w = island.Works;
            float distance = WallDistance(p);
            if (distance >= 4 && p.Distance(w.Chest) > 3 && p.Distance(w.Pan) > 4 &&
                p.Distance(w.Plate) > 3 && p.Distance(w.Barrel) > 2 && p.Distance(w.Ballast) > 2) return soil;
            float swept = WorkDistance(p);
            ulong key = BlockKey(p);
            float grit = Rules.Unit(key,1);
            float damp = Rules.Clamp(.64f*ground.Moisture+.43f*ground.Flood,0,1);
            float bed = Rules.Ease((1.7f-swept)*.56f);
            float talus = Rules.Ease((3.25f+.78f*grit-distance)*.32f);
            int gritstone = Mix(0xad9063,0x6b6854,damp);
            int baseTint = Mix(0x79694c,0x384a3b,damp);
            int dust = Tint(Mix(baseTint,gritstone,bed),.82f+.31f*grit);
            if (distance > .1f && distance < 1.9f && swept > 1.6f && ground.Depth < .035f &&
                up.Y > .855f && Rules.Unit(key,2)*bond*bond < .46f)
                loose.Add(vertices.Count,key);
            return Mix(soil,dust,Max(talus,bed)*.94f);
        }

        void PlaceFragments(int index, V a, V b, V c, V face)
        {
            if (loose.Count == 0 || !loose.TryGetValue(index,out ulong key)) return;
            loose.Remove(index);
            if (face.Y <= 0) return;
            V up = V.Normalize(face);
            if (up.Y < .846f) return;
            // Move into this particular triangle, keeping every patch on
            // the rendered plane even where a coarse edge meets a fine one.
            V foot = a + (b-a)*(.38f*Rules.Unit(key,74)) + (c-a)*(.36f*Rules.Unit(key,75));
            Point at = new Point(foot.X,foot.Z);
            if (WallDistance(at) < .085f || (foot-a).LengthSquared() > 1.4f || GateDistance(at) < 1) return;
            chips.Add((foot,up,key));
        }

        void FallenStone()
        {
            // Secure the damp rooting sites before placing loose rubble.
            // A neighbouring chip must not bury a stem on the same face.
            static V Along(V up, ulong key) => V.Normalize(V.Cross(up,Rad(Tau*Rules.Unit(key,4))));
            if (parts != null && stand == null)
                foreach (var item in chips)
                {
                    var at = new Point(item.Foot.X,item.Foot.Z);
                    Surface soil = island.Sample(at);
                    if (soil.Wear > .32f) continue;
                    float growth = Rules.Unit(item.Key,3);
                    if (growth < .103f && soil.Moisture > .35f)
                        Frond(item.Foot,item.Up,Along(item.Up,item.Key),item.Key,soil);
                    else if (growth < .36f && soil.Depth < .06f)
                    {
                        float vigour = .66f*soil.Moisture+.34f*Colony(at,.2f);
                        float height = (.21f+.29f*Rules.Unit(item.Key,12))*(.62f+vigour);
                        float reach = HerbRadius(1,height);
                        if (ClearVerge(at,reach,soil.Wear) && Claim(at,reach,.19f*height))
                            brush.Add((item.Foot,item.Up,item.Key,vigour,height));
                    }
                }
            foreach (var item in chips)
            {
                V n = item.Up;
                ulong key = item.Key;
                V along = Along(n,key);
                V across = V.Cross(n,along);
                float radius = .126f+.36f*Rules.Unit(key,5);
                int c = Mix(0x59513d,0x96876c,Rules.Unit(key,7));
                V foot = item.Foot;
                if (parts == null && Rules.Unit(key,3) < .24f)
                {
                    var at = new Point(foot.X,foot.Z);
                    Surface soil = island.Sample(at);
                    if (soil.Moisture > .35f && soil.Wear < .32f)
                    {
                        GroundFern(foot - n*.014f,along,across,key);
                        continue;
                    }
                }
                int count = Rules.Unit(key,10) < .58f ? 1 : 3;
                if (parts != null)
                {
                    var at = new Point(foot.X,foot.Z);
                    float reach = radius*(count == 1 ? 1.27f : 1.72f);
                    if (!ClearVerge(at,reach,island.Sample(at).Wear) || !Claim(at,reach)) continue;
                }
                for (int j = 0; j < count; j++)
                {
                    ulong id = Rules.Stream(key,(ulong)(j+12));
                    float r = radius*(j == 0 ? 1 : .18f+.3f*Rules.Unit(id,1));
                    V p = j == 0 ? foot : foot + (along*(.84f-j) + across*(.69f*Rules.Unit(id,2)))*radius;
                    V top = p+along*(r*.17f)+n*Min(.08f,r*.32f);
                    V Rim(int i)
                    {
                        int k = i%5;
                        float angle = k*Tau/5;
                        float t = r*(.75f+.29f*Rules.Unit(id,(ulong)(k+4)));
                        float rim = j == 0 ? Min(r,.32f)*(.092f+.115f*Rules.Unit(id,(ulong)(k+25))) : -.006f;
                        return p + (along*Cos(angle)+across*(Sin(angle)*.68f))*t + n*rim;
                    }
                    V a = Rim(0);
                    for (int k = 1; k <= 5; k++)
                    {
                        V b = Rim(k);
                        Tri(a,b,top,n,c,Matte,Tint(c,1.12f));
                        if (j == 0)
                            Panel(p+(a-p)*1.22f-Y*.1f,p+(b-p)*1.22f-Y*.1f,b,a,a+b-2*p,Tint(c,.56f),Matte,c);
                        a = b;
                    }
                }
            }
            chips.Clear();
        }

        void GroundFern(V p, V u, V across, ulong key)
        {
            int blade = Mix(0x6c842b,0x42714a,Rules.Unit(key,34));
            for (int i = 0; i < 7; i++)
            {
                float a = i*2.4f;
                V ray = u*Cos(a) + across*Sin(a);
                V side = V.Cross(Y,ray);
                float height = .21f+.36f*Rules.Unit(key,(ulong)(54+i));
                V center = p + (Y*.76f+ray*.47f)*height;
                V tip = p + (Y*(.38f+.31f*Cos(a))+ray)*height;
                V fold = side*(height*.116f);
                V ridge = center+Y*(height*.064f);
                int light = Mix(blade,0xc8bf52,.49f);
                Tri(p,center-fold,ridge,Y,Tint(blade,.71f),Leaf,light);
                Tri(center+fold,p,ridge,Y,blade,Leaf,light);
                Tri(center-fold,ridge,tip,Y,blade,Leaf,light);
                Tri(ridge,center+fold,tip,Y,Tint(blade,.73f),Leaf,light);
            }
        }

        // One possible rooted vine per exposed end of a cornice. The four
        // gates bound this cost even when an island has kilometres of walls.
        void HangingVine(V root, V u, V n, ulong key)
        {
            if (stand != null) return;
            Surface site = island.Sample(new Point(root.X,root.Z));
            float damp = Seepage(new Point(root.X,root.Z),n,site);
            float growth = Rules.Ease((damp-.10f)*1.54f)*(1-.76f*site.Wear);
            if (growth < .12f+.44f*Rules.Unit(key,1)) return;
            int count = 5+(int)(7*growth);
            float fall = .87f+growth*(1.57f+1.33f*Rules.Unit(key,2));
            float roll = Tau*Rules.Unit(key,3);
            int green = Mix(0x908735,0x24654b,damp);
            V stem = root;
            for (int i = 1; i <= count; ++i)
            {
                ulong k = Rules.Stream(key,(ulong)i+20);
                float t = i/(float)count;
                V tip = root-Y*(fall*t)+u*(.107f*Sin(roll+7*t))+n*(.056f+.063f*Sin(PI*t));
                Spar(stem,tip,.019f-.01f*t,.017f-.01f*t,0x465531,Matte,4,false);
                stem = tip;
                V lateral = u*(i%2 == 0 ? 1 : -1);
                if (i%2 == 0 && i < count)
                    runners.Add((stem,n,k,damp,.24f+.24f*Rules.Unit(k,7)));
                float reach = (.19f+.155f*Rules.Unit(k,1))*(1-.37f*t);
                V vein = (lateral*.71f+n*(.34f+.26f*Rules.Unit(k,2))-Y*(.31f+.44f*Rules.Unit(k,3)))*reach;
                V fold = (Y*.31f+lateral*.19f)*reach;
                V mid = stem+vein*.4f, spine = mid+n*(.18f*reach);
                V end = stem+vein-Y*(.19f*reach);
                int sun = Mix(green,0xbccc54,.31f+.49f*Rules.Unit(k,4));
                int first = vertices.Count;
                Tri(stem,mid-fold,spine,n,Tint(green,.65f),Leaf,green);
                Tri(stem,spine,mid+fold,n,green,Leaf,sun);
                Tri(mid-fold,end,spine,n,green,Leaf,sun);
                Tri(spine,end,mid+fold,n,sun,Leaf,green);
                Bend(first,stem,n,reach*.5f,.27f);
            }
        }

        void JointGrowth(V p, V u, V n, ulong key, Surface site, int rock)
        {
            // A rising shutter and its guides scour the ends of the damp joints.
            if (GateDistance(new Point(p.X,p.Z)) < .5f) return;
            IvyRoot(p,u,n,Rules.Stream(key,162),false);
            // Lime and iron wash out of a crack in rain. Shorter mineral
            // streaks persist where the joint dries between tides.
            float damp = Rules.Clamp(site.Moisture*.71f + site.Flood*.49f + site.Cover*.18f,0,1);
            float length = (.14f+.54f*Rules.Unit(key,31))*(.62f+damp);
            int patina = Mix(0x987847,0x4a6243,damp);
            for (int i = 0; i < 3; i++)
            {
                V head = p + n*.055f + u*((i-1)*.053f) - Y*.047f;
                V tail = head - Y*(length*(.48f+.51f*Rules.Unit(key,(ulong)(i+37))));
                Tri(head-u*.034f,head+u*.031f,tail,n,Mix(rock,patina,.72f),Matte,Tint(rock,.86f));
            }
            if (Rules.Unit(key,42) > .11f+.8f*damp) return;
            int leaf = Mix(0x7c7b35,0x305939,damp);
            // p is the actual course corner (or the top of a plinth).
            // Extend the fold over the arris, keeping the petiole on p.
            int first = vertices.Count;
            V root = p;
            for (int i = 0; i < 6; i++)
            {
                ulong id = Rules.Stream(key,(ulong)(50+i));
                float a = i*2.39996f;
                float reach = .078f + Rules.Unit(id,1)*.186f;
                V ray = u*Cos(a)+n*(.37f+.39f*Rules.Unit(id,2));
                V keel = root + n*Mortar + (ray*.51f+Y*(.19f+.37f*Sin(a)))*reach;
                V tip = root + n*Mortar + (ray+Y*(.57f*Sin(a)-.42f))*reach;
                V side = (u*ray.Length()-n*Cos(a))*(reach*.176f);
                int rim = Mix(leaf,0xc6bb59,Rules.Unit(id,3)*.68f);
                Tri(keel-side,root,keel,Y,leaf,Leaf,rim);
                Tri(root,keel+side,keel,Y,Tint(leaf,.69f),Leaf,rim);
                Tri(keel-side,keel,tip,Y,leaf,Leaf,rim);
                Tri(keel,keel+side,tip,Y,Tint(leaf,.77f),Leaf,rim);
            }
            Bend(first,root+n*Mortar,n,.25f,.29f);
        }
    }
}
