using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Heavy timber nailed into the rear and side plates, with a
        // hung beam carrying the long edge over the dining benches.
        internal void GalleryFrame(InnLoft loft, int frame, int dye)
        {
            V u = At(loft.Across,0), n = At(loft.Inward,0);
            int oak = Mix(Oak,0x572c15,.37f);
            int boards = Market.For(island).LocalShafts ? 0xa86c43 : 0xad8763;

            void Floor(Block deck)
            {
                V mid = At(deck.Center,loft.Level), side = u*Abs(deck.Half.Dot(loft.Across));
                float depth = Abs(deck.Half.Dot(loft.Inward))*2;
                Slab(mid-Y*(InnLoft.Deck*.5f+.004f),side*2,Y*(InnLoft.Deck-.008f),n*depth,Umber);
                int count = (int)Ceiling(depth/.265f);
                for (int j = 0; j < count; ++j)
                {
                    V a = mid+n*((j/(float)count-.5f)*depth+.003f);
                    V b = a+n*(depth/count-.006f);
                    float polish = (j+.5f)/count;
                    int tone = Mix(boards,Teak,.23f+.157f*Sin(4.32f*j));
                    Panel(a-side,a+side,b+side,b-side,Y,tone,Wood,Mix(tone,0xd99052,.27f*(1-polish)));
                }
                int ties = (int)Ceiling(depth/.88f);
                for (int j = 0; j < ties; ++j)
                {
                    V bottom = mid-Y*(InnLoft.Deck+.041f)+n*(((j+.5f)/ties-.5f)*depth);
                    // Both ends are housed in the plate or the hung beam.
                    Batten(bottom,side*2,n*.133f,-Y*.084f,oak);
                }
            }
            Floor(loft.Gallery);
            Floor(loft.Walkway);
            Floor(loft.LandingDeck);
            var runner = loft.Runner;
            WovenMat(runner,n,u,Mix(Pine,dye,.32f),.19f*loft.Berths);
            for (int i = 0; i < loft.Berths; ++i)
            {
                Point at = runner.Center+loft.Inward*(loft.Berth(i).Center-runner.Center).Dot(loft.Inward);
                V pick = At(at,runner.Top+.003f);
                foreach (int s in Sides)
                foreach (int t in Sides)
                {
                    V side = u*(s*.239f), tip = n*(t*.323f);
                    Panel(pick+side,pick+tip,pick+tip*.73f,pick+side*.73f,Y,Hemp,Cloth,Linen);
                }
                Panel(pick-u*.074f,pick+n*.105f,pick+u*.074f,pick-n*.105f,Y,Hemp,Cloth,Gold);
            }
            foreach (var rail in loft.Rails())
            {
                V centre = At(rail.Center,loft.Level);
                float x = Abs(rail.Half.Dot(loft.Across)), z = Abs(rail.Half.Dot(loft.Inward));
                V span = x > z ? u : n, facing = x > z ? -n : u;
                float length = 2*Max(x,z);
                V ends = span*(length*.5f);
                V finish = centre+Y*(InnLoft.Guard-InnLoft.Cap*.5f);
                Slab(finish,2*ends,Y*InnLoft.Cap,facing*.127f,boards);
                Slab(centre+Y*(InnLoft.FootRail*.5f),2*ends,Y*InnLoft.FootRail,facing*InnLoft.Rail,frame);
                Slab(centre-Y*.115f,2*ends,Y*.233f,facing*.151f,oak);
                int bays = InnLoft.Gaps(rail);
                V right = span*(InnLoft.Spindle*.5f), front = facing*(InnLoft.Spindle*.5f);
                for (int i = 0; i <= bays; ++i)
                {
                    var spindle = loft.Upright(rail,i);
                    V foot = At(spindle.Center,loft.Level+InnLoft.FootRail);
                    V high = At(spindle.Center,spindle.Top);
                    int paint = i%3 == 0 ? Mix(dye,frame,.41f) : boards;
                    foreach (int s in Sides)
                    {
                        V side = front*s, edge = right*s;
                        Panel(foot+side-right,foot+side+right,high+side+right,high+side-right,side,oak,Wood,paint);
                        Panel(foot+edge-front,foot+edge+front,high+edge+front,high+edge-front,edge,oak,Wood,paint);
                    }
                }
            }

            foreach (var post in new[] { loft.Hanger(true), loft.Hanger(false) })
            {
                V bottom = At(post.Center,loft.Level-.136f);
                V head = At(post.Center,post.Top);
                Beam(head-n*1.21f,head+n*1.21f,.15f,oak);
                Housed(bottom,head,.12f,frame);
                Housed(head-Y*.52f,head-n*.5f,.073f,oak);
                Housed(head-Y*.52f,head+n*.5f,.073f,oak);
                V strap = bottom+Y*.28f;
                Slab(strap,u*.138f,Y*.058f,n*.138f,Pitch);
            }
            // Fix the night light to the outer side of the middle
            // hanger so a reaching hand and a loaded shoulder clear it.
            V bracket = At(loft.Hanger(false).Center,loft.Level+1.157f);
            V lamp = bracket-n*.263f+Y*.023f;
            Slab(bracket-n*.202f,u*.229f,Y*.046f,n*.417f,Iron,Metal);
            Beam(bracket-Y*.16f,lamp-Y*.057f,.046f,Brass,Metal);
            Spar(lamp,lamp+Y*.063f,.127f,.137f,Brass,Metal,5);
            Spar(lamp+Y*.063f,lamp+Y*.262f,.104f,.115f,0xffc165,Glass,5,false);
            Spar(lamp+Y*.262f,lamp+Y*.344f,.156f,.04f,0x426063,Metal,5);
            foreach (int s in Sides)
            {
                V edge = lamp+u*(s*.118f)+Y*.063f;
                Panel(edge-n*.026f,edge+n*.026f,edge+n*.026f+Y*.199f,edge-n*.026f+Y*.199f,
                      u*s,Iron,Metal,Brass);
            }

            // Little linen-lined bays shade the pillows from the opening.
            var back = loft.Headboard;
            Slab(At(back.Center,(back.Top+loft.Level)*.5f),u*(Abs(back.Half.Dot(loft.Across))*2),
                 Y*(back.Top-loft.Level),n*(Abs(back.Half.Dot(loft.Inward))*2),oak);
            for (int i = 0; i <= loft.Berths; ++i)
            {
                Block screen = loft.Divider(i);
                V end = u*Abs(screen.Half.Dot(loft.Across)), side = n*Abs(screen.Half.Dot(loft.Inward));
                V foot = At(screen.Center,loft.Level), head = At(screen.Center,screen.Top);
                Slab((foot+head)*.5f,end*2,head-foot,side*2,frame);
                Slab((foot+head)*.5f+end-u*.045f,u*.09f,head-foot,n*.095f,boards);
                Slab(head-Y*.041f,end*2,Y*.082f,n*.104f,boards);
                foreach (int s in Sides)
                {
                    V a = foot+side*(s*1.06f)+Y*.21f, b = a+Y*.695f;
                    V edge = end*.797f;
                    int cloth = Mix(i%2 == 0 ? Pine : dye,Hemp,.26f);
                    Panel(a-edge,a+edge,b+edge,b-edge,n*s,Tint(cloth,.62f),Cloth,cloth);
                    V hem = b+side*(s*.082f)-Y*.057f;
                    Panel(hem-edge,hem+edge,hem+edge+Y*.024f,hem-edge+Y*.024f,n*s,Linen,Cloth,Gold);
                }
            }
            if (loft.Berths == 2) WashSet(loft,u,n,boards,dye);
            TravellersRail(loft,u,n,frame,dye);
            StairJoinery(loft,frame,dye,boards);
        }

        void WashSet(InnLoft loft, V u, V n, int oak, int dye)
        {
            Block chest = loft.LinenChest;
            V foot = At(chest.Center,loft.Level), top = At(chest.Center,chest.Top);
            V half = u*Abs(chest.Half.Dot(loft.Across)), side = n*Abs(chest.Half.Dot(loft.Inward));
            V lid = top-Y*.076f;
            Slab((lid+foot)*.5f,half*1.97f,lid-foot,side*1.96f,Teak);
            Slab((top+lid)*.5f,half*2,top-lid,side*2,oak);
            Slab(top+half-Y*.154f,u*.041f,Y*.194f,n*.091f,Brass,Metal);
            foreach (int s in Sides)
            {
                V high = top+half*(s*.837f)+Y*.003f;
                V edge = high+side, band = u*.043f;
                Panel(high-side-band,high-side+band,edge+band,edge-band,Y,Iron,Metal,Brass);
                Panel(edge-band,edge+band,edge+band-Y*.536f,edge-band-Y*.536f,n,Iron,Metal,Brass);
            }
            // Fold a clean towel over the aisle end. The basin's lip
            // and the neck of the ewer finish at their contact heights.
            V towel = top+half+Y*.007f+u*.004f, back = towel-u*.518f;
            V drop = towel-Y*.343f, width = side*.786f;
            Panel(back-width,back+width,towel+width,towel-width,Y,Hemp,Cloth,Linen);
            Panel(towel-width,towel+width,drop+width,drop-width,u,Linen,Cloth,Hemp);
            Panel(drop-width,drop+width,drop+width-Y*.049f,drop-width-Y*.049f,u,dye,Cloth);
            V bowl = At(loft.Basin.Center,chest.Top);
            Vessel(bowl,Metal,7,(0,.11f,Jade),(.109f,.19f,0x79a59b),(loft.Basin.Top-chest.Top,.164f,Linen),
                 (.072f,.137f,0x416463));
            V jug = At(loft.Ewer.Center,chest.Top);
            Vessel(jug,Metal,6,(0,.082f,Teak),(.179f,.131f,0x478982),(.273f,.05f,0x75b4a5),
                 (loft.Ewer.Top-chest.Top,.065f,Hemp),(.361f,.051f,0x254d47));
            V grip = jug+n*.169f+Y*.243f;
            foreach (int s in Sides)
            {
                V a = jug+Y*(s > 0 ? .329f : .157f)+n*(s > 0 ? .044f : .104f);
                V bend = grip+Y*(s*.041f);
                Panel(a,bend,bend-Y*.022f,a-Y*.022f,u,Brass,Metal,Gold);
                Panel(a,bend,bend-Y*.022f,a-Y*.022f,-u,Brass,Metal,Gold);
            }
            V low = grip-Y*.062f, handle = grip+Y*.041f;
            foreach (int s in Sides)
                Panel(low-n*.011f,low+n*.011f,handle+n*.011f,handle-n*.011f,u*s,Brass,Metal,Gold);
        }

        // The spare end wall carries one peg per pallet. With the third
        // screen close behind, hang the bundles above the timber instead
        // of taking away space for a loaded guest at the foot of the bed.
        void TravellersRail(InnLoft loft, V u, V n, int frame, int dye)
        {
            int count = loft.Berths;
            V p = At(loft.At(-loft.EdgeX+1.37f,loft.Back-.043f),loft.Level+1.61f);
            V run = u*(count*.605f+.188f);
            Slab(p,run,Y*.139f,n*.089f,frame);
            Batten(p+Y*.093f-n*.032f,run+u*.114f,Y*.056f,-n*.19f,Oak);
            for (int i = 0; i < count; ++i)
            {
                V hook = p+u*((i-(count-1)*.5f)*.605f)-n*.12f;
                Beam(hook+n*.112f,hook,.044f,Oak);
                V peg = hook+n*.037f+Y*.019f;
                if (i == 0)
                {
                    // Fold a striped travel cloak over the pin.
                    V Fold(int j, float t) => peg+u*((j-3)*(.011f+.076f*t))-
                        Y*((count == 2 ? .897f : .46f)*t+.021f*(j%2))+n*((j%2)*.044f);
                    for (int j = 0; j < 6; ++j)
                    {
                        V left = Fold(j,.86f), right = Fold(j+1,.86f);
                        Panel(Fold(j,0),Fold(j+1,0),right,left,-n,0x456461,Cloth,0x243b3d);
                        Panel(left,right,Fold(j+1,1),Fold(j,1),-n,Hemp,Cloth,Linen);
                    }
                    continue;
                }
                int hide = Market.For(island).LocalHides ? 0x914729 : Mix(dye,Hemp,.41f);
                V bag = peg-Y*(count == 2 ? .545f : .348f)+n*.024f;
                V w = u*.181f, h = Y*.132f;
                Slab(bag,2*w,2*h,n*.112f,hide,Cloth);
                foreach (int s in Sides)
                {
                    V end = bag+w*(s*.896f)+h;
                    Strand(peg,end,.013f,Teak);
                }
                V flap = bag-n*.059f;
                Panel(flap-w+h,flap+w+h,flap+w*.65f,flap-w*.65f,-n,0x683523,Cloth,0xc07034);
                Panel(flap-u*.022f,flap+u*.022f,flap+u*.022f-Y*.059f,flap-u*.022f-Y*.059f,-n,Brass,Metal,Gold);
            }
        }

        // Travellers take a place under the eaves. The head of each
        // pallet goes against the same wall, leaving one continuous aisle.
        void GuestLinen(InnLoft loft, int dye)
        {
            V across = At(loft.Across,0), n = At(loft.Inward,0);
            for (int i = 0; i < loft.Berths; ++i)
            {
                var mat = new GuestBed(loft,i);
                V p = At(mat.Center,mat.MatY);
                V edge = n*(Interior.MatWidth*.5f), end = across*(Interior.MatLength*.5f);
                int quilt = i == 1 ? Mix(dye,0x254f51,.77f) : Mix(dye,0x933d2a,.22f*i);
                // The cover turns over the exposed end of the bed.
                // Keep the side drops a finger outside the mattress to
                // avoid two plies showing on the same vertical surface.
                Slab(p-Y*.035f,end*2,Y*.07f,edge*2,Hemp,Cloth);
                float lofting = .012f+.011f*Rules.Ease((26-island.Climate.HeatC)/26);
                V skirt = edge+n*.008f, centre = edge*.831f;
                V foot = p+end+across*.007f+Y*lofting;
                V shoulder = p-end*.37f+Y*(lofting+.008f);
                V drop = Y*(lofting+.056f);
                int fold = Tint(quilt,.68f);
                Panel(foot-centre,foot+centre,shoulder+centre,shoulder-centre,Y,fold,Cloth,quilt);
                Panel(foot-centre,foot+centre,foot+centre-drop,foot-centre-drop,across,fold,Cloth,Tint(quilt,.42f));
                V weave = foot-across*.208f+Y*.004f;
                foreach (int s in Sides)
                {
                    V row = weave+across*(s*.059f), width = across*.013f;
                    Panel(row-centre-width,row-centre+width,row+centre+width,row+centre-width,Y,Hemp,Cloth,Linen);
                    V straight = centre*s, lip = skirt*s;
                    V corner = foot+lip-Y*.009f;
                    V hem = foot+lip-drop;
                    Panel(foot+straight,corner,shoulder+lip,shoulder+straight,Y,fold,Cloth,quilt);
                    Panel(foot+straight,corner,hem,foot+straight-drop,across,fold,Cloth,Tint(quilt,.42f));
                    Panel(shoulder+lip,corner,hem,shoulder+lip-drop,n*s,quilt,Cloth,Tint(quilt,.53f));
                }
                V band = shoulder-across*.146f-Y*(lofting+.007f);
                Panel(shoulder-skirt,shoulder+skirt,band+skirt,band-skirt,Y,Linen,Cloth,Gold);
                Pillow(At(mat.Pillow,mat.MatY),n,-across,mat.PillowY-mat.MatY,1);
            }
        }

        void StairJoinery(InnLoft loft, int frame, int dye, int wood)
        {
            V side = At(loft.Across,0), along = At(loft.Inward,0);
            V foot = At(loft.Foot,loft.Floor), span = side*(InnLoft.Width*.5f);
            V step = along*InnLoft.Tread, rise = Y*InnLoft.Riser;
            V pitch = (step+rise)*InnLoft.Steps;
            V basePoint = foot-span-side*(InnLoft.Stringer*.5f);
            for (int i = 0; i < InnLoft.Steps; i++)
            {
                V toe = foot+(step+rise)*i, a = toe+rise, b = a+step;
                Panel(toe-span,toe+span,a+span,a-span,-along,Umber,Wood,Teak);
                V lip = a-along*.027f;
                Panel(lip-span,lip+span,b+span,b-span,Y,wood,Wood,Tint(wood,.84f));
                Panel(lip-span,lip+span,lip+span-Y*.048f,lip-span-Y*.048f,-along,Oak,Wood,wood);
            }

            // The cupboard under the treads takes the load on one side.
            V inner = basePoint-side*(InnLoft.Stringer*.5f);
            V rear = inner+along*InnLoft.Run;
            V slope = inner+pitch;
            Tri(inner,rear,slope,-side,0x37211b,Wood,Teak);
            V width = side*(InnLoft.Width+InnLoft.Stringer);
            Panel(rear,rear+width,slope+width,slope,along,Umber,Wood,Teak);
            Tri(inner+side*InnLoft.Stringer,rear+side*InnLoft.Stringer,
                slope+side*InnLoft.Stringer,side,Umber,Wood,Teak);
            V head = basePoint+Y*InnLoft.Guard;
            Beam(head,head+pitch,.117f,wood);
            Beam(basePoint+Y*.102f,basePoint+Y*.102f+pitch,.142f,frame);
            for (int i = 0; i <= 7; i++)
            {
                V p = basePoint+pitch*(i/7f);
                V floor = basePoint+along*(i*InnLoft.Run/7);
                Slab((p+floor)*.5f+Y*.494f,side*.103f,p-floor+Y*.988f,along*.085f,frame);
                if (i == 7) break;
                foreach (int s in Sides)
                {
                    V a = p+side*(s*.025f), b = a+pitch/7;
                    V high = Y*.954f;
                    Panel(a,b,b+high,a+high,side*s,Mix(dye,Umber,.63f),Wood,Oak);
                }
            }
            V start = inner+along*.768f-side*.014f;
            for (int i = 0; i < 5; i++)
            {
                V a = start+along*(i*.618f)+Y*.065f;
                V b = a+along*.568f;
                V cap = Y*(.338f+.395f*i);
                Panel(a,b,b+cap,a+cap,-side,Mix(dye,Umber,.64f),Wood,dye);
                V latch = a+along*.431f+cap*.695f-side*.029f;
                Slab(latch,side*.066f,Y*.044f,along*.154f,Brass);
            }
            V ledge = inner+along*2.656f+Y*.871f-side*.062f;
            Slab(ledge,side*.149f,Y*.062f,along*1.951f,Teak);
            for (int j = -1; j <= 1; ++j)
            {
                V pot = ledge+along*(j*.32f)+Y*.031f;
                int glaze = j%3 == 0 ? Mix(0x448078,Pitch,.27f) : j%2 == 0 ? 0xb77946 : 0xdac399;
                Turn(pot,Matte,5,(0,.091f,glaze),(.155f,.102f,glaze),(.197f,.054f,glaze),(.274f,.051f,glaze));
            }
        }
    }
}
