using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Four narrow drills on each side, then a grassed headland. A
        // person coming from the gate can work right through to the turn.
        void Croft(Farm f, FoldStock stock, FieldMargin bed)
        {
            Point axis = f.Far-f.Near;
            if (axis.Squared < 1) return;
            Point row = axis.Unit;
            ulong seed = Rules.Stream(island.Seed,0x4472696c6cUL);
            foreach (int side in Sides)
            {
                Point outwards = row.Right*side;
                // The renderer grows its own crop and its own grass there.
                if (!Undergrowth) continue;
                for (int rank = 0; rank < 4; rank++)
                {
                    float offset = Farmstead.Lane+.34f+rank*.623f;
                    ulong key = Rules.Stream(seed,(ulong)(rank+(side+1)*3));
                    Drill(f.Near+outwards*offset,row,axis.Length,outwards,key,bed);
                }
                // The margin follows the fall of the land. Competing uses
                // interrupt the bank, including beside the opening.
                Point corner = f.Gate+outwards*3.55f;
                Point far = f.Far+outwards*3.55f;
                Margin(corner,far,stock,bed);
                Margin(f.Gate+outwards*1.46f,corner,stock,bed);
                Margin(f.Far+outwards*1.112f,far,stock,bed);
            }
            FieldGate(f,row,stock,bed);
            if (island is ISettlement town) Pasture(town,stock);
        }

        // Grass at the actual feeding stations. Damp soil carries more
        // blades, with the nearest tips cut short by repeated browsing.
        // Individual bites and the remaining grams stay in the village.
        void Pasture(ISettlement town, FoldStock stock)
        {
            for (int k = 0; k < town.Grazing.Count; k++)
            {
                Point site = town.Grazing[k];
                ulong key = Rules.Stream(stock.Grain,(ulong)k+140);
                float bearing = Rules.Unit(key,0)*Tau;
                for (int j = 0; j < 11; j++)
                {
                    float radius = .11f+.39f*Rules.Unit(key,(ulong)j+1);
                    Point p = site+Point.Forward(bearing+j*2.4f)*radius;
                    Surface s = town.Sample(p);
                    if (s.Depth > 0 || s.Wear > .48f || Farmstead.Cultivated(town.Farm,p,.13f)) continue;
                    float growth = (s.Moisture*.72f+s.Fertility*.28f)*(1-s.Wear);
                    float h = .042f+radius*growth*.36f;
                    int green = Mix(stock.Cut,0x527537,growth);
                    V root = FarmBed(At(p,0),-.012f);
                    int first = vertices.Count;
                    for (int i = -1; i <= 1; ++i)
                    {
                        V d = Rad(i*2.4f+j+bearing), half = V.Cross(d,Y)*.019f;
                        V tip = root+d*.08f+Y*h*(i == 0 ? 1.17f : .86f);
                        foreach (int side in Sides)
                            Tri(root-half,root+half,tip,d*side,Tint(green,.53f),Leaf,Tint(green,1.34f));
                    }
                    Bend(first,root,Y,h,.38f);
                }
            }
        }

        void Drill(Point start, Point row, float length, Point offset, ulong key, FieldMargin bed)
        {
            int segments = (int)Ceiling(length/.463f);
            float first = .27f+.33f*Rules.Unit(key,1);
            float step = (length-first-.32f-.25f*Rules.Unit(key,2))/segments;
            V left = default, top = default, right = default;
            bool planted = false;
            for (int i = 0; i <= segments; ++i)
            {
                ulong stem = Rules.Stream(key,(ulong)i+3);
                float across = .076f*(Rules.Unit(stem,2)-.5f);
                float along = first+i*step+.135f*(Rules.Unit(stem,1)-.5f);
                Point at = start+row*along+offset*across;
                Surface soil = island.Sample(at);
                if (soil.Depth > 0 || soil.Wear > .32f || !bed.Free(at,.266f))
                {
                    planted = false;
                    continue;
                }
                V basePoint = At(at,0);
                float wet = .57f*soil.Moisture+.43f*soil.Flood;
                int earth = Mix(0x99653e,0x563223,wet+.24f*soil.Fertility);
                float crust = .72f+.34f*Rules.Unit(stem,6);
                float crest = .028f+wet*.035f+.043f*Rules.Unit(stem,3);
                V edge = At(offset,0)*(.161f+.096f*Rules.Unit(stem,4));
                V a = FarmBed(basePoint-edge,-.014f);
                V b = FarmBed(basePoint,crest);
                V c = FarmBed(basePoint+edge,-.014f);
                if (planted)
                {
                    Panel(left,a,b,top,Y,Tint(earth,.77f),Matte,Tint(earth,crust));
                    Panel(right,c,b,top,Y,Tint(earth,.60f),Matte,Tint(earth,crust*.75f));
                }
                // A mound under each stool carries the root into the
                // terrain, even where a crossing interrupts both furrows.
                V m = At(row,0)*(.083f+.077f*Rules.Unit(stem,7));
                V back = FarmBed(basePoint-m,-.012f);
                V front = FarmBed(basePoint+m,-.012f);
                V cap = b+Y*.013f;
                Tri(a,back,cap,Y,Tint(earth,.72f),Matte,earth);
                Tri(back,c,cap,Y,Tint(earth,.68f),Matte,Tint(earth,.81f));
                Tri(c,front,cap,Y,Tint(earth,.55f),Matte,earth);
                Tri(front,a,cap,Y,Tint(earth,.83f),Matte,Tint(earth,1.05f));
                left = a; top = b; right = c;
                planted = true;
                float strength = GrainGrowth(at,soil);
                // Leave stubble where a shallow, salty or heavily worn
                // section did not carry the rest of the stand.
                float density = .31f+.78f*strength;
                if (Rules.Unit(stem,5) > density) strength *= .11f;
                GrainClump(b-Y*.019f,At(row,0),At(offset,0),strength,wet,stem);
            }
        }

        void GrainClump(V root, V n, V u, float vigour, float moisture, ulong key)
        {
            float scale = .72f+.28f*Rules.Unit(key,10);
            float h = (.123f+.67f*Sqrt(vigour))*scale;
            int first = vertices.Count;
            float ripe = Rules.Clamp((.64f-moisture)*1.12f+.28f*Rules.Unit(key,11),0,1);
            int leaf = Mix(Mix(0xb7a557,0x518038,vigour),0xc69f4a,ripe);
            int grain = Mix(0xb8bd5c,0xe6ab42,ripe+.24f*Rules.Unit(key,12));
            V lean = n*((Rules.Unit(key,13)-.5f)*.22f)+u*((Rules.Unit(key,14)-.5f)*.125f);
            float spin = Rules.Unit(key,15)*Tau;
            // The lower blades arch over the furrow. A short leaf
            // encloses the foot of a three-sided culm, visible end on too.
            for (int i = 0; i < 4; i++)
            {
                float a = 2.4f*i+spin;
                V dir = n*Cos(a)+u*Sin(a);
                float t = Rules.Unit(key,(ulong)i+16);
                V foot = root+dir*(.011f*i)-Y*.012f;
                float reach = .091f+.089f*t+.031f*vigour;
                V mid = root+dir*(reach*.45f)+Y*(h*(.43f+.22f*t))+lean*.28f;
                V tip = root+dir*reach+lean*.29f+Y*(h*(.22f+.50f*t));
                V half = V.Cross(dir,Y)*(.017f+.018f*vigour);
                int shade = Tint(leaf,.49f+.046f*i);
                foreach (int side in Sides)
                {
                    if (i < 3)
                    {
                        Panel(foot-half*.55f,foot+half*.55f,mid+half,mid-half,dir*side,
                              shade,Leaf,leaf);
                        Tri(mid-half,mid+half,tip,Y*side,leaf,Leaf,Tint(leaf,1.38f));
                    }
                    else Tri(foot-half,foot+half,tip,dir*side,shade,Leaf,Tint(leaf,1.17f));
                }
            }
            if (vigour > .135f)
            {
                V neck = root+lean+Y*(h*.80f);
                V head = root+lean*1.58f+Y*h;
                V swell = V.Lerp(neck,head,.37f);
                V tip = head+(head-neck)*.27f;
                V Edge(int i) => Rad(spin+i*Tau/3);
                for (int i = 0; i < 3; ++i)
                {
                    V a = Edge(i), b = Edge((i+1)%3);
                    // The nodes are shared across stem and ear. Their
                    // positions and wind weights must agree in a gust.
                    V node = neck+a*.012f, next = neck+b*.012f;
                    Panel(root+a*.016f,root+b*.016f,next,node,a+b,Tint(leaf,.54f),Leaf,Tint(grain,.81f));
                    V left = swell+a*.028f, right = swell+b*.028f;
                    Panel(node,next,right,left,a+b,Tint(grain,.81f),Leaf,grain);
                    int bright = Mix(grain,0xffd997,.68f);
                    Tri(left,right,tip,a+b,grain,Leaf,bright);
                    // The small raised husks continue past the upper
                    // spikelets. Keep their roots welded to the ear.
                    V awn = tip+a*.038f+(tip-swell)*(.12f+.21f*Sin(i*2.1f));
                    Tri(left,V.Lerp(left,right,.29f),awn,a+b,grain,Leaf,bright);
                }
            }
            Bend(first,root,Y,h,.55f);
        }

        void Margin(Point from, Point to, FoldStock stock, FieldMargin bed)
        {
            Point line = to-from;
            int count = (int)Ceiling(line.Length/.55f);
            V n = At(line.Unit,0), u = V.Cross(Y,n);
            V left = default, top = default, right = default;
            bool joined = false;
            for (int i = 0; i <= count; i++)
            {
                Point at = from+line*(i/(float)count);
                Surface sample = island.Sample(at);
                if (sample.Depth > 0 || sample.Wear > .26f || !bed.Free(at,.39f))
                {
                    joined = false;
                    continue;
                }
                V p = At(at,0);
                float growth = (.31f+.69f*sample.Fertility)*(.81f+.19f*Cos(i*1.615f));
                V edge = u*(.148f+.089f*growth);
                V a = FarmBed(p-edge,-.026f), c = FarmBed(p+edge,-.026f);
                V b = FarmBed(p+u*(.064f*Sin(2.36f*i)),.014f+growth*.035f);
                int colour = Mix(0x997145,0x547334,growth);
                if (joined)
                {
                    Panel(left,a,b,top,Y,0x594734,Matte,colour);
                    Panel(right,c,b,top,Y,0x665036,Matte,colour);
                }
                left = a; top = b; right = c;
                joined = true;
                int first = vertices.Count;
                for (int k = 0; k < 6; k++)
                {
                    float turn = i*1.52f+k*2.4f;
                    V foot = FarmBed(p+n*(.17f*Sin(turn))+u*(.066f*Cos(turn)),-.012f);
                    V end = foot+Y*(growth*(.36f+.105f*Cos(i+2*k)))+Rad(turn)*.13f;
                    V half = Rad(turn+1.571f)*.034f;
                    Tri(foot-half,foot+half,end,n,Tint(colour,.59f),Leaf,Tint(colour,1.52f));
                    Tri(foot-half,foot+half,end,-n,Tint(colour,.73f),Leaf,Tint(colour,1.38f));
                }
                Bend(first,b,Y,.31f,.44f);
            }
        }
    }
}
