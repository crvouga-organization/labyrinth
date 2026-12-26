using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Contracts.PierHouse;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // The cap carries a perch. The ends and overhang also delimit the
    // clearance a bird needs when approaching from the pier.
    public static class StageRoof
    {
        public const float Start = Front - .334f, End = Back + .394f;
        public const float Edge = Half + .42f, Cap = .216f;
        public static float Top(PierHouse room) => Harbor.Deck + room.Ridge + Cap * .5f;
    }

    internal sealed partial class Workshop
    {
        // A trestle at each pile, sill above the wash, crossed knees down
        // to the driven timbers. The decking butts into the main walk.
        void Trestles(PierHouse room)
        {
            V P(float d, float z, float h) => At(room.At(d,z),Harbor.Deck+h);
            var floor = room.Floor;
            Box(At(floor.Center,Harbor.Deck-.117f),Depth,.106f,2*floor.Half.Z,Pitch);
            const int count = 33;
            float step = 2*floor.Half.Z/count;
            for (int i = 0; i < count; i++)
            {
                float z = (i+.5f)*step-floor.Half.Z;
                int tone = Mix(0x775949,0xb39676,Rules.Unit(island.Seed,(ulong)(831+i)));
                Box(P(Depth*.5f,z,-.034f),Depth,.068f,step-.006f,tone);
                // Salt and drips darken the standing boards at the sill.
                if (Abs(z) > Jamb)
                    Box(P(Front*.5f,z,.002f),Front,.004f,step-.008f,Tint(tone,.74f));
            }
            for (int bay = 0; bay <= 3; bay++)
            {
                float z = bay*Harbor.Bay-Half;
                Beam(P(.08f,z,-.284f),P(Depth,z,-.284f),.26f,Umber);
                for (int row = 1; row <= 2; row++)
                {
                    float d = row*Back*.5f;
                    float foot = QuayFitting.Heel(island.Sample(room.At(d,z)).Y)-Harbor.Deck;
                    V wet = P(d,z,Harbor.Sea-Harbor.Deck+.182f);
                    Spar(P(d,z,foot),wet,.176f,.164f,Tar,Wood,8,false);
                    Spar(wet,P(d,z,-.164f),.164f,.16f,Teak,Wood,8,false);
                    float knee = Max(foot+.09f,-1.62f);
                    if (knee < -.57f)
                    {
                        Beam(P(d,z,knee),P(d-1.42f,z,-.254f),.144f,Umber);
                        if (bay < 3) Beam(P(d,z,knee),P(d,z+1.4f,-.245f),.142f,Teak);
                    }
                }
            }
            foreach (int side in Sides)
                Beam(P(side < 0 ? Front : Back,-Half-.16f,-.255f),
                     P(side < 0 ? Front : Back,Half+.16f,-.255f),.24f,Pitch);
        }

        internal void PierStage(PierHouse room)
        {
            Trestles(room);
            V P(float d, float z, float h) => At(room.At(d,z),Harbor.Deck+h);
            V sea = X*room.Side;
            int siding = room.Fish ? 0x436966 : 0x8a4936;
            int trim = room.Fish ? 0xb7a67a : 0x655040;
            float eave = room.Eaves, ridge = room.Ridge;
            // All openings stop at the same posts as the body and sight
            // tests. Keep the splitting shutter open to the water.
            for (int i = 0; i < (room.TakingIn ? 15 : 9); i++)
            {
                if (i >= 9 && i < 12) continue; // bench and stock
                var (box,low) = room.Part(i);
                float h = box.Top-low;
                bool end = i == 4 || i == 5 || i >= 12;
                V n = end ? (i == 5 ? Z : -Z) : (i < 2 || i == 6 ? -sea : sea);
                float width = 2*(end ? box.Half.X : box.Half.Z);
                Box(At(box.Center,low+h*.5f),box.Half.X*2,h,box.Half.Z*2,Umber);
                Boarding(At(box.Center,low)+n*(Wall+.001f),n,width,h,.238f,siding);
                Boarding(At(box.Center,low)-n*(Wall+.001f),-n,width,h,.296f,room.Fish ? 0x967553 : Teak);
            }
            if (room.TakingIn) FreightHatch(room, siding);
            if (room.Airing)
            {
                // Wind crosses the full width above the splash boards. The
                // low ledge carries the ends of the drying poles. Two boards
                // protect the tie and the hinge of each propped rain flap.
                for (int i = 0; i < 2; ++i)
                {
                    int side = 2*i-1;
                    V outwards = Z*side;
                    var (cap,bottom) = room.Part(room.Parts-2+i);
                    float h = cap.Top-bottom;
                    Box(At(cap.Center,bottom+h*.5f),cap.Half.X*2,h,cap.Half.Z*2,Umber);
                    Boarding(At(cap.Center,bottom)+outwards*PierHouse.Upright,outwards,
                             2*cap.Half.X,h,.224f,siding);
                    Beam(P(Front,side*Half,RailHeight-.054f),P(Back,side*Half,RailHeight-.054f),
                         .237f,trim,Wood,.108f);
                    for (int j = 0; j < PierHouse.Frames; ++j)
                    {
                        V a = P(Station(j),side*Half,Head+.065f) + outwards*.158f;
                        V b = P(Station(j+1),side*Half,Head+.065f) + outwards*.158f;
                        V fall = outwards*1.056f - Y*.412f;
                        V up = V.Normalize(outwards*.412f+Y*1.056f);
                        for (int k = 0; k < 6; k++)
                            Slab(V.Lerp(a,b,(k+.5f)/6f)+fall*.5f,(b-a)*.16f,up*.056f,fall,
                                 Tint(siding,.921f+.17f*Rules.Unit(island.Seed,(ulong)(1307+j*6+k))));
                        Beam(a+fall,b+fall,.082f,trim);
                        foreach (var end in new[] { V.Lerp(a,b,.126f), V.Lerp(a,b,.874f) })
                        {
                            Beam(end-up*.041f,end+fall-up*.041f,.059f,Oak);
                            Beam(end+fall*.842f-up*.07f,end-Y*.903f,.045f,Pitch);
                            Spar(end-X*.085f,end+X*.085f,.046f,.046f,Iron,Metal,6);
                        }
                    }
                }
            }
            foreach (int side in Sides)
            {
                float d = side < 0 ? Front : Back;
                V basePoint = P(d,0,eave), peak = P(d,0,ridge), n = sea*side;
                V cross = Z*Half;
                Tri(basePoint-cross,basePoint+cross,peak,n,siding,Wood);
                Tri(basePoint-cross,basePoint+cross,peak,-n,Umber,Wood);
                Beam(basePoint-cross,basePoint+cross,.282f,trim);
                Beam(basePoint,peak,.175f,Pitch);
                for (int j = 1; j < 11; j++)
                {
                    float a = j/11f;
                    V pin = basePoint+cross*(a*2-1);
                    if (j != 5 && j != 6)
                        Beam(pin,pin+Y*((ridge-eave)*(1-Abs(2*a-1))),.069f,Tint(trim,.88f));
                }
                float jamb = side < 0 ? Jamb : PierHouse.Window;
                foreach (int s in Sides)
                {
                    V stile = P(d,(jamb+.096f)*s,0), post = P(d,Half*s,0);
                    Beam(stile,stile+Y*eave,.208f,trim);
                    Beam(post,post+Y*eave,.295f,Pitch);
                    Box(post+Y*.279f,.314f,.558f,.314f,Umber);
                    // Both leaves lie back against the boards. Strap hinges
                    // and a stay keep them from blowing into the lane.
                    float bottom = side < 0 ? .058f : 1.16f;
                    float height = Head-bottom;
                    V hinge = P(d,jamb*s,bottom)+n*.164f;
                    for (int k = 0; k < 6; k++)
                        Box(hinge+Z*(s*(k+.5f)*jamb/6)+Y*(height*.5f),.081f,height,jamb/6-.006f,
                            Tint(side < 0 ? Teak : siding,.91f+.043f*((k+2)%5)));
                    V edge = hinge+Z*(jamb*s);
                    Beam(hinge+n*.053f+Y*.13f,edge+n*.053f+Y*(height-.13f),.089f,Oak);
                    foreach (float y in new[] { .154f,height-.154f })
                        Beam(hinge+n*.071f+Y*y,edge+n*.071f+Y*y,.072f,Iron,Metal);
                }
                Beam(P(d,-jamb-.22f,Head+.033f),P(d,jamb+.22f,Head+.033f),.257f,Pitch);
                if (side > 0) Box(P(d,0,1.11f),.379f,.083f,2*PierHouse.Window+.14f,Oak);
            }

            // Rafters, ties, open soffits, lapped courses and a weather cap.
            const float start = StageRoof.Start, endRun = StageRoof.End;
            for (int i = 0; i <= PierHouse.Frames; i++)
            {
                float d = Station(i);
                Beam(P(d,-Half,eave-.08f),P(d,Half,eave-.08f),.176f,Teak);
                Beam(P(d,0,eave-.075f),P(d,0,ridge-.067f),.14f,Umber);
                foreach (int s in Sides)
                {
                    Beam(P(d,0,ridge-.064f),P(d,(Half+.25f)*s,eave-.19f),.151f,Umber);
                    // The middle tie bears on the lintel over the hoist,
                    // leaving the full hatch clear down to the roller.
                    if (room.TakingIn && s < 0 && Abs(d-HatchCentre) < HatchHalf) continue;
                    Beam(P(d,s*Half,eave-.92f),P(d,s*(Half-.88f),eave-.075f),.153f,Teak);
                    Beam(P(d,s*Half,0),P(d,s*Half,eave-.04f),2*PierHouse.Upright,Umber);
                }
            }
            foreach (int s in Sides)
            {
                float edge = s*StageRoof.Edge;
                V fall = Z*edge-Y*((ridge-eave)*1.1f);
                V a = P(start,0,ridge), b = P(endRun,0,ridge);
                V normal = V.Normalize(Y+Z*(s*(ridge-eave)/Half));
                Slab((a+b+fall)*.5f-normal*.068f,b-a,normal*.13f,fall,0x654b3c);
                for (int i = 0; i < 13; i++)
                {
                    V toe = fall*((i+1)/13f), top = fall*(i/13f);
                    int roof = Tint(room.Fish ? 0x60584a : 0x443f38,.88f+.16f*Rules.Unit(island.Seed,(ulong)(47+i)));
                    Lap(a+toe,b+toe,b+top,a+top,normal,roof,.044f);
                }
                Beam(a,a+fall,.159f,trim);
                Beam(b,b+fall,.159f,trim);
                Beam(a+fall,b+fall,.154f,Umber);
            }
            Beam(P(start-.047f,0,ridge),P(endRun+.047f,0,ridge),StageRoof.Cap,Pitch);
            V peg = P(Front,0,eave+.13f);
            Beam(peg,peg-sea*.523f,.097f,Teak);
            V loop = peg-sea*.412f;
            Strand(loop,loop-Y*.206f,.012f,Tar);
            Lantern(loop-Y*.557f,.724f);
            if (room.Fish)
                Fish(peg-Z*.763f+Y*.54f-sea*.125f,Z,-sea,1.526f,true);
            else
            {
                // Two crossed keys above the tally desk.
                foreach (int s in Sides)
                {
                    V stock = peg-Z*(s*.644f)+Y*.37f-sea*.146f;
                    V bit = peg+Z*(s*.63f)+Y*1.15f-sea*.146f;
                    Beam(stock,bit,.089f,Gold,Metal);
                    Beam(bit,bit-Y*.235f,.084f,Gold,Metal);
                    Spar(stock,stock-sea*.062f,.172f,.162f,Brass,Metal,10);
                }
            }
            WharfStock(room);
        }

        // Goods enter over the end roller. Anchor the jib back into the
        // middle truss. The idle hook hangs clear of the lifting opening.
        void FreightHatch(PierHouse room, int siding)
        {
            V P(float x, float y, float reach = 0) =>
                At(room.At(HatchCentre + x, -Half - reach), Harbor.Deck + y);
            V across = X * room.Side;
            foreach (int s in Sides)
            {
                float jamb = s * (HatchHalf + .094f);
                Beam(P(jamb,0),P(jamb,room.Eaves),.208f,Teak);
                var hinge = P(HatchHalf*s,Roller+.027f,.174f);
                float height = HatchHead-Roller-.05f;
                V leaf = across*(s*HatchHalf);
                for (int j = 0; j < 5; j++)
                    Box(hinge+leaf*((j+.5f)/5)+Y*(height*.5f),HatchHalf*.195f,height,.069f,
                        Tint(siding,1.13f+.126f*Sin(17*j)));
                foreach (float y in new[] { .173f, height-.173f })
                {
                    V pin = hinge-Z*.067f+Y*y;
                    Beam(pin,pin+leaf,.083f,Oak);
                    Beam(pin-Z*.053f,pin+leaf*.72f-Z*.053f,.057f,Iron,Metal);
                    Spar(pin-Y*.11f,pin+Y*.11f,.042f,.042f,Iron,Metal,6);
                }
                Beam(hinge+Y*.19f-Z*.068f,hinge+leaf+Y*(height-.19f)-Z*.068f,.082f,Teak);
                // Two struts carry the thrust well outside the sash.
                Beam(P(jamb,HatchHead-.29f,.082f),P(0,Hoist-.08f,1.07f),.142f,Pitch);
                Box(P(jamb,Roller-.06f,.125f),.159f,.218f,.261f,Iron,Metal);
            }
            Beam(P(-1.44f,HatchHead+.087f),P(1.44f,HatchHead+.087f),.237f,Pitch);
            Spar(P(-HatchHalf,Roller-.047f,.128f),P(HatchHalf,Roller-.047f,.128f),.091f,.091f,Oak,Wood,10);
            foreach (float x in new[] { -.93f,-.18f,.18f,.93f })
                Spar(P(x-.037f,Roller-.047f,.128f),P(x+.037f,Roller-.047f,.128f),.097f,.097f,Iron,Metal);

            var arm = room.Part(16).Box;
            Box(At(arm.Center,Harbor.Deck+Hoist),2*arm.Half.X,.25f,2*arm.Half.Z,Oak);
            Beam(P(0,Hoist,-arm.Half.Z+.12f),P(0,room.Eaves,-arm.Half.Z+.12f),.18f,Teak);
            foreach (float z in new[] { -.11f,1.08f,arm.Half.Z-.09f })
                Box(P(0,Hoist,z),.253f,.271f,.084f,Iron,Metal);
            V upper = At(room.Part(17).Box.Center,Harbor.Deck+Hoist-.308f);
            V lower = upper-Y*.42f;
            Strand(upper+Y*.185f,upper,.04f,Tar);
            foreach (V hub in new[] { upper, lower })
            {
                Spar(hub-X*.084f,hub+X*.084f,.095f,.095f,Iron,Metal,10);
                foreach (int s in Sides)
                {
                    Box(hub+X*(s*.095f),.05f,.241f,.184f,Teak);
                    Spar(hub+X*(s*.114f),hub+X*(s*.135f),.034f,.034f,Brass,Metal,6);
                }
            }
            foreach (int s in Sides) Strand(upper+Z*(s*.1f),lower+Z*(s*.1f),.022f,Hemp);
            Hoop(lower-Y*.186f,X,Y,.091f,.022f,Iron,Metal,10);
            V cleat = P(.947f,Roller+.059f,-.23f);
            Beam(cleat-Y*.063f,P(1.258f,Roller-.053f),.104f,Teak);
            Beam(cleat-Y*.098f,cleat+Y*.089f,.091f,Pitch);
            Beam(cleat+Y*.07f-Z*.19f,cleat+Y*.07f+Z*.19f,.07f,Iron,Metal);
            // Return the hauling end over the right jamb. The line
            // remains beside the load through the full height of the door.
            V lead = P(.964f,HatchHead-.038f,-.142f);
            Spar(lead-X*.071f,lead+X*.071f,.086f,.086f,Iron,Metal,8);
            Strand(upper+X*.054f+Z*.073f,lead+Y*.064f,.016f,Hemp);
            Strand(lead+Z*.078f,cleat+Y*.061f,.016f,Hemp);
        }

        void WharfStock(PierHouse room)
        {
            var bench = room.Part(9).Box;
            V foot = At(bench.Center,Harbor.Deck), sea = X*room.Side;
            bool supplied = !island.Port.Abandoned;
            foreach (int s in Sides)
            {
                foreach (int j in Sides)
                {
                    V leg = foot+X*(s*.464f)+Z*(j*1.51f);
                    Beam(leg,leg+Y*(Counter-.068f),.126f,Pitch);
                }
                Beam(foot+X*(s*.463f)-Z*1.51f+Y*.688f,foot+X*(s*.463f)+Z*1.51f+Y*.688f,.135f,Teak);
            }
            V table = foot+Y*Counter;
            for (int i = -2; i <= 2; i++)
                Box(table+X*(i*.224f)-Y*.051f,.221f,.102f,3.26f,Tint(Oak,1-.041f*(i+2)));
            V salt = At(room.Part(10).Box.Center,Harbor.Deck);
            V store = At(room.Part(11).Box.Center,Harbor.Deck);
            if (room.Fish)
            {
                Net(salt+X*1.6f-Z*.433f+Y*2.35f,salt-X*1.6f-Z*.433f+Y*2.35f,1.11f);
                for (int i = -1; i <= 1; i++)
                    Cask(salt+X*(1.137f*i),.77f);
                Cask(store-X*.46f,1.04f);
                Crate(store+X*.446f,.832f);
                // Leave the centre plank clear for the incoming wicker.
                Box(table+Z*.90f+Y*.027f,.831f,.054f,1.13f,0x65422f);
                if (!supplied) return;
                for (int i = -1; i <= 1; i++)
                    Fish(table+Z*(.9f+i*.34f)+sea*(-.32f+.04f*i)+Y*.106f,sea,Y,.64f);
                for (int i = 0; i < 5; i++)
                    Fish(table+Z*(-1.49f+i*.184f)+sea*.328f+Y*.05f,-sea,Y,.571f);
                // Suspended from the tie over the salt tubs.
                V line = store+Z*.462f+Y*2.34f;
                Beam(line-X*.87f,line+X*.87f,.056f,Oak);
                foreach (int s in Sides) Strand(line+X*(s*.824f),line+X*(s*.824f)+Z*.37f+Y*(room.Eaves-2.34f),.013f);
                for (int i = -3; i <= 3; i++)
                    Fish(line+X*(i*.226f),-Y,-Z,.54f+.12f*Cos(i*2),true);
            }
            else
            {
                for (int i = -1; i <= 1; i++)
                {
                    if (room.TakingIn && i == 0) continue;
                    V at = room.TakingIn ? At(room.Part(i < 0 ? 10 : 15).Box.Center,Harbor.Deck) : salt+X*(1.13f*i);
                    Crate(at,.95f);
                    if (supplied && i != 0) Crate(at+Y*.972f,.564f);
                }
                foreach (int s in Sides)
                {
                    Crate(store+X*(s*.459f),.87f);
                    if (supplied) Crate(store+X*(s*.459f)+Y*.891f,.87f);
                }
                if (!supplied) return;
                Crate(table-Z*1.087f,.71f);
                // A merchant's open ledger, tally and ink stone.
                Box(table+Z*.191f+Y*.038f,.461f,.076f,.733f,Pitch);
                foreach (int s in Sides)
                {
                    V paper = table+Z*(.191f+s*.172f)+Y*.089f;
                    Box(paper,.447f,.026f,.328f,Linen);
                    for (int j = -3; j <= 3; j++)
                        Box(paper+Y*.014f+X*(.047f*j),.006f,.002f,.23f-.02f*(j&3),Umber);
                }
                Spar(table+Z*.855f,table+Z*.855f+Y*.109f,.103f,.085f,Iron,Metal);
                Strand(table+Z*.855f+Y*.07f,table+Z*.968f+Y*.422f,.012f,Hemp);
            }
        }
    }
}
