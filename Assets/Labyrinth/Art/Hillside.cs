using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static float TrunkRadius(float height) => height*.039f;
        bool Near(Point p) => p.Distance(island.Port.Center) < 96 || WallDistance(p) < 9 || LaneDistance(p,14) < 14;
        static Point Toe(Stem tree, float twist, int i)
        {
            ulong root = Rules.Stream(tree.Identity,(ulong)i+901);
            float reach = tree.Height*(.057f+.059f*Rules.Unit(root,1));
            return tree.At+Point.Forward(twist+i*1.57f+.78f*Rules.Unit(root,2))*reach;
        }

        // Keep only the five bearing heights per tree after the terrain
        // batch leaves the builder. Surveyed tips and branch forks stay put.
        float[] seats;

        void SeatTrees(GroundGrid grid)
        {
            float Seat(Point at)
            {
                if (grid.Bearing(at,out V foot,out _)) return foot.Y-.054f;
                return island.Sample(at).Y-.054f;
            }
            seats = new float[5*island.Trees.Count];
            for (int i = 0; i < island.Trees.Count; i++)
            {
                var tree = island.Trees[i];
                Reserve(tree.At,TrunkRadius(tree.Height));
                seats[5*i] = Seat(tree.At);
                if (!Near(tree.At)) continue;
                float twist = Rules.Unit(tree.Identity,3)*Tau;
                for (int r = 0; r < 4; r++) seats[5*i+r+1] = Seat(Toe(tree,twist,r));
            }
        }

        // The opaque load-bearing wood and the porous shoots share tile
        // bounds. Only the latter ask the GPU to sample the cutout texture.
        readonly List<(V Base,float Radius,float Rise,int Leaf,ulong Key,bool Close,float Moisture)> shoots =
            new List<(V,float,float,int,ulong,bool,float)>();
        readonly List<(V Foot,V Normal,ulong Key,float Green,float Height)> shelter =
            new List<(V,V,ulong,float,float)>();
        int[] shrubEnds;

        // A stand also shelters the next generation. Follow the forest
        // margin into damp, low-wear pockets, making a denser group in the
        // lee of the ridge. Store the shrubs with the tree that owns them.
        void Understorey(GroundGrid grid)
        {
            shrubEnds = new int[island.Trees.Count+1];
            for (int i = 0; i < island.Trees.Count; i++)
            {
                var tree = island.Trees[i];
                shrubEnds[i] = shelter.Count;
                // Thin the distant tier just as for the crown sprays. Keep
                // whole groups intact in openings and clearings.
                if (tree.At.Distance(island.Port.Center) > 139 && WallDistance(tree.At) > 9 &&
                    LaneDistance(tree.At,53) >= 53 && Rules.Unit(tree.Identity,964) > .22f) continue;
                Surface soil = island.Sample(tree.At);
                var rock = Stratum(tree.At,soil,Y);
                float vigour = Vigour(soil,Colony(tree.At,.068f));
                float damp = .46f*vigour+.32f*soil.Cover+.22f*(1-rock.Exposure);
                int count = (int)((3+5*damp)*(.38f+.92f*Rules.Unit(tree.Identity,965)));
                float angle = Tau*Rules.Unit(tree.Identity,966);
                for (int j = 0; j < count; j++)
                {
                    ulong id = Rules.Stream(tree.Identity,(ulong)j+971);
                    Point ray = Point.Forward(angle+2.39996f*j+.62f*Rules.Unit(id,1));
                    Point at = tree.At+ray*(tree.Height*(.17f+.57f*Rules.Unit(id,2)));
                    Surface bed = island.Sample(at);
                    if (bed.Depth > 0 || bed.Y < Harbor.Sea+.92f || bed.Wear > .13f ||
                        !grid.Bearing(at,out V foot,out V up) || up.Y < .85f || Abs(foot.Y-bed.Y) > .21f)
                        continue;
                    float green = Vigour(bed,Colony(at,.19f));
                    if (Rules.Unit(id,3) > .12f+.78f*green+.63f*damp) continue;
                    float height = (.39f+.74f*Rules.Unit(id,4))*(.69f+.47f*green)*(.79f+.29f*damp);
                    height *= 1-.43f*Rules.Ease((.982f-up.Y)*7.2f);
                    float reach = HerbRadius(1,height);
                    if (LaneDistance(at,4) <= 1.53f+reach || !ClearVerge(at,reach,bed.Wear) ||
                        !Claim(at,reach,height*.19f)) continue;
                    shelter.Add((foot,up,id,green,height));
                }
            }
            shrubEnds[island.Trees.Count] = shelter.Count;
        }

        internal IEnumerable<Chunk> Woodland()
        {
            int count = island.Trees.Count;
            var order = new int[count];
            for (int i = 0; i < count; i++) order[i] = i;
            Array.Sort(order, (a, b) =>
            {
                Point pa = island.Trees[a].At, pb = island.Trees[b].At;
                int tx = Band(pa.X).CompareTo(Band(pb.X));
                if (tx != 0) return tx;
                int tz = Band(pa.Z).CompareTo(Band(pb.Z));
                return tz != 0 ? tz : a.CompareTo(b);
            });
            int start = 0;
            for (int n = 0; n < count; n++)
            {
                int index = order[n];
                Stem tree = island.Trees[index];
                Tree(index,tree);
                if (n+1 < count && vertices.Count < 16000)
                {
                    Point next = island.Trees[order[n+1]].At;
                    if (Band(tree.At.X) == Band(next.X) && Band(tree.At.Z) == Band(next.Z)) continue;
                }
                yield return new Chunk(0,vertices.Take(),indices.Take(),bark:true);
                foreach (var site in shoots)
                    Shoot(site.Base,site.Radius,site.Rise,site.Leaf,site.Key,site.Close,site.Moisture);
                shoots.Clear();
                if (shrubEnds != null)
                    for (; start <= n; start++)
                    {
                        int stem = order[start];
                        for (int j = shrubEnds[stem]; j < shrubEnds[stem+1]; j++)
                        {
                            var item = shelter[j];
                            Tussock(item.Foot,item.Normal,item.Key,item.Green,item.Height,1);
                        }
                    }
                if (HasMesh) yield return TakeCards(true);
            }
            shelter.Clear();
            shrubEnds = null;
            foreach (var site in brush)
                Tussock(site.Foot,site.Up,site.Key,site.Vigour,site.Height,1);
            brush.Clear();
            if (HasMesh) yield return TakeCards(true);

            static int Band(float v) => (int)Floor(v/96f);
        }

        // Keep the branch continuous through the bend. Successive rings
        // share vertices and taper into a finer petiole at the shoot.
        void Limb(V a, V b, float r, float t, int bark, int sides, V? bend = null)
        {
            V axis = V.Normalize(b-a), u = Across(axis), v = V.Cross(axis,u);
            V tilt = axis*((r-t)/V.Distance(a,b));
            int previous = -1;
            void Section(V center, float radius, float light)
            {
                int start = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float angle = i*Tau/sides;
                    V ray = u*Cos(angle)+v*Sin(angle);
                    int color = Tint(bark,light*(.94f+.14f*ray.Y));
                    Add(center+ray*radius,V.Normalize(ray+tilt),color,Wood);
                }
                if (previous >= 0)
                    for (int i = 0; i < sides; i++)
                    {
                        int j = (i+1)%sides;
                        Face(previous+i,previous+j,start+j);
                        Face(previous+i,start+j,start+i);
                    }
                previous = start;
            }
            Section(a,r,.82f);
            if (bend.HasValue) Section(bend.Value,.52f*r+.48f*t,.98f);
            Section(b,t,1.04f);
        }

        // A flared rib grows out of the lower bole. Its skirts continue
        // into the earth on both sides, tapering below the actual bed at
        // the tip. There is no open air between the rib and the ground.
        void Buttress(V foot, V toe, float h, ulong key, int bark)
        {
            V side = V.Normalize(V.Cross(Y,toe-foot));
            float rise = h*(.053f+.041f*Rules.Unit(key,3));
            float width = h*(.013f+.009f*Rules.Unit(key,4));
            int first = vertices.Count;
            void Flare(V center, float breadth, float lift)
            {
                V basePoint = center-Y*(h*.026f);
                V ridge = center+Y*lift;
                Add(basePoint-side*breadth,-side,Tint(bark,.42f),Wood);
                Add(ridge-side*(.19f*breadth),V.Normalize(Y-side*.53f),Tint(bark,.77f),Wood);
                Add(ridge+side*(.19f*breadth),V.Normalize(Y+side*.53f),Tint(bark,.84f),Wood);
                Add(basePoint+side*breadth,side,Tint(bark,.49f),Wood);
            }
            Flare(foot,width,rise);
            Flare(V.Lerp(foot,toe,.56f),width*.73f,rise*.29f+.033f);
            Flare(toe,width*.23f,.024f);
            for (int k = 0; k < 2; k++)
            for (int i = first+k*4; i < first+k*4+3; i++)
            {
                Face(i,i+4,i+5); Face(i,i+5,i+1);
            }
        }

        // The survey owns stem, height, fertility and cover. A short,
        // sheltered stem spreads, exposed trees turn towards the light and
        // crowded trees retain a taller clear bole before the first fork.
        void Tree(int index, Stem tree)
        {
            Surface soil = island.Sample(tree.At);
            V root = At(tree.At,soil.Y);
            float h = tree.Height;
            ulong id = tree.Identity;
            float twist = Rules.Unit(id,3)*Tau;
            bool close = Near(tree.At);
            float upright = Rules.Ease(.42f*soil.Cover+1.1f*Rules.Unit(id,11)-.325f);
            float broad = 1-.45f*upright;
            float damp = Rules.Clamp(.74f*soil.Moisture+.26f*soil.Fertility,0,1);
            float exposed = (1-soil.Cover)*(.37f+.63f*Rules.Unit(id,19));
            V light = Rad(twist);
            V curl = V.Cross(Y,light);
            V lean = light*(h*broad*(.046f+.152f*exposed));
            V kink = curl*(h*(Rules.Unit(id,9)-.5f)*(.059f+.086f*exposed));
            float divide = Min(.49f,Max(2.14f/h,.214f+.147f*upright+.12f*Rules.Unit(id,10)));
            V fork = root+Y*(h*divide)+lean*.18f+kink*.41f;
            V shoulder = root+Y*(h*(divide+.14f))+lean*.51f-kink*.78f;
            float topSize = h*(.154f+.138f*broad);
            float topRise = h*(.245f+.102f*upright);
            V leader = root+Y*(h-topRise)+lean;
            int bark = Mix(0x847465,0x423b31,.73f*damp+.27f*Rules.Unit(id,12));
            if (Rules.Unit(id,15) < .19f) bark = Mix(bark,0xb9b4a5,.51f);
            int leaf = Mix(0xa5a141,0x256447,.46f*damp+.54f*Rules.Unit(id,13));
            leaf = Mix(leaf,0x1b4939,.57f*upright);
            V foot = root-Y*(h*.049f);
            if (seats != null) foot.Y = Min(foot.Y,seats[5*index]);

            // Horizontal sections preserve the root centre. Independent
            // longitudinal ridges carry the same furrows around each bend.
            int sides = close ? 7 : 5;
            int previous = -1;
            void Ring(V pivot, float radius, float lightness)
            {
                int row = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    V ray = Rad(twist+i*Tau/sides);
                    float relief = Rules.Unit(id,(ulong)i+443);
                    V normal = V.Normalize(ray+Y*.048f);
                    int tone = Tint(bark,lightness*(.87f+.23f*relief));
                    Add(pivot+ray*(radius*(.92f+.08f*relief)),normal,tone,Wood);
                }
                if (previous >= 0)
                    for (int i = 0; i < sides; i++)
                    {
                        int j = (i+1)%sides;
                        Face(previous+i,previous+j,row+j);
                        Face(previous+i,row+j,row+i);
                    }
                previous = row;
            }
            Ring(foot,TrunkRadius(h),.57f);
            float girth = .73f+.33f*Rules.Unit(id,16);
            if (close) Ring(root+Y*(h*.075f)-kink*.14f,h*(.019f+.012f*girth),.75f);
            Ring(fork,h*.0245f*girth,1);
            Ring(shoulder,h*.016f*girth,.94f);
            Ring(leader,h*.006f,1.03f);

            if (close)
                for (int i = 0; i < 4; i++)
                {
                    V heel = Ground(Toe(tree,twist,i))-Y*.054f;
                    if (seats != null) heel.Y = Min(heel.Y,seats[5*index+i+1]);
                    V basePoint = root;
                    if (seats != null) basePoint.Y = seats[5*index]+.054f;
                    var direction = V.Normalize(new V(heel.X-root.X,0,heel.Z-root.Z));
                    Buttress(basePoint+direction*(h*.021f),heel,h,Rules.Stream(id,(ulong)i+901),bark);
                }

            int count = (close ? 5 : 3)+(Rules.Unit(id,6) < .47f ? 1 : 0);
            for (int j = 0; j < count; j++)
            {
                ulong key = Rules.Stream(id,(ulong)j+33);
                V ray = Rad(twist+2.39996f*j+.93f*Rules.Unit(key,3));
                float tier = j/(float)count;
                float reach = (.22f+.129f*Rules.Unit(key,1))*(1-.45f*tier)*broad;
                V origin = tier < .49f ? V.Lerp(fork,shoulder,tier*2) :
                                         V.Lerp(shoulder,leader,(tier-.49f)*1.34f);
                float size = h*(.164f+.119f*Rules.Unit(key,2))*(1.02f-.32f*upright);
                float rise = h*(.15f+.15f*Rules.Unit(key,6)+.074f*upright);
                float lift = .035f+.142f*Rules.Unit(key,4)+.081f*tier;
                V tip = origin+ray*(h*reach)+lean*(.24f+.25f*exposed)+
                        Y*Min(h*lift,Max(h*.026f,root.Y+h-origin.Y-rise));
                rise = Min(rise,root.Y+h-tip.Y);
                float r = h*.028f*(1-.4f*tier)/Sqrt(count+1);
                if (close)
                {
                    V axis = V.Normalize(tip-origin);
                    V away = Across(axis);
                    float spin = Tau*Rules.Unit(key,7);
                    V arc = away*Cos(spin)+V.Cross(axis,away)*Sin(spin);
                    V bend = V.Lerp(origin,tip,.51f)+arc*(V.Distance(origin,tip)*.124f);
                    Limb(origin,tip,r*1.31f,h*.003f,bark,4,bend);
                    if (j%2 == 0)
                    {
                        float shootLift = Min(h*.04f,root.Y+h-bend.Y-rise*.68f);
                        V secondary = bend+ray*(reach*h*.22f)+V.Cross(ray,Y)*(h*.095f)+Y*shootLift;
                        Limb(bend,secondary,r*.59f,h*.002f,bark,3);
                        shoots.Add((secondary,size*.74f,rise*.68f,Tint(leaf,.79f),Rules.Stream(key,14),false,damp));
                    }
                }
                else Limb(origin,tip,r*1.23f,h*.003f,bark,3);
                shoots.Add((tip,size,rise,Tint(leaf,.79f+.27f*tier),key,close,damp));
            }
            shoots.Add((leader,topSize,topRise,Tint(leaf,1.1f),id,close,damp));
        }

        void Shoot(V stem, float radius, float rise, int leaf, ulong key, bool close, float moisture)
        {
            int first = vertices.Count;
            if (parts == null)
                Crown(stem,radius,leaf,key,close,rise/1.374f);
            else
            {
                var crowns = close ? parts.Near : parts.Far;
                float band = .74f*moisture+.26f*Rules.Unit(key,81);
                var crown = crowns[(int)Rules.Clamp(band*crowns.Length,0,crowns.Length-1)];
                var at = new Point(stem.X,stem.Z);
                float space = Min(WallDistance(at),GateDistance(at));
                float x = Max(-crown.Min.X,crown.Max.X), z = Max(-crown.Min.Z,crown.Max.Z);
                radius = Min(radius,(space-WindReach(radius))/Sqrt(x*x+z*z));
                if (radius <= .04f) return;
                V forward = Rad(Tau*Rules.Unit(key,82))*radius;
                float scale = rise/(crown.Max.Y-crown.Min.Y);
                Place(crown,stem-Y*(crown.Min.Y*scale),V.Cross(Y,forward),Y*scale,forward,leaf,.57f);
            }
            WeightCards(first,1,Min(1,radius*.78f));
        }

        // Offline prototype. The two distances share the same three primary
        // twigs. Smaller spreading fans fill the lower branches in the near
        // model. All planes meet at the petiole and keep their own normals.
        void Crown(V basePoint, float radius, int leaf, ulong key, bool close, float height = 1)
        {
            float turn = Tau*Rules.Unit(key,37);
            for (int i = 0; i < (close ? 6 : 3); i++)
            {
                ulong shoot = Rules.Stream(key,(ulong)i+113);
                V ray = Rad(turn+2.4f*i+.37f*Rules.Unit(shoot,0));
                float span = (i < 3 ? .751f : .49f)+.275f*Rules.Unit(shoot,1);
                float rise = i == 0 ? 1.374f : i < 3 ? 1.05f+.286f*Rules.Unit(shoot,2) : .52f+.34f*Rules.Unit(shoot,2);
                float spread = i == 0 ? .125f : i < 3 ? .48f : .84f;
                V tip = basePoint+Y*(rise*height)+ray*(spread*radius);
                V half = V.Cross(ray,Y)*(radius*span);
                V normal = V.Normalize(V.Cross(half,tip-basePoint));
                int shade = Mix(leaf,0x1c3429,i < 3 ? .56f : .68f);
                int light = Tint(Mix(leaf,0xc3c470,.12f+.26f*Rules.Unit(shoot,4)),i < 3 ? 1.13f : .89f);
                V across = V.Normalize(half)*.44f;
                int a = Add(basePoint-half,V.Normalize(normal-across),shade,Leaf);
                Add(basePoint+half,V.Normalize(normal+across),shade,Leaf);
                Add(tip+half,V.Normalize(normal+across+Y*.74f),light,Leaf);
                Add(tip-half,V.Normalize(normal-across+Y*.74f),Tint(light,.91f),Leaf);
                Face(a,a+1,a+2); Face(a,a+2,a+3);
            }
        }
    }
}
