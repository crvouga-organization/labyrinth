using Labyrinth.Contracts;
using static System.MathF;
using Ship = Labyrinth.Contracts.ShipLayout;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Fixed joinery stays in the ship's frame, including the window
        // seat, table and the wall beside the open sliding door.
        static V PlaceOnBoard(V hull, in Ship.Piece p) => hull + At(p.Center, p.Bottom);

        void Stock(V hull, in Ship.Piece p, int color)
        {
            float h = p.Top - p.Bottom;
            Box(PlaceOnBoard(hull,p) + Y*(h*.5f), p.Half.X*2, h, p.Half.Z*2, color);
        }

        void Cabin(V o)
        {
            const float z = Ship.CabinFore, aft = Ship.CabinAft;
            const float span = Ship.CabinSide, l = Ship.JambL, r = Ship.JambR;
            const int sea = 0x38625d, rail = 0x77412f;
            foreach (var p in Ship.Pieces)
                if (p.Kind == Ship.Part.Cabin) Stock(o,p,sea);

            // Bent beams butt against a fore-and-aft king plank. The
            // soffit closes the joint between the camber and the walls.
            V top = o + Z*((aft+z)*.5f);
            float length = z-aft+.37f;
            Box(top+Y*2.329f,2*span-.16f,.028f,z-aft,0x9b8668);
            for (int i = -8; i < 8; ++i)
            {
                V Crown(int k) => top+X*(k*(span+.154f)/8)+Y*(2.657f-.0051f*k*k);
                V a = Crown(i), b = Crown(i+1);
                Slab((a+b)*.5f,b-a,Y*.12f,Z*length,i is -8 or 7 ? rail : Tint(0x863e2f,1+.033f*(i%3)));
                foreach (int s in Sides)
                {
                    V end = Z*(length*.5f*s);
                    V u = a+end-Z*(.118f*s), v = b+end-Z*(.118f*s);
                    Panel(u,v,new V(v.X,o.Y+2.315f,v.Z),new V(u.X,o.Y+2.315f,u.Z),Z*s,sea,Wood,Pine);
                    Beam(a+end,b+end,.093f,0x9d5036);
                    Beam(a+end+Z*(s*.045f),b+end+Z*(s*.045f),.025f,Brass,Metal);
                }
            }
            foreach (int s in Sides)
            {
                V side = top+X*(s*(span+.013f));
                Box(side+Y*.142f,.082f,.284f,z-aft+.035f,Umber);
                Box(side+Y*2.238f,.135f,.156f,z-aft+.153f,Teak);
                Box(side+Y*.91f,.099f,.071f,z-aft+.036f,Gold,Metal);
                for (int n = 0; n <= 4; ++n)
                {
                    V post = side+Z*((n-2)*(z-aft-.12f)*.25f);
                    Box(post+Y*1.154f,.106f,2.30f,.118f,Teak);
                    Box(post+Y*.26f,.139f,.235f,.174f,rail);
                    if (n == 1 || n == 3) Scuttle(post+Y*1.522f+X*(s*.045f),X*s);
                }
            }

            // A pair of transom lights opens a view back to the sea.
            V stern = o+Z*Ship.Transom;
            foreach (float h in new[] { Ship.Sill, Ship.Mullion })
                Box(stern+Y*h,span*2+.08f,.116f,.24f,Teak);
            for (int i = -4; i <= 4; ++i)
            {
                V bar = stern+X*(i*Ship.Window*.25f)+Y*((Ship.Sill+Ship.Mullion)*.5f);
                Box(bar,i%4 == 0 ? .086f : .033f,Ship.Mullion-Ship.Sill,.082f,i%4 == 0 ? Teak : 0xbda67b);
            }
            Box(stern+Y*1.51f,Ship.Window*2,.034f,.043f,0xbda67b);

            // Iron hangers take the weight of the door above the opening.
            V face = o+Z*(z+.027f);
            foreach (float x in new[] { l-.032f,r+.032f })
            {
                V jamb = face+X*x;
                Box(jamb+Y*1.08f,.10f,2.16f,.16f,Teak);
                Box(jamb+Y*.18f,.156f,.36f,.20f,Copper,Metal);
            }
            Box(face+Y*2.174f,span*2,.132f,.104f,Teak);
            Box(face+Z*.097f+Y*2.19f,3.328f,.069f,.05f,Iron,Metal);
            V door = face+X*(r+.107f)+Z*.076f;
            float width = r-l;
            for (int i = 0; i < 9; ++i)
                Box(door+X*((i+.5f)*width/9)+Y*1.068f,width/9-.007f,2.062f,.058f,Tint(Teak,.84f+.062f*(i%4)));
            foreach (int s in Sides)
            {
                V stile = door+X*(width*(.5f+.435f*s));
                Box(stile+Y*1.067f+Z*.045f,.108f,2.076f,.047f,rail);
                Box(stile+Y*2.093f+Z*.072f,.045f,.26f,.047f,Iron,Metal);
                Spar(stile+Y*2.188f+Z*.06f,stile+Y*2.188f+Z*.126f,.052f,.052f,Brass,Metal);
                Box(door+X*(width*.5f)+Z*.052f+Y*(1.055f+s*.84f),width,.105f,.067f,rail);
            }
            Beam(door+X*.192f+Y*.28f+Z*.046f,door+X*(width-.2f)+Y*1.83f+Z*.046f,.111f,rail);
            V grip = door+X*.182f+Y*1.012f+Z*.099f;
            Spar(grip-Z*.082f,grip,.047f,.046f,Gold,Metal);
            Hoop(grip-Y*.066f,X,Y,.069f,.013f,Gold,Metal,10);
            V hook = face+X*(-1.665f)+Y*2.081f;
            Beam(hook,hook+Z*.284f,.037f,Iron,Metal);
            Beam(hook-Y*.21f,hook+Z*.236f,.024f,Iron,Metal);
            Lantern(hook+Z*.241f-Y*.436f,.72f);
        }

        void Scuttle(V p, V n)
        {
            Spar(p-n*.014f,p+n*.043f,.257f,.249f,0x1e393c,Metal,12);
            Hoop(p+n*.041f,Y,Z,.229f,.038f,Brass,Metal,14);
            foreach (int s in Sides)
                Beam(p+n*.079f+Y*(s*.074f)-Z*.196f,p+n*.079f+Y*(s*.074f)+Z*.196f,.021f,Gold,Metal);
        }

        void Helm(V p)
        {
            // A wheel set over the steering drum. Two chains descend into
            // the box and a pale binding marks the spoke for amidships.
            Box(p+Y*.083f,.79f,.166f,.49f,Teak);
            Box(p+Y*.446f,.61f,.791f,.41f,Pine);
            Box(p+Y*.778f,.69f,.09f,.47f,Teak);
            V center = p+Y*.944f+Z*.183f;
            Spar(center-Z*.382f,center,.193f,.193f,Umber,Wood,12);
            for (int i = 0; i < 5; ++i)
                Hoop(center-Z*(.106f+.035f*i),X,Y,.201f,.018f,Hemp,Rope,12);
            foreach (int side in Sides)
            {
                V line = center+X*(side*.202f)-Z*(.17f+side*.071f);
                Spar(line,line-Y*.26f,.017f,.017f,Hemp,Rope,6);
            }
            Spar(center-Z*.046f,center+Z*.116f,.139f,.103f,Copper,Metal,14);
            Spar(center+Z*.116f,center+Z*.123f,.071f,.07f,Gold,Metal,8);
            Hoop(center,X,Y,.418f,.052f,0x82472e,Wood,32);
            Hoop(center+Z*.039f,X,Y,.425f,.015f,Gold,Metal,32);
            for (int i = 0; i < 8; ++i)
            {
                V r = Y*Cos(i*Tau/8)+X*Sin(i*Tau/8);
                Spar(center+r*.114f,center+r*.395f,.038f,.02f,Oak);
                Spar(center+r*.38f,center+r*.48f,.034f,.036f,Copper,Metal);
                Spar(center+r*.477f,center+r*.595f,.024f,.041f,i == 0 ? Linen : Oak);
                Spar(center+r*.59f,center+r*.616f,.041f,.032f,Brass,Metal);
            }
        }

        // A navigation table with the chart held open by the dividers and
        // a lipped, gimballed compass. No island or destination is indicated.
        void ChartTable(V p, Point half, float high)
        {
            V top = p+Y*high;
            foreach (int side in Sides)
            {
                V bank = p+X*(side*(half.X-.25f));
                Box(bank+Y*(high*.5f),.46f,high-.084f,half.Z*1.85f,Umber);
                for (int i = 0; i < 3; ++i)
                {
                    V drawer = bank+Z*half.Z+Y*(.19f+.227f*i);
                    Box(drawer,.41f,.217f,.085f,Teak);
                    Spar(drawer,drawer+Z*.066f,.026f,.031f,Gold,Metal);
                }
                Box(top+X*(side*(half.X-.02f)),.04f,.064f,half.Z*2,Teak);
            }
            Box(top-Y*.046f,half.X*2,.092f,half.Z*2,Oak);
            Box(top-Z*(half.Z-.018f),half.X*2,.086f,.038f,Teak);
            V chart = top-X*.08f+Y*.008f;
            Box(chart,1.025f,.009f,.57f,Linen,Matte);
            foreach (int side in Sides)
                Spar(chart+X*(side*.51f)+Y*.025f-Z*.286f,chart+X*(side*.51f)+Y*.025f+Z*.286f,.035f,.035f,0xd8bf91,Matte,9);
            for (int k = -3; k <= 3; ++k)
            {
                V at = chart+X*(k*.118f)+Y*.0051f;
                Panel(at-X*.0015f-Z*.25f,at+X*.0015f-Z*.25f,at+X*.0015f+Z*.25f,at-X*.0015f+Z*.25f,Y,0x99886b);
            }
            V rose = chart-X*.242f+Y*.006f;
            for (int i = 0; i < 16; ++i)
            {
                V r = Rad(Tau*i/16f), d = V.Cross(Y,r);
                V end = rose+r*(i%4 == 0 ? .203f : i%2 == 0 ? .142f : .088f);
                Tri(rose-r*.008f,rose+r*.042f-d*.03f,end,Y,0x8b4b35);
                Tri(rose+r*.042f,rose+r*.042f+d*.027f,end,Y,0x385359);
            }
            V hinge = chart+X*.214f+Y*.023f+Z*.139f;
            Spar(hinge-Y*.014f,hinge+Y*.013f,.027f,.027f,Copper,Metal);
            foreach (int side in Sides)
                Beam(hinge,hinge-Z*.31f+X*(side*.142f),.014f,Brass,Metal);
            V compass = top+X*.884f+Y*.028f+Z*.027f;
            Box(compass,.445f,.055f,.446f,Pine);
            Spar(compass,compass+Y*.123f,.173f,.199f,Brass,Metal,16);
            V needle = compass+Y*.124f;
            Spar(needle,needle+Y*.008f,.176f,.176f,Linen,Matte,16);
            Hoop(needle,X,Z,.185f,.022f,Gold,Metal,18);
            V pole = Rad(.47f);
            foreach (int s in Sides)
                Tri(needle+Y*.009f-X*.027f,needle+Y*.009f+X*.027f,needle+Y*.009f+pole*(s*.149f),Y,s > 0 ? Red : Pine);
            Lantern(top-X*.984f,.77f);
        }

        void LogBooks(V p, Point half, float height)
        {
            foreach (int s in Sides)
                Box(p+Y*(height*.5f)+Z*(s*(half.Z-.027f)),half.X*2,height,.054f,Pine);
            Box(p-X*(half.X-.015f)+Y*(height*.5f),.03f,height,half.Z*2,Umber);
            for (int bay = 0; bay < 4; ++bay)
            {
                V shelf = p+Y*(.077f+bay*.39f);
                Box(shelf,half.X*2,.052f,half.Z*2,Teak);
                Box(shelf+X*half.X+Y*.066f,.027f,.118f,half.Z*2,Pine);
                if (bay == 0 || bay == 2)
                {
                    for (int n = 0; n < 7; ++n)
                    {
                        V end = shelf+Z*((n-3)*.183f)+Y*.119f;
                        Spar(end-X*.165f,end+X*.179f,.074f,.075f,n%3 == 1 ? Hemp : Linen,Cloth,8);
                        Spar(end+X*.176f,end+X*.18f,.04f,.04f,Umber,Wood,8);
                    }
                    continue;
                }
                for (int n = 0; n < 14; ++n)
                {
                    V book = shelf+Z*((n-6.5f)*.1f);
                    float h = .237f+.10f*Rules.Unit(73,(ulong)(n+bay*18));
                    int color = ((n+bay)%4) switch { 1 => Red, 2 => Pine, 3 => Jade, _ => Teak };
                    Box(book+Y*(.023f+h*.5f),.342f,h,.093f,color,Cloth);
                    Box(book+Y*h+X*.17f,.013f,.018f,.092f,Gold,Metal);
                }
            }
            Box(p+Y*(height-.032f),half.X*2+.052f,.064f,half.Z*2+.05f,Teak);
        }
    }
}
