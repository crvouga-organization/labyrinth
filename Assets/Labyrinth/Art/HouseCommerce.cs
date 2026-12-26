using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Serve callers where the traffic is. The grocer weighs and
        // counts from the same edge the innkeeper draws a drink from.
        void PublicHall(Interior room, MarketRole role, float eave, int dye, float wear)
        {
            var bar = room.Counter;
            V n = At(bar.Face,0);
            V u = At(room.Table.Face,0); // from aisle towards the end of the bar
            V foot = At(bar.Center,room.Floor), top = foot+Y*bar.Height;
            V span = u*(bar.Length*.5f);
            V edge = n*(bar.Depth*.5f);
            int wood = Mix(0x9c5d34,0xe6a864,.51f*wear);
            int frame = Mix(0x3e211a,dye,.49f);
            Slab(top-Y*.052f,span*2,Y*.104f,edge*2,wood);
            Between((top+foot)*.5f-Y*.049f,span*2-u*.081f,Y*(bar.Height-.098f),edge*2-n*.122f,frame);
            // Let the serving surface overhang the recessed panels.
            V toe = foot+edge-n*.058f;
            Batten(toe+Y*.11f,span*2,Y*.18f,n*.111f,Umber);
            Batten(top+edge-Y*.083f,span*2,Y*.037f,n*.021f,Brass);
            int panels = (int)Ceiling(bar.Length/.85f);
            V step = span*(2f/panels);
            var bay = room.Service;
            int marked = !bay.Fitted ? -1 : (int)((.5f+V.Dot(At(bay.Counter.Center,0)-foot,u)/bar.Length)*panels);
            for (int i = 0; i < panels; ++i)
            {
                V basePoint = toe-span+step*i+u*.067f+Y*.25f;
                V width = step-u*.134f, height = Y*(bar.Height-.409f);
                Panel(basePoint,basePoint+width,basePoint+width+height,basePoint+height,n,
                      Tint(dye,.74f),Wood,dye);
                V peak = basePoint+width*.5f+n*.003f;
                if (i == marked) ShopMark(bay.Sign,peak+height*.5f,n,1.04f,wear);
                else Tri(peak-width*.4f+height,peak,peak+width*.4f+height,n,Brass,Wood,dye);
            }
            // The light at the inner end is beside the serving hands.
            WorkLight(top-span+u*.176f-n*.253f,u,n);
            if (room.Hearth.Length > 0)
            {
                Tap(At(room.Tap,top.Y),u,n);
                V drinks = room.Service.Fitted ? top+u*.697f : top;
                Tankard(drinks-u*.348f+n*.204f,u,n);
                Tankard(drinks-u*.071f+n*.173f,-u,n);
                Kitchen(room,eave);
                if (room.Loft.Built)
                {
                    Scullery(room.Loft);
                    SupperBoard(room, frame, wood);
                }
                foreach (int s in Sides) Trestle(room.DiningBench(s),room.Floor,frame,wood);
            }
            else if (bay.Fitted) Outfit(top,u,n,dye);
            else Weigh(top-u*.16f,u,n,role == MarketRole.Merchant,dye);

            var table = room.Table;
            Trestle(table,room.Floor,frame,wood);
            V centre = At(table.Center,room.Floor+table.Height);
            V end = n*(table.Length*.5f);
            V broad = u*(table.Depth*.5f);
            V strip = u*.163f;
            WovenMat(room.Rushes,n,u,dye,wear);
            V a = centre+Y*.004f;
            if (bay.Fitted && bay.Work == Trade.Market)
            {
                // The long trestle is a cutting bench. Use an oiled board
                // under the square and a short vice at the working end.
                Slab(a+Y*.015f,end*1.94f,Y*.035f,broad*1.85f,Oak);
                Joiner(a+Y*.033f,n,u,dye);
                V jaw = a-end*.665f+Y*.083f;
                foreach (int t in Sides)
                    Slab(jaw+n*(t*.105f),n*.082f,Y*.107f,u*.438f,Teak);
                Spar(jaw-n*.308f,jaw+n*.174f,.022f,.022f,Iron,Metal,5);
                Beam(jaw-n*.285f-u*.151f,jaw-n*.285f+u*.151f,.034f,Oak);
                Booth(room,dye,frame);
                return;
            }
            Panel(a-end-strip,a-end+strip,a+end+strip,a+end-strip,Y,Tint(dye,.76f),Cloth,dye);
            foreach (int s in Sides)
            {
                V lip = a+end*s+n*(s*.007f), hem = lip-Y*.184f;
                Panel(lip-strip,lip+strip,hem+strip,hem-strip,n*s,dye,Cloth,Tint(dye,.69f));
                Panel(hem-strip,hem+strip,hem+strip-Y*.041f,hem-strip-Y*.041f,n*s,Linen,Cloth,Hemp);
                V place = centre+end*(s*.64f);
                if (room.Hearth.Length > 0)
                {
                    if (room.Loft.Built)
                    {
                        PlaceAtTable(place + broad*.645f, n*s, -u);
                        PlaceAtTable(place - broad*.645f, -n*s, u);
                    }
                    else
                    {
                        Tankard(place+broad*(s*.67f),-n*s,u);
                        V dish = place-broad*(s*.637f);
                        Vessel(dish,Wood,6,(0,.089f,Teak),(.044f,.145f,Oak),(.015f,.089f,Umber));
                    }
                }
                else
                {
                    // A merchant can lift the goods straight back aboard.
                    // A shop lays out the same provisions in open bins.
                    Slab(place+Y*.134f,n*.601f,Y*.268f,u*.707f,role == MarketRole.Merchant ? dye : Oak);
                    foreach (int t in Sides)
                    {
                        V band = place+n*(.224f*t)+Y*.135f;
                        Slab(band,n*.048f,Y*.271f,u*.716f,role == MarketRole.Merchant ? Hemp : Umber);
                    }
                    PortMeal(place+Y*.272f,n,u,Market.For(island).Pack);
                }
            }
            if (room.Loft.Built) ServingDish(a, n, u, Market.For(island).Pack);
            else PortMeal(a+Y*.005f,n,u,Market.For(island).Pack);
            Booth(room,dye,frame);
            int wool = Mix(dye,0x54171b,.16f);
            WallHanging(room,eave,wool,Market.For(island).Pack);
            if (room.Hearth.Length > 0 && eave > 3.72f)
            {
                HighLights(room,eave,frame);
                if (room.Loft.Built) GuestLinen(room.Loft,dye);
            }
        }

        // The tabletop stands across a working aisle. Keep cool water
        // between the two patrons on the long settle, with a timber
        // cheek below each place and a lip on the back of the board.
        void SupperBoard(in Interior room, int frame, int wood)
        {
            var a = new TableSetting(new DiningPlace(room, 0), room.Floor);
            var b = new TableSetting(new DiningPlace(room, 1), room.Floor);
            V n = At(room.Table.Face, 0);
            V u = At(a.Inward, 0);
            V centre = At((a.Cup + b.Cup) * .5f, a.Level) - n*.077f;
            float length = a.Cup.Distance(b.Cup) + .198f;
            const float depth = .323f;
            Slab(centre-Y*.018f,u*length,Y*.036f,n*depth,wood);
            Slab(centre-n*.149f+Y*.021f,u*length,Y*.042f,n*.023f,frame);
            foreach (int s in Sides)
            {
                V leg = centre + u*(s*(length*.5f-.109f));
                float height = TableSetting.Board-.036f;
                Between(leg-Y*(.036f+height*.5f),u*.042f,Y*height,n*(depth-.039f),frame);
                V pin = leg+n*(depth*.5f-.027f)-Y*.081f;
                // A flush diamond nail head. Its shank is inside the cheek.
                V head = pin+n*.009f;
                Panel(head-u*.012f,head+Y*.012f,head+u*.012f,head-Y*.012f,n,Brass,Metal,Gold);
                // The mug's foot has polished the oak.
                V ring = At(s < 0 ? a.Cup : b.Cup, a.Level + .001f);
                for (int j = 0; j < 8; j++)
                {
                    V left = Rad(j*Tau/8), right = Rad((j+1)*Tau/8);
                    Panel(ring+left*.065f,ring+right*.065f,ring+right*.056f,ring+left*.056f,Y,Umber,Wood,Oak);
                }
            }
            V brace = u*(length*.5f-.109f);
            Housed(centre-brace-Y*.143f,centre+brace-Y*.143f,.053f,Teak);
            V jug = centre-n*.021f;
            Vessel(jug,Fired,8,(0,.061f,0x427478),(.125f,.101f,0x72a496),(.194f,.087f,Linen),
                 (.242f,.045f,0x8fbea8),(.275f,.044f,0x427478),(.295f,.059f,0xe2aa61),
                 (.253f,.037f,0x315253));
            V ear = jug+n*.132f+Y*.205f;
            Beam(ear,jug+n*.045f+Y*.261f,.021f,0x5f938b,Fired);
            Beam(ear,jug+n*.087f+Y*.137f,.023f,0x5f938b,Fired);
        }

        // Tableware follows the port's staple. The kitchen, not the
        // furnishing, decides whether there is a meal for anyone.
        void ServingDish(V p, V u, V n, MarketPack staple)
        {
            V at = p + Y*.003f;
            if (staple is MarketPack.ShipBiscuit or MarketPack.Flatbread)
            {
                // A shallow, cloth-lined bread basket and its plaited cover.
                Turn(at,Rope,8,(0,.141f,Teak),(.07f,.192f,Oak),(.084f,.177f,Linen),(.127f,.034f,Hemp));
                foreach (int s in Sides)
                {
                    V hem = at + u*(s*.215f) + Y*.002f;
                    V fold = hem+Y*.046f, lip = at+u*(s*.172f)+Y*.084f;
                    V w = n*.057f;
                    foreach (int face in Sides)
                    {
                        Panel(hem-w,hem+w,fold+w,fold-w,u*(face*s),Hemp,Cloth,Linen);
                        Panel(fold-w,fold+w,lip+w,lip-w,(Y+u*s)*face,Linen,Cloth,Hemp);
                    }
                }
            }
            else
            {
                float rim = staple == MarketPack.DriedFish ? .179f : .148f;
                Turn(at,Fired,8,(0,.111f,Teak),(.101f,rim,0xb36242),(.117f,rim+.006f,0xffce87),
                     (.174f,.043f,0xbb7956));
                foreach (int s in Sides)
                    Beam(at+u*(rim*s)+Y*.067f,at+u*((rim+.074f)*s)+Y*.088f,.047f,Teak,Wood,.029f);
            }
            float lift = staple is MarketPack.ShipBiscuit or MarketPack.Flatbread ? .127f : .174f;
            Turn(at+Y*lift,Wood,5,(0,.018f,Teak),(.033f,.031f,Oak));
        }

        // Follow the same meridian up the outside, across the lip,
        // then down the inside. Reversing the axis at the lip would
        // also rotate the facets of an odd-sided bowl by half a turn.
        void Vessel(V p, int mat, int sides, params (float h, float r, int color)[] profile) =>
            Vessel(p,mat,sides,false,profile);

        void Vessel(V p, int mat, int sides, bool hanging, params (float h, float r, int color)[] profile)
        {
            var foot = profile[0];
            var baseInside = profile[profile.Length - 1];
            V centre = p + Y*baseInside.h;
            V from = Z;
            for (int i = 1; i <= sides; ++i)
            {
                V to = i == sides ? Z : Rad(i*Tau/sides);
                for (int j = 1; j < profile.Length; ++j)
                {
                    var a = profile[j-1];
                    var b = profile[j];
                    V start = p + Y*a.h, end = p + Y*b.h;
                    V outside = (from+to)*(b.h-a.h) + Y*(a.r-b.r);
                    Panel(start+from*a.r,start+to*a.r,end+to*b.r,end+from*b.r,
                          outside,a.color,mat,b.color);
                }
                Tri(centre+from*baseInside.r,centre+to*baseInside.r,centre,Y,baseInside.color,mat);
                if (hanging)
                {
                    V baseOutside = p + Y*foot.h;
                    Tri(baseOutside+from*foot.r,baseOutside+to*foot.r,baseOutside,-Y,foot.color,mat);
                }
                from = to;
            }
        }

        internal void PlaceAtTable(V p, V across, V toward)
        {
            Vessel(p,Fired,9,(0,.081f,0x3a6c66),(.063f,.136f,0xffce87),(.019f,.066f,0x679692));
            // Carve the spoon from a single blank. A shallow oval scoop
            // meets the narrow end of the stem, which rests on the board.
            V basePoint = p + across*.178f - toward*.093f;
            V rim = basePoint+Y*.017f;
            V Lip(int j)
            {
                float a = (j-.5f)*Tau/8;
                return rim+toward*(.042f*Cos(a))+across*(.028f*Sin(a));
            }
            V root = rim+toward*.038f-Y*.008f;
            for (int j = 0; j < 8; j++)
            {
                V left = Lip(j), right = Lip((j+1)%8);
                Tri(left,right,basePoint+Y*.005f,Y,Oak,Wood,Umber);
                // The first rim edge continues onto the top of the handle.
                // Wrap the underside around its triangular cross section.
                if (j == 0)
                {
                    Tri(left,root,basePoint,-Y,Teak,Wood,Umber);
                    Tri(root,right,basePoint,-Y,Teak,Wood,Umber);
                }
                else Tri(left,right,basePoint,-Y,Teak,Wood,Umber);
            }
            V end = basePoint+toward*.184f+across*.029f+Y*.009f, edge = across*.013f;
            Panel(Lip(0),Lip(1),end+edge,end-edge,Y,Oak,Wood,Teak);
            Panel(Lip(0),root,end-Y*.009f,end-edge,-across,Teak,Wood);
            Panel(root,Lip(1),end+edge,end-Y*.009f,across,Teak,Wood);
            Tri(end-edge,end+edge,end-Y*.009f,toward,Oak,Wood,Teak);
        }

        // Housed trestle ends keep the floor clear of splayed legs.
        void Trestle(Interior.Fitting fit, float floor, int frame, int wood)
        {
            V n = At(fit.Face,0), u = V.Cross(Y,n);
            V top = At(fit.Center,floor+fit.Height);
            V end = u*(fit.Length*.5f), side = n*(fit.Depth*.5f);
            Slab(top-Y*.047f,end*2,Y*.094f,side*2,wood);
            foreach (int s in Sides)
            {
                V p = top+end*(.76f*s)-Y*fit.Height;
                V a = p-side*.92f, b = p+side*.92f;
                V upper = p+Y*(fit.Height-.089f);
                V c = upper+side*.68f, d = upper-side*.68f;
                V gauge = u*.034f;
                foreach (int k in Sides)
                    Panel(a+gauge*k,b+gauge*k,c+gauge*k,d+gauge*k,u*k,frame,Wood,Teak);
                Panel(a-gauge,a+gauge,d+gauge,d-gauge,-n,Umber,Wood,Teak);
                Panel(b-gauge,b+gauge,c+gauge,c-gauge,n,Umber,Wood,Teak);
            }
            Housed(top-end*.76f-Y*(fit.Height*.69f),top+end*.76f-Y*(fit.Height*.69f),.099f,Umber);
        }

        // Small coopered keg on its own cradle. Both hoops follow the
        // swelling of the staves. Put the tap towards the room.
        void Tap(V foot, V u, V n)
        {
            V c = foot+Y*.381f;
            foreach (int s in Sides)
            {
                V cradle = foot+n*(.195f*s);
                Slab(cradle+Y*.068f,n*.103f,Y*.136f,u*.541f,Umber);
                Spar(c,c+n*(.288f*s),.303f,.248f,Teak,Wood,9,false);
                Spar(c+n*(.186f*s),c+n*(.231f*s),.281f,.272f,Iron,Metal,9,false);
                V head = c+n*(.29f*s);
                for (int i = 0; i < 9; i++)
                {
                    V Rim(int j) => head+(u*Sin(j*Tau/9)+Y*Cos(j*Tau/9))*.248f;
                    Tri(head,Rim(i),Rim(i+1),n*s,Oak,Wood,Teak);
                }
            }
            V bung = c-Y*.116f+n*.282f;
            Spar(bung,bung+n*.13f,.046f,.032f,Brass,Metal,6);
            Beam(bung+n*.105f-Y*.057f,bung+n*.105f+Y*.103f,.036f,Brass,Metal);
            Slab(bung+n*.105f+Y*.11f,u*.127f,Y*.038f,n*.041f,Pitch);
        }

        void Tankard(V p, V u, V n)
        {
            Vessel(p,Wood,6,(0,.074f,Umber),(.154f,.083f,Teak),(.141f,.073f,Pitch));
            V rim = p+u*.069f+Y*.133f;
            V end = rim+u*.071f;
            foreach (int s in Sides)
            {
                Panel(rim,end,end-Y*.018f,rim-Y*.018f,n*s,Brass,Metal);
                Panel(end-Y*.018f,end-u*.018f-Y*.018f,end-u*.018f-Y*.079f,end-Y*.079f,n*s,Brass,Metal);
                Panel(rim-Y*.079f,end-Y*.079f,end-Y*.097f,rim-Y*.097f,n*s,Brass,Metal);
            }
        }

        // The same dried catch, flour or hard ship ration that feeds
        // the market goes on the household's board.
        void PortMeal(V p, V u, V n, MarketPack supply)
        {
            if (supply == MarketPack.DriedFish)
            {
                for (int i = -1; i <= 1; i++)
                {
                    V centre = p+n*(i*.128f)+Y*.012f;
                    V head = centre-u*.207f, tail = centre+u*.147f;
                    V r = centre+n*.057f, l = centre-n*.057f;
                    V spine = centre+Y*.066f;
                    foreach (int s in Sides)
                    {
                        V side = s < 0 ? l : r;
                        Tri(head,side,spine,Y,0x96aca6,Metal,0x3e6571);
                        Tri(tail,side,spine,Y,0xe8c684,Metal,0x45606b);
                    }
                    Tri(tail,tail+u*.081f-n*.062f,tail+u*.081f+n*.062f,Y,Red,Cloth,0xd88d4a);
                }
            }
            else if (supply == MarketPack.Flatbread)
                Turn(p,Matte,8,(0,.147f,Teak),(.048f,.203f,0xa95b2e),(.094f,.158f,0xe5a347),(.118f,.06f,0xf5bc68));
            else
                for (int i = -1; i <= 1; i++)
                    Slab(p+u*(i*.153f)+Y*.033f,n*.318f,Y*.066f,u*.135f,0xe1ae62,Matte);
        }

        // Hang the beaten pans upside down beside the cook's hearth.
        // The plate is low enough to reach beneath the rear gallery.
        void Scullery(InnLoft loft)
        {
            V u = At(loft.Across,0), n = -At(loft.Inward,0);
            V rail = At(loft.At(loft.EdgeX-1.015f,loft.Back-.06f),loft.Floor+1.889f);
            Batten(rail,u*1.398f,Y*.117f,n*.139f,Teak);
            for (int j = -1; j <= 1; j++)
            {
                V hook = rail+u*(j*.432f)+n*.077f;
                V p = hook-Y*(j == 0 ? .366f : .254f);
                int pan = j == 0 ? Iron : Copper;
                float width = j == 0 ? .215f : .149f;
                V edge = u*.026f;
                Panel(hook-edge,hook+edge,p+edge,p-edge,n,Brass,Metal,pan);
                V hub = p+n*.033f;
                V Rim(int i) => p+(u*Cos(Tau*i/9)+Y*Sin(Tau*i/9))*width;
                for (int i = 0; i < 9; i++)
                    Tri(Rim(i),Rim(i+1),hub,n,i < 4 ? Gold : pan,Metal,pan);
            }
        }

        void Kitchen(Interior room, float eave)
        {
            var fire = room.Hearth;
            V o = At(fire.Center,room.Floor);
            V n = At(fire.Face,0), u = V.Cross(Y,n);
            V span = u*(fire.Length*.5f), edge = n*(fire.Depth*.5f);
            Slab(o+Y*.096f,span*2,Y*.192f,edge*2,0x68584c,Rubble);
            // Fired hearthstones under the split billets. Let the ash
            // reach the toe of the stones, out of the draught of the flue.
            Slab(o+Y*.209f,span*2,Y*.034f,edge*2,0x7c4932,Fired);
            V centre = o+n*.132f+Y*.227f;
            V Ash(int i)
            {
                float t = i*Tau/11, r = (i & 1) == 0 ? .95f : .83f;
                return centre + u*(Cos(t)*.605f*r) + n*(Sin(t)*.397f*r);
            }
            for (int i = 0; i < 11; i++)
                Tri(Ash(i), Ash((i+1)%11), centre + Y*.009f,Y,i%3 == 1 ? 0x9c8b77 : 0x766459,Fired,Pitch);
            Between(o-edge*.77f+Y*.731f,span*2,Y*1.14f,edge*.46f,0x35231d,Rubble);
            foreach (int s in Sides)
            {
                V pier = o+span*(s*.842f)+n*.022f;
                Between(pier+Y*.708f,u*.268f,Y*1.026f,n*.849f,0x938274,Rubble);
                Slab(pier+Y*1.207f,u*.32f,Y*.153f,n*.913f,0xb8a28a,Matte);
            }
            V mantle = o+Y*1.358f;
            Slab(mantle,span*2,Y*.175f,edge*1.943f,0x92705c,Rubble);
            V ledge = mantle+Y*.088f;
            Panel(ledge-span-edge*.97f,ledge+span-edge*.97f,ledge+span+edge*.97f,
                  ledge-span+edge*.97f,Y,0xa37b58,Fired,0xc79977);
            V upper = At(fire.Center,room.Floor+fire.Height);
            V stack = At(fire.Center,room.Sill+eave);
            foreach (int s in Sides)
            {
                V a = mantle+edge*(.933f*s), b = upper+n*(.2485f*s);
                Panel(a-span,a+span,b+u*.4215f,b-u*.4215f,n*s,0x685c51,Rubble,0xbd9d81);
                V c = mantle+span*s, d = upper+u*(.4215f*s);
                Panel(c-edge*.933f,c+edge*.933f,d+n*.2485f,d-n*.2485f,u*s,0x6b4b3d,Rubble,0x96715e);
            }
            Slab((upper+stack)*.5f,u*.843f,stack-upper,n*.497f,0x997b68,Rubble);
            V spit = o+n*.21f+Y*1.046f;
            Beam(spit-u*.61f,spit+u*.61f,.057f,Iron,Metal);
            V pot = spit-Y*.563f;
            // Rest the iron bail on the spit and pin it into the rolled
            // lip on either side. Leave the middle clear for a ladle.
            foreach (int s in Sides)
                Spar(spit,pot+u*(s*.211f)+Y*.291f,.014f,.018f,Iron,Metal,4,false);
            Vessel(pot,Metal,9,hanging:true,(0,.149f,Pitch),(.225f,.271f,Copper),(.298f,.216f,Brass),(.257f,.182f,Pitch));
            foreach (int s in Sides)
            {
                // Their flats carry one another and leave an air gap
                // below the iron pot. Only the middle has charred.
                V a = centre+Y*(s > 0 ? .177f : .064f);
                V tilt = u*.448f+n*(.174f*s);
                // Char the centre of one split billet. Only the two sawn
                // ends have end grain, even as the fire eats into the wood.
                V face = Across(V.Normalize(tilt))*.0565f, rise = Y*.0565f;
                foreach (int end in Sides)
                {
                    V b = a+tilt*end;
                    Panel(b-face-rise,b+face-rise,b+face+rise,b-face+rise,tilt*end,0x492d22,Wood,0xb37e51);
                    foreach (int side in Sides)
                    {
                        V x = face*side, y = rise*side;
                        Panel(a+x-rise,a+x+rise,b+x+rise,b+x-rise,x,0x281e1b,Wood,0x69412a);
                        Panel(a+y-face,a+y+face,b+y+face,b+y-face,y,0x281e1b,Wood,0x69412a);
                    }
                }
            }
        }
    }
}
