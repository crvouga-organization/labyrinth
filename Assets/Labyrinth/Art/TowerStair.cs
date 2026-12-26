using Labyrinth.Contracts;
using static Labyrinth.Contracts.LightStation;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static float LightLevel(int row) => 4.01f + row*3.08f;

        // Pierce both the plaster and the tapered outside course. Behind
        // each glazed arch, splay the stone towards the stair for daylight.
        void StairLight(V p, V l, V r, V n, float baseY, float topY, float y)
        {
            float sill = y-.545f, head = y+.35f, cos = Cos(PI/Faces);
            V u = V.Cross(Y,n);
            float Out(float h) => QuayFitting.ShaftRadius(h);
            V A(V ray, float h, bool inside) => p+Y*h+ray*(inside ? Bore : Out(h));
            V B(int sign, float h, bool inside) => A(n*cos,h,inside) + u*(sign*(inside ? .218f : .19f));
            for (int i = 0; i < 2; ++i)
            {
                bool inner = i == 0;
                V normal = inner ? -n : n;
                int color = inner ? 0x99866f : y > 5.1f && y < 9.35f ? 0xded8c7 : 0x934638;
                void Strip(float a, float b) =>
                    Panel(A(l,a,inner),A(r,a,inner),A(r,b,inner),A(l,b,inner),normal,color);
                Strip(baseY,sill);
                Strip(head,topY);
                foreach (int s in Sides)
                {
                    V ray = s < 0 ? l : r;
                    Panel(A(ray,sill,inner),A(ray,head,inner),B(s,head,inner),B(s,sill,inner),normal,color);
                }
            }
            foreach (int s in Sides)
                Panel(B(s,sill,true),B(s,sill,false),B(s,head,false),B(s,head,true),-s*u,0x887462);
            Panel(B(-1,sill,true),B(1,sill,true),B(1,sill,false),B(-1,sill,false),Y,0xc7ae86);
            Panel(B(-1,head,true),B(1,head,true),B(1,head,false),B(-1,head,false),-Y,0x69554a);
        }

        // The painted cone stops at the sill on the sea side. Standing at
        // the last landing, a keeper can see the approach and the shallows.
        void WatchWall(V p, V l, V r, V n, bool opening, bool pierced, V sea)
        {
            const float y = 11.475f, sill = Watch + .765f, head = LightStation.Crown - .127f;
            const int lime = 0xb6a384, shade = 0x807466;
            V In(V ray, float h) => p + ray * Bore + Y*h;
            V Out(V ray, float h) => p + ray * QuayFitting.ShaftRadius(h) + Y*h;
            if (!pierced)
                Panel(In(l,LightStation.Soffit),In(r,LightStation.Soffit),In(r,y),In(l,y),-n,shade,Matte,lime);
            if (!opening)
            {
                Panel(In(l,y),In(r,y),In(r,LightStation.Crown),In(l,LightStation.Crown),-n,lime,Matte,shade);
                return;
            }
            Panel(In(l,y),In(r,y),In(r,sill),In(l,sill),-n,lime);
            Panel(Out(l,y),Out(r,y),Out(r,sill),Out(l,sill),n,0xded8c7);
            Panel(In(l,sill),In(r,sill),Out(r,sill),Out(l,sill),Y,Oak,Wood);
            Panel(In(l,head),In(r,head),In(r,LightStation.Crown),In(l,LightStation.Crown),-n,Umber,Wood);
            Panel(Out(l,head),Out(r,head),Out(r,13.61f),Out(l,13.61f),n,Iron,Metal);
            Panel(In(l,head),In(r,head),Out(r,head),Out(l,head),-Y,Oak,Wood);
            Beam(In(l,sill),In(r,sill),.075f,Teak);
            Beam(Out(l,sill),Out(r,sill),.061f,Iron,Metal);
            foreach (V u in new[] { l, r })
            {
                // Span the narrowest seam facing the anchorage with a
                // single light. The mullions either side carry the head.
                if (V.Dot(u,sea) >= Cos(PI/Faces)) continue;
                Beam(In(u,sill),In(u,head),.046f,Pine);
                Beam(Out(u,sill),Out(u,head),.038f,Iron,Metal);
            }
        }

        void TowerStair(V p)
        {
            // The round foot is backed by the compacted bank. The iron
            // spindle hangs from the beams and clears the oil store.
            V floor = p + Y * LightStation.Floor;
            Spar(floor-Y*.71f,floor,Rim+.04f,Rim+.04f,0x8d8170,Matte,Faces);
            Spar(p+Y*1.995f,p+Y*LightStation.Crown,Core,Core,0x493e35,Wood,12);
            Spar(p+Y*LightStation.Crown,p+Y*(LightStation.Crown+.11f),1.43f,1.43f,Umber,Wood,Faces);
            for (int j = 0; j <= Turns; ++j)
            {
                float y = j == 0 ? 2.01f : Watch - (Turns-j)*LightStation.Pitch - .117f;
                Spar(p+Y*y,p+Y*(y+.064f),Core+.018f,Core+.018f,Iron,Metal,12,false);
            }
            // Close the open end of the landing. The other end leads
            // down the stair. Keep the rail below the seaward panes.
            V landing = p + Y*Watch;
            for (int j = 0; j < Posts; j++)
            {
                V at = landing + At(LightStation.Post(j),0);
                Beam(at,at+Y*Hand,PostRadius*2,Iron,Metal);
            }
            V end = At(Radial(Landing),0);
            Beam(landing + end*Core + Y*Hand,landing + end*Rim + Y*Hand,.069f,Teak);
            for (int i = 0; i < Steps + Landing; i++)
            {
                V u = At(Radial(i),0), v = At(Radial(i+1),0);
                float h = Nosing(i);
                V foot = p+Y*h;
                V a = foot+u*Core, b = foot+u*Rim, c = foot+v*Rim, d = foot+v*Core;
                V down = Y*LightStation.Slab;
                // A tapered iron seat runs under the outer edge and into
                // the masonry. The concealed top and back need no faces.
                V inner = foot + (u+v)*.5f*(Rim-.17f) - down;
                V outer = foot + (u+v)*.5f*(Rim+.102f) - down;
                Panel(b,c,c-down,b-down,u+v,Iron,Metal);
                V tang = V.Normalize(v-u)*.033f, toe = outer - Y*.12f;
                Tri(inner-tang, outer-tang, toe-tang, -tang, Iron, Metal);
                Tri(inner+tang, outer+tang, toe+tang, tang, Iron, Metal);
                Panel(inner-tang,inner+tang,toe+tang,toe-tang,-Y,Iron,Metal);
                int cut = i < Steps ? (i%2 == 0 ? Teak : Oak) : Pine;
                Panel(a,b,c,d,Y,cut,Wood);
                Panel(a-down,b-down,c-down,d-down,-Y,Umber,Wood);
                if (h < 2.1f) Panel(a,d,d-down,a-down,-u,Iron,Metal);
                Panel(a,b,b-down,a-down,V.Cross(Y,u),Iron,Metal);
                Panel(c,d,d-down,c-down,-V.Cross(Y,v),Iron,Metal);
                if (i >= Steps) continue;
                int trim = i%PerTurn == 0 ? Brass : 0x99724c;
                V f = V.Cross(Y,u), lip = f*.009f, top = Y*.009f;
                Panel(a+lip+top,b+lip+top,b-lip+top,a-lip+top,Y,trim,Metal);
                Panel(a+lip+top,b+lip+top,b+lip-top,a+lip-top,f,trim,Metal);
                Panel(a-lip+top,b-lip+top,b-lip-top,a-lip-top,-f,trim,Metal);
                // The rail is jointed at the same height on successive
                // treads, including the last turn into the watch room.
                V hold = p+u*(Bore-.09f)+Y*(h+.77f);
                V next = p+v*(Bore-.09f)+Y*(h+.77f+Rise);
                Beam(hold,next,.055f,Teak);
                if (i%2 == 0) Spar(hold,hold+u*.103f,.028f,.033f,Iron,Metal,4,false);
            }
        }
    }
}
