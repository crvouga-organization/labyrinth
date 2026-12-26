using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void Workbench(Residence h, Interior room, MarketRole role, int dye, float wear)
        {
            var bench = room.Bench;
            V n = At(bench.Face,0), u = V.Cross(Y,n);
            V top = At(bench.Center,room.Floor+bench.Height);
            V edge = u*(bench.Length*.5f);
            V toe = n*(bench.Depth*.5f);
            bool dressed = h.Work == Trade.Market || h.Work == Trade.Inn;
            int wood = dressed ? 0x9e5a32 : 0xb5794f;
            int frame = dressed ? Tint(dye,.79f) : Umber;
            // A heavy front rail takes the weight of a leaning body.
            // Hands polish the edge above it. The back stays dry and dark.
            foreach (int s in Sides)
            {
                V p = top+n*(s*.171f)-Y*.036f;
                Slab(p,edge*2,Y*.072f,n*.338f,s > 0 ? Mix(wood,0xe2ab6a,wear*.56f) : wood);
                V a = top+edge*s-u*(s*.118f)-Y*bench.Height;
                foreach (int k in Sides)
                {
                    V heel = a+n*(k*.267f);
                    Housed(heel,a+n*(k*.223f)+Y*(bench.Height-.067f),.086f,frame);
                }
                Slab(a+Y*.195f,n*.534f,Y*.094f,u*.058f,Teak);
            }
            Slab(top-Y*(bench.Height-.196f),edge*1.84f,Y*.072f,n*.077f,Umber);
            Slab(top-Y*.134f+n*.19f,edge*1.74f,Y*.142f,n*.082f,frame);
            Batten(top-Y*.054f+toe,edge*2,Y*.041f,n*.026f,wood);
            var seat = room.Seat;
            V centre = At(seat.Center,room.Floor+seat.Height);
            V plank = u*(seat.Length*.5f);
            int polish = Mix(Teak,0xf3b77a,wear*.71f);
            if (h.Residents == 1)
            {
                Spar(centre-Y*.059f,centre,.158f,.18f,polish,Wood,9);
                for (int j = 0; j < 3; ++j)
                {
                    V leg = Rad(j*Tau/3);
                    Beam(centre+leg*.154f-Y*seat.Height,centre+leg*.11f-Y*.048f,.047f,frame);
                }
            }
            else
            {
                Slab(centre-Y*.032f,plank*2,Y*.064f,n*seat.Depth,polish);
                foreach (int s in Sides)
                {
                    V leg = centre+plank*(.82f*s);
                    Slab(leg-Y*(seat.Height*.5f+.026f),u*.059f-Y*(s*.007f),Y*(seat.Height-.052f),
                         n*.273f,frame);
                }
                Beam(centre-plank*.91f-Y*.163f,centre+plank*.91f-Y*.163f,.055f,Umber);
            }

            // A family unrolls the other bedding after work. Store it
            // above the tread on the end rails while the table is in use.
            if (h.Residents > 1)
                Slab(top-Y*(bench.Height-.231f),edge*1.81f,Y*.024f,n*.443f,Umber);
            for (int j = 1; j < h.Residents; j++)
            {
                V roll = top-Y*(bench.Height-.338f)+n*(j == 1 ? -.11f : .11f);
                V axis = edge-u*.21f;
                Spar(roll-axis,roll+axis,.095f,.095f,j == 1 ? dye : Hemp,Cloth,7);
                foreach (int r in Sides)
                {
                    V tie = roll+axis*(r*.66f);
                    Spar(tie-u*.025f,tie+u*.025f,.101f,.101f,Linen,Cloth,7,false);
                }
            }

            // Hang a small oil light opposite the seat so that the
            // worker's own shoulder does not shadow the cutting edge.
            if ((seat.Center-bench.Center).Dot(bench.Face.Right) > 0) u = -u;
            if (room.Counter.Length == 0)
            {
                if (!room.Service.Fitted) WorkLight(top+u*(bench.Length*.5f-.092f)-n*.223f,u,n);
                HandTools(role,top,u,n,dye,wear,h);
            }
            else
            {
                // The sale moved to the front. The best daylight stays
                // over the back table for sorting and preparing produce.
                Slab(top+Y*.026f,u*1.23f,Y*.052f,n*.51f,Oak);
                if (room.Service.Fitted && room.Service.Work == Trade.Market)
                {
                    // Shape new handles at the light, away from the goods.
                    for (int i = -1; i <= 1; ++i)
                    {
                        V a = top+n*(i*.117f)+Y*.09f;
                        Spar(a-u*.58f,a+u*(.42f+i*.094f),.035f,.028f,i == 0 ? Teak : Oak,Wood,6);
                    }
                }
                else PortMeal(top+Y*.054f,u,n,Market.For(island).Pack);
            }
        }

        void WorkLight(V foot, V u, V n)
        {
            V crook = foot+Y*1.024f;
            V wick = crook+n*.287f-Y*.376f;
            Beam(foot,crook+Y*.038f,.039f,Iron,Metal);
            Beam(crook,crook+n*.316f,.036f,Iron,Metal);
            Beam(crook-Y*.164f,crook+n*.164f,.024f,Brass,Metal);
            Spar(wick+Y*.243f,crook+n*.287f,.009f,.009f,Iron,Metal,4,false);
            Spar(wick,wick+Y*.044f,.076f,.097f,Brass,Metal,6);
            Spar(wick+Y*.044f,wick+Y*.194f,.085f,.072f,0xffcb69,Glass,6,false);
            Spar(wick+Y*.194f,wick+Y*.256f,.113f,.035f,0x48605c,Metal,6);
            foreach (int s in Sides)
                Beam(wick+u*(s*.09f)+Y*.042f,wick+u*(s*.078f)+Y*.197f,.013f,Iron,Metal);
        }

    }
}
