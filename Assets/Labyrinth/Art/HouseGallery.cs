using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Heavy timber nailed into the rear and side plates, with a
        // hung beam carrying the long edge over the dining benches.
        internal void GalleryFrame(InnLoft loft, float tie, int frame, int dye)
        {
            V u = At(loft.Across,0), n = At(loft.Inward,0);
            V AtEdge(float x, float z) => At(loft.At(x,z),loft.Level);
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
                    Slab(bottom,side*2,Y*.084f,n*.133f,oak);
                }
            }
            Floor(loft.Gallery);
            Floor(loft.Walkway);
            Floor(loft.LandingDeck);
            foreach (var rail in loft.Rails())
            {
                V centre = At(rail.Center,loft.Level);
                float x = Abs(rail.Half.Dot(loft.Across)), z = Abs(rail.Half.Dot(loft.Inward));
                V span = x > z ? u : n, facing = x > z ? -n : u;
                float length = 2*Max(x,z);
                V ends = span*(length*.5f);
                V finish = centre+Y*(InnLoft.Guard-.055f);
                Slab(finish,2*ends,Y*.11f,facing*.127f,boards);
                Slab(centre+Y*.069f,2*ends,Y*.138f,facing*.107f,frame);
                Slab(centre-Y*.115f,2*ends,Y*.233f,facing*.151f,oak);
                int bays = (int)Ceiling(length/.86f);
                V start = centre-ends, step = span*(length/bays);
                for (int i = 0; i < bays; ++i)
                {
                    V foot = start+step*i;
                    Slab(foot+Y*.472f,span*.105f,Y*.951f,facing*.105f,frame);
                    foreach (int s in Sides)
                    {
                        V side = facing*s;
                        V a = foot+Y*.094f+side*.024f;
                        V b = a+step, cap = Y*.804f;
                        Panel(a,b,b+cap,a+cap,side,Mix(dye,Umber,.63f),Wood,oak);
                        V peg = (a+b)*.5f+side*.006f;
                        V peak = peg+cap*.89f, basePoint = peg+cap*.14f;
                        V rib = peg+cap*.56f;
                        Panel(peak,rib+step*.263f,basePoint,rib-step*.263f,side,dye,Wood,Mix(dye,Gold,.58f));
                    }
                }
                Slab(centre+ends+Y*.472f,span*.101f,Y*.951f,facing*.101f,frame);
            }

            V end = AtEdge(InnLoft.Return-.063f,loft.Overlook+.053f);
            V middle = AtEdge((InnLoft.Return-loft.EdgeX)*.5f,loft.Overlook+.053f);
            foreach (var at in new[] { end, middle })
            {
                V bottom = at-Y*.136f;
                V head = At(new Point(at.X,at.Z),tie-.085f);
                Beam(head-n*1.21f,head+n*1.21f,.15f,oak);
                Beam(bottom,head,.12f,frame);
                Beam(head-Y*.52f,head-n*.5f,.073f,oak);
                Beam(head-Y*.52f,head+n*.5f,.073f,oak);
                V strap = bottom+Y*.28f;
                Slab(strap,u*.138f,Y*.058f,n*.138f,Pitch);
            }
            StairJoinery(loft,frame,dye,boards);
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
                int quilt = Mix(dye,0x933d2a,.22f*i);
                Slab(p-Y*.035f,end*2,Y*.07f,edge*2,Hemp,Cloth);
                V foot = p+end+Y*.023f, shoulder = p-end*.37f+Y*.031f;
                Panel(foot-edge,foot+edge,shoulder+edge,shoulder-edge,Y,Tint(quilt,.65f),Cloth,quilt);
                V band = shoulder-across*.146f-Y*.021f;
                Panel(shoulder-edge,shoulder+edge,band+edge,band-edge,Y,Linen,Cloth,Gold);
                foreach (int s in Sides)
                {
                    V left = shoulder+edge*s, right = foot+edge*s;
                    Panel(left,right,right-Y*.078f,left-Y*.084f,n*s,quilt,Cloth,Tint(quilt,.57f));
                }
                V head = At(mat.Pillow,mat.PillowY);
                Slab(head-Y*.0425f,across*Interior.PillowLength,Y*.085f,n*Interior.PillowWidth,Linen,Cloth);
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
            for (int j = -3; j <= 3; ++j)
            {
                V pot = ledge+along*(j*.246f)+Y*.031f;
                int glaze = j%3 == 0 ? Mix(0x448078,Pitch,.27f) : j%2 == 0 ? 0xb77946 : 0xdac399;
                Turn(pot,Matte,5,(0,.091f,glaze),(.155f,.102f,glaze),(.197f,.054f,glaze),(.274f,.051f,glaze));
            }
        }
    }
}
