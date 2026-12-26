using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Mounted once in the address's street batch. The same fittings
        // that stop a shoulder determine the length of every piece of work.
        internal void Furnish(Residence h, Interior room, MarketRole role, float eave, int finish, int trim)
        {
            V n = At(room.Outward,0), u = V.Cross(Y,n);
            V door = At(h.Door,h.Sill);
            var shaft = HouseDrive(h.Work);
            V drive = At(-shaft.Axis,0);
            float w = room.HalfWidth, d = room.Depth*.5f;
            float age = Rules.Ease((8-h.Founded)/7f);
            float traffic = Traffic(h,island.Sample(h.Approach));
            float wear = Rules.Clamp(.33f*age+.56f*traffic+.11f*h.Shortfall/h.Residents,0,1);
            int wash = Mix(finish,0xffefcd,.43f);
            int frame = Mix(trim,0xab7855,Scouring(h,false)+.04f);
            int dye = Homespun(role,h,trim);

            if (room.Counter.Length > 0)
            {
                wash = Mix(wash,room.Hearth.Length > 0 ? 0xe29452 : 0x6da495,.25f);
                frame = Mix(frame,dye,.51f);
            }
            if (room.Service.Fitted)
            {
                if (h.Work == Trade.Mill) wash = Mix(wash,0xab6c47,.65f);
                if (h.Work == Trade.Garden) wash = Mix(wash,0x8aa678,.46f);
            }
            TreadBoards(h,room,wear);
            V back = door-n*room.Depth;
            if (drive != -n) Laths(back,n,w-.16f,eave,wash,frame,age,room);
            if (drive != -n && !WorkBay(room,back))
            {
                Reveal(back+Y*1.454f,n,frame,1);
                BedScreen(back+Y*1.454f,n,room,dye);
            }
            int bays = d > 2.5f ? 2 : 1;
            float half = (w-Interior.HalfOpening)*.5f;
            foreach (int s in Sides)
            {
                V side = door-n*d+u*(s*w);
                V front = door+u*(s*(w-half));
                if (drive != u*s) Laths(side,-u*s,d-.16f,eave,wash,frame,age,room);
                if (drive != n) Laths(front,-n,half-.087f,eave,wash,frame,age,room);
                if (drive != n) Reveal(front+Y*1.412f,-n,frame,Min(1,(2*half-.30f)/1.14f));
                for (int i = 0; i < bays; i++)
                {
                    V casement = side+n*(d*((i+.5f)*2/bays-1))+Y*1.448f;
                    if (drive == u*s || WorkBay(room,casement)) continue;
                    Reveal(casement,-u*s,frame,1);
                    BedScreen(casement,-u*s,room,dye);
                }
                // Land the knee braces on the piers between the lights.
                float station = s*room.TieOffset;
                if (shaft.Bearing)
                {
                    float journal = V.Dot(At(shaft.Wall,0)-side,n);
                    if (Abs(journal-station) < MillShaft.HalfWidth+.09f)
                        station = journal+s*(MillShaft.HalfWidth+.09f);
                }
                V tie = side-u*(s*w)+n*station+Y*(eave-.16f);
                Slab(tie,u*(2*w-.32f),Y*.193f,n*.148f,Pitch);
                foreach (int r in Sides)
                {
                    V heel = tie+u*(r*(w-.208f));
                    Housed(heel-Y*(eave-.17f),heel,.111f,Mix(Teak,frame,.33f));
                    Housed(heel-Y*.54f,heel-u*(r*.60f),.103f,Umber);
                }
            }
            Pegs(h,room,role,dye,wear);
            Bedding(h,room,dye,wear);
            Cupboard(h,room,role,frame,dye,wear);
            if (room.RangeSide != 0) Cookstove(room,eave,dye,wear);
            Workbench(h,room,role,dye,wear);
            if (room.Service.Grindstone.Length > 0) SharpeningBench(room);
            if (room.Counter.Length > 0) PublicHall(room,role,eave,dye,wear);
            else if (room.Service.Fitted) SideCounter(room.Service,dye,frame,wear,room.Sill+eave);
            if (room.Service.Fitted && room.Service.Work != Trade.Inn) Stores(room,frame,dye);
        }

        // Both ends finish in mortises. Leave out just the hidden end
        // grain, retaining all four faces of each square post and brace.
        void Housed(V a, V b, float width, int colour)
        {
            V d = V.Normalize(b-a);
            V u = Across(d)*(width*.5f), v = V.Cross(d,u);
            foreach (int s in Sides)
            {
                V front = v*s, side = u*s;
                Panel(a-u+front,a+u+front,b+u+front,b-u+front,front,Tint(colour,.83f),Wood,colour);
                Panel(a-v+side,a+v+side,b+v+side,b-v+side,side,Tint(colour,.83f),Wood,colour);
            }
        }

        // An upright fitted between two bearing faces has no exposed
        // ends. Keep all four sides, including the view from behind.
        void Between(V p, V run, V height, V depth, int wood, int material = Wood)
        {
            V u = run*.5f, h = height*.5f, n = depth*.5f;
            int low = Tint(wood,.87f);
            foreach (int s in Sides)
            {
                V a = p+u*s, b = p+n*s;
                Panel(a-n-h,a+n-h,a+n+h,a-n+h,u*s,low,material,wood);
                Panel(b-u-h,b+u-h,b+u+h,b-u+h,n*s,low,material,wood);
            }
        }

        // Scuff what gets used. Carry the two turns of the walk and the
        // standing place at each bench across the joints in short boards.
        void TreadBoards(Residence home, Interior room, float wear)
        {
            Point n = home.Outward, u = n.Right;
            Point a = home.Door, b = room.Turn, c = home.Bed;
            Point desk = room.Bench.Center + room.Bench.Face * .57f;
            Point stand = room.Cupboard.Face * .54f;
            Point shelf = room.Dresser.Center + stand, cook = room.RangeCenter + stand;
            float width = room.HalfWidth-.16f, length = room.Depth-.36f;
            // Local woodsmen can quarter broad boards. Otherwise reuse
            // narrower cargo planks, retaining the grey of salt on the cut.
            bool timber = Market.For(island).LocalShafts;
            int count = (int)Ceiling(length/(timber ? .279f : .231f));
            int dark = timber ? 0x784531 : 0x83604f;
            int pale = timber ? 0xca8248 : 0xb5936d;
            bool publicRoom = room.Counter.Length > 0;
            Block bar = publicRoom ? room.Counter.On(home.Floor) : default;
            Block counter = publicRoom ? room.Table.On(home.Floor) : default;
            Block mat = room.Bedding, table = room.Bench.On(home.Floor);
            Block seat = room.Seat.On(home.Floor), cupboard = room.Cupboard.On(home.Floor);
            static float Edge(Point p, Block block)
            {
                Point d = p-block.Center;
                return Max(0,Max(Abs(d.X)-block.Half.X,Abs(d.Z)-block.Half.Z));
            }
            static float Gap(Point p, Point from, Point to)
            {
                Point run = to-from;
                return p.Distance(from+run*Rules.Clamp((p-from).Dot(run)/run.Squared,0,1));
            }

            int Polish(int wood, Point p)
            {
                float gait = Min(Gap(p,a,b),Gap(p,b,c));
                float prep = room.RangeSide == 0 ? p.Distance(shelf) : Gap(p,shelf,cook);
                float use = Min(gait,Min(p.Distance(desk),prep));
                // Dirt survives sweeping beneath the furniture. Let the
                // dark footprint turn with each piece and spare the aisle.
                float shade = Min(Edge(p,mat),Min(Edge(p,table),Min(Edge(p,cupboard),Edge(p,seat)+.09f)));
                if (publicRoom)
                {
                    float caller = Gap(p,b,room.Caller);
                    float staff = Min(Gap(p,b,room.ServiceTurn),Gap(p,room.ServiceTurn,room.Host));
                    use = Min(use,Min(caller,staff));
                    shade = Min(shade,Min(Edge(p,bar),Edge(p,counter)));
                }
                var shop = room.Service;
                if (shop.Grindstone.Length > 0)
                    shade = Min(shade,Edge(p,shop.Grindstone.On(room.Floor)));
                if (shop.Fitted)
                {
                    use = Min(use,Min(p.Distance(shop.Host),Min(Gap(p,b,shop.Aisle),Gap(p,shop.Aisle,shop.Caller))));
                    shade = Min(shade,Edge(p,shop.Counter.On(room.Floor)));
                    if (shop.Forge.Length > 0)
                        shade = Min(shade,Min(Edge(p,shop.Forge.On(room.Floor)),Edge(p,shop.Screen.On(room.Floor))));
                }
                float outside = Min(width-Abs((p-a).Dot(u)),room.Depth-.16f+(p-a).Dot(n));
                int light = Mix(wood,0xeab375,Rules.Ease(1-use/.76f)*(.19f+.56f*wear));
                float dirt = .59f*Rules.Ease(1-shade/.40f)+.38f*Rules.Ease(1-outside/.64f);
                return Mix(light,0x271b15,dirt);
            }

            V basePoint = At(room.Boards.Center,room.Floor-.006f);
            V span = At(u,0)*width, run = At(n,0)*(length*.5f);
            Panel(basePoint-span-run,basePoint+span-run,basePoint+span+run,basePoint-span+run,Y,0x392819,Wood);
            for (int i = 0; i < count; ++i)
            {
                // Reuse the cut end of one course to stagger the next seam.
                float seam = width*((i*3)%7-3)*.127f;
                float z = .20f+length*(i+.5f)/count;
                V along = At(n,0)*(length/count*.5f-.0025f);
                foreach (int s in Sides)
                {
                    float from = seam+.003f*s;
                    // The joints are real cuts. Between them the only
                    // variation is vertex tint. Bound its samples on long
                    // planks so a broad room does not pay per square metre.
                    int boards = (int)Min(publicRoom ? 2 : 4,Ceiling(Abs(width*s-from)/.53f));
                    int wood = Mix(dark,pale,.28f+.078f*((i*5+s+9)%7));
                    int previous = 0;
                    for (int j = 0; j <= boards; j++)
                    {
                        Point p = a-n*z+u*(from+(width*s-from)*j/boards);
                        V v = At(p,room.Floor);
                        int color = Polish(wood,p);
                        int k = Add(v-along,Y,color,Wood);
                        Add(v+along,Y,color,Wood);
                        if (j > 0)
                        {
                            int start = s > 0 ? previous : k, end = s > 0 ? k : previous;
                            Face(start,start+1,end);
                            Face(end,start+1,end+1);
                        }
                        previous = k;
                    }
                }
            }
        }

        // The dark lower boards take splashes and kicks. The fresh
        // limewash above them catches sky light between the heavy ties.
        void Laths(V p, V n, float half, float height, int lime, int paint, float age, Interior room)
        {
            Point at = new Point(p.X,p.Z);
            var soil = island.Sample(at);
            float wet = Rules.Ease(soil.Flood+.52f*soil.Moisture);
            V u = V.Cross(Y,n);
            V basePoint = p+n*.162f+Y*.028f;
            V end = u*half;
            V foot = basePoint+n*.014f, head = basePoint+Y*(height-.028f);
            int low = Mix(0x977652,0x615842,wet);
            if (!room.Bench.Face.Equals(new Point(n.X,n.Z)))
                Panel(foot-end,foot+end,head+end,head-end,n,low,Matte,lime);
            else
            {
                V mid = At(room.Window,room.Sill)-p;
                V left = mid-u*(Interior.WindowWidth*.5f), right = mid+u*(Interior.WindowWidth*.5f);
                Panel(foot-end,foot+left,head+left,head-end,n,low,Matte,lime);
                Panel(foot+right,foot+end,head+end,head+right,n,low,Matte,lime);
                V sill = At(room.Window,room.WindowFoot)+n*.176f;
                V lintel = At(room.Window,room.WindowHead)+n*.176f;
                V edge = u*(Interior.WindowWidth*.5f);
                Panel(foot+left,foot+right,sill+edge,sill-edge,n,low,Matte,lime);
                // A short timber infill bears on the lintel. The broad
                // lime panels retain their shallow inward slope.
                Panel(lintel-edge,lintel+edge,head+right,head+left,n,Mix(Teak,paint,.58f),Wood,Umber);
            }
            // Quarter wide boards for a public hall. Set the narrow
            // strips aside for the private bays with shorter returns.
            int count = (int)Ceiling(2*half/(room.Counter.Length > 0 ? .51f : .405f));
            V first = foot-end+n*.003f;
            V pitch = end*(2f/count);
            int slat = Mix(0x925c3c,paint,.31f);
            for (int i = 0; i < count; ++i)
            {
                V a = first+pitch*i, b = a+pitch-u*.006f;
                int dye = Tint(slat,.89f+.045f*((i*3)%5));
                Panel(a,b,b+Y*.839f,a+Y*.839f,n,Mix(0x442621,0x443d30,wet),Wood,dye);
            }
            // Mitre the two shoulders of the dado cap into the wall.
            V rail = foot+Y*.807f+n*.052f, lip = rail+Y*.074f;
            Panel(rail-end,rail+end,lip+end,lip-end,n,Umber,Wood,Teak);
            V crown = lip+Y*.017f+n*.009f;
            Panel(lip-end,lip+end,crown+end,crown-end,n,Teak,Wood,Mix(Oak,0x836141,age));
            Panel(crown-end,crown+end,crown+end-n*.085f,crown-end-n*.085f,Y,Oak,Wood,Teak);
            Batten(head-Y*.155f+n*.025f,end*2,Y*.176f,n*.059f,Umber);
        }

        // The inside and outside share the axis, sill height and bay count.
        // The coloured pane approximates transmitted sky behind closed glass.
        void Reveal(V pane, V n, int frame, float scale, bool upper = false)
        {
            V u = V.Cross(Y,n);
            Point face = new Point(-n.X,-n.Z);
            float sun = .5f-.42f*Sin(island.Climate.Latitude)*face.Dot(island.Frame.North);
            int low = Mix(0x557389,0x7596a5,sun), sky = Mix(0xb2ebfd,0xe5f6ff,sun);
            V c = pane+n*.183f;
            V edge = u*((upper ? .397f : .449f)*scale), rise = Y*(upper ? .4925f : .499f);
            V inset = n*.094f, spread = u*.038f;
            V opening = edge+spread, end = opening+u*.068f;
            // Splay the sides onto the plaster and project the sill past
            // them. The light-facing cheek is paler on the sunny elevation.
            foreach (int s in Sides)
            {
                V a = c+edge*s;
                V lean = n*(s*.006f);
                Panel(c-rise,a-rise,a+rise+lean,c+rise+lean,n,Tint(low,1+.045f*s),Matte,sky);
                V lip = c+opening*s+inset;
                int jamb = Mix(frame,0xdca867,.16f+.28f*sun);
                if (upper)
                {
                    // High lights are fixed in a splayed liner. The lower
                    // casements need a projecting sill and shutter stops.
                    V outerEdge = c+end*s+n*.024f;
                    V cap = c+rise*s+n*.024f, band = Y*(s*.078f);
                    Panel(a-rise,a+rise,outerEdge+rise,outerEdge-rise,n,Pitch,Wood,jamb);
                    Panel(cap-end,cap+end,cap+end+band,cap-end+band,n,frame,Wood,Teak);
                    continue;
                }
                Panel(a-rise,a+rise,lip+rise,lip-rise,-u*s,Pitch,Wood,jamb);
                V outer = c+end*s+inset;
                Panel(lip-rise,outer-rise,outer+rise,lip+rise,n,Umber,Wood,frame);
                Panel(outer-rise,outer+rise,outer+rise-inset,outer-rise-inset,u*s,Umber,Wood,frame);

                V rail = c+rise*s, front = rail+inset*(s < 0 ? 1.45f : 1);
                V overhang = end+u*(s < 0 ? .042f : 0);
                V step = Y*(s*.078f);
                int light = s > 0 ? Teak : Mix(0xc89456,0xffefbf,.28f+.44f*sun);
                Panel(rail-overhang,rail+overhang,front+overhang,front-overhang,-Y*s,frame,Wood,light);
                Panel(front-overhang,front+overhang,front+overhang+step,front-overhang+step,
                      n,light,Wood,frame);
                V bar = c+Y*(s*.151f)+n*.033f;
                Panel(bar-edge,bar+edge,bar+edge+Y*.032f,bar-edge+Y*.032f,n,Umber,Wood,Oak);
            }
            V mullion = c+n*.041f, fillet = u*.027f;
            Panel(mullion-fillet-rise,mullion+fillet-rise,mullion+fillet+rise,mullion-fillet+rise,n,Teak,Wood,Oak);
        }
    }
}
