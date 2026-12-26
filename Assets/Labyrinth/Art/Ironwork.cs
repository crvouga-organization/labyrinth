using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The mortar bed covers the plank seams. Keep the flags within
        // 4 mm of the sole, including at the edges of the public aisle.
        void Setts(in ServiceBay bay)
        {
            var pave = bay.Paving;
            V p = At(pave.Center,bay.Floor+.002f);
            V n = At(pave.Face,0), u = V.Cross(Y,n);
            V along = u*pave.Length, across = n*pave.Depth;
            V corner = p-(along+across)*.5f;
            Panel(corner,corner+along,corner+along+across,corner+across,Y,0x3c3227,Fired);
            for (int row = 0; row < 5; ++row)
            {
                V a = corner + across*(row*.20f) + Y*.002f;
                for (int col = 0; col < 4; ++col)
                {
                    V b = a+along*(col*.25f)+u*.004f+n*.004f;
                    V x = along*.25f-u*.008f, z = across*.20f-n*.008f;
                    V mid = b+.5f*(x+z);
                    float distance = V.Distance(mid,At(bay.Forge.Center,bay.Floor));
                    int rock = Mix(0x4b3129,0xb38965,System.MathF.Min(1,distance*.47f));
                    Panel(b,b+x,b+x+z,b+z,Y,Tint(rock,.9f+.046f*((row*2+col)%5)),Fired);
                }
            }
        }

        // A hand-cranked stone sinks into the trough. The castings
        // sit on oak cheeks, with the crank on the room side. The
        // driving hand has left the handle so the stone stays at rest.
        void SharpeningBench(in Interior room)
        {
            var service = room.Service;
            var bed = service.Grindstone;
            V n = At(bed.Face,0), u = V.Cross(Y,n);
            V p = At(bed.Center,room.Floor);
            V top = p+Y*bed.Height;
            V hub = At(service.Spindle,room.Floor+ServiceBay.SpindleHeight);
            V side = u*(bed.Length*.5f), end = n*(bed.Depth*.5f);
            const int grit = 0xa69981, damp = 0x746d62;
            foreach (int sign in Sides)
            {
                V edge = side*sign;
                foreach (int face in Sides)
                {
                    V at = p+edge*.85f+end*(face*.73f);
                    Slab(at+Y*.253f,u*.121f,Y*.506f,n*.11f,Teak);
                }
                Slab(top+edge*.947f-Y*.139f,u*.08692f,Y*.278f,2*end,Oak);
                Slab(top+end*(sign*.92f)-Y*.139f,2*side,Y*.278f,n*.0696f,Teak);
                V rim = hub+n*(.157f*sign);
                Slab(rim-Y*.214f,u*.154f,Y*.506f,n*.086f,Oak);
                Slab(rim,u*.124f,Y*.112f,n*.107f,Iron,Metal);
            }
            Slab(top-Y*.283f,2*side,Y*.059f,2*end,Pitch);
            V water = top-Y*.0495f;
            V x = side*.894f, z = end*.84f;
            Panel(water-x-z,water+x-z,water+x+z,water-x+z,Y,0x6b98a0,StillWater);
            Spar(hub-n*.077f,hub+n*.077f,ServiceBay.WheelRadius,ServiceBay.WheelRadius,grit,Matte,14);
            Spar(hub-n*.241f,hub+n*.289f,.038f,.038f,Iron,Metal,7);
            foreach (int sign in Sides)
                Spar(hub+n*(sign*.076f),hub+n*(sign*.116f),.108f,.067f,damp,Metal,7);
            V pin = hub+n*.282f, grip = pin-u*.209f-Y*.106f;
            Beam(pin,grip,.047f,Iron,Metal);
            Spar(grip-n*.013f,grip+n*.146f,.035f,.04f,Oak,Wood,6);

            // An iron rest supports the blade just short of the rim.
            V rest = hub+u*(ServiceBay.WheelRadius+.075f);
            Slab(rest-Y*.097f,u*.066f,Y*.213f,n*.157f,Teak);
            Slab(rest+Y*.023f,u*.143f,Y*.048f,n*.242f,Iron,Metal);
        }
    }
}
