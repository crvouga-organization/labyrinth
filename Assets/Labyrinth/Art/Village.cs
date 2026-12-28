using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static readonly int[] Limewash = { 0xddd3bd,0xd8c6a2,0xc9ccbb,0xe3dccb,0xcdae8b,0xd9caa6 };
        static readonly int[] Paint = { 0x5b7a70,0x8a4a38,0x4c6470,0x6d8078,0x707a58,0x84583f };
        static readonly int[] Tile = { 0x8a5a45,0x9a6248,0x5c5d5e,0x5d625b,0x80503f,0x8b6650 };

        // The browser can cull whole addresses as it climbs through town.
        // Partition before packing the vertices so the same lantern, pane,
        // sill and plaster always remain on one renderer. Use the original
        // address for all fittings, tints and household lookups.
        internal IEnumerable<Chunk> Village(WheelMount mount, bool groupByStreet)
        {
            var plots = island.Plots;
            if (groupByStreet && plots.Count > 5)
            {
                var order = new int[plots.Count];
                int Compare(int a, int b, bool east)
                {
                    Point p = plots[a].Walls.Center, q = plots[b].Walls.Center;
                    int rank = east ? p.X.CompareTo(q.X) : p.Z.CompareTo(q.Z);
                    return rank == 0 ? a.CompareTo(b) : rank;
                }
                for (int i = 0; i < order.Length; ++i) order[i] = i;
                // Two bands of addresses from the landing inland. Sort each
                // from left to right, keeping about four houses together.
                System.Array.Sort(order,(a,b) => Compare(a,b,false));
                var along = Comparer<int>.Create((a,b) => Compare(a,b,true));
                int lanes = System.Math.Min(3,(order.Length+7)/8);
                int next = 0;
                for (int band = 0; band < 2; band++)
                {
                    int first = next, count = (band+1)*order.Length/2-first;
                    System.Array.Sort(order,first,count,along);
                    for (int lane = 1; lane <= lanes; ++lane)
                    {
                        int end = first+lane*count/lanes;
                        while (next < end)
                        {
                            int address = order[next++];
                            House(plots[address],address);
                            yield return null;
                        }
                        foreach (var step in WeldSteps()) yield return step;
                        Climbers();
                    }
                }
            }
            else
                for (int i = 0; i < plots.Count; i++) House(plots[i],i);
            FitFarm();
            yield return null;
            townGrid = null;
            var port = island.Port;
            Bridge(port.Bridge);
            Bearings(mount);
            var head = new Wellhead(island);
            V well = At(head.Center,head.Base);
            // Field stone up to a dressed kerb, worn pale where buckets ride.
            Turn(well,Rubble,14,(Wellhead.Foot,.895f,0x6e675b),(.14f,.927f,0x817264),(.78f,.842f,0xa3957c),
                 (Wellhead.Shoulder,Wellhead.Radius,0xb5a88f));
            Turn(well,Matte,14,(Wellhead.Shoulder,Wellhead.Radius,0xb5a88f),(Wellhead.Lip,.918f,0xc6b89c));
            Spar(well+Y*Wellhead.Lip,well+Y*Wellhead.Cap,.67f,.665f,Tar,Matte,14);
            foreach (int s in Sides)
            {
                V a = At(head.Post(s),head.Base);
                Beam(a,a+Y*Wellhead.PostTop,2*Wellhead.PostHalf,Teak);
                Slab(well+X*(s*Wellhead.RoofX)+Y*Wellhead.RoofY,X*Wellhead.Run-Y*(s*Wellhead.Rise),
                     Y*Wellhead.Thickness,Z*Wellhead.RoofDepth,0x7a6a55,Shake);
            }
            V axle = well+Y*Wellhead.Axle, span = X*Wellhead.HalfSpan;
            Spar(axle-span,axle+span,Wellhead.Drum,Wellhead.Drum,Oak);
            Cord(axle,well+Y*Wellhead.Cap,0,.016f,Hemp,1);
            // A rope loop runs from the hand roller to the drum. Keep it
            // between the hands and inside both timber uprights.
            V grip = At(head.Grip,head.Base+Wellhead.GripHeight), crossbar = At(head.Outward.Right,0)*Wellhead.GripHalf;
            V drive = axle+X*((grip.X-axle.X)*.7f), belt = V.Normalize(V.Cross(X,drive-grip));
            foreach (int s in Sides)
            {
                Beam(grip+crossbar*s,grip+crossbar*s-Y*(Wellhead.GripHeight-Wellhead.Lip+.03f),.034f,Iron);
                Cord(grip+belt*(s*Wellhead.GripRadius),drive+belt*(s*Wellhead.Drum),0,.011f,Hemp,1);
            }
            Spar(grip-crossbar,grip+crossbar,Wellhead.GripRadius,Wellhead.GripRadius,Teak);
            Point face = port.Counter-port.Market;
            if (face.Length < .01f) face = port.Landing-port.Market;
            face = face.Length > .01f ? face.Unit : new Point(0,-1);
            var stand = TradeStand.Fit(island);
            if (island is ILayeredIsland { Atlas: { } atlas })
            {
                if (stand.Present && !stand.Exchange) StreetStand(stand, atlas);
            }
            else Stall(Ground(port.Market),At(face,0),!port.Abandoned);
            if (stand.Exchange)
                foreach (var step in ExchangeSteps(stand)) yield return step;
            foreach (var step in WeldSteps()) yield return step;
            Climbers();
        }

        internal void House(Plot plot, int index)
        {
            Residence? home = null;
            int resident = -1;
            if (island is ISettlement settlement)
                for (int i = 0; i < settlement.Homes.Count; ++i)
                    if (settlement.Homes[i].Plot == index) { home = settlement.Homes[i]; resident = i; break; }
            bool surveyed = Interior.Shell(island,plot,out var room);
            bool occupied = surveyed && room.Furnished;
            var shaft = HouseDrive(plot.Use);
            V drive = At(-shaft.Axis,0);
            Block wall = plot.Walls;
            Point offset = plot.Door-wall.Center;
            bool sideDoor = home.HasValue ? Abs(home.Value.Outward.X) > .5f :
                Abs(offset.X)-wall.Half.X > Abs(offset.Z)-wall.Half.Z;
            float w = sideDoor ? wall.Half.Z : wall.Half.X;
            float d = sideDoor ? wall.Half.X : wall.Half.Z;
            V outwards = home.HasValue ? At(home.Value.Outward,0) :
                sideDoor ? (offset.X > 0 ? X : -X) : (offset.Z > 0 ? Z : -Z);
            V across = V.Cross(Y,outwards);
            int use = (int)plot.Use;
            ulong key = Rules.Stream(island.Seed^0x486f757365UL,(ulong)index);
            int finish = Tint(Limewash[(use+index)%6],.93f+.087f*Rules.Unit(key,2));
            Surface yard = island.Sample(plot.Door);
            int trim = Mix(Paint[use],Paint[(int)(Rules.Stream(key,3)%6)],.215f);
            int roof = Tile[(int)(Rules.Stream(key,4)%6)];
            bool faded = island.Port.Abandoned || parts != null && island is ISettlement && !home.HasValue;
            float worn = Scouring(home,faded);
            trim = Mix(trim,0x68583f,worn);
            finish = Mix(finish,0xbeaf97,worn*.38f);
            if (faded)
            {
                roof = Mix(roof,0x756459,.49f);
                finish = Mix(finish,0xbbb097,.57f);
            }
            var job = Market.For(island).Role(resident);
            int dye = home.HasValue && job != MarketRole.None ? Homespun(job,home.Value,trim) : trim;
            var face = new Frontage(island,plot,job,faded,finish,dye,worn,home,
                room.Service.Fitted && room.Service.Work == Trade.Market);
            var air = island.Climate;
            float wet = Rules.Ease((air.RainMm-36)/182)*air.Humidity;
            int kiln = Mix(0xb85e3a,0x715445,face.Exposure);
            roof = Mix(Mix(roof,kiln,.42f),0x4c4c37,.29f*wet);
            const float halfOpening = Interior.HalfOpening;
            Point along = new Point(across.X,across.Z);
            float shift = Rules.Clamp((home?.Door ?? plot.Door).Dot(along)-wall.Center.Dot(along),
                                      -w+halfOpening,w-halfOpening);
            Point at = surveyed ? room.Door : home?.Door ?? wall.Center+new Point(outwards.X,outwards.Z)*d+along*shift;
            Point jamb = along*.5f;
            float sill = surveyed ? room.Sill : home?.Sill ?? .065f+Max(island.Sample(at).Y,
                Max(island.Sample(at+jamb).Y,island.Sample(at-jamb).Y));
            float floor = surveyed ? room.Floor : home?.Floor ?? sill+.028f;
            V basePoint = At(wall.Center,sill);
            float height = Max(3.05f,wall.Top-sill);
            bool upperFloor = plot.Use == Trade.Inn && height > 4.8f;
            float eave = face.Plate(height,Min(w,d),upperFloor);
            if (shaft.Bearing) eave = Max(eave,shaft.Axle-sill+Cheek+.15f);
            if (shaft.Grist.Fitted) eave = Max(eave,shaft.Grist.Crown-sill+.234f);
            V front = basePoint+outwards*d;
            V door = At(at,sill);
            int hand = drive == outwards ? (V.Dot(At(shaft.Wall,sill)-door,across) > 0 ? -1 : 1) :
                face.WorkingSide(across,shift);
            // The door and room share the resident's clear passage, sill and floor.
            Slab(basePoint-Y*.094f,across*(2*w-.146f),Y*.188f,outwards*(2*d-.146f),0x5c4d3e,Matte);
            if (surveyed && !occupied)
                Floorboards(At(room.Boards.Center,floor),across,outwards,w-.16f,d-.18f,key);
            else if (!occupied)
                Floorboards(At(wall.Center,floor)-outwards*.1f,across,outwards,w-.062f,d-.1f,key);
            if (!home.HasValue && island is ILayeredIsland { Atlas: { } })
                BankCourse(At(wall.Center,floor),across,outwards,w-.154f,d-.154f,wet);
            V back = basePoint-outwards*d;
            bool backLight = occupied && room.Bench.Face.Equals(room.Outward);
            V rear = backLight ? At(room.Window,room.Sill) : back;
            if (drive == -outwards) DriveWall(shaft,back,w,eave,face.Wall,wet,Rules.Stream(key,20),.021f,face.Facing);
            else
            {
                WindowWall(back,-outwards,2*w-.042f,eave,face.Wall,wet,room,face.Facing);
                Apron(back,-outwards,2*w,face,wet);
                EndBays(back,-outwards,w,eave,face,backLight ? -shift : 0);
                if (upperFloor) UpperBay(back,-outwards,w,eave,true,face);
                if (!occupied) Lining(back+outwards*.16f,outwards,w-.159f,eave);
                Footing(back,-outwards,w,Rules.Stream(key,20),wet);
            }
            // A recessed transom over the clear passage separates the two
            // painted bays. It has a timber face on one-storey houses.
            float header = eave-2.18f;
            if (header < 1.8f)
                Slab(door+Y*(2.18f+header*.5f)-outwards*.103f,across*(2*halfOpening),
                     Y*header,outwards*.105f,Tint(trim,.78f),Wood);
            else Limewall(door+Y*2.18f-outwards*.026f,outwards,2*halfOpening,header,face.Wall,wet,false,face.Facing);
            if (header > .41f)
            {
                // Continue the door jambs over the lintel to support the
                // upper plate and cover the step in the transom reveal.
                foreach (int s in Sides)
                {
                    V post = door+across*(s*halfOpening)-outwards*.015f;
                    Beam(post+Y*2.344f,post+Y*eave,.101f,Umber);
                }
            }
            float transom = face.Transom(eave);
            if (header > 1.12f && !face.Stone)
            {
                float level = 2.345f;
                foreach (int s in Sides)
                {
                    V corner = basePoint+Y*level+(across*w+outwards*d)*s;
                    if (drive != outwards*s)
                        Beam(corner-across*(CornerWidth*s),corner-across*((2*w-CornerWidth)*s),.113f,Teak);
                    if (drive != across*s)
                        Beam(corner-outwards*(CornerWidth*s),corner-outwards*((2*d-CornerWidth)*s),.113f,Teak);
                }
                if (!upperFloor && plot.Use != Trade.Mill)
                {
                    float rail = face.Job == MarketRole.Shopkeeper ? transom : eave;
                    foreach (int s in Sides)
                    {
                        V foot = door+across*(s*halfOpening);
                        float brace = Min((rail-level)*.77f,w-halfOpening-s*shift);
                        if (brace > .46f)
                            Beam(foot+Y*level,foot+Y*rail+across*(s*brace),.095f,Teak);
                    }
                }
            }
            if (drive != outwards)
            {
                UpperBay(front,outwards,w,eave,upperFloor,face,true);
                if (transom < eave) ShopLights(front,outwards,w,shift,transom,eave,face);
            }
            Slab(basePoint+Y*eave,across*(2*w),Y*.128f,outwards*(2*d),Umber);
            foreach (int s in Sides)
            {
                V end = basePoint+outwards*(s*d);
                V side = basePoint+across*(s*w);
                V gable = end+Y*eave;
                float bay = w-halfOpening-s*shift;
                ulong baseKey = Rules.Stream(key,(ulong)(25+s));
                if (drive == across*s) DriveWall(shaft,side,d,eave,face.Wall,wet,baseKey,.154f,face.Facing);
                else
                {
                    WindowWall(side,across*s,2*d-.13f,eave,face.Wall,wet,room,face.Facing);
                    Apron(side,across*s,2*d,face,wet);
                    UpperBay(side,across*s,d,eave,upperFloor,face);
                    if (!occupied) Lining(side-across*(s*.16f),-across*s,d-.159f,eave);
                    Footing(side,across*s,d,baseKey,wet);
                }
                if (bay > .001f)
                {
                    V panel = front+across*(s*(w-bay*.5f));
                    ulong panelKey = Rules.Stream(key,(ulong)(28+s));
                    if (drive == outwards && Abs(shaft.Wall.Z-panel.Z) < bay*.5f)
                        DriveWall(shaft,panel,bay*.5f,eave,face.Wall,wet,panelKey,.0215f,face.Facing);
                    else
                    {
                        Limewall(panel,outwards,Max(.001f,bay-.043f),eave,face.Wall,wet,true,face.Facing);
                        if (drive != outwards)
                            Apron(panel,outwards,bay,face,wet,s);
                        Footing(panel,outwards,bay*.5f,panelKey,wet);
                    }
                    if (bay > .97f && drive != outwards)
                        StreetBay(panel,outwards,bay,s,s == hand,face.HasTools(w,d),upperFloor,face,room,key);
                }
                Beam(gable-across*w,gable+across*w,.165f,Umber);
                Beam(side+Y*eave-outwards*d,side+Y*eave+outwards*d,.15f,Teak);
                foreach (int r in Sides)
                {
                    V post = end+across*(r*w);
                    Shoe(post,Mix(0x867664,0x645d47,yard.Flood));
                    CornerPost(post,outwards*s,across*r,eave,face,wet);
                    if (face.Stone) continue;
                    float knee = Min(.744f,eave-2.106f);
                    Beam(post+Y*(eave-knee),post+Y*eave-across*(r*knee),.111f,face.Frame);
                }
                if (drive == across*s) continue;
                int bays = d > 2.5f ? 2 : 1;
                RootClimber(side+outwards*(bays > 1 ? 0 : d-.45f),across*s,eave,d/bays-.1f,face,wet,Rules.Stream(baseKey,61));
                for (int i = 0; i < bays; i++)
                {
                    V casement = side+outwards*(d*((i+.5f)*2/bays-1))+Y*1.448f;
                    // The room and its bench are measured from the door.
                    // Keep both jambs on the wall that contains the opening.
                    V work = casement+across*shift;
                    if (occupied && WorkBay(room,work)) OpenLight(work,across*s,face.Paint);
                    else
                    {
                        bool narrow = !face.Weather(across*s) && i == 0 && plot.Use != Trade.Garden;
                        bool plant = i == 0 && (plot.Use == Trade.Inn ||
                            plot.Use == Trade.Garden && s != hand && !face.Weather(across*s));
                        HouseLight(casement,across*s,narrow,2*d/bays-.15f,face,room,
                                   flowers:plant ? Rules.Stream(baseKey,18) : null);
                    }
                    if (upperFloor) HouseLight(casement+Y*(room.UpperLight-1.448f),across*s,true,2*d/bays-.15f,face,room,true);
                }
                if (bays > 1)
                    Beam(side+Y*.26f,side+Y*eave,.136f,Umber);
                else
                    foreach (int r in Sides)
                        Beam(side+outwards*(r*d)+Y*(eave-.764f),
                             side+outwards*(r*(d-.683f))+Y*eave,.104f,Teak);
            }
            if (shaft.Grist.Fitted)
                MillEaves(shaft,front,outwards,w,d,eave,face);
            if (room.Loft.Built)
                GuestEaves(room,front,outwards,w,d,shift,eave,face);
            int thatched = vertices.Count;
            int cover = CoverDye(face,roof,wet);
            Roof(basePoint+Y*eave,height-eave,across,outwards,w,d,plot.Use,face,cover,key,room);
            Settle(thatched,basePoint+Y*eave,across,outwards,w,d,
                Min(.06f*(height-eave),(.035f+.10f*face.Wear)*(face.Cover == RoofCover.Thatch ? 1.5f : 1)));
            if (backLight && drive != -outwards) OpenLight(rear+Y*1.454f,-outwards,face.Paint);
            else if (drive != -outwards)
                HouseLight(back+Y*1.454f,-outwards,false,2*w-.15f,face,room,flowers:plot.Use == Trade.Garden ? key : null);
            Entry(door,across,outwards,face.Paint,key,Traffic(home,yard));
            ShopBoard(room,eave,face.Paint,face.Wear);
            if (shaft.Grist.Fitted)
                GrindingFloor(shaft.Grist,sill+eave,face.Frame,face.Paint,home);
            if (room.Loft.Built) GalleryFrame(room.Loft,face.Frame,dye);
            if (occupied)
                Furnish(home.Value,room,job,eave,finish,trim);
            else if (home.HasValue || !(island is ILayeredIsland { Atlas: { } }))
            {
                V bed = home.HasValue ? At(home.Value.Bed,floor) : At(at,floor)-outwards*Min(2,2*d-.45f);
                IssuedMat(bed,across,outwards,d,trim);
            }
            if (drive != outwards)
            {
                StreetWork(front,across,outwards,w,shift,hand,eave,face,room.Loft.Built ? cover : roof,room.Loft.Built);
                if (occupied && room.Service.Fitted && room.Service.Work == Trade.Garden)
                    PhysicGarden(door,outwards,w,shift,hand,eave,face);
                if (occupied && face.Job == MarketRole.Fisher)
                    MendingRack(door,outwards,w+hand*shift,hand,eave,face);
            }
            else if (!faded)
                EntranceLamp(door,across*hand,outwards,w-hand*shift,eave,face);
        }

        // The top of the tile and underside of the fascia have to agree
        // with the gutter mouth. The lowest timber sits 26 cm below the
        // plate even on the steepest roof.
        static V RoofEdge(V ridge, V heel)
        {
            V edge = ridge+(heel-ridge)*1.153f+Y*.089f;
            edge.Y = Max(edge.Y,heel.Y-.097f);
            return edge;
        }

        void RoofSide(V ridge, V heel, V run, float depth, float back, float front, in Frontage face, int tile, ulong key, bool collect)
        {
            V end = RoofEdge(ridge,heel);
            V edge = end-ridge;
            V down = V.Normalize(new V(edge.X,0,edge.Z));
            float full = depth+RoofVerge;
            V a = ridge-run*back, b = ridge+run*front;
            V l = end-run*full, r = end+run*full;
            V sink = Y*.073f;
            Panel(a-sink,b-sink,r-sink,l-sink,-Y,Umber,Wood);
            // Match the exposed end grain to the underside. House the
            // lower edge of each pan inside the rolled lip of the next.
            Covering(a,b,l,r,down,face.Cover,tile,key);
            float catchment = (full+(back+front)*.5f)*V.Dot(end-ridge,down);
            Eaves(ridge,heel,end,run,depth,collect ? catchment : 0);
        }

        // Thin boards set over a backing need only their face, drip and
        // upper edge. The ends of each run are housed in a stile or post.
        void Batten(V centre, V run, V up, V depth, int dye, int edge = -1, int material = Wood)
        {
            V a = centre-(run+up)*.5f+depth*.5f;
            V b = a+run;
            int dark = edge < 0 ? Tint(dye,.87f) : edge;
            Panel(a,b,b+up,a+up,depth,dark,material,dye);
            Panel(a,b,b-depth,a-depth,-up,dark,material);
            Panel(a+up,b+up,b+up-depth,a+up-depth,up,dye,material);
        }

        const float Pintle = .491f, Swing = .432f;

        // On sunny elevations the shutters are propped further from the
        // wall. Vary the individual stays by the house and bay, within the
        // same clearance. The fit below also limits the projection of
        // their tips into the lane. These fittings are static at load.
        internal float ShutterAngle(V pane, V n, int s)
        {
            var air = island.Climate;
            Point bearing = new Point(n.X,n.Z);
            float equator = -bearing.Dot(island.Frame.North)*Sin(air.Latitude);
            float light = Rules.Ease((air.HeatC-8)/29+.48f*equator);
            int x = (int)Floor(pane.X*8), z = (int)Floor(pane.Z*8);
            ulong bay = unchecked(((ulong)(uint)x << 32) | (uint)z);
            float cut = Rules.Unit(island.Seed^bay,(ulong)(s+3));
            return Min(.472f,.017f+light*.236f+cut*cut*.332f);
        }

        void Window(V p, V n, int trim, bool closed, bool narrow = false, float clear = float.PositiveInfinity,
                    bool frameOnly = false, float depth = 1)
        {
            V u = V.Cross(Y,n), bearing = n;
            // Shorten the projection into the lane after rotating the
            // shutter. Keep the same aperture and catch both hinges.
            n *= depth;
            if (parts != null)
            {
                var frame = closed ? parts.Shutter : narrow ? parts.Loft : parts.Casement;
                bool open = !closed && !narrow;
                float span = open ? 2*(Pintle+Swing) : frame.Max.X-frame.Min.X;
                if (narrow) clear = Min(clear,parts.Loft.Max.X-parts.Loft.Min.X);
                if (clear <= 0) return;
                float fit = Min(1,clear/span);
                Place(frame,p,u*fit,Y,n,paint:trim);
                if (!open) return;
                foreach (int s in Sides)
                {
                    float angle = ShutterAngle(p,bearing,s);
                    float ca = Cos(angle), sa = Sin(angle)*s;
                    var shutter = s < 0 ? parts.LeftLeaf : parts.RightLeaf;
                    V pin = p+u*(s*Pintle*fit)+n*.129f;
                    Place(shutter,pin,(u*ca+n*sa)*fit,Y,n*ca-u*sa,paint:trim);
                }
                return;
            }
            // A weathered casing holds six small lights. The jamb and head
            // stand proud of the putty line. The sill falls away from the
            // glass and rests on two corbels at the sides of the opening.
            float w = narrow ? .589f : .844f;
            const float top = .501f;
            float edge = w*.5f;
            // Bed the glass clear of its dark backing. A full-depth
            // rebate of 54 mm keeps 13 mm even at a planted window.
            // Run the case into the plaster at the shallowest fit
            // (143 × .24 = 34 mm). Stop short of the inside face at
            // full depth, 155.5 mm back from the survey line.
            V back = closed ? p : p-n*.080f;
            Batten(back,u*(w+.13f),Y*1.147f,n*(closed ? .062f : .126f),0x44352c);
            V glass = p+n*.037f;
            foreach (int s in Sides)
            {
                V jamb = glass+u*(edge*s);
                V face = jamb+n*.068f;
                Panel(jamb-Y*top,face-Y*top,face+Y*top,jamb+Y*top,-u*s,0x44302a,Wood,0x67523e);
                Panel(face-Y*.544f,face+u*(s*.065f)-Y*.544f,
                      face+u*(s*.065f)+Y*.562f,face+Y*.562f,n,Umber,Wood,Teak);
                V arris = face+u*(s*.065f);
                V bed = arris-n*.248f;
                Panel(arris-Y*.544f,bed-Y*.544f,bed+Y*.552f,arris+Y*.552f,
                      u*s,0x5b4032,Wood,Umber);

                V bracket = p+u*(s*(edge-.041f))-Y*.669f;
                V root = bracket-n*.125f-Y*.159f;
                V lift = Y*.207f;
                V brace = n*.289f+lift;
                V section = V.Normalize(V.Cross(u,bearing*.289f+lift))*.059f;
                // A short sill also has a correspondingly shallow
                // corbel, including its sloping cross section.
                if (depth < 1) section += (n-bearing)*V.Dot(section,bearing);
                Batten(root+brace*.5f,brace,u*.062f,section,Umber);
                if (closed) continue;
                for (int j = 0; j < 3; j++)
                {
                    V a = glass+Y*(j*2*top/3-top)+u*(s < 0 ? -edge : .006f);
                    V b = a+u*(edge-.006f);
                    V rise = Y*(2*top/3-.004f);
                    int pane = s < 0 ? 0x7a969f : 0x6b889b;
                    Panel(a,b,b+rise,a+rise,n,0x1c3034,Matte,Tint(pane,.85f+.15f*j));
                }
            }
            Slab(p+Y*.532f+n*.041f,u*(w+.134f),Y*.078f,n*.137f,Umber);
            Slab(p+Y*.597f+n*.054f,u*(w+.204f),Y*.053f,n*.211f-Y*.028f,0x925d3c);
            Slab(p-Y*.562f+n*.079f,u*(w+.273f),Y*.104f,n*.308f-Y*.035f,0x865a42);
            Slab(p-Y*.623f+n*.203f,u*(w+.294f),Y*.043f,n*.073f,0x69452e);
            if (!closed)
            {
                Batten(glass+n*.039f,Y*1.036f,u*.045f,n*.055f,0x936949);
                foreach (int s in Sides)
                    Batten(glass+n*.025f+Y*(s*top/3),u*w,Y*.035f,n*.049f,0x966b48);
                if (!narrow && !frameOnly)
                    foreach (int side in Sides)
                        Shutter(p+u*(side*Pintle)+n*.129f,u,n,side,trim);
                return;
            }
            foreach (int side in Sides)
                Shutter(p+u*(side*edge)+n*.151f,u,n,-side,trim);
        }

        void Shutter(V pin, V u, V n, int s, int paint)
        {
            // Local origin on the two pintles. The outer ledge is darker
            // where the brace leans against it and the end grain is bare.
            const float span = .414f;
            V middle = pin+u*(s*.207f)-n*.059f;
            Slab(middle,u*span,Y*1.012f,n*.052f,Tint(paint,.697f));
            V front = middle+n*.029f;
            for (int j = -1; j <= 1; j++)
            {
                V mid = front+u*(span*j/3);
                V half = u*(span/6-.003f);
                int c = j == 0 ? Tint(paint,.83f) : paint;
                Panel(mid-half-Y*.506f,mid+half-Y*.506f,mid+half+Y*.506f,mid-half+Y*.506f,
                      n,Tint(paint,.78f),Wood,c);
            }
            V lean = front+n*.008f;
            V diagonal = (Y*.563f-u*(s*.296f));
            Batten(lean,diagonal,V.Normalize(V.Cross(n,diagonal))*.052f,n*.026f,
                   Tint(paint,.78f),Tint(paint,.697f));
            foreach (int r in Sides)
            {
                V rail = front+n*.013f+Y*(r*.319f);
                Batten(rail,u*span,Y*.083f,n*.033f,Tint(paint,.697f));
                V bolt = pin+Y*(r*.319f);
                V tip = bolt+u*(s*.171f)+n*.006f;
                Panel(bolt-Y*.026f,tip-Y*.011f,tip+Y*.011f,bolt+Y*.026f,n,Iron,Metal);
                Spar(bolt-Y*.053f,bolt+Y*.053f,.016f,.016f,0x70503b,Metal,4,false);
            }
        }

        // Canvas 2.4 m wide between its hems, 1.3 m out from the wall. The
        // boltrope holds the back tight and the two front corners take the load,
        // so the middle hangs and creases run in from the corners.
        static V Canopy(float x, float t)
        {
            float middle = Sin(PI*x), belly = Sin(PI*t);
            return new V((x-.5f)*2.4f,
                -(.184f*t+(.045f+.095f*middle)*belly+.105f*t*middle+.017f*t*Abs(Sin(12*PI*x)))+
                .013f*belly*Sin(Tau*(3.5f*Abs(x-.5f)+1.7f*t))*(1-middle*.5f),1.3f*t);
        }

        void Awning(V root, V n, float width, float length, int color, float sill = float.NegativeInfinity)
        {
            V u = V.Cross(Y,n);
            if (parts != null)
            {
                // The recipe spans 2.4 m between hems and projects 1.3 m.
                // Limit the sag over the highest point under the leading edge.
                float floor = sill;
                for (int i = -2; i <= 2; i++)
                {
                    V tip = root + n*length + u*(i*width*.25f);
                    floor = Max(floor,island.Sample(new Point(tip.X,tip.Z)).Y);
                }
                float fall = Min(1,(root.Y-floor-2.18f)/-parts.Awning.Min.Y);
                if (fall <= .2f) return;
                V across = u*(width/2.4f), down = Y*fall, reach = n*(length/1.3f);
                int faded = Mix(color,0xb9a88a,.45f);
                Place(parts.Awning,root,across,down,reach,paint:faded);
                // Sailcloth over the worst of the tears, wherever they came.
                ulong key = Rules.Stream((ulong)(long)Round(root.X*16),(ulong)(long)Round(root.Z*16));
                float luck = Rules.Unit(key,1);
                for (int k = luck < .3f ? 2 : luck < .72f ? 1 : 0; k < 2; k++)
                {
                    ulong id = Rules.Stream(key,(ulong)k+7);
                    float x = .12f+.74f*Rules.Unit(id,1), t = .22f+.56f*Rules.Unit(id,2);
                    float wide = .045f+.040f*Rules.Unit(id,3), tall = .08f+.08f*Rules.Unit(id,4), lean = .5f*(Rules.Unit(id,5)-.5f);
                    int patch = new[] { 0x8d8468,0x6d7672,0x94785a,faded }[(int)(Rules.Unit(id,6)*3.99f)];
                    foreach (int side in Sides)
                    {
                        V At(float a, float b)
                        {
                            V p = Canopy(x+wide*(a+lean*b),t+tall*(b-lean*a));
                            return root+across*p.X+down*(p.Y+side*.006f)+reach*p.Z;
                        }
                        for (int i = -1; i < 1; i++)
                        for (int j = -1; j < 1; j++)
                            Panel(At(i,j),At(i+1,j),At(i+1,j+1),At(i,j+1),Y*side,Tint(patch,j < 0 ? .9f : 1),Cloth,Tint(patch,j < 0 ? 1 : .86f));
                    }
                }
                return;
            }
            V Edge(float x, float t)
            {
                V p = Canopy(x,t);
                return root+u*(p.X*width/2.4f)+Y*p.Y+n*(p.Z*length/1.3f);
            }
            // Dust lies in the belly, rain has run down from the wall and the
            // front hem has soaked it up.
            int Worn(int stripe, float x, float t)
            {
                float run = Rules.Unit((ulong)(long)Round(x*48),0x72756e73);
                float dirt = .07f+.17f*t*t*t+.15f*run*run*(1-t)+.10f*Sin(PI*t)*Sin(PI*x)*Rules.Unit((ulong)(long)Round(x*17+t*5*31),3);
                return Tint(stripe%2 == 0 ? color : 0xb8aa8a,1-dirt);
            }
            for (int i = 0; i < 12; i++)
            {
                int stripe = i;
                Drape((a,t) => Edge((stripe+a)/12,t),2,6,(a,t) => Worn(stripe,(stripe+a)/12,t));
                // The flap has worn uneven, and one length has half torn off.
                float tatter = stripe == 8 ? .45f : .80f+.28f*Rules.Unit((ulong)stripe,0x68656d);
                V Hem(float a, float v)
                {
                    float x = (stripe+a)/12;
                    return Edge(x,1)+n*(.017f*v+.012f*v*Sin(9*x+2))-Y*(v*tatter*(.095f+.055f*Sin(PI*a)));
                }
                Drape(Hem,4,1,(a,v) => Tint(Worn(stripe,(stripe+a)/12,1),.94f-.22f*v));
            }
            foreach (int s in Sides)
            {
                V end = root+u*(s*width*.496f);
                Beam(end,end+n*length-Y*.19f,.069f,Teak);
            }
        }

        void Stall(V p, V n, bool stocked)
        {
            V u = V.Cross(Y,n);
            foreach (int i in Sides)
            foreach (int j in Sides)
            {
                V foot = p+u*(i*1.123f)+n*(j*.863f);
                Beam(foot-Y*.51f,foot+Y*2.45f,.117f,Teak);
                Beam(foot+Y*1.99f,foot+Y*2.44f-u*(i*.437f),.074f,Oak);
            }
            V ridge = p+Y*2.727f;
            Beam(ridge-u*1.44f,ridge+u*1.44f,.131f,Teak);
            foreach (int s in Sides) Awning(ridge,n*s,2.797f,1.279f,Red,p.Y);
            V counter = p+n*.581f;
            Slab(counter+Y*.421f,u*2.312f,Y*.841f,n*.748f,Pine);
            // Narrow reveals and a supporting cleat let the eye follow the
            // counter boards and the crate ends at arm's length.
            Slab(counter+Y*.845f,u*2.455f,Y*.04f,n*.869f,Umber);
            for (int row = -1; row <= 1; ++row)
                Slab(counter+Y*.897f+n*(row*.299f),u*2.488f,Y*.064f,n*.296f,Tint(Oak,1+.077f*row));
            V face = counter+n*.404f;
            for (int i = -6; i <= 6; i++)
                Slab(face+u*(i*.17f)+Y*.438f,u*.163f,Y*.768f,n*.068f,i%3 == 0 ? 0x4a5d52 : Jade);
            foreach (int s in Sides)
            {
                Slab(face+Y*(.418f+s*.331f),u*2.344f,Y*.106f,n*.118f,Teak);
                V upright = p+u*(s*1.123f)+n*.863f;
                Beam(upright+Y*2.446f,upright+Y*2.593f-n*.866f,.124f,Oak);
                V box = counter+u*(s*.773f)+n*.476f;
                Slab(box+Y*.206f,u*.511f,Y*.404f,n*.39f,Umber);
                for (int row = 0; row < 3; row++)
                    Slab(box+Y*(.097f+row*.127f)+n*.208f,u*.537f,Y*.113f,n*.044f,Oak);
                foreach (int r in Sides)
                    Slab(box+u*(r*.247f)+n*.217f+Y*.232f,u*.056f,Y*.446f,n*.071f,Teak);
            }
            if (!stocked) return;
            for (int i = 0; i < 3; i++)
            {
                V bin = counter+u*((i-1)*.744f)+Y*.968f;
                Slab(bin+Y*.016f,u*.699f,Y*.07f,n*.57f,Umber);
                foreach (int s in Sides)
                {
                    Slab(bin+u*(s*.332f)+Y*.065f,u*.036f,Y*.169f,n*.577f,Tint(Teak,1+.06f*s));
                    // Short front lip for picking, full-height back against
                    // the seller. Pins run into the two end boards.
                    float edge = s > 0 ? .088f : .144f;
                    V wall = bin + n*(s*.264f) + Y*(edge*.5f-.002f);
                    Slab(wall,u*.63f,Y*edge,n*.049f,Tint(Oak,.91f+.065f*i));
                    foreach (int end in Sides)
                    {
                        V strap = wall + u*(end*.303f) + n*(s*.027f);
                        Slab(strap,u*.057f,Y*(edge-.007f),n*.009f,0x635344,Metal);
                        foreach (int pin in Sides)
                        {
                            V head = strap + Y*(pin*(edge*.5f-.022f)) + u*(end*.009f);
                            Spar(head, head+n*(s*.009f),.007f,.0055f,Brass,Metal,6);
                        }
                    }
                }
                // The joinery supports a sample of the food on offer. Individual
                // pieces aren't the live shop balance or usable puzzle items.
                if (parts != null) Place(parts.Produce[i], bin + Y*.051f, u, Y, n);
            }
        }

        void Bridge(Block bridge)
        {
            V p = At(bridge.Center,bridge.Top);
            var rails = new BridgeRails(bridge);
            V along = At(rails.Along,0), cross = At(rails.Across,0);
            float span = rails.Span, width = rails.Width;
            int count = (int)Rules.Clamp(Ceiling(2*span/.268f),1,128);
            for (int j = 0; j < count; j++)
                Slab(p+along*(span*((2*j+1f)/count-1))-Y*.078f,along*(2*span/count-.009f),
                     Y*.156f,cross*(width*2),Tint(Oak,.8f+.24f*Rules.Unit(island.Seed,(ulong)j)));
            foreach (int s in Sides)
            {
                V abutment = p+along*((span-.387f)*s);
                float footing = Min(bridge.Top-.831f,island.Sample(new Point(abutment.X,abutment.Z)).Y-.237f);
                float rise = bridge.Top-footing-.169f;
                Slab(abutment-Y*(.162f+.5f*rise),along*.644f,Y*rise,cross*(2*width+.12f),0x77695a,Matte);
                Slab(abutment-Y*.318f,along*.733f,Y*.298f,cross*(2*width+.21f),0xa59177,Matte);
                V edge = At(rails.Edge(s),bridge.Top);
                Beam(edge-along*span-Y*.245f,edge+along*span-Y*.245f,.238f,Umber);
                V rail = edge+Y*BridgeRails.RailLevel;
                Beam(rail-along*span,rail+along*span,BridgeRails.Rail,Teak);
                for (int j = 0; j <= BridgeRails.Bays; j++)
                {
                    Point axis = rails.Axis(s,j);
                    V a = At(axis,bridge.Top);
                    float bottom = rails.Foot(island,axis,j);
                    Beam(At(axis,bottom),a+Y*BridgeRails.Crown,BridgeRails.Post,Pine);
                    if ((j-BridgeRails.Bays/2)%2 == 0)
                    {
                        float brace = Min(.868f,a.Y-bottom-.12f);
                        foreach (int r in Sides)
                            Beam(a-Y*brace,a+along*(r*span*.231f)-Y*.235f,.121f,Teak);
                        Slab(a-Y*.479f,along*.184f,Y*.138f,cross*.187f,Iron,Metal);
                    }
                    Box(a+Y*BridgeRails.CapLevel,BridgeRails.Cap,BridgeRails.CapDepth,BridgeRails.Cap,Brass,Metal);
                    if (j < BridgeRails.Bays)
                        Beam(a+Y*BridgeRails.Low,a+along*(2*span/BridgeRails.Bays)+Y*BridgeRails.High,BridgeRails.Brace,Oak);
                }
            }
        }
    }
}
