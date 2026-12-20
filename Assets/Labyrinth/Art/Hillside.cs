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
            if (island is ILayeredIsland { Atlas: { Regrowth: { } } }) return;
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
        readonly List<(V Base,float Radius,float Rise,int Leaf,ulong Key,bool Close,float Moisture,V Sweep)> shoots =
            new List<(V,float,float,int,ulong,bool,float,V)>();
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
            if (stand != null) yield break;
            int count = island.Trees.Count;
            var order = new int[count];
            Point[] gap = ClearSky(island.Trees);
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
                Tree(index,tree,gap[index]);
                if (n+1 < count && vertices.Count < 16000)
                {
                    Point next = island.Trees[order[n+1]].At;
                    if (Band(tree.At.X) == Band(next.X) && Band(tree.At.Z) == Band(next.Z)) continue;
                }
                yield return new Chunk(0,vertices.Take(),indices.Take(),bark:true);
                foreach (var site in shoots)
                    Shoot(site.Base,site.Radius,site.Rise,site.Leaf,site.Key,site.Close,site.Moisture,site.Sweep);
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
                V basePoint = center-Y*(h*.032f);
                V ridge = center+Y*lift;
                Add(basePoint-side*breadth,-side,Tint(bark,.42f),Wood);
                Add(ridge,Y,Tint(bark,.84f),Wood);
                Add(basePoint+side*breadth,side,Tint(bark,.49f),Wood);
            }
            Flare(foot,width,rise);
            Flare(V.Lerp(foot,toe,.56f),width*.73f,rise*.29f+.033f);
            Flare(toe,width*.23f,.024f);
            for (int k = 0; k < 2; k++)
            for (int i = first+k*3; i < first+k*3+2; i++)
            {
                Face(i,i+3,i+4); Face(i,i+4,i+1);
            }
        }

        // Accumulate the direction away from neighbouring crowns. Each
        // pair of overlapping crowns within 12 m contributes once. A tall
        // tree casts more shade than its smaller neighbour. Opposing stems
        // can cancel, retaining a vertical leader in the middle of a grove.
        internal static Point[] ClearSky(IReadOnlyList<Stem> trees)
        {
            var gap = new Point[trees.Count];
            var heads = new Dictionary<(int,int),int>();
            var next = new int[trees.Count];
            for (int a = 0; a < trees.Count; ++a)
            {
                Stem t = trees[a];
                int x = (int)Floor(t.At.X/12), z = (int)Floor(t.At.Z/12);
                for (int i = x-1; i <= x+1; ++i)
                for (int j = z-1; j <= z+1; ++j)
                {
                    if (!heads.TryGetValue((i,j),out int link)) continue;
                    for (int b = link-1; b >= 0; b = next[b]-1)
                    {
                        Stem other = trees[b];
                        Point ray = t.At-other.At;
                        float span = Min(12,.53f*(t.Height+other.Height));
                        if (ray.Squared >= span*span) continue;
                        float distance = ray.Length;
                        Point shade = ray*(Rules.Ease(1-distance/span)/Max(distance,.01f));
                        float split = Rules.Clamp(.5f+(other.Height-t.Height)/span,.12f,.88f);
                        gap[a] += shade*(2*split);
                        gap[b] -= shade*(2-2*split);
                    }
                }
                heads.TryGetValue((x,z),out next[a]);
                heads[(x,z)] = a+1;
            }
            return gap;
        }

        // Apical dominance is strongest in cooler, crowded stands. Buds
        // pointing into wind or shade lose reach and light. The root centre,
        // first collar and the height reached by the leader remain surveyed.
        void Tree(int index, Stem tree, Point open)
        {
            Surface soil = island.Sample(tree.At);
            V root = At(tree.At,soil.Y);
            float h = tree.Height;
            ulong id = tree.Identity;
            float twist = Rules.Unit(id,3)*Tau;
            bool close = Near(tree.At);
            float cold = Rules.Ease((21-island.Climate.HeatC)/12);
            float upright = Rules.Ease(1.54f*Rules.Unit(id,11)+.22f*cold+.36f*soil.Cover-.59f);
            float broad = 1-.47f*upright;
            float damp = Rules.Clamp(.74f*soil.Moisture+.26f*soil.Fertility,0,1);
            V lee = default;
            if (island is IRockSurvey survey)
            {
                float exposed = Rules.Ease((survey.RockAt(tree.At).Exposure-.16f)*1.43f);
                lee = At(survey.PrevailingWind,0)*(exposed*(1-.41f*soil.Cover));
            }
            // Shorten only the boughs reaching the ruin. Leave room for
            // the thickest wood. Shoots check their own sweep at the tip.
            float room = Max(0,Min(WallDistance(tree.At),GateDistance(tree.At))-TrunkRadius(h));
            V Reach(V p)
            {
                V d = new V(p.X-root.X,0,p.Z-root.Z);
                return d.LengthSquared() <= room*room ? p : p+d*(room/d.Length()-1);
            }
            V gap = At(open,0)/Max(1,open.Length);
            V force = lee+.91f*gap;
            force /= Max(1,force.Length());
            V light = Rad(twist);
            V curl = V.Cross(Y,light);
            V lean = (light*(.038f+.062f*Rules.Unit(id,19))+force*.17f)*broad;
            lean *= h*Min(1,.212f/Max(.001f,lean.Length()));
            V kink = curl*(h*(Rules.Unit(id,9)-.5f)*(.062f+.098f*broad));
            float divide = Min(.47f,Max(2.14f/h,.156f+.061f*upright+.28f*Rules.Unit(id,10)));
            V fork = Reach(root+Y*(h*divide)+lean*.26f+kink*.63f);
            V shoulder = Reach(root+Y*(h*(divide+.14f))+lean*.56f-kink*.82f);
            float topSize = h*(.084f+.242f*broad);
            float topRise = h*(.245f+.105f*upright);
            V leader = Reach(root+Y*(h-topRise)+lean);
            int bark = Mix(0x917d68,0x443d33,.73f*damp+.27f*Rules.Unit(id,12));
            if (Rules.Unit(id,15) < .19f) bark = Mix(bark,0xb9b4a5,.51f);
            int leaf = Mix(0xb2a33d,0x22643c,.46f*damp+.54f*Rules.Unit(id,13));
            leaf = Mix(leaf,0x183b2f,.7f*upright);
            V foot = root-Y*(h*.049f);
            if (seats != null) foot.Y = Min(foot.Y,seats[5*index]);

            // Horizontal sections preserve the root centre. Independent
            // longitudinal ridges carry the same furrows around each bend.
            int sides = close ? 7 : 4;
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
            float girth = .74f+.36f*Rules.Unit(id,16);
            Ring(root+Y*(h*.075f)-kink*.16f,h*(.014f+.016f*girth),.78f);
            if (close) Ring(V.Lerp(root,fork,.58f)+light*(h*.012f),h*.0255f*girth,.89f);
            Ring(fork,h*.024f*girth,1);
            if (close) Ring(shoulder,h*.016f*girth,.94f);
            else shoulder = V.Lerp(fork,leader,.41f);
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

            int count = (close ? 5 : 3)+(Rules.Unit(id,6) < .39f ? 1 : 0);
            for (int j = 0; j < count; j++)
            {
                ulong key = Rules.Stream(id,(ulong)j+33);
                V ray = Rad(twist+2.39996f*j+1.08f*Rules.Unit(key,3));
                float tier = j/(float)count;
                float shade = Max(0,-V.Dot(ray,force));
                float vigour = 1-.62f*shade;
                float reach = (.13f+.158f*Rules.Unit(key,1))*(1-(.31f+.45f*upright)*tier)*broad*vigour;
                V origin = tier < .5f ? V.Lerp(fork,shoulder,tier*2) :
                                        V.Lerp(shoulder,leader,(tier-.5f)*1.43f);
                float size = h*(.237f+.127f*Rules.Unit(key,2))*(1-(.19f+.226f*tier)*upright)*vigour;
                float rise = h*(.154f+.146f*Rules.Unit(key,6)+.032f*upright)*vigour;
                float lift = .039f+.167f*broad*Rules.Unit(key,4)+.058f*tier;
                V tip = Reach(origin+ray*(h*reach)+lean*.34f+
                              Y*Min(h*lift,Max(h*.026f,root.Y+h-origin.Y-rise)));
                rise = Min(rise,root.Y+h-tip.Y);
                float r = h*.027f*(1-.49f*tier)*Sqrt(vigour/(count+1));
                V sweep = ray*(.119f+.17f*upright)+force*.15f;
                V bud = Reach(tip+(Y*rise+sweep*size)*.16f);
                if (close || j == 0)
                {
                    V axis = V.Normalize(bud-origin);
                    V away = Across(axis);
                    float spin = Tau*Rules.Unit(key,7);
                    V arc = away*Cos(spin)+V.Cross(axis,away)*Sin(spin);
                    V bend = Reach(V.Lerp(origin,bud,.39f+.18f*Rules.Unit(key,15))+
                                   arc*(V.Distance(origin,bud)*.162f));
                    Limb(origin,bud,r*1.39f,h*.0026f,bark,close && j == 0 ? 4 : 3,bend);
                    if (close && j%2 == 0)
                    {
                        float shootLift = Min(h*(.024f+.07f*Rules.Unit(key,12)),root.Y+h-bend.Y-rise*.71f);
                        V side = V.Cross(ray,Y)*(Rules.Unit(key,8) < .5f ? -1 : 1);
                        V secondary = Reach(bend+ray*(reach*h*.25f)+side*(h*.129f*vigour)+Y*shootLift);
                        Limb(bend,secondary+Y*(.11f*rise),r*.68f,h*.002f,bark,3);
                        shoots.Add((secondary,size*.7f,rise*.71f,Tint(leaf,.81f),Rules.Stream(key,14),
                                    false,damp,side*.22f+force*.18f));
                        // Keep an older spur on a shaded fork.
                        if (j == 0 || j == 2 && shade > .37f)
                        {
                            V spur = V.Lerp(origin,bend,.36f+.38f*Rules.Unit(key,10));
                            V twig = Reach(spur+Y*(h*(.056f+.052f*Rules.Unit(key,13)))-side*(h*.079f));
                            Limb(spur,twig+Y*(.085f*rise),r*.66f,h*.0018f,bark,3);
                            shoots.Add((twig,size*.59f,rise*.54f,Tint(leaf,.83f),Rules.Stream(key,43),
                                        false,damp,ray*.21f));
                        }
                    }
                }
                else Limb(origin,bud,r*1.29f,h*.0026f,bark,3);
                shoots.Add((tip,size,rise,Tint(leaf,.73f+.34f*tier),key,close,damp,sweep));
            }
            shoots.Add((leader,topSize,topRise,Tint(leaf,1.13f),id,close,damp,force*.26f));
        }

        void Shoot(V stem, float radius, float rise, int leaf, ulong key, bool close, float moisture, V sweep)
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
                radius = Min(radius,(space-WindReach(radius))/(.89f*Sqrt(x*x+z*z)+sweep.Length()));
                if (radius <= .04f) return;
                V forward = Rad(Tau*Rules.Unit(key,82))*(radius*.89f);
                V axis = (Y*rise+sweep*radius)/(crown.Max.Y-crown.Min.Y);
                Place(crown,stem-axis*crown.Min.Y,V.Cross(Y,forward),axis,forward,leaf,.57f);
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
                float spread = i == 0 ? .184f : i < 3 ? .59f : .87f;
                V tip = basePoint+Y*(rise*height)+ray*(spread*radius);
                V half = V.Cross(ray,Y)*(radius*span);
                V tail = half*(.72f+.28f*Rules.Unit(shoot,3));
                V normal = V.Normalize(V.Cross(half,tip-basePoint));
                int shade = Mix(leaf,0x1c3429,i < 3 ? .48f : .51f);
                int light = Tint(Mix(leaf,0xc3c470,.12f+.26f*Rules.Unit(shoot,4)),i < 3 ? 1.23f : 1.02f);
                V across = V.Normalize(half)*.44f;
                int a = Add(basePoint-tail,V.Normalize(normal-across),shade,Leaf);
                Add(basePoint+tail,V.Normalize(normal+across),shade,Leaf);
                Add(tip+half,V.Normalize(normal+across+Y*.74f),light,Leaf);
                Add(tip-half,V.Normalize(normal-across+Y*.74f),Tint(light,.91f),Leaf);
                Face(a,a+1,a+2); Face(a,a+2,a+3);
            }
        }
    }
}
