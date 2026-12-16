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
                // One weathered skin. The ends and the cap close the wall, so
                // internal faces and a hidden copy behind every course are unnecessary.
                float lip = Min(.274f,h*.23f);
                V crown = basePoint+Y*(h-lip);
                int courses = (int)Rules.Clamp(Ceiling(h/1.62f),2,6);
                int stones = (int)Rules.Clamp(Ceiling(span/3.37f),1,10);
                float rise = (h-lip)/courses;
                foreach (int s in Sides)
                {
                    V p = basePoint+u*(s*span*.5f), end = p+Y*(h-lip), delta = v*(width*.5f);
                    Panel(p-delta,p+delta,end+delta,end-delta,s*u,0x475150,Matte,stone);
                    V inset = v*(width*.418f);
                    Panel(end-delta,end+delta,end+inset+Y*lip,end-inset+Y*lip,s*u,stone,Matte,0xac966e);
                }
                for (int j = 0; j < courses; j++)
                {
                    int count = stones+(j%2 == 1 && span > 3 ? 1 : 0);
                    float step = span/count;
                    for (int k = 0; k < count; k++)
                    {
                        V foot = basePoint+u*((k+.5f)*step-span*.5f)+Y*(j*rise);
                        float wear = Rules.Unit(key,(ulong)(2+j*16+k));
                        int c = Mix(0x43585a,stone,.27f+.76f*(j+1)/courses);
                        c = Tint(c,.851f+.31f*wear);
                        foreach (int s in Sides)
                        {
                            V q = foot+v*(s*width*.5f);
                            V x = u*(step*.5f), y = Y*rise;
                            Panel(q-x,q+x,q+x+y,q-x+y,s*v,Tint(c,.744f),Matte,c);
                        }
                    }
                }
                for (int k = 0; k < stones; k++)
                {
                    V p = crown+u*(k*span/stones-span*.5f);
                    V q = crown+u*((k+1)*span/stones-span*.5f);
                    float wear = Rules.Unit(key,(ulong)(200+k));
                    int c = Mix(0xbca17f,0x7e8058,wear);
                    V outer = v*(width*.5f), inner = v*(width*.418f);
                    foreach (int s in Sides)
                        Panel(p+outer*s,q+outer*s,q+inner*s+Y*lip,p+inner*s+Y*lip,s*v,
                              Tint(c,.74f),Matte,c);
                    Panel(p-inner+Y*lip,q-inner+Y*lip,q+inner+Y*lip,p+inner+Y*lip,Y,c,Matte);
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
