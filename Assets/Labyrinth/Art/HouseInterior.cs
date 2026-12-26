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
                float station = s*d*(bays == 1 ? .58f : .214f);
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
                    Beam(heel-Y*(eave-.20f),heel,.111f,Mix(Teak,frame,.33f));
                    Beam(heel-Y*.54f,heel-u*(r*.60f),.103f,Umber);
                }
            }
            Pegs(h,room,role,dye,wear);
            Bedding(h,room,dye,wear);
            Cupboard(h,room,role,frame,dye,wear);
            Workbench(h,room,role,dye,wear);
            if (room.Counter.Length > 0) PublicHall(room,role,eave,dye,wear);
            else if (room.Service.Fitted) SideCounter(room.Service,dye,frame,wear);
        }

        // Scuff what gets used. Carry the two turns of the walk and the
        // standing place at each bench across the joints in short boards.
        void TreadBoards(Residence home, Interior room, float wear)
        {
            Point n = home.Outward, u = n.Right;
            Point a = home.Door, b = room.Turn, c = home.Bed;
            Point desk = room.Bench.Center + room.Bench.Face * .57f;
            Point shelf = room.Cupboard.Center + room.Cupboard.Face * .54f;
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
                float use = Min(gait,Min(p.Distance(desk),p.Distance(shelf)));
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
                if (shop.Fitted)
                {
                    use = Min(use,Min(p.Distance(shop.Host),Min(Gap(p,b,shop.Aisle),Gap(p,shop.Aisle,shop.Caller))));
                    shade = Min(shade,Edge(p,shop.Counter.On(room.Floor)));
                    if (shop.Forge.Length > 0) shade = Min(shade,Edge(p,shop.Forge.On(room.Floor)));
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
            Batten(foot+Y*.846f+n*.021f,end*2,Y*.083f,n*.062f,Umber);
            Batten(foot+Y*.890f+n*.021f,end*2,Y*.016f,n*.079f,Mix(Oak,0x836141,age));
            Batten(head-Y*.155f+n*.025f,end*2,Y*.176f,n*.059f,Umber);
        }

        // The inside and outside share the axis, sill height and bay count.
        // The coloured pane approximates transmitted sky behind closed glass.
        void Reveal(V pane, V n, int frame, float scale)
        {
            V u = V.Cross(Y,n);
            Point face = new Point(-n.X,-n.Z);
            float sun = .5f-.42f*Sin(island.Climate.Latitude)*face.Dot(island.Frame.North);
            int low = Mix(0x597187,0x819baf,sun), sky = Mix(0xb2ebfd,0xdcf4ff,sun);
            V c = pane+n*.183f;
            V edge = u*(.449f*scale), rise = Y*.499f, reveal = n*.057f;
            // The two lights tilt back slightly in opposing directions.
            // Keep a continuous reflection behind the glazing bars.
            foreach (int s in Sides)
            {
                V a = c+edge*s;
                V lean = n*(s*.006f);
                Panel(c-rise,a-rise,a+rise+lean,c+rise+lean,n,Tint(low,1+.045f*s),Matte,sky);
                Panel(a-rise,a+rise,a+rise+reveal,a-rise+reveal,-u*s,Pitch,Wood,Umber);
                a = c+reveal+u*(s*(.449f*scale+.041f));
                Batten(a,u*.085f,Y*1.12f,n*.045f,frame);
                V rail = c+Y*(s*.53f)+reveal;
                Batten(rail,edge*2+u*.207f,Y*.092f,n*(s < 0 ? .149f : .072f),s < 0 ? Oak : Umber);
                V bar = c+Y*(s*.154f)+n*.04f;
                Panel(bar-edge,bar+edge,bar+edge+Y*.028f,bar-edge+Y*.028f,n,Umber,Wood,Oak);
            }
            Batten(c+n*.041f,u*.047f,Y*.995f,n*.036f,Teak);
        }
    }
}
