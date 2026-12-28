using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // An empty berth after a delivery. The same painted rail, banded
        // fender and tarred line travel with the chest up the bank.
        internal IEnumerable<Chunk> ExchangeSteps(TradeStand stand)
        {
            V n = At(stand.Forward,0), u = V.Cross(Y,n);
            V basePoint = At(stand.Center,stand.Level(island));
            V toe = At(harbor.Landing,Harbor.Deck)-Z*harbor.PierLength;
            int side = island.Port.Seller.X < harbor.Landing.X ? -1 : 1;
            V outboard = X*side;
            V pad = FirstPile(toe,side)+Z*(PileSpan*.5f)+outboard*.296f;
            // Raise the cleat above the rope rail on a painted riser.
            V sill = pad+Y*.29f;
            Box(pad+Y*.058f,.334f,.461f,.97f,Pine);
            Box(sill-Y*.029f,.365f,.058f,1.04f,Teak);
            BoatPaint(pad+Y*.121f-outboard*.17f,Z*side,Y,-outboard,.83f);
            Mooring(sill);
            foreach (int end in Sides)
            {
                V strap = pad+Z*(end*.369f)-outboard*.168f;
                Box(strap+Y*.05f,.028f,.414f,.047f,Brass,Metal);
                Spar(strap+Y*.201f,strap+Y*.201f-outboard*.025f,.024f,.02f,Gold,Metal,6);
                V knee = pad+Z*(end*.369f)-Y*.192f;
                Beam(knee-outboard*.365f,knee+outboard*.13f,.137f,Umber);
                V edge = knee+outboard*.085f;
                Cord(edge+Y*.185f,edge+outboard*.134f-Y*.094f,.035f,.02f,Hemp,3);
                V fender = edge+outboard*.134f;
                Turn(fender,Cloth,9,(-.548f,.057f,Pitch),(-.48f,.11f,0x966d44),(-.402f,.119f,Hemp),
                    (-.316f,.132f,Pine),(-.277f,.131f,Gold),(-.152f,.112f,Jade),(-.076f,.056f,Hemp));
            }
            V coil = sill+outboard*.204f-Y*.204f;
            Ring(coil,Y,Z,.089f,.204f,.017f,Hemp,Cloth,38,3.5f);
            Cord(sill+Y*.206f+outboard*.08f,coil+Y*.104f,0,.016f,Hemp,2);
            Spar(coil+Y*.083f,coil+Y*.226f,.028f,.031f,Red,Cloth,6);

            yield return null;
            if (!stand.Outboard) UnloadingCloth(stand);
            if (!stand.Present) yield break;
            yield return null;

            foreach (int end in Sides)
            {
                Point post = stand.Post(end);
                Point foot = post+stand.Forward*.41f;
                V rear = At(post,stand.Floor(island,post)), front = At(foot,stand.Floor(island,foot));
                V a = At(post,basePoint.Y+.271f), b = At(foot,a.Y);
                if (stand.Outboard)
                {
                    // The sea bed can lie several metres below the buyer.
                    // Through-bolt two knees to the outside of the stringer.
                    V tie = FirstPile(toe,side);
                    tie.Z = front.Z;
                    V pin = tie-Y*.246f;
                    Beam(rear-Y*.072f-n*.057f,tie-Y*.072f,.116f,Teak);
                    Beam(pin,rear-Y*.084f,.092f,Umber);
                }
                Beam(rear-Y*.082f,a+Y*1.99f,2*TradeStand.PostHalf,Teak);
                Beam(front-Y*.077f,b,.106f,Umber);
                Beam(a,b+n*.065f,.112f,Oak);
                V bolt = b+n*.066f;
                Spar(bolt,bolt+n*.015f,.027f,.026f,Brass,Metal,6);
            }
            SailCover(stand,basePoint,n,u);
            yield return null;
            SeaChest(basePoint,n,u);
            yield return null;
            V mouth = At(stand.Slot,stand.SlotY(island));
            JobBox(mouth,n,u);
            BiscuitTray(basePoint+Y*.89f-u*(.193f*stand.MailSide)+n*.052f,n,u);
        }

        void SeaChest(V p, V n, V u)
        {
            void Timber(float y, float w, float h, float d, int c) =>
                Slab(p+Y*y+n*.05f,u*w,Y*h,n*d,c);
            Timber(.349f,.932f,.059f,.394f,Pitch);
            Timber(.405f,.867f,.065f,.352f,Oak);
            Timber(.578f,.862f,.281f,.349f,Pine);
            Timber(.75f,.867f,.062f,.352f,Jade);
            Timber(.81f,.917f,.052f,.39f,Teak);
            Timber(.861f,.936f,.058f,.403f,Oak);
            foreach (int side in Sides)
            {
                V run = p+u*(side*.336f);
                foreach (int face in Sides)
                {
                    V band = run+n*(.05f+face*.177f);
                    Slab(band+Y*.577f,u*.051f,Y*.408f,n*.011f,Brass,Metal);
                    Slab(band+Y*.814f+n*(face*.023f),u*.051f,Y*.115f,n*.016f,Brass,Metal);
                    foreach (int end in Sides)
                    {
                        V pin = band+n*(face*.006f)+Y*(.581f+end*.142f);
                        Spar(pin,pin+n*(face*.008f),.014f,.009f,Gold,Metal,6);
                    }
                }
                // A rope becket on each end falls slack between two eyes.
                V grip = p+u*(side*.453f)+n*.064f+Y*.665f;
                Slab(grip-u*(side*.015f),u*.032f,Y*.069f,n*.287f,Teak);
                Cord(grip-n*.11f,grip+n*.11f,.115f,.021f,Hemp,8);
            }
            V catchPlate = p+n*.251f+Y*.775f;
            Slab(catchPlate,u*.097f,Y*.146f,n*.024f,Iron,Metal);
            Spar(catchPlate-Y*.034f,catchPlate-Y*.034f+n*.022f,.031f,.026f,Gold,Metal);
            // A narrow till on the lid and a brass handle below the hasp.
            V till = p+n*.238f+Y*.568f;
            Slab(till,u*.402f,Y*.118f,n*.032f,Teak);
            Slab(till+n*.02f+Y*.031f,u*.263f,Y*.016f,n*.01f,Pitch);
            foreach (int side in Sides)
            {
                V eye = till+n*.021f-Y*.017f+u*(side*.071f);
                Spar(eye,eye+n*.019f,.023f,.018f,Brass,Metal);
                Spar(eye+n*.019f,eye+n*.019f-Y*.064f,.01f,.015f,Gold,Metal,5,false);
            }
            V bar = till+n*.04f-Y*.081f;
            Spar(bar-u*.091f,bar+u*.091f,.017f,.017f,Brass,Metal);
            BoatPaint(p-n*.126f+Y*.552f,-u,Y,-n,.66f);
        }

        // A folded order protrudes through an actual gap in a red tin
        // box. The projecting cap sheds rain clear of the paper.
        void JobBox(V lip, V n, V u)
        {
            V p = lip-n*.177f;
            Slab(p,u*.355f,Y*.031f,n*.297f,Pitch);
            Slab(p-Y*.13f,u*.374f,Y*.2f,n*.319f,0xb53527,Metal);
            Slab(p+Y*.057f,u*.374f,Y*.054f,n*.319f,Red,Metal);
            Slab(p+Y*.091f,u*.402f,Y*.018f,n*.348f,Copper,Metal);
            Slab(p+Y*.114f,u*.361f,Y*.03f,n*.312f,Red,Metal);
            // Incised in the lid plate on delivery. This is the dispatch
            // count, while live remaining packs belong to the village.
            V slip = p+Y*.125f;
            Slab(slip,u*.26f,Y*.013f,n*.178f,Brass,Metal);
            for (int i=0; i<island.Port.Stock; ++i)
            {
                V tick = slip+u*(.021f*(i%10)-.099f)+n*(.047f-.035f*(i/10))+Y*.007f;
                Slab(tick,u*.005f,Y*.002f,n*.023f,Pitch,Matte);
            }
            foreach (int side in Sides)
            {
                V corner = p+u*(.165f*side);
                Slab(corner,u*.044f,Y*.068f,n*.32f,Copper,Metal);
                Slab(corner-Y*.126f+n*.162f,u*.016f,Y*.205f,n*.01f,Brass,Metal);
                V stud = corner-Y*.204f+n*.166f;
                Spar(stud,stud+n*.007f,.01f,.008f,Gold,Metal,6);
            }
            Slab(lip+Y*.033f-n*.021f,u*.341f,Y*.012f,n*.059f,Brass,Metal);
            Slab(lip-Y*.028f-n*.016f,u*.311f,Y*.011f,n*.049f,Brass,Metal);
            V top = lip-Y*.018f+n*.012f;
            V fold = top-Y*.119f+n*.013f;
            Slab((top+fold)*.5f,u*.225f,top-fold,n*.007f,0xdbac6c,Matte);
            Slab(top-n*.033f+Y*.003f,u*.225f,Y*.006f,n*.068f,Linen,Matte);
            V seal = top-Y*.08f+n*.018f;
            Tri(top-u*.113f+n*.005f,top+u*.113f+n*.005f,seal,n,0xffedba,Matte,Linen);
            Spar(seal-n*.004f,seal+n*.006f,.025f,.023f,0x9b2f23,Matte,9);
            Spar(seal+n*.006f,seal+n*.008f,.014f,.012f,Gold,Metal,5);
        }

        void BiscuitTray(V p, V n, V u)
        {
            Slab(p+Y*.018f,u*.454f,Y*.036f,n*.36f,Pitch);
            foreach (int side in Sides)
            {
                Slab(p+u*(side*.216f)+Y*.041f,u*.021f,Y*.082f,n*.361f,Oak);
                Slab(p+n*(side*.17f)+Y*.048f,u*.419f,Y*.073f,n*.02f,Teak);
            }
            V bale = p+u*.104f+Y*.112f;
            Slab(bale,u*.162f,Y*.159f,n*.269f,Linen,Cloth);
            Slab(bale+Y*.077f,u*.166f,Y*.021f,n*.232f,Hemp,Cloth);
            Slab(bale,u*.054f,Y*.181f,n*.274f,Pine,Cloth);
            Slab(bale,u*.172f,Y*.187f,n*.022f,Brass,Cloth);
            V stack = p-u*.098f+Y*.038f;
            if (Market.For(island).Pack == MarketPack.ShipBiscuit)
            {
                for (int i=0; i<3; ++i)
                {
                    V rim = stack+Y*(i*.036f);
                    Turn(rim,Matte,9,(0,.071f,Teak),(.006f,.086f,Oak),(.028f,.089f,0xd08a46),(.036f,.077f,0xffc577));
                }
                V toast = stack+Y*.108f;
                for (int i=0; i<6; ++i)
                {
                    V dot = toast+Rad(i*Tau/6)*.045f;
                    Spar(dot,dot+Y*.003f,.008f,.006f,Teak,Matte,5);
                }
            }
            else
            {
                Slab(stack+Y*.058f,u*.179f,Y*.116f,n*.206f,Hemp,Cloth);
                Slab(stack+Y*.058f,u*.19f,Y*.127f,n*.031f,Red,Cloth);
            }
            // The opening price is a row of hammered brass studs.
            for (int i=0; i<island.Port.Price; ++i)
            {
                V coin = p+n*.179f+Y*.052f+u*((i-(island.Port.Price-1)*.5f)*.061f);
                Spar(coin,coin+n*.009f,.023f,.021f,Gold,Metal,9);
            }
        }

        // The line between the reefed sail and the header carries the
        // load back to the two posts. No stays run across the approach.
        void SailCover(TradeStand stand, V p, V n, V u)
        {
            V ridge = p-n*.21f+Y*2.716f;
            V stem = p-n*.21f+Y*2.224f;
            Beam(stem-u*.63f,stem+u*.63f,.113f,Pine);
            Beam(ridge-u*.918f,ridge+u*.918f,.071f,Oak);
            foreach (int side in Sides)
            {
                V heel = stem+u*(.413f*side);
                V head = ridge+u*(.413f*side);
                Beam(heel,head,.091f,Teak);
                V arm = heel+Y*.093f;
                Beam(arm-n*.51f,arm+n*.946f,.079f,Oak);
                Beam(heel-Y*.347f,arm+n*.316f,.079f,Teak);
                // Tie in below the ridge so the sagging cloth clears
                // both stays mid-span and wraps over the spar at each end.
                Beam(head-Y*.08f,arm+n*.946f-Y*.018f,.067f,Teak);
                Beam(head-Y*.08f,arm-n*.51f-Y*.018f,.061f,Umber);
                V pin = heel+n*.041f;
                Spar(pin,pin+n*.021f,.028f,.021f,Gold,Metal,6);
                V tail = ridge+u*(.899f*side);
                Spar(tail,tail+u*(side*.037f),.059f,.043f,Brass,Metal,8);
            }
            foreach (int end in Sides)
            {
                float run = end > 0 ? .946f : -.51f;
                // The bolt-rope draws in slightly between the two yards.
                V Edge(float x, float t) => ridge+Y*.048f+u*(x*(.892f-.055f*Sin(PI*t)))+n*(t*run)
                    -Y*(.346f*t+(.047f+.052f*(1-x*x))*Sin(PI*t)-.010f*Sin(PI*t)*Sin(9*x*x+7*t));
                V Hem(float x, float drop) => Edge(x,1)-Y*drop+n*(end*.026f);
                V left = Edge(-1,1)-Y*.043f, right = Edge(1,1)-Y*.043f;
                Spar(left,right,.041f,.041f,Teak);
                for (int i=0; i<9; ++i)
                {
                    float a = 2f*i/9-1, b = 2f*(i+1)/9-1, mid = (a+b)*.5f;
                    // Two summers of salt and sun have had the colour out of it.
                    int stripe = Mix(i==1 || i==7 ? Gold : i%2==0 ? 0x26777d : 0xc4b797,0x9f9680,.46f);
                    V Lie(float s, float t) => Edge(a+(b-a)*s,t);
                    int Worn(float s, float t) => Tint(stripe,1-.05f-.16f*t*t-.10f*Rules.Unit((ulong)(i*2+(int)(s*2)),0x72756e73)*(1-t));
                    Drape(Lie,2,5,Worn);
                    foreach (int face in Sides)
                    {
                        V lip = Hem(mid,.150f+.056f*Rules.Unit((ulong)i,0x68656d));
                        Panel(Edge(a,1),Edge(b,1),Hem(b,.129f),Hem(a,.129f),n*(face*end),Tint(stripe,.8f),Cloth,Tint(stripe,.66f));
                        Tri(Hem(a,.129f),Hem(b,.129f),lip,n*(face*end),Tint(stripe,.66f),Cloth);
                    }
                }
                foreach (int side in Sides)
                    Cord(ridge+u*(.86f*side),Edge(side,1)-Y*.06f,.047f,.017f,Hemp,5);
            }

            V sign = stem-Y*.446f;
            V lamp = sign-u*(.208f*stand.MailSide);
            V board = sign+u*(.132f*stand.MailSide);
            Slab(board,u*.393f,Y*.353f,n*.043f,Teak);
            foreach (int side in Sides)
            {
                V eye = board+u*(side*.143f);
                Cord(eye+Y*.168f,eye+Y*.401f,0,.013f,Hemp,1);
                V paint = board+n*(side*.027f);
                Slab(paint,u*.359f,Y*.314f,n*.015f,Pine);
                BoatPaint(paint+n*(side*.009f),u*side,Y,n*side,.794f);
            }
            V foot = lamp-Y*.185f;
            Lantern(foot,.57f);
            Spar(foot+Y*.336f,lamp+Y*.408f,.013f,.014f,Iron,Metal);
        }

        // The cutter's mark on both boards and chest. Two sails, a
        // painted gunwale and a pair of curling wave crests.
        void BoatPaint(V p, V u, V up, V n, float scale)
        {
            V Mark(float x, float y) => p+(u*x+up*y)*scale;
            Panel(Mark(-.198f,-.023f),Mark(.198f,-.023f),Mark(.125f,-.088f),Mark(-.114f,-.088f),n,Gold,Matte,Red);
            Tri(Mark(-.156f,-.006f),Mark(-.023f,.152f),Mark(-.023f,-.006f),n,Linen,Cloth);
            Tri(Mark(.003f,-.006f),Mark(.003f,.122f),Mark(.143f,-.006f),n,Gold,Cloth,Linen);
            for (int i=-1; i<=1; ++i)
            {
                float x = i*.114f;
                Tri(Mark(x-.073f,-.14f),Mark(x,-.091f),Mark(x+.065f,-.14f),n,0x65b6b5,Matte,Linen);
            }
        }

        // Unroll a waterproof sling between the landed stock and its
        // timber rack. The woven body follows grade under passing feet.
        void UnloadingCloth(TradeStand stand)
        {
            Point toward = island.Port.Seller-stand.Center;
            float start = stand.Present ? -.073f : -.278f;
            float length = Max(.84f,toward.Length+.368f);
            Point axis = toward.Length > .57f ? toward.Unit : stand.Forward;
            int rows = (int)Ceiling(length/.14f);
            V Fold(float x, float t)
            {
                float dart = Abs(x)*Abs(2*t-1);
                Point at = stand.Center+axis*(start+length*t)+axis.Right*(x*(.416f-.041f*dart));
                return Ground(at)+Y*(.022f+.006f*Cos(PI*(2*x+5*t))+.011f*dart);
            }
            int[] bands = { 0x744631,0x2a5b58,0xd49847,0x88613b,0xa98659,0xa98659,0xa98659,0x88613b,0xd49847,0x2a5b58,0x744631 };
            float[] edge = { -1,-.94f,-.76f,-.69f,-.64f,-.21f,.21f,.64f,.69f,.76f,.94f,1 };
            for (int j=0; j<rows; ++j)
            {
                float a = j/(float)rows, b = (j+1f)/rows;
                for (int i=0; i<bands.Length; ++i)
                {
                    int c = bands[i];
                    Panel(Fold(edge[i],a),Fold(edge[i+1],a),Fold(edge[i+1],b),Fold(edge[i],b),Y,c,Cloth,Tint(c,.95f));
                }
            }
            foreach (int side in Sides)
            {
                V ring = Fold(side*.846f,.936f);
                Spar(ring,ring+Y*.006f,.038f,.034f,Brass,Metal,7);
                Spar(ring+Y*.006f,ring+Y*.009f,.018f,.016f,Pitch,Matte,7);
            }
            // A tied packet stays with the sling at the delivery address.
            // In a narrow lane it serves as the entire walkable exchange.
            Point origin = stand.Center+axis*(start+length-.304f);
            V OnSling(float x, float z, float y) => Ground(origin + axis.Right*x + axis*z) + Y*y;
            void Strip(float a, float b, float x, float z, float y, int tint)
            {
                Panel(OnSling(a,x,y),OnSling(b,x,y),OnSling(b,z,y),OnSling(a,z,y),Y,tint,Cloth,Tint(tint,.8f));
            }
            foreach (int side in Sides)
            {
                V a = OnSling(side*.181f,-.12f,.041f), b = OnSling(side*.181f,.12f,.041f);
                V c = OnSling(side*.155f,-.1f,.068f), d = OnSling(side*.155f,.1f,.068f);
                Panel(a,b,d,c,Y,Teak,Cloth,Hemp);
                Panel(OnSling(-.181f,side*.12f,.041f),OnSling(.181f,side*.12f,.041f),
                      OnSling(.155f,side*.1f,.068f),OnSling(-.155f,side*.1f,.068f),Y,Oak,Cloth,Hemp);
            }
            Strip(-.155f,.155f,-.1f,.1f,.068f,0xd5aa68);
            Strip(-.164f,.164f,-.032f,.032f,.073f,Pine);
            Strip(-.024f,.024f,-.113f,.113f,.077f,0x85412c);
            V tie = OnSling(0,0,.077f);
            Spar(tie,tie+Y*.009f,.029f,.025f,Brass,Metal,6);
            if (stand.Present) return;

            // Set a thin timber tally and a letter slot into the cover.
            // Each follows the bank, including when the road climbs steeply.
            Point at = stand.Slot;
            V Along(Point d) => (Ground(at+d*.14f)-Ground(at-d*.14f))/.28f;
            V n = Along(axis), u = Along(axis.Right);
            V lip = At(at,stand.SlotY(island));
            Slab(lip-Y*.018f,u*.331f,Y*.028f,n*.25f,Teak);
            Slab(lip-Y*.009f,u*.29f,Y*.024f,n*.207f,Red,Metal);
            Slab(lip+Y*.005f,u*.251f,Y*.009f,n*.038f,Pitch);
            Slab(lip+Y*.012f-n*.061f,u*.186f,Y*.005f,n*.098f,Linen,Matte);
            Spar(lip+Y*.015f-n*.06f,lip+Y*.019f-n*.06f,.024f,.022f,Red,Matte);
            at -= axis.Right*(.352f*stand.MailSide);
            u = Along(axis.Right);
            n = Along(axis);
            V tally = Ground(at)+Y*.048f;
            Slab(tally,u*.331f,Y*.026f,n*.25f,Teak);
            for (int i=0; i<island.Port.Price; ++i)
            {
                V stud = tally+u*((i-(island.Port.Price-1)*.5f)*.054f)+n*.08f+Y*.013f;
                Spar(stud,stud+Y*.007f,.021f,.019f,Gold,Metal,8);
            }
            for (int i=0; i<island.Port.Stock; ++i)
            {
                V tick = tally+u*(.022f*(i%10)-.099f)+n*(.013f-.024f*(i/10))+Y*.014f;
                Slab(tick,u*.008f,Y*.004f,n*.019f,Gold,Metal);
            }
        }
    }
}
