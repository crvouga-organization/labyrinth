using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // One loading end, with a pair of ledged doors. Only the mill
        // warrants the projecting covered winch and its return line.
        void LoadingBay(V root, V n, float half, float rise, Frontage face)
        {
            bool mill = face.Job == MarketRole.Miller;
            V u = V.Cross(Y,n);
            float width = Min(mill ? 1.53f : 1.171f,half*.47f);
            float height = Min((mill ? .67f : .64f)*rise,1.644f);
            V foot = root+n*.122f+Y*.109f;
            Batten(foot+Y*(height*.5f),u*width,Y*height,n*.165f,Pitch);
            V sill = foot+n*.023f;
            Slab(sill,u*(width+.284f),Y*.106f,n*.417f,face.Frame);
            foreach (int s in Sides)
            {
                V side = u*(width*s*.25f);
                V shutter = foot+side+n*.101f;
                for (int k = -1; k <= 1; k++)
                {
                    V board = shutter+u*(k*width/6)+Y*(height*.5f);
                    Batten(board,u*(width/6-.009f),Y*(height-.043f),n*.051f,
                           Tint(face.Paint,.94f+.064f*k*s));
                }
                foreach (float t in new[] { .19f,.81f })
                    Batten(shutter+Y*(t*height)+n*.036f,u*(width*.464f),Y*.072f,n*.036f,face.Frame);
                Beam(shutter+side*.84f+n*.04f+Y*(height*.19f),
                     shutter-side*.84f+n*.04f+Y*(height*.81f),.056f,face.Frame);
                V stile = foot+side*2;
                Slab(stile+Y*(height*.5f),u*.102f,Y*height,n*.254f,face.Frame);
            }
            V head = foot+Y*height;
            Slab(head,u*(width+.331f),Y*.137f,n*.314f,face.Frame);
            if (!mill) return;

            V boom = head+Y*.094f;
            V pin = boom+n*.936f;
            foreach (int s in Sides)
            {
                V port = u*(s*(width*.5f+.077f));
                V end = head+port+n*.823f;
                Beam(head+port-n*.192f,end,.14f,face.Frame);
                Beam(head+port-Y*(height*.67f)-n*.081f,end-n*.096f,.118f,face.Frame);
                V jack = boom+u*(s*.079f);
                Beam(jack-n*.38f,jack+n*1.065f,.094f,Teak);
                V peak = boom+Y*.267f;
                V pitch = u*(s*(width*.5f+.277f))-Y*.36f;
                Slab(peak+pitch*.5f+n*.42f,pitch,Y*.091f,n*1.232f,Tint(face.Boards,1.15f));
                Beam(peak+n*1.027f,peak+pitch+n*1.027f,.103f,face.Frame);
            }
            Spar(pin-u*.056f,pin+u*.056f,.142f,.142f,Oak,Wood,10);
            Spar(pin-u*.153f,pin+u*.153f,.04f,.04f,Iron,Metal,6);
            Cord(pin+n*.146f,pin+n*.146f-Y*.635f,0,.021f,Hemp,1);
            V belay = foot+u*(width*.5f)+Y*.32f+n*.171f;
            Spar(belay-n*.134f,belay+n*.05f,.028f,.036f,Oak,Wood,6);
            Cord(pin-n*.134f,belay,.04f,.018f,Hemp,3);
            V block = pin+n*.146f-Y*.689f;
            Spar(block-Y*.091f,block+Y*.087f,.074f,.045f,Teak,Wood,6);
            Hoop(block-Y*.147f,u,Y,.084f,.015f,Iron,Metal,8);
        }

        // The same swept width protects the route under a hanging board,
        // the valance of a cloth shade and the free edge of a timber hood.
        float StreetLevel(V p, V n, float half, float reach)
        {
            V u = V.Cross(Y,n);
            int count = (int)Ceiling(half*4);
            float level = p.Y;
            for (int i = 0; i <= count; ++i)
            for (int j = 0; j <= 3; ++j)
            {
                V at = p+u*(half*(2f*i/count-1))+n*(reach*j/3);
                level = Max(level,HouseBed(at));
            }
            return level;
        }

        internal void StreetWork(V front, V u, V n, float half, float shift, int hand, float eave,
                                 Frontage face, int tile, bool gallery = false)
        {
            V door = front+u*shift;
            MarketRole role = face.Job;
            bool cover = half-Abs(shift) >= 1 && (role == MarketRole.Innkeeper || role == MarketRole.Gardener ||
                         role == MarketRole.Sailor || role == MarketRole.Merchant);
            float span = Min(half-Abs(shift)-.116f,role == MarketRole.Innkeeper ? 1.273f : 1.03f);
            V head = door+Y*Min(eave-.113f,3.093f);
            float room = cover ? head.Y-StreetLevel(door,n,span,1.064f)-2.207f : 0;
            // A sail loft needs a long yard. Set it above the lamp on
            // the wide front, provided the carry in from the lane fits.
            if (face.Open && role == MarketRole.Sailor && eave >= 3.42f && half-Abs(shift) >= 3.16f)
            {
                float yard = Min(2.89f,(half-Abs(shift))*.716f);
                V high = door+Y*Min(eave-.156f,3.643f);
                float gap = high.Y-StreetLevel(door,n,yard+.204f,.56f)-2.207f;
                if (gap > .61f) { head = high; span = yard; room = gap; }
            }
            // Suspend the inn's light from the porch where there is
            // headroom above the entire approach. Otherwise mount it
            // beside the opening as on an ordinary house.
            bool pendant = face.Open && room >= .753f && role == MarketRole.Innkeeper;
            if (face.Open && !pendant)
                EntranceLamp(door,u*hand,n,half-hand*shift,eave,face);
            if (face.Open && (role == MarketRole.Fisher || role == MarketRole.Innkeeper))
            {
                bool inn = role == MarketRole.Innkeeper;
                V post = front+u*(hand*(half-.22f));
                V pin = post+Y*Min(eave-.08f,inn ? 3.37f : 3.105f);
                float gap = pin.Y-StreetLevel(post,n,.146f,1.13f)-2.208f;
                if (parts == null)
                {
                    if (gap > .911f) Sign(pin,n,inn);
                }
                else
                {
                    var sign = inn ? parts.Inn : parts.Fishmonger;
                    float scale = Min(1,gap/-sign.Min.Y);
                    if (scale >= .33f)
                    {
                        Batten(pin-Y*.138f,Y*.462f,u*.146f,n*.162f,face.Frame);
                        Place(sign,pin,u*scale,Y*scale,n*scale,paint:face.Paint);
                    }
                }
            }
            if (role == MarketRole.Fisher)
            {
                float width = half-hand*shift-Interior.HalfOpening;
                V bay = door+u*(hand*(Interior.HalfOpening+width*.5f));
                if (width > 1.188f) FishBoard(bay-u*(hand*Inset(width)),n,face.Open);
                if (face.Open && width > 1.41f)
                {
                    // Shade just the fish slab, clear of the sign at the
                    // outer post. Leave the rest of the frontage in light.
                    float length = Min(2.07f,width-.451f);
                    V at = bay-u*(hand*.127f);
                    ClothShade(at,n,length,.821f,Min(eave-.045f,2.89f),face.Paint);
                }
                return;
            }
            if (OutfittersShade(front,n,half,shift,eave,face)) return;
            if (role == MarketRole.Shopkeeper && face.Open)
            {
                ClothShade(front,n,2*half-.381f,1.208f,Min(3.03f,eave-.057f),face.Paint);
                return;
            }
            if (room < .334f) return;
            if (role == MarketRole.Innkeeper && gallery && span > 1.21f && room > .541f)
            {
                InnPorch(head,n,span,Min(.49f,room-.08f),face,tile,pendant);
                return;
            }
            switch (role)
            {
                case MarketRole.Sailor:
                case MarketRole.Merchant:
                    float fall = Min(.496f,room-.068f);
                    Brackets(head,n,span,fall,face.Frame);
                    if (!face.Open) return;
                    if (role == MarketRole.Sailor) Reef(head,n,span,fall,face.Paint);
                    else if (face.Outfitter)
                    {
                        V shelf = head-Y*(fall-.063f)+n*.239f;
                        Slab(shelf,u*(span*2),Y*.049f,n*.361f,face.Frame);
                        foreach (int s in Sides)
                        {
                            V p = shelf+n*(s*.076f)+Y*.086f;
                            Spar(p-u*span,p+u*span,.061f,.061f,Oak,Wood,7);
                            Beam(p-u*(span*.91f)+Y*.067f,p+u*(span*.91f)+Y*.067f,.054f,Teak);
                        }
                    }
                    else Bolts(head,n,span,fall,face);
                    break;
                case MarketRole.Innkeeper:
                case MarketRole.Gardener:
                    Pentice(head,n,span,Min(.486f,room-.079f),face.Frame,tile,role == MarketRole.Gardener,pendant);
                    break;
            }
        }

        void ClothShade(V at, V n, float width, float reach, float height, int paint)
        {
            V root = at+Y*height, u = V.Cross(Y,n);
            float floor = StreetLevel(at,n,width*.51f,reach+.04f);
            if (root.Y-floor < (parts == null ? 2.69f : 2.41f)) return;
            Slab(root,u*(width+.091f),Y*.076f,n*.141f,Teak);
            Awning(root,n,width,reach,paint,floor+.024f);
            float fall = parts == null ? 1 : Min(1,(root.Y-floor-2.204f)/-parts.Awning.Min.Y);
            foreach (int s in Sides)
            {
                V end = root+u*(s*width*.496f);
                V stay = end-Y*(.427f*fall);
                Beam(stay-n*.072f,end+n*(reach*.794f)-Y*(.15f*fall),.053f,Teak);
                Beam(stay,end,.072f,Umber);
            }
        }

        static float YardSupport(float span) => span > 2 ? span*.79f : Min(.74f,span*.8f);

        void Brackets(V head, V n, float span, float fall, int wood)
        {
            V u = V.Cross(Y,n);
            foreach (int s in Sides)
            {
                V arm = head+u*(s*YardSupport(span))-Y*fall;
                Beam(arm-n*.142f,arm+n*.487f,.085f,wood);
                Beam(arm,arm+Y*fall,.101f,wood);
                Beam(arm+n*.451f,arm+n*.451f+Y*(fall*.58f),.078f,wood);
            }
        }

        // A compact tiled roof over the inn door. On a potting shed,
        // leave the laths open to admit sun and air.
        void Pentice(V head, V n, float half, float drop, int wood, int tile, bool laths, bool pendant)
        {
            V u = V.Cross(Y,n);
            V slope = n*(laths ? .724f : .944f)-Y*.184f;
            V tip = head+slope;
            Beam(head-u*half,head+u*half,.127f,wood);
            Beam(tip-u*half,tip+u*half,.124f,wood);
            if (pendant)
            {
                Spar(tip-Y*.05f,tip-Y*.137f,.028f,.021f,Iron,Metal,6,false);
                Lantern(tip-Y*.567f,.734f);
            }
            foreach (int s in Sides)
            {
                V post = u*(s*.697f);
                Beam(head+post,tip+post,.116f,wood);
                Beam(head+post-Y*drop,tip+post-slope*.13f,.097f,wood);
                Beam(head+post-Y*drop,head+post,.133f,wood);
            }
            if (laths)
            {
                for (int i = 0; i < 8; ++i)
                {
                    V root = head+slope*(i/7f)+Y*.081f;
                    Slab(root,u*(half*2+.067f),Y*.036f,n*.084f-Y*.056f,Oak);
                }
            }
            else
            {
                Slab(head+slope*.5f+Y*.066f,u*(half*2),Y*.068f,slope,Teak);
                V root = head+Y*.104f;
                TilePlane(root-u*half,root+u*half,root+slope-u*half,root+slope+u*half,n,tile,81);
            }
        }

        // Split wood dries below a glazed sill between its two corbels.
        // Offset successive courses so the upper lengths cannot roll out.
        void Billets(V bay, V n, Frontage face)
        {
            V u = V.Cross(Y,n);
            V shelf = bay+Y*.421f+n*.101f;
            Slab(shelf,u*.709f,Y*.051f,n*.211f,face.Frame);
            foreach (int s in Sides)
            {
                V side = shelf+u*(s*.332f);
                Slab(side+Y*.179f,u*.038f,Y*.348f,n*.195f,face.Frame);
            }
            const float r = .061f;
            int stock = face.Timber ? 0xe3ae6b : 0xb99676;
            for (int row = 0; row < (face.Timber ? 3 : 2); ++row)
            for (int i = 0; i < 5-row; ++i)
            {
                float stagger = .018f*Sin(i*2.64f+row);
                V heel = shelf+u*(r*(i*2-4+row))+Y*(.025f+r*(1+row*1.72f))-n*.058f;
                V end = heel+n*(.152f+stagger);
                Spar(heel,end,r,r,Umber,Wood,6,false);
                int dye = Tint(stock,.92f+stagger*6);
                for (int k = 0; k < 6; ++k)
                {
                    V Grain(int j) => end+(u*Cos(j*Tau/6)+Y*Sin(j*Tau/6))*r;
                    Tri(Grain(k),Grain(k+1),end,n,dye,Wood,Tint(dye,.69f));
                }
            }
        }

        // Cloth for sale is folded tight round a straight pin. Keep
        // the coloured rolls separated by the bands on their shelf.
        void Bolts(V head, V n, float half, float fall, Frontage face)
        {
            V u = V.Cross(Y,n);
            V shelf = head-Y*(fall-.063f)+n*.239f;
            Slab(shelf,u*(half*2),Y*.049f,n*.361f,face.Frame);
            for (int i = 0; i < (fall > .388f ? 3 : 2); i++)
            {
                V core = shelf+n*(i == 2 ? 0 : i == 0 ? -.082f : .082f)+
                         Y*(i == 2 ? .25f : .108f);
                int dye = i == 2 ? 0xc8854d : i == 1 ? face.Paint : Linen;
                float length = half+i*.021f;
                Spar(core-u*length,core+u*length,.082f,.082f,dye,Cloth,9);
                foreach (int s in Sides)
                {
                    V knot = core+u*(s*length*.51f);
                    Spar(knot-u*.046f,knot+u*.046f,.087f,.087f,Hemp,Cloth,9,false);
                }
            }
        }

        // A furled sail hangs from a yard, the same roll as on the launch.
        void Reef(V head, V n, float span, float fall, int dye)
        {
            V u = V.Cross(Y,n);
            V axis = head+n*.225f-Y*(fall-.207f);
            float width = span*.968f-.13f;
            Spar(axis-u*(span+.177f),axis+u*(span+.177f),.074f,.074f,Oak,Wood,7);
            if (span > 2)
                Furl(axis-u*width,axis+u*width,V.Normalize(Y*.86f+n*.5f),.074f,.155f,4,dye,12,4);
            else
                Furl(axis-u*width,axis+u*width,V.Normalize(Y*.86f+n*.5f),.074f,.104f,3,dye,14,5);
            foreach (int s in Sides)
            {
                V pin = axis+u*(s*YardSupport(span));
                Beam(pin-Y*.175f,pin,.098f,Teak);
            }
        }
    }
}
