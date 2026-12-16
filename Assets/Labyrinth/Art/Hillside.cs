using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static float TrunkRadius(float height) => height*.039f;
        bool Near(Point p) => p.Distance(island.Port.Center) < 96 || WallDistance(p) < 9;
        static Point Toe(Stem tree, float twist, int i) =>
            tree.At+Point.Forward(twist+i*1.57f)*(tree.Height*.102f);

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

        internal void Woodland()
        {
            for (int index = 0; index < island.Trees.Count; index++)
            {
                Stem tree = island.Trees[index];
                V root = Ground(tree.At);
                float h = tree.Height;
                ulong id = tree.Identity;
                float twist = Rules.Unit(id,3)*Tau;
                float moisture = island.Sample(tree.At).Moisture;
                bool near = Near(tree.At);
                V lean = Rad(twist)*(h*.072f);
                V fork = root+Y*(h*.436f)+lean*.416f;
                V top = root+Y*(h*.82f)+lean;
                int bark = Mix(0x685039,0x493c35,moisture);
                int leaf = Mix(0x94a14a,0x387559,.67f*moisture+.33f*Rules.Unit(id,2));
                V basePoint = root-Y*(h*.049f);
                if (seats != null) basePoint.Y = Min(basePoint.Y,seats[5*index]);
                Spar(basePoint,fork,TrunkRadius(h),h*.024f,bark,Wood,near ? 7 : 4,false);
                Spar(fork,top,h*.026f,h*.012f,Tint(bark,1.15f),Wood,5,false);
                if (near)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        V heel = Ground(Toe(tree,twist,i))-Y*.054f;
                        if (seats != null) heel.Y = Min(heel.Y,seats[5*index+i+1]);
                        Spar(root+Y*(h*.117f),heel,h*.031f,.031f,bark,Wood,5,false);
                    }
                }
                int count = near ? 6 : 3;
                for (int j = 0; j < count; j++)
                {
                    ulong key = Rules.Stream(id,(ulong)j+33);
                    V ray = Rad(twist+2.39996f*j);
                    float up = j/(float)count;
                    float reach = (.13f+.093f*Rules.Unit(key,1))*(1-.35f*up);
                    V bend = V.Lerp(fork,top,up*.72f)+ray*(h*reach*.52f);
                    V tip = bend+Y*(h*(.123f+.097f*Rules.Unit(key,4)))+ray*(h*reach*.48f);
                    if (near)
                    {
                        Spar(V.Lerp(fork,top,up*.51f),bend,h*.019f,h*.012f,bark,Wood,5,false);
                        Spar(bend,tip,h*.0134f,h*.006f,bark,Wood,4,false);
                    }
                    else Spar(fork,tip,h*.016f,h*.004f,bark,Wood,3,false);
                    Shoot(tip,h*(.135f+.079f*Rules.Unit(key,2)),Tint(leaf,.81f+.2f*up),key,near,moisture);
                }
                Shoot(top,h*.21f,leaf,id,near,moisture);
            }
        }

        void Shoot(V tip, float radius, int leaf, ulong key, bool close, float moisture)
        {
            if (parts == null)
            {
                Crown(tip,radius,leaf,key,close);
                return;
            }
            // Both tiers share a terminal shoot, moisture band and azimuth.
            var crowns = close ? parts.Near : parts.Far;
            float band = .74f*moisture + .26f*Rules.Unit(key,81);
            var crown = crowns[(int)Rules.Clamp(band*crowns.Length,0,crowns.Length-1)];
            if (close)
            {
                var at = new Point(tip.X,tip.Z);
                float space = Min(WallDistance(at),GateDistance(at));
                float x = Max(-crown.Min.X,crown.Max.X), z = Max(-crown.Min.Z,crown.Max.Z);
                radius = Min(radius,(space-WindReach(radius))/Sqrt(x*x+z*z));
                if (radius <= .04f) return;
            }
            V forward = Rad(Tau*Rules.Unit(key,82))*radius;
            int first = vertices.Count;
            Place(crown,tip,V.Cross(Y,forward),Y*radius,forward,leaf,.33f);
            Bend(first,tip,Y,crown.Max.Y*radius,Min(1,radius));
        }

        void Crown(V p, float radius, int leaf, ulong key, bool close)
        {
            // Broken crown tiers. Deep, cool undersides give way to the lighter
            // exposed shoots, independent of the live key light and cast shadows.
            int n = close ? 8 : 5;
            V Edge(int j)
            {
                j %= n;
                float angle = Tau*j/n;
                float r = radius*(.779f+.416f*Rules.Unit(key,(ulong)j+77));
                return p+new V(Sin(angle)*1.04f,.318f*Rules.Unit(key,(ulong)j+20)-.235f,Cos(angle)*.93f)*r;
            }
            V bottom = p-Y*(radius*.623f);
            V top = p+new V(.147f,.751f,-.117f)*radius;
            int shade = Mix(leaf,0x1b4542,.75f);
            for (int i = 0; i < n; i++)
            {
                V a = Edge(i), b = Edge(i+1);
                int mid = Tint(leaf,.862f+.215f*Rules.Unit(key,(ulong)i+56));
                int light = Mix(mid,0xc7c95c,.33f);
                Tri(a,b,bottom,-Y,mid,Leaf,shade);
                if (close)
                {
                    V c = V.Lerp(a,top,.497f)+(a-p)*.251f, d = V.Lerp(b,top,.497f)+(b-p)*.251f;
                    Panel(a,b,d,c,Y,mid,Leaf,light);
                    Tri(c,d,top,Y,light,Leaf,Tint(light,1.115f));
                    V flake = V.Lerp(a,b,.419f)+(a+b-2*p)*.119f;
                    Tri(a,b,flake-Y*(radius*.15f),Y,Tint(mid,.91f),Leaf,shade);
                }
                else Tri(a,b,top,Y,mid,Leaf,light);
            }
        }
    }
}
