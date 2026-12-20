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
            float reach = tree.Height*(.057f+.045f*Rules.Unit(root,1));
            return tree.At+Point.Forward(twist+i*1.57f+.58f*Rules.Unit(root,2))*reach;
        }

        // Keep only the five bearing heights per tree after the terrain
        // batch leaves the builder. Surveyed tips and branch forks stay put.
        float[] seats;

        void SeatTrees(Chunk ground, float[] x, float[] z, int[] cells)
        {
            float Seat(Point at)
            {
                int i = Cell(x,at.X), j = Cell(z,at.Z);
                if (i >= 1 && i+2 < x.Length && j >= 1 && j+2 < z.Length &&
                    GroundPlane(ground,cells,j*x.Length+i,at,out V foot,out _)) return foot.Y-.054f;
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
                if (HasMesh) yield return TakeCards(true);
            }

            static int Band(float v) => (int)Floor(v/96f);
        }

        // Share both ends around a taper. A branch continues slightly into
        // its parent so that a bend cannot expose a hollow cut end.
        void Limb(V a, V b, float r, float t, int bark, int sides)
        {
            V axis = V.Normalize(b-a), u = Across(axis), v = V.Cross(axis,u);
            V tilt = axis*((r-t)/V.Distance(a,b));
            int start = vertices.Count;
            for (int i = 0; i < sides; i++)
            {
                float angle = i*Tau/sides;
                V ray = u*Cos(angle)+v*Sin(angle);
                V normal = V.Normalize(ray+tilt);
                int color = Tint(bark,.94f+.14f*ray.Y);
                Add(a+ray*r,normal,Tint(color,.81f),Wood);
                Add(b+ray*t,normal,color,Wood);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = start+2*i, k = start+2*((i+1)%sides);
                Face(j,k,k+1); Face(j,k+1,j+1);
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
            float upright = Rules.Ease(.46f*soil.Cover+1.12f*Rules.Unit(id,11)-.28f);
            float broad = 1-.49f*upright;
            float damp = Rules.Clamp(.74f*soil.Moisture+.26f*soil.Fertility,0,1);
            float exposed = (1-soil.Cover)*(.37f+.63f*Rules.Unit(id,19));
            V light = Rad(twist);
            V curl = V.Cross(Y,light);
            V lean = light*(h*broad*(.029f+.11f*exposed));
            V kink = curl*(h*(Rules.Unit(id,9)-.5f)*(.037f+.096f*exposed));
            float divide = Min(.51f,Max(2.14f/h,.275f+.14f*upright+.087f*Rules.Unit(id,10)));
            V fork = root+Y*(h*divide)+lean*.12f+kink*.37f;
            V shoulder = root+Y*(h*(divide+.124f))+lean*.62f-kink;
            float topSize = h*(.132f+.076f*broad);
            float topRise = h*(.215f+.108f*upright);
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
            if (close) Ring(root+Y*(h*.108f)-kink*.16f,h*.031f,.81f);
            Ring(fork,h*.025f,1);
            Ring(shoulder,h*.017f,.94f);
            Ring(leader,h*.006f,1.03f);

            if (close)
                for (int i = 0; i < 4; i++)
                {
                    V heel = Ground(Toe(tree,twist,i))-Y*.054f;
                    if (seats != null) heel.Y = Min(heel.Y,seats[5*index+i+1]);
                    V knee = root+Y*(h*(.086f+.079f*Rules.Unit(id,(ulong)i+80)));
                    Limb(knee,heel,h*.024f,.026f,Tint(bark,.72f),4);
                }

            int count = (close ? 5 : 3)+(Rules.Unit(id,6) < .47f ? 1 : 0);
            for (int j = 0; j < count; j++)
            {
                ulong key = Rules.Stream(id,(ulong)j+33);
                V ray = Rad(twist+2.39996f*j+.93f*Rules.Unit(key,3));
                float tier = j/(float)count;
                float reach = (.186f+.087f*Rules.Unit(key,1))*(1-.46f*tier)*broad;
                V origin = tier < .49f ? V.Lerp(fork,shoulder,tier*2) :
                                         V.Lerp(shoulder,leader,(tier-.49f)*1.34f);
                float size = h*(.126f+.091f*Rules.Unit(key,2))*(1.02f-.39f*upright);
                float rise = h*(.113f+.096f*Rules.Unit(key,6)+.082f*upright);
                float lift = .045f+.116f*Rules.Unit(key,4)+.081f*tier;
                V tip = origin+ray*(h*reach)+lean*(.24f+.25f*exposed)+
                        Y*Min(h*lift,root.Y+h-origin.Y-rise);
                float r = h*.028f*(1-.4f*tier)/Sqrt(count+1);
                if (close)
                {
                    V bend = V.Lerp(origin,tip,.55f)-Y*(h*.026f)+V.Cross(Y,ray)*(h*.042f);
                    Limb(origin,bend,r*1.31f,r*.76f,bark,4);
                    Limb(bend-ray*(r*.35f),tip,r*.84f,h*.003f,bark,3);
                    if (j%2 == 0)
                    {
                        float shootLift = Min(h*.073f,root.Y+h-bend.Y-rise*.57f);
                        V secondary = bend+V.Cross(ray,Y)*(h*.103f)+Y*shootLift;
                        Limb(bend,secondary,r*.59f,h*.002f,bark,3);
                        shoots.Add((secondary,size*.63f,rise*.57f,Tint(leaf,.79f),Rules.Stream(key,14),false,damp));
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
