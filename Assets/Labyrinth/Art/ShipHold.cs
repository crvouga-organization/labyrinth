using Labyrinth.Contracts;
using static System.MathF;
using Ship = Labyrinth.Contracts.ShipLayout;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A second rigid model keeps the shipwright's two meshes within
        // 16-bit indices. Neither the cabin nor the hold moves with the boat.
        internal void Quarters()
        {
            V o = At(harbor.Ship, Harbor.Deck);
            V sole = o - Y*Ship.Drop;
            foreach (var piece in Ship.Pieces)
            {
                V p = PlaceOnBoard(o,piece);
                Point half = piece.Half;
                float high = piece.Top - piece.Bottom;
                switch (piece.Kind)
                {
                    case Ship.Part.Sole:
                        Stock(o,piece,0x563e2f);
                        Floorboards(p + Y*high,half);
                        break;
                    case Ship.Part.Lining:
                    case Ship.Part.Bulkhead:
                        Stock(o,piece,piece.Kind == Ship.Part.Bulkhead ? Pine : Umber);
                        CeilingBoards(p,half,high,piece.Kind == Ship.Part.Bulkhead);
                        break;
                    case Ship.Part.Mast:
                        Spar(p,p+Y*Ship.Drop,.208f,.207f,Oak,Wood,12,false);
                        foreach (float h in new[] { .16f, Ship.Drop-.31f })
                            Spar(p+Y*h,p+Y*(h+.107f),.244f,.244f,Copper,Metal,12);
                        Box(p+Y*.093f,.54f,.186f,.54f,Teak);
                        break;
                    case Ship.Part.Cot:
                        Berths(p,half,1);
                        break;
                    case Ship.Part.Bunks:
                        Berths(p,half,2);
                        break;
                    case Ship.Part.Desk:
                        ChartTable(p,half,high);
                        break;
                    case Ship.Part.Locker:
                        LogBooks(p,half,high);
                        break;
                    case Ship.Part.Bench:
                        SeaChest(p,half,high);
                        break;
                    case Ship.Part.Mess:
                        Mess(p,half,high);
                        break;
                    case Ship.Part.Cargo:
                        CargoBins(p,half,high);
                        break;
                    case Ship.Part.Wheel:
                        Helm(p);
                        break;
                }
            }
            Overhead(o);
            Companionway(o);
            RidingLantern(sole-X*1.91f+Y*1.57f-Z*.55f,X);
            RidingLantern(sole+X*2.05f+Y*1.67f-Z*4.92f,Z);
            RidingLantern(sole+X*.10f+Y*1.65f+Z*5.94f,-Z);

            // Blue wool at the skipper's feet, warp and selvedge bound
            // together. It stops well short of the door's travelling edge.
            V rug = o+new V(-.28f,.008f,-7.95f);
            Box(rug,1.65f,.013f,1.89f,0x375664,Cloth);
            foreach (int s in Sides)
            {
                Box(rug+X*(s*.752f)+Y*.0073f,.042f,.003f,1.76f,0xcca765,Cloth);
                Box(rug+Z*(s*.861f)+Y*.0073f,1.53f,.003f,.042f,0xcca765,Cloth);
                for (int k = -3; k <= 3; ++k)
                {
                    V knot = rug+Y*.0078f+Z*(s*.722f)+X*(k*.193f);
                    Panel(knot-X*.071f,knot+Z*.073f,knot+X*.071f,knot-Z*.073f,Y,Linen,Cloth,Hemp);
                }
            }
        }

        void Floorboards(V center, Point half)
        {
            int count = (int)Ceiling(2*half.X/.206f);
            float w = half.X*2/count;
            for (int i = 0; i < count; ++i)
            {
                float x = -half.X+(i+.5f)*w;
                V u = X*(.5f*w-.005f);
                float heel = -half.Z, end = heel+1.3f+1.006f*(i%3);
                while (heel < half.Z)
                {
                    if (end > half.Z-.96f) end = half.Z;
                    V a = center+X*x+Z*(heel+.005f)+Y*.004f, b = a+Z*(end-heel-.01f);
                    float scuff = .35f*Rules.Clamp(1-Abs(x+.4f)/1.38f,0,1);
                    int tone = Mix(0x926645,0xbc9868,scuff);
                    Panel(a-u,a+u,b+u,b-u,Y,Tint(tone,.83f+.045f*(i%4)),Wood,tone);
                    heel = end;
                    end += 3.87f;
                }
            }
        }

        // Horizontal planking against the inside faces of the hull.
        void CeilingBoards(V p, Point half, float high, bool partition)
        {
            bool end = half.X > half.Z;
            V cross = end ? X : Z, normal = end ? Z : X;
            int n = (int)Ceiling(high/.19f);
            foreach (int side in Sides)
            {
                if (!partition && V.Dot(p-At(harbor.Ship,Harbor.Deck),normal)*side > 0) continue;
                V d = normal*side;
                V face = p+d*((end ? half.Z : half.X)+.002f);
                V span = cross*(end ? half.X : half.Z);
                for (int j = 0; j < n; ++j)
                {
                    V a = face+Y*(high*j/n+.005f), b = face+Y*(high*(j+1)/n-.005f);
                    int c = partition ? 0x598071 : j < 3 ? 0x856049 : 0xb99670;
                    Panel(a-span,a+span,b+span,b-span,d,Tint(c,.83f+.041f*(j%3)),Wood,c);
                }
                foreach (float y in new[] { .13f, high-.12f })
                    Beam(face-span+Y*y,face+span+Y*y,.093f,Teak);
            }
        }

        void Overhead(V o)
        {
            // The deck underside follows the same aperture as its upper
            // surface. Stop the bearers at a trimmer on either side.
            V bottom = o - Y*Ship.DeckThickness;
            const float half = Ship.HalfHold;
            void Bearers(float left, float right, float aft, float fore)
            {
                V a = bottom+X*left+Z*aft, b = bottom+X*left+Z*fore;
                V cross = X*(right-left);
                Panel(a,b,b+cross,a+cross,-Y,0x9b7a58,Wood,0xb5946d);
                int count = (int)Ceiling((fore-aft)/1.21f);
                for (int j = 0; j < count; ++j)
                {
                    V rib = V.Lerp(a,b,(j+.5f)/count)-Y*.046f;
                    Beam(rib,rib+cross,.148f,0x704b37,Wood,.092f);
                    foreach (int side in Sides)
                    {
                        if (side < 0 && left > -half || side > 0 && right < half) continue;
                        V post = rib+X*(side > 0 ? right-left-.086f : .086f);
                        Box(post-Y, .13f,2,.165f,0x78513c);
                        Beam(post-Y*.304f,post-X*(side*.354f),.105f,Teak);
                    }
                }
            }
            Bearers(-half,half,Ship.Aft,Ship.WingAft);
            Bearers(-half,Ship.Wing,Ship.WingAft,Ship.End);
            Bearers(-half,Ship.Inner,Ship.End,Ship.Head);
            Bearers(-half,Ship.Wing,Ship.Head,Ship.WingFore);
            Bearers(-half,half,Ship.WingFore,Ship.Fore);
            foreach (float x in new[] { Ship.PassageL-.037f,Ship.PassageR+.037f })
                Box(bottom+X*x+Z*Ship.Bulkhead-Y*1.04f,.108f,2.08f,.144f,Teak);
            Box(bottom+X*((Ship.PassageL+Ship.PassageR)*.5f)+Z*Ship.Bulkhead-Y*.052f,
                Ship.PassageR-Ship.PassageL+.21f,.106f,.155f,Teak);
        }

        void Companionway(V o)
        {
            const float width = Ship.Outer-Ship.Inner, head = Ship.Head, end = Ship.End;
            V above = o+X*Ship.Mid;
            // The bronze nonslip strip and the pitch of the steps meet on
            // the same nosing line used by the walking capsule.
            for (int i = 0; i < Ship.Steps; ++i)
            {
                V edge = above+Z*(head-(i+1)*Ship.Tread)-Y*((i+1)*Ship.Rise);
                V tread = edge+Z*(Ship.Tread*.5f);
                Box(tread-Y*.041f,width,.082f,Ship.Tread+.021f,i%3 == 1 ? 0x986b4a : 0xa37954);
                Box(edge+Y*.003f+Z*.011f,width-.04f,.009f,.035f,Brass,Metal);
                Box(edge+Z*(Ship.Tread-.018f)+Y*(Ship.Rise*.5f),width,Ship.Rise,.038f,Teak);
                foreach (int s in Sides)
                {
                    V pin = tread+X*(s*(width*.5f-.081f));
                    Spar(pin,pin+Y*.005f,.013f,.012f,Iron,Metal,6);
                }
            }
            Box(above+Z*head-Y*.014f,width+.13f,.04f,.074f,Brass,Metal);
            Box(above+Z*(end-.04f)-Y*.068f,width+.16f,.138f,.08f,Teak);
            foreach (float x in new[] { Ship.Inner-.0375f,Ship.Outer+.0375f })
            {
                V side = o+X*x;
                int s = x < Ship.Mid ? 1 : -1;
                V rail = side+Y*.877f;
                Box(side+Z*((head+end)*.5f)-Y*(Ship.Drop*.5f-.074f),.075f,Ship.Drop+.148f,head-end,Pine);
                for (int i = 0; i < 13; ++i)
                {
                    V plank = side+Z*(end+(head-end)*(i+.5f)/13);
                    Box(plank-Y*1.051f,.084f,2.33f,(head-end)/13-.009f,i%2 == 0 ? 0x577d72 : 0x5e8378);
                }
                V grip = rail+Z*head+X*(s*.125f);
                V down = grip-Z*Ship.Run-Y*Ship.Drop;
                Beam(grip,down,.084f,Oak);
                for (int j = 0; j <= 4; ++j)
                {
                    V post = side+Z*(head+(end-head)*j*.25f);
                    Spar(post,post+Y*.907f,.065f,.059f,0x72412d);
                    Spar(post+Y*.816f,post+Y*.926f,.069f,.071f,Brass,Metal);
                    V pin = V.Lerp(grip,down,j*.25f);
                    Spar(pin-X*(s*.13f),pin,.018f,.018f,Brass,Metal,6);
                }
                Beam(rail+Z*end,rail+Z*head,.092f,Teak);
                Beam(side+Z*end+Y*.478f,side+Z*head+Y*.478f,.055f,Teak);
            }
            foreach (float y in new[] { .095f,.478f,.877f })
                Box(above+Z*(end-.026f)+Y*y,width+.115f,y == .095f ? .174f : .088f,.098f,y < .4f ? Pine : Teak);
        }

        void RidingLantern(V eye, V normal)
        {
            Beam(eye-normal*.10f+Y*.343f,eye+normal*.24f+Y*.343f,.039f,Iron,Metal);
            V hook = eye+normal*.186f;
            Lantern(hook,.58f);
            Beam(hook+Y*.353f,hook+Y*.51f,.019f,Iron,Metal);
        }

        void CargoBins(V p, Point half, float high)
        {
            bool end = half.X > half.Z;
            V along = end ? X : Z, face = end ? Z : X;
            float length = end ? half.X : half.Z, depth = end ? half.Z : half.X;
            int count = end ? 4 : 5;
            float pitch = length*2/count;
            for (int j = 0; j < count; ++j)
            {
                V item = p+along*(pitch*(j+.5f)-length);
                if (j%3 == 1 || end && j == 2)
                    Cask(item,pitch*1.008f);
                else
                {
                    float size = pitch*.878f;
                    Crate(item,size);
                    if (high > 2*size+.05f)
                        Crate(item+Y*size,size*.937f);
                }
            }
            V left = p+face*(depth-.035f)-along*length;
            V across = along*(length*2);
            foreach (float y in new[] { .131f,.588f })
                Beam(left+Y*y,left+Y*y+across,.093f,Teak);
            for (int i = 0; i <= count; ++i)
            {
                V a = left+along*(pitch*i);
                Beam(a,a+Y*.744f,.095f,Pine);
                if (i != count)
                {
                    V b = a+Y*.713f;
                    Cord(b,b+along*pitch,.11f,.023f,Hemp,5);
                }
            }
            if (end)
            {
                V shelf = p+Y*1.039f;
                Box(shelf,half.X*2,.09f,half.Z*2,Teak);
                for (int i = 0; i < 6; ++i)
                {
                    V roll = shelf+X*((i-2.5f)*.562f)+Y*.146f;
                    Spar(roll-Z*.319f,roll+Z*.31f,.089f,.10f,i%2 == 0 ? Hemp : Linen,Cloth,10);
                    foreach (int sign in Sides)
                        Hoop(roll+Z*(sign*.19f),X,Y,.097f,.015f,Umber,Rope,10);
                }
            }
        }
    }
}
