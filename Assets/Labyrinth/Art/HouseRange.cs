using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Closing stock and crockery sit on the short end. The cooking
        // end stands on a stone plinth and takes a lidded iron pot. No
        // invented glow or live fire in an unattended house.
        void Cookstove(Interior room, float eave, int dye, float wear)
        {
            V n = At(room.Cupboard.Face,0), u = V.Cross(Y,n)*room.RangeSide;
            V basePoint = At(room.RangeCenter,room.Floor);
            V side = u*Interior.RangeWidth, front = n*room.Cupboard.Depth;
            V hot = basePoint+Y*room.Cupboard.Height;
            int soot = Mix(0x6a5545,0x403833,.42f+.51f*wear);
            Slab(basePoint+Y*.082f,side,Y*.164f,front,0x83694d,Matte);
            Slab(basePoint+Y*.422f,side*.894f,Y*.529f,front*.87f,soot,Metal);
            Slab(hot-Y*.031f,side,Y*.062f,front,Iron,Metal);
            V door = basePoint+n*.231f+Y*.446f;
            Slab(door,side*.78f,Y*.286f,n*.023f,0x9d7245,Matte);
            V plate = door+n*.013f;
            V l = side*.327f;
            Panel(plate-l-Y*.101f,plate+l-Y*.101f,plate+l+Y*.101f,plate-l+Y*.101f,n,Pitch,Metal,soot);
            Slab(plate+l+n*.011f,u*.093f,Y*.041f,n*.026f,0xca9359,Matte);

            V pipe = At(room.Flue,hot.Y);
            V exit = At(room.Flue,room.Sill+eave);
            Spar(pipe,exit,.066f,.066f,soot,Metal,7,false);
            foreach (V collar in new[] { pipe,exit-Y*.054f })
                Spar(collar,collar+Y*.054f,Interior.PipeWidth*.5f,Interior.PipeWidth*.5f,Iron,Metal,7,false);
            Turn(hot+n*.048f-u*.066f,Fired,7,(0,.095f,soot),(.109f,.14f,0x885137),
                 (.155f,.124f,0xb97846),(.169f,.136f,dye),(.212f,.028f,0xb58251));
        }

        // Carry the same pipe straight through to a rain hood. A round
        // flashing can straddle two slopes. Seat its skirt on whichever
        // plane is lower there, using the actual hip cut and roof cover.
        void StovePipe(Interior room, V ridge, float ceiling, V side, V run, float slope, float rise,
                       float back, float front, float full, RoofCover cover)
        {
            float bed = cover == RoofCover.Thatch ? StrawDepth : cover == RoofCover.Clay ? .085f : .051f;
            V crown = At(room.Flue,ridge.Y+bed);
            V Skin(V p)
            {
                float z = V.Dot(p-ridge,run);
                float hip = z < 0 ? back : front;
                float fall = Abs(V.Dot(p-ridge,side))*slope;
                if (Abs(z) > hip && hip < full)
                    fall = Max(fall,(Abs(z)-hip)*rise/(full-hip));
                return p-Y*fall;
            }

            V root = Skin(crown), neck = root+Y*.327f;
            V mouth = crown+Y*.412f;
            V basePoint = At(room.Flue,ceiling);
            Spar(basePoint,mouth,.066f,.066f,Iron,Metal,7,false);
            for (int i = 0; i < 8; i++)
            {
                V a = Rad(i*Tau/8), b = Rad((i+1)*Tau/8);
                V lo = Skin(crown+a*.265f), hi = Skin(crown+b*.265f);
                Panel(lo,hi,neck+b*.092f,neck+a*.092f,Y,0x69584a,Metal,Copper);
            }
            Spar(neck-Y*.021f,neck+Y*.069f,.101f,.073f,Brass,Metal,7,false);
            Spar(mouth-Y*.064f,mouth,.09f,.099f,Pitch,Metal,7,false);
            foreach (int s in Sides)
                Slab(mouth+side*(s*.074f)+Y*.052f,side*.022f,Y*.131f,run*.029f,Iron,Metal);
            Turn(mouth+Y*.081f,Metal,7,(0,.174f,Iron),(.039f,.174f,Iron),(.14f,.018f,Copper));
        }
    }
}
