using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Save offcuts of sail duck, apron cloth, sacking and working
        // wool. Reuse the house colour in the binding. A short year
        // shows first in patched, much washed bedding.
        int Homespun(MarketRole role, Residence home, int paint)
        {
            int cloth = role switch
            {
                MarketRole.Fisher => 0x287988,
                MarketRole.Sailor => 0xaa5339,
                MarketRole.Miller => 0xb7904a,
                MarketRole.Innkeeper => 0xa2342b,
                MarketRole.Shopkeeper => 0x38756b,
                MarketRole.Merchant => 0x674567,
                MarketRole.Hunter => 0x814533,
                MarketRole.Gardener => 0x608044,
                MarketRole.Forester => 0x2a5942,
                _ => Market.For(island).Pack == MarketPack.Flatbread ? 0xc08837 : 0x435876
            };
            float shortage = (float)home.Shortfall/home.Residents;
            float faded = .19f*Rules.Ease((8-home.Founded)/7f)+.35f*shortage;
            return Mix(Mix(cloth,paint,.18f),0xd0b98e,faded);
        }

        void Bedding(Residence h, Interior room, int dye, float wear)
        {
            V basePoint = At(room.Bed,room.Floor);
            V along = At(room.Headward,0), across = V.Cross(Y,along);
            V end = along*(Interior.MatLength*.5f);
            V side = across*(Interior.MatWidth*.5f);
            V top = At(room.Bed,room.MatY);
            int straw = Mix(0xdcb678,0x98714f,wear*.55f);
            Slab(basePoint+Y*.012f,side*2,Y*.024f,end*2,0x765032,Cloth);
            foreach (int s in Sides)
            {
                V a = basePoint+Y*.024f+side*s;
                V b = top+side*(s*.91f);
                Panel(a-end,a+end,b+end*.96f,b-end*.96f,side*s,0xa47c4b,Cloth,straw);
                V c = basePoint+Y*.024f+end*s;
                V d = top+end*(s*.96f);
                Panel(c-side,c+side,d+side*.91f,d-side*.91f,end*s,0x855234,Cloth,straw);
            }
            V head = top+end*.96f;
            Panel(top-side*.91f,top+side*.91f,head+side*.91f,head-side*.91f,Y,Hemp,Cloth,Linen);

            // The cover follows the crown and turns under at both sides.
            // Thicker wool traps more air. The top hem folds back below
            // the shoulder and the brass-coloured pick repeats at the foot.
            // Even the thinnest quilt must clear the sheet at the
            // trough of a 5 mm wrinkle. Carry the last pick over the
            // shoulder of the mat before turning it down.
            float loft = .009f+.009f*Rules.Ease((26-island.Climate.HeatC)/26);
            float fold = h.Shortfall > 0 ? .145f : .283f;
            // Keep the tuck and both edges on the shorter divisions
            // where the quilt is seen through a room screen.
            int folds = room.Counter.Length > 0 ? 4 : 6;
            V Edge(int i, float z, float lift)
            {
                bool edge = i == 0 || i == folds;
                float x = (i - folds*.5f)*(edge ? .936f/folds : .864f/(folds-2));
                float tuck = edge ? -.040f : loft+.005f*Sin(3*i+z*5);
                return top+across*x+along*z+Y*(lift+tuck);
            }
            void Band(float a, float b, int from, int to, float low = 0, float high = 0)
            {
                for (int i = 0; i < folds; i++)
                {
                    float fade = i == 0 || i == folds-1 ? .78f : 1;
                    Panel(Edge(i,a,low),Edge(i+1,a,low),Edge(i+1,b,high),Edge(i,b,high),Y,
                          Tint(from,fade),Cloth,Tint(to,fade));
                }
            }
            int border = h.Income > 2 ? Gold : Hemp;
            // Working wool is heavy enough for a raised binding. Sail
            // duck takes a second pieced strip. Lean households repair
            // the frayed foot of the cover with a saved coarse offcut.
            Band(-1.02f,-.972f,Umber,dye,-.024f);
            Band(-.972f,-.85f,dye,dye);
            if (h.Work == Trade.Fish)
            {
                Band(-.85f,-.829f,Linen,border);
                Band(-.829f,-.791f,Pitch,Pitch);
                Band(-.791f,-.765f,border,Linen);
                Band(-.765f,-.71f,dye,dye);
                Band(-.71f,-.679f,Pitch,Pitch);
                Band(-.679f,-.657f,border,Linen);
            }
            else if (h.Income > 1)
            {
                Band(-.85f,-.823f,Pitch,border);
                Band(-.823f,-.693f,border,0xf1bf75,0,.005f);
                Band(-.693f,-.657f,border,Pitch,.005f,0);
            }
            else Band(-.85f,-.657f,dye,dye);
            Band(-.657f,fold,dye,Tint(dye,.82f));
            Band(fold,fold+.016f,Pitch,dye,0,.024f);
            Band(fold+.016f,fold+.151f,Mix(dye,Linen,.31f),dye,.024f,.014f);
            Band(fold+.151f,fold+.173f,Linen,border,.014f,.011f);
            Band(fold+.173f,fold+.235f,dye,Tint(dye,.86f),.011f);
            if (h.Shortfall > 0)
            {
                V patch = top-along*.608f+across*.20f+Y*(loft+.012f);
                V rise = along*.084f+across*.011f, run = across*.126f-along*.016f;
                Panel(patch-run-rise,patch+run-rise,patch+run+rise,patch-run+rise,Y,Hemp,Cloth,
                      Mix(Teak,dye,.51f));
                foreach (int s in Sides)
                {
                    V hem = patch+rise*s+Y*.003f;
                    Panel(hem-run,hem+run,hem+run-along*(s*.014f),hem-run-along*(s*.014f),Y,Pitch,Cloth);
                }
            }
            Pillow(At(room.Pillow,room.MatY),across,along,room.PillowY-room.MatY,2);
        }

        // Both kinds of mattress use the same linen. Keep a vertex
        // at the measured crown that takes the sleeper's head.
        void Pillow(V crown, V across, V along, float rise, int rows)
        {
            V Puff(float x, float z)
            {
                float height = (1-x*x)*(1-z*z)*rise;
                return crown+across*(x*Interior.PillowWidth*.5f)+along*(z*Interior.PillowLength*.5f)+Y*height;
            }
            for (int i = -2; i < 2; i++)
            for (int j = -rows; j < rows; j++)
            {
                float x = i*.5f, z = j/(float)rows, next = (j+1)/(float)rows;
                Panel(Puff(x,z),Puff(x+.5f,z),Puff(x+.5f,next),Puff(x,next),Y,
                      j == -rows ? 0xc7945e : Linen,Cloth,j == rows-1 ? Hemp : Linen);
            }
        }

        // The upper board is the family's serving board. The two slatted
        // tiers below it hold the actual closing balance, up to six sacks.
        void Cupboard(Residence home, Interior room, MarketRole role, int frame, int dye, float wear)
        {
            var fit = room.Dresser;
            V p = At(fit.Center,room.Floor);
            V n = At(fit.Face,0), u = V.Cross(Y,n);
            V end = u*(fit.Length*.5f-.038f);
            V top = p+Y*fit.Height;
            int wood = Mix(Teak,frame,.53f);
            foreach (int s in Sides)
            {
                V post = p+end*s;
                Between(post+Y*(fit.Height*.5f),u*.066f,Y*fit.Height,n*.453f,wood);
                V foot = post+n*.236f;
                Batten(foot+Y*.352f,u*.088f,Y*.698f,n*.036f,frame,0x58402c);
            }
            Slab(top-Y*.029f,u*fit.Length,Y*.058f,n*fit.Depth,Tint(Oak,1-.12f*wear));
            Batten(top-Y*.052f+n*.259f,u*fit.Length,Y*.053f,n*.026f,frame);
            Panel(p-end-n*.212f,p+end-n*.212f,top+end-n*.212f,top-end-n*.212f,n,0x372622,Wood,Pitch);
            int places = home.Residents;
            float pitch = Min(.408f,(fit.Length-.14f)/places);
            for (int row = 0; row < 2; row++)
            {
                V shelf = p+Y*(.132f+.278f*row);
                Slab(shelf-Y*.021f,u*(fit.Length-.108f),Y*.042f,n*.478f,Umber);
                for (int slot = 0; slot < places && row*places+slot < home.Stores; slot++)
                {
                    V foot = shelf+u*((slot-(places-1)*.5f)*pitch)+n*.018f;
                    int bag = row == 0 ? 0xb78a51 : 0xd69c5b;
                    // A packed sack settles onto four corners. Pull its
                    // shoulders up into a gathered neck and folded mouth.
                    V tie = foot+Y*.203f+u*((slot%2 == 0 ? 1 : -1)*.021f);
                    for (int k = 0; k < 4; k++)
                    {
                        V axis = (k%2 == 0 ? u : n)*(k < 2 ? 1 : -1);
                        V side = V.Cross(Y,axis);
                        V a = axis-side, b = axis+side;
                        V left = foot+a*.116f+Y*.101f, right = foot+b*.116f+Y*.101f;
                        V l = tie+a*.026f, r = tie+b*.026f;
                        Panel(foot+a*.095f,foot+b*.095f,right,left,axis,Tint(bag,.68f),Cloth,bag);
                        Panel(left,right,r,l,axis+Y*.88f,bag,Cloth,Hemp);
                        V d = tie+a*.049f+Y*.027f, e = tie+b*.049f+Y*.027f;
                        Panel(l,r,e,d,axis-Y*.8f,Pitch,Cloth,Linen);
                        Tri(d,e,tie+Y*.014f,Y,Linen,Cloth,Pitch);
                    }
                }
            }

            // One bowl per mouth. The longer end of the towel hangs over
            // the near edge. The handled pot keeps water clear of the bags.
            V runner = top-u*(room.RangeSide == 0 ? .164f : 0)+Y*.004f;
            float span = .23f+.115f*(places-1);
            V lip = runner+n*.28f;
            Panel(runner-u*span-n*.217f,runner+u*span-n*.217f,lip+u*span,lip-u*span,Y,dye,Cloth,Tint(dye,1.1f));
            V hem = lip+n*.016f-Y*(.15f+.08f*wear);
            Panel(lip-u*span,lip+u*span,hem+u*span,hem-u*span,n,dye,Cloth,Tint(dye,.79f));
            Panel(hem-u*span,hem+u*span,hem+u*span-Y*.024f,hem-u*span-Y*.024f,n,Linen,Cloth,Hemp);
            for (int i = 0; i < places; ++i)
            {
                V c = runner+u*((i-(places-1)*.5f)*.279f)+n*(i == 1 ? -.058f : .067f);
                Earthenware(c,role == MarketRole.Fisher ? 0x459090 : 0xd9833d,.118f,.104f);
            }
            if (room.RangeSide != 0) return;
            V crock = top+u*(fit.Length*.5f-.197f);
            WaterJug(crock,u,.384f,role == MarketRole.Innkeeper ? 0x408380 : 0xbe6039);
        }

        void Earthenware(V p, int glaze, float radius, float height)
        {
            V rim = p+Y*height;
            for (int i = 0; i < 7; ++i)
            {
                V a = Rad(i*Tau/7)*radius, b = Rad((i+1)*Tau/7)*radius;
                Panel(p+a*.52f,p+b*.52f,rim+b,rim+a,a+b-Y*radius,glaze,Metal,0xffcd87);
                Tri(rim+a,rim+b,p+Y*(height*.32f),Y,Tint(glaze,.84f),Metal,Pitch);
            }
        }

        void WaterJug(V p, V side, float h, int glaze)
        {
            Turn(p,Metal,7,(0,h*.207f,glaze),(.49f*h,.355f*h,glaze),(.78f*h,.145f*h,glaze),
                 (.96f*h,.180f*h,0xf4bf80),(h,.147f*h,0x4c2823));
            V a = p+Y*(h*.78f)+side*(.13f*h), b = a+side*(.30f*h)+Y*(.04f*h);
            V c = b+side*(.058f*h)-Y*(h*.276f);
            Beam(a,b,h*.068f,glaze,Metal);
            Beam(b,c,h*.068f,glaze,Metal);
            Beam(c,p+side*(.286f*h)+Y*(.307f*h),h*.068f,glaze,Metal);
        }
    }
}
