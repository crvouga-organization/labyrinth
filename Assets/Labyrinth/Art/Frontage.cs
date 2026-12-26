using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // Weather reaches a roof long before it reaches the hearth below.
    // Measure only the protected volume between the lining and the plate.
    // The exposed eaves and the gable above the plate stay in the open.
    public readonly struct HouseShelter
    {
        public readonly Block Walls;
        public readonly float Sill, PlateY;

        public HouseShelter(IIsland island, Plot plot, in Interior room)
        {
            Walls = plot.Walls;
            Sill = room.Sill;
            float height = Max(3.05f,Walls.Top-Sill);
            float exposure = (island as IRockSurvey)?.RockAt(Walls.Center).Exposure ?? .37f;
            PlateY = room.Loft.Built ? room.Loft.Tie : Sill + Plate(plot.Use,exposure,height,
                Min(Walls.Half.X,Walls.Half.Z),plot.Use == Trade.Inn && height > 4.8f);
        }

        public bool Covers(V centre) =>
            centre.Y >= Sill && centre.Y < PlateY &&
            Walls.Contains(new Point(centre.X,centre.Z),-Interior.WallThickness*.5f);

        internal static float Plate(Trade shell, float exposure, float height, float span, bool upper)
        {
            float pitch = shell switch
            {
                Trade.Mill => .79f,
                Trade.Grain => .705f,
                Trade.Market => .56f,
                Trade.Fish => .595f,
                _ => .51f
            };
            if (upper) return InnLoft.Plate(height,span);
            return Rules.Clamp(height-span*(pitch-.166f*exposure),2.61f,height-.43f);
        }
    }

    internal sealed partial class Workshop
    {
        // The walls belong to the plot. Its working gear belongs to the
        // occupant. A sailor and a fisher can inherit the same shell.
        internal readonly struct Frontage
        {
            public readonly Trade Shell;
            public readonly MarketRole Job;
            public readonly bool Open, Timber, Stores, Hides, Outfitter;
            public readonly float Exposure, Wear;
            public readonly V Wind;
            readonly V walk;
            public readonly int Paint, Boards, Frame, Lime;
            // Stone walls stand on their own corners and need no frame.
            public readonly RoofCover Cover;
            public readonly bool Stone;
            public readonly float Lean;
            public readonly int Quarry;
            public int Wall => Stone ? Quarry : Lime;
            public int Facing => Stone ? Rubble : Matte;

            public Frontage(IIsland site, Plot plot, MarketRole role, bool vacant, int wash, int dye, float wear,
                            Residence? home = null, bool outfitter = false)
            {
                Shell = plot.Use;
                Outfitter = outfitter;
                Stores = home?.Stores > 0;
                walk = home.HasValue ? At(home.Value.Workplace-home.Value.Door,0) : default;
                Job = role == MarketRole.None ? (MarketRole)plot.Use : role;
                Open = !vacant;
                var market = Market.For(site);
                Timber = market.LocalShafts;
                Hides = market.LocalHides;
                Wear = Rules.Ease(wear);
                // The pre-settlement survey survives the grading of the lot.
                var rock = site as IRockSurvey;
                var ground = rock?.RockAt(plot.Walls.Center) ?? new Bedrock(.5f,.37f,0);
                Wind = At(rock?.PrevailingWind ?? default,0);
                Exposure = ground.Exposure;

                int dust = Mix(0xf9c07f,0xffecd0,ground.Resistance);
                Lime = Mix(wash,dust,.47f);
                int grain = Timber ? 0xa97044 : 0x88665b;
                Frame = Mix(grain,0x452723,.45f+Exposure*.19f);
                Paint = Mix(dye,0xa59171,.13f*Exposure+Wear*.31f);
                // Pitch the exposed boards of the wet trades. Keep the
                // softer straw colours of fresh local boards inland.
                bool marine = plot.Use == Trade.Fish || plot.Use == Trade.Mill;
                int wood = marine ? Mix(0x55412e,Paint,.49f) : Mix(grain,Paint,.34f);
                Boards = Mix(wood,0xb7a78e,.67f*Wear);

                // The harder the rock under the town, the more of it went
                // into walls. Quarried stone costs a season, so a household
                // that found timber first is still under a frame.
                ulong lot = Rules.Stream(site.Seed^0x515541525259UL,
                    (ulong)(uint)Round(plot.Walls.Center.X*16)<<32|(uint)(int)Round(plot.Walls.Center.Z*16));
                Lean = Rules.Unit(lot,3);
                Stone = plot.Use != Trade.Fish && Rules.Unit(lot,1) <
                    .72f*ground.Resistance+(plot.Use == Trade.Mill || plot.Use == Trade.Inn ? .22f : 0)-(Timber ? .10f : 0);
                Cover = CoverFor(plot.Use,Timber,Exposure,ground.Resistance,Rules.Unit(lot,2));
                Quarry = Mix(Mix(0xb0a184,0x8d8a80,ground.Resistance),0xc2b494,.4f*Lean);
            }

            // Keep the loading side towards the walk to work so the tools
            // can come off the wall without crossing the entrance. Where
            // the door was fitted off centre, use the broader bay.
            public int WorkingSide(V across, float shift)
            {
                if (Abs(shift) > .03f) return shift > 0 ? -1 : 1;
                float along = V.Dot(across,walk);
                if (Abs(along) < .31f) along = V.Dot(across,Wind);
                return along < 0 ? -1 : 1;
            }

            // The shade and the clerestory meet at the same lintel.
            public float Transom(float eave) =>
                Shell == Trade.Market && eave > 3.84f ? Max(3.224f,eave-.826f) : eave;

            // Hips and shutters protect the weather face.
            public bool Weather(V n) => V.Dot(n,Wind) < -.32f;
            public bool Crosswise(float width, float depth) => width > depth &&
                (Shell == Trade.Fish || Shell == Trade.Market || Shell == Trade.Garden ||
                 Shell == Trade.Grain && Exposure > .45f);

            public bool HasTools(float width, float depth) => Job switch
            {
                MarketRole.Farmer => !Stores || Crosswise(width,depth),
                MarketRole.Sailor or MarketRole.Fisher or MarketRole.Forester or
                    MarketRole.Hunter or MarketRole.Merchant => true,
                _ => false
            };

            public float Plate(float height, float span, bool upper) =>
                HouseShelter.Plate(Shell,Exposure,height,span,upper);
        }

        // When the short wall faces the street, slide the fixed light
        // towards the door. Keep the lamp beyond the nearest jamb.
        internal const float RailWidth = 2.04f;
        internal static float Inset(float width) => width < RailWidth ? 0 : Max(0,1.185f-width*.5f);

        // Reserve the doorpost and corner timber before fitting the
        // casement. The lamp, its bracket and the tool rail share a bay.
        void StreetBay(V panel, V n, float width, int side, bool lamp, bool tools, bool upper,
                       Frontage face, Interior room, ulong key)
        {
            V p = panel+Y*1.412f;
            float clear = width-.30f;
            V u = V.Cross(Y,n);
            // Leave a straight run beside the loading door for a sack.
            // Pair small fixed lights instead of propping shutters here.
            if (face.Open && face.Shell == Trade.Mill && width >= 2.4f)
            {
                V centre = p-u*(side*(width*.5f-1.112f));
                foreach (int s in Sides)
                    HouseLight(centre+u*(s*.468f),n,true,.91f,face,room);
                return;
            }
            bool rail = lamp && width >= RailWidth && tools;
            if (rail) p -= u*(side*Inset(width));
            bool narrow = rail || width < 1.86f || lamp && width < 2.64f;
            bool plant = face.Job == MarketRole.Gardener ? !lamp || !face.Weather(n) :
                         !lamp && (face.Job == MarketRole.Innkeeper || face.Job == MarketRole.Shopkeeper);
            HouseLight(p,n,narrow,clear,face,room,flowers:plant ? Rules.Stream(key,(ulong)(41+side)) : null);
            if (upper) HouseLight(panel+Y*room.UpperLight,n,true,clear,face,room,true);
            if (!face.Open) return;
            if (rail) PegRail(panel,n,width,side,face);
            if (!lamp && !narrow && face.Job == MarketRole.Forester) Billets(panel,n,face);
        }

        // Hang the light beside the opening, as high as the rafters
        // allow. Leave room for the yard or the bolts above a shop.
        void EntranceLamp(V door, V side, V n, float span, float eave, Frontage face)
        {
            bool stock = face.Job == MarketRole.Merchant || face.Job == MarketRole.Sailor;
            float offset = Min(stock ? 1.386f : 1.028f,Max(.812f,span-.351f));
            float height = Min(face.Shell == Trade.Inn ? 2.949f : 2.716f,eave-.247f);
            V hook = door+side*offset+Y*height;
            Batten(hook+n*.027f,Y*.224f,side*.111f,n*.131f,face.Frame);
            Beam(hook-n*.058f,hook+n*.358f,.071f,face.Frame);
            V pin = hook+n*.274f;
            Slab(pin,side*.073f,Y*.085f,n*.048f,Iron,Metal);
            Lantern(pin-Y*.448f,.734f);
        }

        // A gathered linen screen at a sleeping place. On the ground
        // floor use the distance to the actual mat. Leave the open
        // working light alone. The inn can screen its upper lights too.
        void HouseLight(V p, V n, bool narrow, float clear, Frontage face, Interior room,
                        bool upper = false, ulong? flowers = null)
        {
            // A planted sill sits inside the back edge of the trough.
            // Keep a hand's breadth for sacks and garden baskets at
            // ground level. Reserve the deep sills for the loft.
            bool box = face.Open && flowers.HasValue && clear >= 1.161f;
            float depth = upper || !face.Open ? 1 : box ? .24f :
                face.Shell == Trade.Mill || face.Shell == Trade.Garden ? .32f : .51f;
            if (upper && room.Loft.Built) p += n*GalleryFace;
            Window(p,n,face.Paint,!face.Open,narrow,clear,depth:depth);
            if (box) WindowBox(p,n,flowers.Value);
            if (!face.Open || room.Outward.Length == 0) return;
            Point at = new Point(p.X,p.Z);
            if (!upper && room.Bed.Distance(at) > 1.73f) return;
            V u = V.Cross(Y,n);
            int hand = V.Dot(At(room.Pillow-at,0),u) < 0 ? -1 : 1;
            float half = narrow ? .2945f : .422f;
            if (parts != null)
            {
                float span = narrow ? parts.Loft.Max.X-parts.Loft.Min.X : 2*(Pintle+Swing);
                half *= Min(1,clear/span);
            }
            // Keep each fold in the recess between the opaque pane
            // and its glazing bars, including on shallow sills.
            foreach (int s in Sides)
            {
                // More direct sun narrows the gap at the ties.
                float shade = ShutterAngle(p,n,s);
                float reach = s == hand ? .98f : .67f+.47f*shade;
                float draw = .308f+shade*.922f;
                int linen = Mix(0xe7d5b8,face.Paint,upper ? .41f : .19f);
                V Fold(int i, float y, float fullness)
                {
                    float x = half*(1-i*reach*fullness/5);
                    float pleat = i%2 == 0 ? .048f : .063f;
                    return p+n*(pleat*depth)+Y*y+u*(x*s);
                }
                for (int i = 0; i < 5; i++)
                {
                    int dye = Tint(linen,i%2 == 0 ? .98f : .792f);
                    V a = Fold(i,.501f,1), b = Fold(i+1,.501f,1);
                    V c = Fold(i,-.074f,draw), d = Fold(i+1,-.074f,draw);
                    V e = Fold(i,-.116f,draw), f = Fold(i+1,-.116f,draw);
                    V g = Fold(i,-.501f,.58f+.39f*shade), h = Fold(i+1,-.501f,.58f+.39f*shade);
                    Panel(a,b,d,c,n,Tint(dye,.7f),Cloth,dye);
                    Panel(c,d,f,e,n,face.Paint,Cloth);
                    Panel(e,f,h,g,n,dye,Cloth,Tint(dye,.61f));
                }
            }
        }

        // A deep shop shade or a shelf of cloth cuts off light from
        // above. Carry small fixed panes over the length of the fitting.
        void ShopLights(V front, V n, float half, float shift, float sill, float eave, Frontage face)
        {
            V u = V.Cross(Y,n);
            float height = eave-.194f-sill;
            void Light(float offset, float width)
            {
                if (width < .52f) return;
                V foot = front+Y*sill+u*offset+n*.096f;
                V head = foot+Y*height;
                int count = (int)Ceiling(width/.385f);
                float span = width/count;
                for (int j = 0; j <= count; j++)
                {
                    V at = foot+u*(span*j-width*.5f);
                    bool end = j == 0 || j == count;
                    Batten(at-n*.016f+Y*(height*.5f),Y*height,u*(end ? .077f : .042f),n*.17f,
                           end ? face.Frame : Teak);
                    if (j == count) break;
                    // Seat the edges separately under the mullions.
                    // Welding adjacent corners loses the glazing finish.
                    V a = at+u*.006f, b = at+u*(span-.006f), rise = Y*height;
                    Panel(a,b,b+rise,a+rise,n,0x1c3034,Matte,j%2 == 0 ? 0x9baead : 0x899faf);
                }
                Slab(foot,u*(width+.189f),Y*.082f,n*.247f-Y*.035f,face.Frame);
                Slab(head,u*(width+.144f),Y*.083f,n*.213f,face.Frame);
                Batten(foot+n*.101f,u*(width+.215f),Y*.042f,n*.069f,face.Paint);
            }
            Light(shift,.934f);
            if (face.Job != MarketRole.Shopkeeper && !face.Outfitter) return;
            foreach (int s in Sides)
            {
                float start = Interior.HalfOpening+.162f;
                float end = half-s*shift-.88f;
                Light(shift+s*(start+end)*.5f,end-start);
            }
        }

        // A lap throws water forward. Leave a narrow dark return under
        // the sawn edge. Both ends are housed in posts or the rake.
        void Lap(V a, V b, V c, V d, V n, int wood, float lip = .026f)
        {
            V nose = (n+Y*.36f)*lip;
            Panel(a+nose,b+nose,c,d,n,Tint(wood,1.07f),Wood,Tint(wood,.85f));
            Panel(a,b,b+nose,a+nose,-Y,Tint(wood,.81f),Wood);
        }

        void Boarding(V foot, V n, float width, float height, float course, int wood)
        {
            V half = V.Cross(Y,n)*(width*.5f);
            int count = (int)Rules.Clamp(Ceiling(height/course),1,15);
            for (int i = 0; i < count; ++i)
            {
                V a = foot+Y*(height*i/count), b = foot+Y*(height*(i+1)/count);
                int shade = Tint(wood,.92f+.033f*((i*3+count)%6));
                Lap(a-half,a+half,b+half,b-half,n,shade);
            }
        }

        // Keep the boarding stops inboard of the drain. A 38 mm collar
        // at 213 mm from the corner needs the first 251 mm clear.
        const float CornerWidth = .279f, BoardEnd = .308f;

        // The timber at the foot of each post takes the splash, then
        // dries towards the plate. End grain is housed in the shoe.
        void CornerPost(V root, V outwards, V across, float eave, Frontage face, float wet)
        {
            if (face.Stone)
            {
                ulong bed = (ulong)(uint)Round(root.X*32)<<32|(uint)(int)Round(root.Z*32);
                Quoins(root,outwards,across,eave,Tint(face.Quarry,1.08f),bed^island.Seed);
                return;
            }
            Surface soil = island.Sample(new Point(root.X,root.Z));
            float damp = Rules.Ease(.37f*wet+soil.Moisture*.61f+soil.Flood*.53f);
            int stain = Mix(Tint(face.Frame,.73f),0x383728,.67f*damp);
            // House the post inside the arris on the same shoe. Leave
            // just the weather face showing where shoulders turn.
            float inset = face.Shell == Trade.Mill ? .096f : .088f;
            root -= (outwards+across)*inset;
            // Scarf a replacement into a weathered foot where there is
            // timber to spare. Carry the cut right around the arris.
            bool repair = face.Open && face.Timber && face.Wear+.38f*soil.Moisture+.19f*soil.Flood > .56f;
            int fresh = Mix(face.Frame,Oak,.63f);
            V Joint(V edge) => edge+root+Y*(.831f+V.Dot(edge,across-outwards)*.896f);
            void Plank(V a, V b, V n, int wood)
            {
                V foot = root+Y*.371f, top = root+Y*eave;
                // Keep sound timber in one piece. A shared edge on
                // an uncut post would lose its vertical grain.
                if (!repair)
                {
                    Panel(a+foot,b+foot,b+top,a+top,n,stain,Wood,wood);
                    return;
                }
                V l = Joint(a), r = Joint(b);
                Panel(a+foot,b+foot,r,l,n,stain,Wood,fresh);
                Panel(l,r,b+top,a+top,n,wood,Wood,Tint(wood,.81f));
            }
            // Run the arris all the way back to the plaster. The bevel
            // picks up the grazing light along a well-used street.
            // Allow for the lime return 21 mm from each edge. Keep at
            // least 3 mm of cover on the sum of the two setbacks.
            float bevel = Min(.023f,.039f-2*(inset-.082f));
            V left = outwards*.082f+across*(.082f-bevel);
            V right = across*.082f+outwards*(.082f-bevel);
            void Side(V n, V u, V edge)
            {
                V heel = n*.082f-u*(CornerWidth-inset);
                Plank(heel,edge,n,face.Frame);
                Plank(heel,heel-n*.127f,-u,Tint(face.Frame,.82f));
                if (repair)
                {
                    V pin = Joint(V.Lerp(heel,edge,.62f));
                    foreach (int s in Sides)
                    {
                        V at = pin+Y*(s*.078f);
                        Spar(at-n*.018f,at+n*.009f,.019f,.018f,Umber,Wood,5);
                    }
                }
            }
            Side(outwards,across,left);
            Side(across,outwards,right);
            Plank(left,right,outwards+across,Tint(face.Frame,1.16f+.43f*face.Wear));
        }

        // Close the cut ends behind the narrow vertical fillets. Limit
        // these to the boarding so the turn at elbow height stays flush.
        void BoardStops(V foot, V n, float width, float height, int trim, float depth = .076f)
        {
            V u = V.Cross(Y,n);
            foreach (int s in Sides)
            {
                V post = foot+u*(s*width*.5f)+Y*(height*.5f);
                Batten(post,Y*height,u*.078f,n*depth,trim);
            }
        }

        // Splashboards run from the masonry sill to just below the
        // casement brackets. The cap and cut ends stay behind the stays.
        void Apron(V p, V n, float width, Frontage face, float wet, int jamb = 0)
        {
            V u = V.Cross(Y,n);
            // A door replaces one corner post in an entrance bay.
            float inside = jamb == 0 ? BoardEnd : .15f;
            width -= BoardEnd+inside;
            if (width < .3f || face.Stone) return;
            p += u*(jamb*(inside-BoardEnd)*.5f);
            Point ground = new Point(p.X+n.X*.24f,p.Z+n.Z*.24f);
            var bank = island.Sample(ground);
            float stain = Rules.Ease(.59f*bank.Flood+.49f*bank.Moisture+.35f*wet);
            if (!face.Weather(n) && !face.Timber && face.Shell != Trade.Fish && face.Shell != Trade.Mill)
            {
                Plinth(p,n,width,face.Quarry);
                return;
            }
            int wood = Mix(face.Boards,0x403b25,.71f*stain);
            float height = face.Timber ? .367f : .314f;
            // House the splashboards in the plaster recess, flush
            // with the arris. Keep the thick boards above the lane.
            V foot = p+Y*.375f-n*.019f;
            V half = u*(width*.5f);
            V splice = foot+Y*(height*.51f), head = foot+Y*height;
            Lap(foot-half,foot+half,splice+half,splice-half,n,wood,.012f);
            Lap(splice-half,splice+half,head+half,head-half,n,face.Boards,.012f);
            BoardStops(foot,n,width,height,face.Frame,.035f);
            Batten(head,u*(width+.079f),Y*.054f,n*.038f-Y*.016f,Tint(face.Frame,1.32f));
        }

        // A plate under the windows of an upper room must stand proud of
        // the joist ends. Elsewhere board the cold space above the tie.
        void UpperBay(V p, V n, float half, float eave, bool upper, Frontage face, bool entrance = false)
        {
            if (eave <= 2.53f) return;
            V u = V.Cross(Y,n);
            V tie = p+Y*2.345f;
            if (upper)
            {
                // Stop the projecting ledge at the outer pair of
                // joists, clear of the downpipe by either corner post.
                half -= .39f;
                int joists = (int)Ceiling(half*2/.87f);
                for (int j = 0; j <= joists; j++)
                {
                    V end = tie+u*((half-.141f)*(2f*j/joists-1))+n*.082f;
                    Slab(end,u*.135f,Y*.168f,n*.244f,face.Frame);
                }
                // The walk past either corner exposes both cut ends.
                // Cover the tenons and leave a drip outside the beam.
                Slab(tie+n*.163f,u*(half*2+.17f),Y*.142f,n*.115f,face.Boards);
                Slab(tie+n*.153f+Y*.094f,u*(half*2+.23f),Y*.056f,n*.186f-Y*.024f,Oak);
                return;
            }
            // Salt and dust land on a replaceable band, out of reach
            // of the window and door heads beneath.
            bool exposed = face.Weather(n) || face.Shell == Trade.Fish || face.Shell == Trade.Mill;
            if (!exposed && (!face.Timber || eave < 3.16f)) return;
            float foot = entrance || eave > 3.3f ? 2.38f : 2.137f;
            float width = 2*(half-BoardEnd);
            Boarding(p+Y*foot,n,width,eave-foot,face.Timber ? .236f : .191f,face.Boards);
            BoardStops(p+Y*foot,n,width,eave-foot,face.Frame);
            Batten(p+Y*foot+n*.022f,u*(width+.079f),Y*.076f,n*.083f,face.Frame);
            // Support long board ends between the corner posts and the
            // central opening of the working mill.
            if (face.Shell == Trade.Mill && eave-foot > 1.04f)
                foreach (int s in Sides)
                {
                    V brace = u*(s*half*.572f)+n*.033f;
                    Beam(p+brace+Y*foot,p+brace+Y*eave,.106f,face.Frame);
                }
        }

        // Frame the single rear opening with two studs. The remaining
        // clear bays can support a rack or cure a hide without obscuring
        // either the working light or the full sweep of its shutters.
        internal void EndBays(V p, V n, float half, float eave, Frontage face, float shift)
        {
            const float stile = 1.062f;
            V u = V.Cross(Y,n);
            if (half-Abs(shift) < stile+.082f) return;
            p += u*shift;
            int lee = V.Dot(u,face.Wind) < 0 ? -1 : 1;
            foreach (int s in Sides)
            {
                float span = half-s*shift, clear = span-stile-.44f;
                V joint = p+u*(s*stile);
                Batten(joint+Y*(.17f+eave*.5f)-n*.06f,Y*(eave-.34f),u*.118f,n*.129f,face.Frame);
                V centre = p+u*(s*((span+stile)*.5f-.083f));
                float top = Min(eave-.31f,2.21f);
                if (s == lee && clear >= .82f && CuringBay(centre,n,clear,top,face)) continue;
                // Field stone stands by itself. Only a framed bay needs a brace.
                if (face.Stone) continue;
                V a = joint+Y*.405f, b = p+u*(s*(span-.027f))+Y*top;
                V along = b-a;
                Batten((a+b)*.5f-n*.052f,along,V.Normalize(V.Cross(n,along))*.119f,n*.094f,face.Frame);
            }
            V sill = p+Y*.835f;
            Batten(sill-n*.041f,u*(stile*2),Y*.116f,n*.091f,face.Frame);
            float height = eave-2.089f;
            if (height > .121f)
                Boarding(p+Y*2.089f,n,2*stile,height,.202f,Tint(face.Boards,1.13f));
        }
    }
}
