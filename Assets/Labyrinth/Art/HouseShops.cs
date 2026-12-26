using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Put the apothecary and the ironworker in their own working
        // corners. The household keeps its existing window and day bench.
        void SideCounter(ServiceBay bay, int dye, int frame, float wear)
        {
            var top = bay.Counter;
            V n = At(top.Face,0), u = V.Cross(Y,n);
            V p = At(top.Center,bay.Floor+top.Height);
            bool mill = bay.Work == Trade.Mill;
            int wood = Mix(mill ? 0x714129 : 0xbc8456,Teak,.41f*wear);
            Trestle(top,bay.Floor,frame,wood);
            V front = p+n*(top.Depth*.5f-.067f);
            V width = u*(top.Length*.5f-.074f);
            int paint = mill ? Iron : Mix(dye,Jade,.52f);
            Batten(front-Y*.203f,2*width,Y*.226f,n*.064f,paint);
            Batten(front-Y*.291f,2*width,Y*.022f,n*.073f,mill ? Pitch : Brass);
            ShopMark(bay.Work,front-Y*.189f+n*.036f,n,.61f,wear);
            if (mill)
            {
                ColdHearth(bay);
                // A shoulder and tapered horn project from a solid iron
                // anvil. This low bench is used to fit tools and rehang
                // worn irons. Keep sparks away from the meal hopper.
                V foot = p+u*.314f;
                Slab(foot+Y*.029f,u*.318f,Y*.058f,n*.236f,Iron,Metal);
                Slab(foot+Y*.115f,u*.147f,Y*.136f,n*.128f,Pitch,Metal);
                V head = foot+Y*.197f;
                Slab(head,u*.393f,Y*.09f,n*.181f,Iron,Metal);
                Slab(head+Y*.052f,u*.396f,Y*.015f,n*.184f,0x787164,Metal);
                Spar(head-u*.184f,head-u*.377f+Y*.028f,.079f,.018f,Iron,Metal,6);
                Hammer(p-u*.405f+Y*.053f,n,u);
                foreach (int s in Sides)
                {
                    V jaw = p-u*.169f+n*(.126f*s)+Y*.026f;
                    Beam(jaw,jaw+u*.17f-n*(.097f*s),.028f,Iron,Metal);
                    Beam(jaw+u*.17f-n*(.097f*s),jaw+u*.217f-n*(.083f*s),.032f,Iron,Metal);
                }
                return;
            }

            // Bound herb bundles, a tray of corked medicines, and a
            // stone pestle resting in a bowl with crushed leaves.
            V tray = p+u*.42f;
            Slab(tray+Y*.024f,u*.51f,Y*.048f,n*.348f,frame);
            for (int i = -1; i <= 1; i++)
            {
                V pot = tray+u*(i*.147f)+Y*.048f;
                int glaze = i < 0 ? Jade : i == 0 ? 0x995f28 : Mix(dye,Pine,.48f);
                float height = i == 0 ? .193f : .149f;
                Turn(pot,Fired,6,(0,.061f,glaze),(height,.069f,glaze),(height+.044f,.031f,glaze),
                     (height+.077f,.032f,glaze),(height+.086f,.028f,Gold));
                Spar(pot+Y*(height+.084f),pot+Y*(height+.115f),.023f,.026f,Hemp,Wood,5);
                V label = pot+n*.069f+Y*(height*.48f);
                Panel(label-u*.038f,label+u*.038f,label+u*.038f+Y*.041f,label-u*.038f+Y*.041f,n,Linen,Cloth);
            }
            V bowl = p-u*.031f;
            Turn(bowl,Matte,8,(0,.081f,Umber),(.124f,.154f,0xb8a486),(.133f,.122f,Hemp),(.054f,.084f,Pine));
            Spar(bowl+Y*.082f,bowl+Y*.276f-u*.149f,.03f,.045f,0xa69683,Matte,6);
            V knot = p-u*.437f+Y*.041f;
            for (int i = -3; i <= 3; i++)
            {
                V stem = knot-u*.228f+n*(i*.041f)+Y*(.052f+.037f*Cos(i*1.39f));
                Beam(knot+u*.085f,stem,.008f,Jade);
                V root = (knot+stem)*.5f;
                Tri(root,stem+n*.036f,stem-u*.067f,Y,0x3a5c34,Matte,0x9eaa5e);
                Tri(root,stem-u*.067f,stem-n*.032f,Y,0x4e682d,Matte,0xacc16b);
            }
            Spar(knot-u*.031f,knot+u*.023f,.048f,.041f,Hemp,Rope,5,false);
        }

        // A recess under a smoke-blackened hood. The hearth is cold
        // while flour is being ground, so it casts no false firelight.
        void ColdHearth(ServiceBay bay)
        {
            var fire = bay.Forge;
            V n = At(fire.Face,0), u = V.Cross(Y,n);
            V p = At(fire.Center,bay.Floor);
            V side = u*(fire.Length*.5f), face = n*(fire.Depth*.5f);
            int rock = 0x5b5550, dark = 0x29201d;
            Slab(p+Y*.328f,2*side,Y*.656f,2*face,rock,Rubble);
            Slab(p+Y*.706f,2*side,Y*.10f,2*face,0x8e7c6e,Rubble);
            Slab(p+Y*1.155f-face*.801f,2*side,Y*.8f,face*.392f,dark,Rubble);
            foreach (int s in Sides)
            {
                V jamb = p+side*s-u*(s*.101f);
                for (int i = 0; i < 4; i++)
                    Slab(jamb+Y*(.856f+i*.20f),u*.202f,Y*.196f,2*face,i%2 == 0 ? rock : 0x73675a,Rubble);
            }
            V pot = p+Y*.759f;
            Slab(pot+Y*.061f,side*1.29f,Y*.122f,face*1.21f,Pitch,Rubble);
            for (int i = -2; i <= 2; i++)
            {
                V bar = pot+u*(i*.116f)+Y*.148f;
                Slab(bar,n*.442f,Y*.052f,u*.066f,Iron,Metal);
            }
            Slab(p+Y*1.599f,side*2,Y*.094f,face*2,Iron,Metal);
            V crown = p+Y*fire.Height;
            V rim = p+Y*1.646f;
            Panel(rim-side+face,rim+side+face,crown+side*.42f-face*.15f,
                  crown-side*.42f-face*.15f,n,Pitch,Rubble,rock);
            foreach (int s in Sides)
            {
                V edge = side*s;
                Panel(rim+edge-face,rim+edge+face,crown+edge*.42f-face*.15f,
                      crown+edge*.42f-face,edge,0x3c312d,Rubble,rock);
            }
            Slab(crown-Y*.046f,2*side,Y*.092f,2*face,rock,Rubble);
        }

        void Hammer(V p, V along, V across)
        {
            V head = p+along*.144f;
            Spar(p-along*.221f,head,.028f,.021f,Teak,Wood,5);
            Slab(head,across*.229f,Y*.096f,along*.085f,Iron,Metal);
            Slab(head+across*.109f,across*.025f,Y*.109f,along*.099f,0x928b7b,Metal);
        }

        // A builder can offer plain stock and show a buyer how the
        // joint will fit. The gauge, mallet and plane stay on the board.
        void Joiner(V a, V along, V across, int dye)
        {
            int stock = Market.For(island).LocalShafts ? 0xcb9861 : 0xab7951;
            V plank = a+along*.684f;
            for (int i = 0; i < 3; ++i)
                Slab(plank+Y*(.027f+i*.054f)+across*(.137f-i*.127f),along*.547f,Y*.054f,across*.326f,
                     i == 1 ? Oak : stock);
            V plane = plank-across*.115f+Y*.162f;
            Slab(plane+Y*.041f,along*.383f,Y*.082f,across*.135f,Teak);
            Beam(plane-along*.035f+Y*.080f,plane-along*.11f+Y*.179f,.067f,Iron,Metal);
            Beam(plane+along*.113f+Y*.071f,plane+along*.104f+Y*.16f,.05f,Oak);
            V square = a-across*.231f-along*.021f+Y*.014f;
            Slab(square+along*.177f,along*.385f,Y*.020f,across*.043f,Brass,Metal);
            Slab(square+across*.208f,across*.450f,Y*.024f,along*.073f,Mix(dye,Teak,.65f));
            for (int i = 1; i < 10; ++i)
            {
                V mark = square+along*(i*.034f)+Y*.011f;
                Beam(mark,mark-across*(i%3 == 0 ? .02f : .012f),.004f,Pitch);
            }
            Hammer(a+along*.201f+Y*.053f,across,along);
        }
    }
}
