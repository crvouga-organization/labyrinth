using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void Bowyer(V p, V u, V n)
        {
            V rest = p-n*.163f;
            foreach (int s in Sides)
            {
                V brace = rest+u*(s*.414f);
                Beam(brace,brace+Y*.352f,.048f,Umber);
                Beam(brace+Y*.287f,brace+n*.076f+Y*.287f,.034f,Teak);
                V handle = rest+n*.046f+Y*.346f;
                V limb = handle+u*(s*.268f);
                V bend = limb+u*(s*.238f)-Y*.070f;
                V tip = bend+u*(s*.161f)-Y*.171f;
                Spar(handle,limb,.026f,.021f,Oak,Wood,5,false);
                Spar(limb,bend,.021f,.016f,Oak,Wood,5,false);
                Spar(bend,tip,.016f,.009f,Teak,Wood,5,false);
                Spar(handle,handle+u*(s*.115f),.032f,.032f,Pitch,Cloth,5,false);
                Strand(tip,handle-Y*.241f,.005f,Linen);
            }
            for (int i = 0; i < 3; ++i)
            {
                var shaft = BenchPiece.Shaft(i);
                var (tail,head) = OnBoard(p,u,n,shaft);
                Strand(tail,head,shaft.Radius,0xe6b86e);
                Tri(tail,tail-u*.138f,tail-u*.035f+Y*.037f,n,i == 2 ? Red : Hemp,Cloth,Linen);
                Tri(tail,tail-u*.138f,tail-u*.035f+Y*.037f,-n,i == 2 ? Red : Hemp,Cloth,Linen);
                Tri(head+n*.025f,head-n*.025f,head-u*.064f,Y,Iron,Metal,0xd9cab8);
            }
        }

        void Split(V p, V u, V n)
        {
            V butt = p-u*.184f;
            V crown = butt+Y*.26f;
            Spar(butt,crown,.233f,.222f,0x683324,Wood,9);
            Spar(crown,crown+Y*.011f,.208f,.208f,Hemp,Wood,9);
            V eye = crown+Y*.133f;
            V end = eye+u*.558f+Y*.331f;
            Beam(eye-u*.057f-Y*.034f,end,.052f,Teak);
            Spar(end-u*.146f-Y*.087f,end,.034f,.037f,Pitch,Cloth,6);
            Slab(eye,u*.179f,Y*.086f,n*.082f,Iron,Metal);
            foreach (int s in Sides)
            {
                V edge = eye-Y*.149f+n*(s*.007f);
                V heel = eye-Y*.034f+n*(s*.041f);
                Panel(edge-u*.132f,edge+u*.136f,heel+u*.077f,heel-u*.077f,n*s,
                      0xd3d7c4,Metal,Iron);
            }
            for (int i = 0; i < 3; ++i)
            {
                var log = BenchPiece.Log(i);
                var (cut,endGrain) = OnBoard(p,u,n,log);
                Spar(cut,endGrain,log.Radius,log.Radius,0x875131,Wood,6);
                Spar(endGrain,endGrain+n*.009f,.074f,.074f,0xeead58,Wood,6);
            }
        }

        void Weigh(V p, V u, V n, bool travelling, int paint)
        {
            V stand = p-n*.066f;
            V scale = stand+Y*.629f;
            Slab(stand+Y*.038f,u*.244f,Y*.076f,n*.246f,Umber);
            Beam(stand,scale+Y*.082f,.055f,Teak);
            Beam(scale-u*.451f+n*.049f,scale+u*.451f+n*.049f,.039f,Brass,Metal);
            Spar(scale-n*.039f,scale+n*.105f,.037f,.053f,Gold,Metal,8);
            V pin = scale+n*.084f;
            Tri(pin-u*.014f,pin+u*.014f,pin+Y*.137f,n,Gold,Metal,Iron);
            Tri(pin-u*.014f,pin+u*.014f,pin+Y*.137f,-n,Gold,Metal,Iron);
            foreach (int s in Sides)
            {
                V hook = scale+u*(s*.372f)+n*.047f;
                V dish = hook-Y*.386f;
                Vessel(dish,Metal,9,hanging:true,(0,.083f,Brass),(.072f,.166f,Gold),(.064f,.149f,Brass),(.016f,.018f,Copper));
                for (int i = 0; i < 3; ++i)
                    Strand(hook,dish+Rad(i*Tau/3)*.154f+Y*.066f,.006f,Gold);
            }
            // The shop keeps its book open. A trader binds the accounts
            // and keeps the cloth in rolls small enough to carry aboard.
            V book = p+n*.204f;
            Slab(book+Y*.026f,u*.398f,Y*.052f,n*.214f,paint,Cloth);
            if (travelling)
            {
                Slab(book+Y*.054f,u*.038f,Y*.009f,n*.215f,Pitch,Cloth);
                for (int i = 0; i < 3; ++i)
                {
                    V bolt = p+u*(.753f+.167f*(i%2))+n*.019f+Y*(i < 2 ? .083f : .234f);
                    if (i == 2) bolt += u*.082f;
                    Spar(bolt-n*.245f,bolt+n*.245f,.085f,.085f,i == 0 ? paint : i == 1 ? Red : Jade,Cloth,7);
                    foreach (int s in Sides)
                    {
                        V tie = bolt+n*(s*.151f);
                        Spar(tie-n*.017f,tie+n*.017f,.09f,.09f,Linen,Cloth,7,false);
                    }
                    Spar(bolt+n*.244f,bolt+n*.247f,.038f,.025f,Umber,Wood,6);
                }
            }
            else
            {
                foreach (int s in Sides)
                {
                    V page = book+u*(s*.094f)+Y*.056f;
                    Slab(page,u*.176f,Y*.012f,n*.197f,Linen,Cloth);
                    for (int j = 0; j < 4; ++j)
                    {
                        V a = page+n*(.037f*j-.054f)+Y*.007f-u*.071f;
                        V b = a+u*(j == 3 ? .094f : .138f);
                        Panel(a,b,b+n*.009f,a+n*.009f,Y,Umber);
                    }
                }
                V weight = p+u*.761f+n*.137f;
                Turn(weight,Metal,6,(0,.074f,Pitch),(.131f,.04f,Iron),(.148f,.058f,Brass));
            }
        }

        void Serve(V p, V u, V n)
        {
            V pot = p-u*.429f-n*.061f;
            Vessel(pot,Metal,10,(0,.187f,Pitch),(.24f,.277f,Copper),(.293f,.232f,Brass),
                 (.302f,.247f,Gold),(.284f,.214f,Brass),(.14f,.125f,Pitch));
            foreach (int s in Sides)
            {
                V rim = pot+u*(s*.244f)+Y*.245f;
                Hoop(rim+n*.043f,u,Y,.088f,.014f,Iron,Metal,7);
            }
            Beam(pot+Y*.215f,pot+u*.291f+Y*.556f,.033f,Oak);
            WaterJug(p+u*.435f-n*.079f,u,.479f,0x20868a);
            for (int i = 0; i < 3; i++)
            {
                V foot = p+u*(.232f*i-.103f)+n*.201f;
                Vessel(foot,Wood,7,(0,.071f,Umber),(.142f,.081f,Teak),(.16f,.082f,Hemp),(.151f,.067f,Pitch));
                Hoop(foot+u*.081f+Y*.081f,u,Y,.041f,.011f,Brass,Metal,6);
            }
        }
    }
}
