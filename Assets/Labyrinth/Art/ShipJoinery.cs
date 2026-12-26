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
                // Flat cotton binding follows the bolster panels. A
                // full torus hid most of its faces inside the cushion.
                foreach (int side in Sides)
                {
                    V band = head+X*(side*.263f);
                    Spar(band-X*.009f,band+X*.009f,ShipBerth.Radius+.004f,ShipBerth.Radius+.004f,Hemp,Cloth,12,false);
                }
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

        // Benches double as sea chests, with a lip to keep the
        // cushion in place and a brass hasp on the inboard face.
        void SeaChest(V p, Point half, float high)
        {
            V forward = p.X > harbor.Ship.X ? -X : X;
            int dye = p.X > harbor.Ship.X ? 0x496f77 : 0x874736;
            V top = p+Y*high;
            Box(p+Y*.177f,2*half.X-.025f,.354f,2*half.Z-.035f,Pine);
            foreach (int s in Sides)
            {
                V end = p+Z*((half.Z-.027f)*s);
                Box(end+Y*.178f,2*half.X,.356f,.045f,Teak);
                V strap = p+Z*(s*.281f)+forward*(half.X-.012f);
                Box(strap+Y*.164f,.022f,.312f,.039f,Iron,Metal);
                foreach (float h in new[] { .054f,.261f })
                    Spar(strap+Y*h,strap+Y*h+forward*.016f,.013f,.012f,Brass,Metal,6);
            }
            Box(top-Y*.064f,half.X*2,.061f,half.Z*2,Oak);
            Box(top-Y*.019f,half.X*2-.022f,.038f,half.Z*2-.026f,dye,Cloth);
            Box(top-Y*.023f+forward*(half.X-.011f),.017f,.011f,half.Z*2-.028f,Hemp,Cloth);
            V catchPin = top-Y*.162f+forward*half.X;
            Box(catchPin,.021f,.136f,.091f,Brass,Metal);
            Hoop(catchPin+forward*.026f-Y*.012f,Y,Z,.041f,.008f,Gold,Metal,9);
        }

        // A dish turns over the rim and comes back towards the floor.
        // Keep one set of spokes all the way round. The signed change
        // of height gives the radial part of the outward normal, so a
        // descending return faces into the cup even at an odd side count.
        void Dish(V p, int mat, int count, params (float h, float r, int color)[] profile)
        {
            V a = Z;
            for (int i = 1; i <= count; ++i)
            {
                V b = i == count ? Z : Rad(i*Tau/count);
                var ring = profile[0];
                V foot = p+Y*ring.h;
                Tri(foot+a*ring.r,foot+b*ring.r,foot,-Y,ring.color,mat);
                for (int j = 1; j < profile.Length; ++j)
                {
                    var next = profile[j];
                    V axis = p+Y*next.h;
                    V outward = (a+b)*(.5f*(next.h-ring.h))+Y*(ring.r-next.r);
                    Panel(foot+a*ring.r,foot+b*ring.r,axis+b*next.r,axis+a*next.r,
                        outward,Tint(next.color,.84f),mat,next.color);
                    ring = next;
                    foot = axis;
                }
                Tri(foot+a*ring.r,foot+b*ring.r,foot,Y,ring.color,mat);
                a = b;
            }
        }

        void Mess(V p, Point half, float height)
        {
            V top = p+Y*height;
            // Cropped oilcloth between the fiddle rails. Two pale bands
            // follow the fold instead of running through the dishes.
            Box(top-Y*.041f,half.X*2,.082f,half.Z*2,Oak);
            Box(top+Y*.002f,.669f,.004f,half.Z*2-.083f,0x567278,Cloth);
            V back = p+Z*(half.Z+.086f);
            foreach (int side in Sides)
            {
                V foot = p+X*(side*(half.X-.147f));
                Beam(foot,foot+Y*(height-.08f),.09f,Teak);
                Beam(foot+Y*.22f,foot+Z*(half.Z-.038f)+Y*(height-.073f),.072f,Teak);
                Box(top+X*(side*(half.X-.024f)),.046f,.09f,half.Z*2,Teak);
                Box(top+Z*(side*(half.Z-.021f)),half.X*2,.09f,.044f,Teak);
                Box(top+X*(side*.294f)+Y*.005f,.031f,.002f,half.Z*2-.084f,0xd7bc7d,Cloth);
                V plate = top+X*(side*.515f)-Z*.061f;
                Dish(plate,Metal,14,(.0005f,.118f,Iron),(.028f,.175f,0x858780),(.033f,.177f,Iron),
                    (.037f,.172f,0xc0bcab),(.032f,.16f,Brass),(.008f,.104f,0xa29b87));
                V spoon = plate-Z*.205f;
                Spar(spoon+X*(side*.127f)+Y*.012f,spoon-X*(side*.075f)+Y*.016f,.011f,.007f,Brass,Metal,6);
                Dish(spoon-X*(side*.096f),Metal,8,(.0005f,.013f,Iron),(.014f,.039f,Brass),
                    (.017f,.035f,Copper),(.004f,.011f,Brass));
                V cup = top+X*(side*.614f)+Z*.241f;
                Dish(cup,Metal,9,(.0005f,.073f,Iron),(.133f,.081f,0x7b928a),(.143f,.084f,Copper),
                     (.149f,.079f,0xb7b393),(.145f,.072f,0x9c9b7c),(.095f,.067f,Pitch));
                Hoop(cup-X*(side*.117f)+Y*.079f,X,Y,.044f,.009f,Copper,Metal,10);
                // Shelf and fiddle rail hold a nested stack of spare
                // dinnerware on one side, a stoppered jug on the other.
                V shelf = back+X*(side*.767f)+Y*1.426f-Z*.148f;
                Box(shelf,.801f,.044f,.317f,Teak);
                Box(shelf+Y*.069f-Z*.137f,.789f,.086f,.029f,Oak);
                foreach (int s in Sides)
                {
                    V cleat = shelf+X*(s*.361f);
                    Box(cleat+Y*.062f,.055f,.192f,.293f,Pine);
                    Beam(cleat-Z*.09f,cleat+Z*.131f-Y*.218f,.044f,Oak);
                }
                if (side > 0)
                {
                    for (int i = 0; i < 4; ++i)
                        Dish(shelf-X*.117f+Y*(.022f+.026f*i),Metal,10,(0,.091f,Iron),
                            (.044f,.13f,0xc6b995),(.046f,.121f,Brass),(.011f,.083f,Iron));
                }
                else
                {
                    V jar = shelf+X*.131f+Y*.026f;
                    Turn(jar,Matte,12,(0,.087f,Umber),(.137f,.106f,0x914930),(.223f,.046f,Teak),
                        (.278f,.047f,0x9a614b),(.285f,.033f,0xc49b6a),(.311f,.034f,Hemp));
                    Hoop(jar-X*.097f+Y*.158f,X,Y,.072f,.016f,0x9e6a49,Matte,10);
                }
                V peg = back+X*(side*.919f)+Y*1.31f;
                Spar(peg,peg-Z*.101f,.02f,.027f,Gold,Metal,6);
                V pan = peg-Z*.079f-Y*.179f;
                Beam(pan,peg-Z*.079f+Y*.043f,.039f,Teak);
                Spar(pan,pan-Z*.061f,.119f,.149f,side<0 ? Copper : Iron,Metal,12);
                Hoop(pan-Z*.062f,Y,X,.149f,.012f,Brass,Metal,12);
            }
            V bowl = top+Z*.047f;
            Dish(bowl,Wood,12,(.005f,.105f,Umber),(.109f,.227f,Oak),(.155f,.241f,Teak),
                 (.161f,.217f,Hemp),(.052f,.126f,Teak));
            for (int i = 0; i < 6; ++i)
            {
                V fruit = bowl+Y*(i == 5 ? .137f : .063f)+Rad(Tau*i/5)*(i == 5 ? 0 : .126f);
                int c = i%2 == 0 ? 0xc48232 : 0x8c983e;
                Turn(fruit,Matte,8,(0,.03f,Tint(c,.7f)),(.064f,.071f,c),(.117f,.052f,Tint(c,1.13f)),(.131f,.014f,c));
                Spar(fruit+Y*.122f,fruit+Y*.151f+X*.012f,.005f,.004f,Teak,Wood,5);
            }
        }
    }
}
