using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A second band of lights above the market diners, matched
        // to the glazed front and flank bays of the high hall.
        void HighLights(Interior room, float eave, int frame)
        {
            V door = At(room.Door,room.Sill), n = At(room.Outward,0), u = V.Cross(Y,n);
            float w = room.HalfWidth, d = room.Depth*.5f;
            V centre = door-n*d;
            foreach (int s in Sides)
            {
                V wall = centre+u*(s*(w-.207f));
                Light(door+u*(s*(w+Interior.HalfOpening)*.5f)-n*.207f,-n);
                foreach (int r in Sides) Light(wall+n*(r*d*.5f),-u*s);
                V post = wall+n*(s*d*.214f);
                V tie = post+Y*(eave-.164f);
                V spring = post+Y*2.345f;
                // The plate reaches the end walls. The offset truss can
                // land anywhere along it without shifting its joinery.
                Batten(wall+Y*2.345f,n*(room.Depth-.34f),Y*.173f,-u*(s*.137f),frame);
                if (room.Loft.Built)
                {
                    // A short knee above standing room clears heads on the
                    // bunks and a loaded shoulder on the stairs.
                    Beam(tie-Y*.51f,tie-u*(s*.568f),.105f,frame);
                    continue;
                }
                Beam(spring,tie-u*(s*1.59f),.142f,frame);
                Beam(spring+Y*.368f,tie-u*(s*.568f),.067f,Oak);
            }

            void Light(V wall, V facing)
            {
                V edge = V.Cross(Y,facing)*.397f;
                V foot = wall+Y*(room.UpperLight-.4925f);
                V top = foot+Y*.985f;
                foreach (int k in Sides)
                {
                    V side = edge*k;
                    Panel(foot,foot+side,top+side,top,facing,0x597688,Matte,0xd4e5ec);
                    V head = top+side, sill = foot+side;
                    Panel(sill,sill+side*.19f,head+side*.19f,head,facing,frame,Wood,Oak);
                    V rail = k < 0 ? foot : top;
                    Panel(rail-edge*1.19f,rail+edge*1.19f,rail+edge*1.19f+Y*(k*.082f),
                          rail-edge*1.19f+Y*(k*.082f),facing,frame,Wood,Oak);
                }
                V bar = foot+facing*.014f;
                V upright = edge*.065f;
                Panel(bar-upright,bar+upright,bar+upright+Y*.985f,bar-upright+Y*.985f,facing,frame,Wood);
            }
        }


        // Set the trestle and both benches on a woven rush mat. The
        // denser binding is replaced on the trampled long edges first.
        void WovenMat(V centre, V along, V across, float length, bool seats, int dye, float wear)
        {
            V a = centre+Y*.008f, u = along*(length*.5f+.317f);
            float half = seats ? 1.232f : .814f;
            V end = across*half;
            int field = Mix(dye,0x765636,.21f+wear*.25f);
            int faded = Mix(0xf5b561,0xb28d53,.60f*wear);
            Panel(a-end-u,a-end+u,a+end+u,a+end-u,Y,field,Cloth,Mix(field,Pitch,.29f));
            foreach (int s in Sides)
            {
                V edge = a+end*(s*.923f)+Y*.002f;
                V inward = across*(s*.065f);
                Panel(edge-u,edge+u,edge+u-inward,edge-u-inward,Y,Hemp,Cloth,faded);
                V hem = a+u*(s*.932f)+Y*.002f;
                V band = along*(s*.121f);
                Panel(hem-end*.84f,hem+end*.84f,hem+end*.84f-band,hem-end*.84f-band,Y,
                      faded,Cloth,Tint(dye,.75f));
            }
        }

        // The island's staple is picked out in undyed wool. A fishing
        // fleet, a mill with a grain supply and a port living on biscuit
        // keep different tapestries on the wall behind the serving end.
        void WallHanging(Interior room, float eave, int dye, MarketPack supply)
        {
            V n = -At(room.Table.Face,0), u = V.Cross(Y,n);
            V middle = At(room.Door-room.Outward*(room.Depth*.5f),room.Sill);
            float width = Min(.81f,room.Depth*.25f-.92f);
            float height = Min(3.12f,eave-.18f);
            V head = middle-n*(room.HalfWidth-.33f)+Y*height;
            if (room.Loft.Built)
            {
                width = .615f;
                var loft = room.Loft;
                head = At(loft.At(loft.StairX-InnLoft.Stringer-.105f,InnLoft.Head-.769f),room.Sill+height);
                foreach (int s in Sides)
                {
                    V peg = head+u*(width*s)-n*.083f;
                    Beam(peg,peg-Y*1.40f,.061f,Teak);
                }
            }
            Beam(head-u*(width+.086f),head+u*(width+.086f),.058f,Oak);
            V side = u*width, foot = head-Y*(height-1.16f)+n*.049f;
            V pin = head-Y*.05f+n*.016f;
            foreach (int s in Sides)
            {
                V peg = head+side*s;
                Beam(peg,peg-n*.163f,.045f,Umber);
                V lo = foot+side*s-Y*.082f, hi = pin+side*s;
                V band = side*(s*.105f);
                Panel(foot,lo-band,hi-band,pin,n,Tint(dye,.69f),Cloth,dye);
                Panel(lo-band,lo,hi,hi-band,n,Gold,Cloth,Linen);
                V trim = lo+n*.003f+Y*.137f;
                Panel(trim,foot+Y*.137f+n*.003f,foot+Y*.196f+n*.003f,trim+Y*.059f,n,Hemp,Cloth,Linen);
            }
            V knot = (head+foot)*.5f+n*.058f;
            V run = side*.684f;
            float scale = Min(.52f,(height-1.16f)*.26f);
            V rise = Y*scale;
            if (supply == MarketPack.DriedFish)
            {
                foreach (int s in Sides)
                {
                    V c = knot+rise*(s*.54f);
                    V tip = c+run*s, tail = c-run*(s*.56f);
                    V back = c+rise*.416f;
                    V belly = c-rise*.368f;
                    Panel(tip,belly,tail,back,n,Gold,Cloth,Linen);
                    Tri(tail,c-run*s+rise*.337f,c-run*s-rise*.337f,n,Gold,Cloth,Linen);
                    V eye = c+run*(s*.51f)+n*.006f;
                    Tri(eye-u*.037f,eye+u*.037f,eye+Y*.063f,n,Pitch,Cloth);
                }
            }
            else if (supply == MarketPack.Flatbread)
            {
                Panel(knot-u*.031f-rise,knot+u*.031f-rise,knot+u*.031f+rise,knot-u*.031f+rise,n,Hemp,Cloth,Linen);
                for (int j = -1; j <= 1; j++)
                foreach (int s in Sides)
                {
                    V lower = knot+rise*(j*.55f-.14f);
                    Tri(lower+u*(s*.048f),lower+run*(s*.687f)+rise*.68f,lower+run*(s*.49f),
                        n,Gold,Cloth,Linen);
                }
            }
            else
            {
                V keel = knot-rise*.68f;
                Panel(keel-run,keel+run,keel+run*.58f-rise*.327f,keel-run*.58f-rise*.327f,n,Linen,Cloth,Gold);
                Tri(knot-rise*.55f,knot-run*.85f-rise*.55f,knot+rise,n,Linen,Cloth,Hemp);
                Tri(knot+rise*.74f,knot+run*.716f-rise*.55f,knot+u*.036f-rise*.55f,n,Gold,Cloth,Hemp);
            }
        }

        // A free-standing folding screen backs the public side of
        // the bed. Project the pleats into the same closed footprint.
        void Booth(Interior room, int dye, int frame)
        {
            var screen = room.BedCurtain;
            V p = At(screen.Center,room.Floor), n = At(screen.Face,0);
            V side = V.Cross(Y,n)*(screen.Length*.5f-.038f);
            V top = p+Y*screen.Height;
            foreach (int s in Sides)
            {
                Beam(p+side*s,top+side*s,.074f,frame);
                V post = top+side*s-Y*.084f;
                V foot = p+side*s+Y*.119f;
                Panel(foot-n*.04f,foot+n*.04f,post+n*.04f,post-n*.04f,side*s,frame,Wood,Oak);
            }
            Beam(top-side-Y*.053f,top+side-Y*.053f,.077f,Oak);
            Beam(p-side+Y*.115f,p+side+Y*.115f,.074f,Teak);
            V Pleat(int i) => p+side*((i-4)*.25f)+n*((i%2)*.061f-.03f);
            for (int i = 0; i < 8; ++i)
            {
                V a = Pleat(i), b = Pleat(i+1);
                V high = Y*(screen.Height-.056f);
                foreach (int s in Sides)
                    Panel(a+Y*.116f,b+Y*.116f,b+high,a+high,n*s,Mix(dye,Pitch,.51f),Cloth,
                          Mix(dye,Hemp,.32f));
            }
        }
    }
}
