using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The skipper and the crew use the same canvas and joinery.
        // The forecastle fits two benches of stacked box berths.
        void Berths(V p, Point half, int count)
        {
            int inward = p.X > harbor.Ship.X ? -1 : 1;
            V across = X*inward;
            int frame = count == 1 ? Teak : Pine;
            float span = half.X*2, length = half.Z*2;
            Box(p+Y*.128f,span,.256f,length,Umber);
            foreach (int side in Sides)
            {
                V end = p+Z*(side*(half.Z-.04f));
                float head = count == 2 ? 1.875f : .758f;
                Box(end+Y*(head*.5f),span,head,.08f,frame);
                Box(end+across*(half.X-.035f)+Y*(head*.5f),.086f,head,.092f,Teak);
                V drawer = p+Z*(side*(half.Z*.5f-.034f))+across*half.X+Y*.132f;
                Box(drawer,.042f,.192f,half.Z-.121f,frame);
                Spar(drawer,drawer+across*.051f,.029f,.032f,Gold,Metal);
            }

            for (int tier = 0; tier < count; ++tier)
            {
                float h = ShipBerth.Frame+tier*ShipBerth.Tier;
                V bunk = p+Y*h;
                Box(bunk,span,.141f,length-.11f,Teak);
                Box(bunk+Y*.141f,span-.089f,.151f,length-.185f,0xcdb895,Cloth);
                Box(bunk+across*(half.X-.034f)+Y*.063f,.071f,.254f,length-.103f,frame);
                Box(bunk+across*(half.X-.028f)+Y*.201f,.083f,.023f,length-.103f,Oak);
                V head = bunk+Y*ShipBerth.Bolster-Z*(half.Z-ShipBerth.Inset);
                // Rounded cotton bolster with end bindings.
                Spar(head-X*.317f,head+X*.317f,ShipBerth.Radius,ShipBerth.Radius,Linen,Cloth,12);
                foreach (int side in Sides)
                    Hoop(head+X*(side*.263f),Y,Z,.125f,.008f,Hemp,Cloth,12);
                int dye = count == 1 ? 0x84352b : (inward == 1) == (tier == 1) ? 0x386777 : 0x965039;
                V cloth = bunk+Y*ShipBerth.Cover;
                float wide = half.X-.053f, foot = half.Z-.12f;
                V Fold(int i, int j)
                {
                    float x = (i-4)*.25f, z = j/12f;
                    float edge = x*x*x*x;
                    float ripple = Sin(i*2.04f+z*3.7f+tier*1.14f)*.018f +
                                   Sin(j*1.91f-x*1.74f)*.022f;
                    return cloth+across*(x*wide)+Z*(-.391f+z*(foot+.391f)+.025f*(x*x-1))+
                           Y*((1-edge)*(ShipBerth.Loft+ripple) + (j == 0 ? .039f : 0));
                }
                for (int i = 0; i < 8; i++)
                for (int j = 0; j < 12; j++)
                {
                    int c = j is 1 or 10 ? Linen : j is 2 or 9 ? Tint(dye,1.31f) : dye;
                    Panel(Fold(i,j),Fold(i+1,j),Fold(i+1,j+1),Fold(i,j+1),Y,c,Cloth,Tint(c,.94f));
                }
                V rail = bunk+across*(half.X-.035f)+Y*.335f;
                foreach (int side in Sides)
                {
                    V toe = rail+Z*(side*(half.Z-.09f));
                    Beam(toe,toe-Z*(side*.611f),.069f,frame,Wood,.147f);
                    Box(toe-Z*(side*.571f)-Y*.079f,.066f,.21f,.079f,frame);
                }
            }

            if (count < 2) return;
            V ladder = p+across*(half.X+.041f)+Z*ShipBerth.Ladder;
            foreach (int side in Sides)
            {
                V rail = ladder+Z*(side*.186f);
                Spar(rail+Y*.132f,rail+Y*1.59f,.023f,.022f,Hemp,Rope,6);
                Spar(rail+Y*1.568f,rail+Y*1.568f-across*.112f,.027f,.029f,Brass,Metal,7);
            }
            for (int i=0; i<5; ++i)
            {
                V rung = ladder+Y*(.249f+i*.263f);
                Box(rung,.079f,.044f,.426f,Oak);
                foreach (int side in Sides)
                    Box(rung+Z*(side*.184f)-Y*.038f,.069f,.031f,.065f,Hemp,Cloth);
            }
            // Reefed privacy curtains leave the pillow and climbing
            // opening visible without hiding the occupant under a flat box.
            V rod = p+across*(half.X-.027f)+Y*1.863f;
            Spar(rod-Z*half.Z,rod+Z*half.Z,.019f,.019f,Brass,Metal,6);
            foreach (int side in Sides)
            {
                V top = rod+Z*(side*(half.Z-.088f));
                for (int fold = 0; fold < 8; ++fold)
                {
                    V Point(int n, int row)
                    {
                        float width = row == 1 ? .084f : row == 2 ? .26f : .39f;
                        float drop = row == 1 ? .43f : row == 2 ? .684f+.013f*Cos(n*1.4f) : 0;
                        return top+across*(.038f+.02f*(n%2)) - Z*(n*.125f*width*side)-Y*drop;
                    }
                    for (int row = 0; row < 2; ++row)
                        Panel(Point(fold,row),Point(fold+1,row),Point(fold+1,row+1),Point(fold,row+1),
                            across,(fold&1) == 0 ? 0xbba786 : 0xe2d6b8,Cloth);
                }
                Beam(top+across*.062f-Y*.43f,top+across*.062f-Y*.43f-Z*(side*.117f),.029f,Red,Cloth);
            }
        }

        // Raised fiddles retain the tin plates. The leaf folds against
        // the forward bulkhead when the crew need the space to change.
        void Mess(V p, Point half, float height)
        {
            V top = p+Y*height;
            Box(top-Y*.041f,half.X*2,.082f,half.Z*2,Oak);
            Box(top+Z*(half.Z-.035f)-Y*.142f,half.X*2,.212f,.089f,Umber);
            foreach (int side in Sides)
            {
                V foot = p+X*(side*(half.X-.147f));
                Beam(foot,foot+Y*(height-.08f),.09f,Teak);
                Beam(foot+Y*.22f,foot+Z*(half.Z-.038f)+Y*(height-.073f),.072f,Teak);
                Box(top+X*(side*(half.X-.024f)),.046f,.09f,half.Z*2,Teak);
                Box(top+Z*(side*(half.Z-.021f)),half.X*2,.09f,.044f,Teak);
                V plate = top+X*(side*.478f)-Z*.126f;
                Turn(plate,Metal,14,(.006f,.126f,Iron),(.03f,.176f,0x858780),(.036f,.171f,0xc0bcab),
                     (.011f,.108f,0xa29b87));
                V cup = top+X*(side*.663f)+Z*.18f;
                Turn(cup,Metal,9,(.003f,.073f,Pine),(.138f,.081f,0x7b928a),(.145f,.081f,0xb7b393),
                     (.143f,.07f,0x9c9b7c),(.101f,.06f,Pitch));
                Hoop(cup-X*(side*.079f)+Y*.079f,X,Y,.044f,.012f,Copper,Metal,9);
            }
            V bowl = top+Z*.091f;
            Turn(bowl,Wood,12,(.005f,.105f,Umber),(.109f,.227f,Oak),(.155f,.241f,Teak),
                 (.161f,.217f,Hemp),(.052f,.126f,Teak));
            for (int i = 0; i < 6; ++i)
            {
                V fruit = bowl+Y*(i == 5 ? .137f : .063f)+Rad(Tau*i/5)*(i == 5 ? 0 : .126f);
                int c = i%2 == 0 ? 0xc48232 : 0x8c983e;
                Turn(fruit,Matte,7,(0,.03f,Tint(c,.7f)),(.064f,.071f,c),(.117f,.052f,Tint(c,1.13f)),(.131f,.002f,c));
            }
        }
    }
}
