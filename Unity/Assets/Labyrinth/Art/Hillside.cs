using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal void Woodland()
        {
            foreach (Stem tree in island.Trees)
            {
                V root = Ground(tree.At);
                float h = tree.Height;
                ulong id = tree.Identity;
                float twist = Rules.Unit(id,3)*Tau;
                float moisture = island.Sample(tree.At).Moisture;
                bool near = tree.At.Distance(island.Port.Center) < 96;
                V lean = Rad(twist)*(h*.072f);
                V fork = root+Y*(h*.436f)+lean*.416f;
                V top = root+Y*(h*.82f)+lean;
                int bark = Mix(0x685039,0x493c35,moisture);
                int leaf = Mix(0x94a14a,0x387559,.67f*moisture+.33f*Rules.Unit(id,2));
                Spar(root-Y*(h*.049f),fork,h*.039f,h*.024f,bark,Wood,near ? 7 : 4,false);
                Spar(fork,top,h*.026f,h*.012f,Tint(bark,1.15f),Wood,5,false);
                if (near)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Point ray = Point.Forward(twist+i*1.57f);
                        V heel = Ground(tree.At+ray*(h*.102f));
                        Spar(root+Y*(h*.117f),heel-Y*.054f,h*.031f,.031f,bark,Wood,5,false);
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
                    Crown(tip,h*(.135f+.079f*Rules.Unit(key,2)),Tint(leaf,.81f+.2f*up),key,near);
                }
                Crown(top,h*.21f,leaf,id,near);
            }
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

        internal void Masonry()
        {
            int index = 0;
            foreach (Block block in island.Walls)
            {
                Point a = block.Center-block.Half, b = block.Center+block.Half;
                float floor = Min(Min(island.Sample(a).Y,island.Sample(b).Y),
                                  Min(island.Sample(new Point(a.X,b.Z)).Y,island.Sample(new Point(b.X,a.Z)).Y));
                floor = Min(floor,island.Sample(block.Center).Y)-.48f;
                if (block.Top <= floor) continue;
                V basePoint = At(block.Center,floor);
                float h = block.Top-floor;
                ulong key = Rules.Stream(island.Seed,(ulong)index++ + 0x53746f6e65);
                bool lateral = block.Half.X >= block.Half.Z;
                V u = lateral ? X : Z, v = lateral ? Z : X;
                float span = 2*Max(block.Half.X,block.Half.Z);
                float width = 2*Min(block.Half.X,block.Half.Z);
                int stone = Mix(0x706d5c,0x94876c,Rules.Unit(key,1));
                Slab(basePoint+Y*(h*.495f),u*span,Y*(h*.99f),v*width,stone,Matte);
                int courses = (int)Rules.Clamp(Ceiling(h/1.23f),2,8);
                int stones = (int)Rules.Clamp(Ceiling(span/2.49f),1,12);
                for (int j = 0; j < courses; j++)
                {
                    int count = stones+j%2;
                    float step = span/count;
                    for (int k = 0; k < count; k++)
                    {
                        V foot = basePoint+u*((k+.5f)*step-span*.5f)+Y*(j*h/courses);
                        float wear = Rules.Unit(key,(ulong)(2+j*16+k));
                        int c = Mix(0x455650,stone,.24f+.71f*(j+1)/courses);
                        c = Tint(c,.892f+.24f*wear);
                        foreach (int s in Sides)
                        {
                            V q = foot+v*(s*(width*.5f+.014f+wear*.022f));
                            V x = u*(step*.491f), y = Y*(h/courses*.974f);
                            Panel(q-x,q+x,q+x+y,q-x+y,s*v,Tint(c,.744f),Matte,c);
                        }
                        if (j+1 == courses)
                            Slab(foot+Y*(h/courses-.161f),u*(step*.987f),Y*.321f,
                                 v*(width+.194f),Mix(0xa9916e,0x797a4d,wear),Matte);
                    }
                }
            }
            var works = island.Works;
            foreach (var portal in new[] { works.Entrance,works.Lock,works.Shortcut,works.Sluice })
            {
                if (portal.HalfWidth <= 0) continue;
                V foot = At(portal.Center,portal.Base);
                V u = At(portal.Outward.Right,0), n = At(portal.Outward,0);
                foreach (int s in Sides)
                {
                    V p = foot+u*(s*(portal.HalfWidth+.53f));
                    for (int i = 0; i < 6; i++)
                        Slab(p+Y*(.394f+i*.79f),u*1.038f,Y*.785f,n*(1.42f+i%2*.074f),
                             i%2 == 0 ? 0x6c6a59 : 0x95846a,Matte);
                    Slab(p+Y*4.726f,u*1.38f,Y*.377f,n*1.8f,0xb29a76,Matte);
                }
                Slab(foot+Y*5.303f,u*(2*portal.HalfWidth+2.34f),Y*.84f,n*1.613f,0x776c57,Matte);
                Slab(foot+Y*5.819f,u*(2*portal.HalfWidth+2.64f),Y*.205f,n*1.83f,0xa59369,Matte);
            }
        }
    }
}
