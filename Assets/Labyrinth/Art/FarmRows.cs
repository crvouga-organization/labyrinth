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
                // The surveyed drills and their raised margins own both
                // banks. The walking grass pass leaves this ground clear.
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
                if (!GroundFacts.GrainGrowth(island,bed,at,soil,out float strength))
                {
                    planted = false;
                    continue;
                }
                V basePoint = At(at,0);
                float wet = .57f*soil.Moisture+.43f*soil.Flood;
                int earth = Mix(0x75553a,0x412c20,wet+.24f*soil.Fertility);
                float crust = .81f+.19f*Rules.Unit(stem,6);
                float crest = .014f+wet*.021f+.019f*Rules.Unit(stem,3);
                V edge = At(offset,0)*(.104f+.078f*Rules.Unit(stem,4));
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
                // Leave stubble where a shallow, salty or heavily worn
                // section did not carry the rest of the stand.
                float density = .53f+.64f*strength;
                if (Rules.Unit(stem,5) > density) strength *= .11f;
                GrainClump(b-Y*.019f,At(row,0),At(offset,0),strength,wet,stem);
            }
        }

        void GrainClump(V root, V n, V u, float vigour, float moisture, ulong key)
        {
            float scale = .85f+.21f*Rules.Unit(key,10);
            float h = (.095f+.93f*Sqrt(vigour))*scale;
            int first = vertices.Count;
            // Dry roots turn first. Even on the same drill a wet pocket
            // keeps its leaves green after the shoulders have gone gold.
            float ripe = Rules.Ease((.64f-moisture)*1.23f+.52f*(.42f-vigour)+.19f*(Rules.Unit(key,11)-.5f));
            int leaf = Mix(Mix(0x93873a,0x386322,vigour),0xb69a3f,ripe*.84f);
            int grain = Mix(0x94af44,0xe8a939,ripe+.14f*Rules.Unit(key,12));
            V lean = n*((Rules.Unit(key,13)-.5f)*.143f)+u*((Rules.Unit(key,14)-.5f)*.082f);
            float spin = Rules.Unit(key,15)*Tau;
            // Flexible ribbons at the foot, then the last leaf folded
            // over the culm. They sink a little way into the loose earth.
            for (int i = 0; i < 3; i++)
            {
                float a = 2.4f*i+spin;
                V dir = n*Cos(a)+u*Sin(a);
                float t = Rules.Unit(key,(ulong)i+16);
                V foot = root+dir*(.012f*i)-Y*.016f;
                float reach = .132f+.074f*t+.022f*vigour;
                V mid = root+dir*(reach*.44f)+Y*(h*(.42f+.19f*t))+lean*.28f;
                V tip = root+dir*reach+lean*.29f+Y*(h*(.20f+.42f*t));
                V half = V.Cross(dir,Y)*(.018f+.015f*vigour);
                int shade = Tint(leaf,.43f+.069f*i);
                foreach (int side in Sides)
                {
                    if (i < 2)
                    {
                        Panel(foot-half*.57f,foot+half*.57f,mid+half,mid-half,dir*side,shade,Leaf,leaf);
                        Tri(mid-half,mid+half,tip,Y*side,leaf,Leaf,Tint(leaf,1.34f));
                    }
                    else Tri(foot-half,foot+half,tip,dir*side,shade,Leaf,Tint(leaf,1.17f));
                }
            }
            // A fertile stool throws several jointed tillers from one root.
            // Each ear ripens and bends under its own weight. A pair of
            // triangles meets at the full grain, with the awns above.
            int stems = vigour <= .135f ? 0 : Rules.Unit(key,20) < .34f+.50f*vigour ? 6 : 5;
            for (int i = 0; i < stems; i++)
            {
                ulong seed = Rules.Stream(key,(ulong)i+21);
                float angle = spin+i*1.63f+.42f*Rules.Unit(seed,1);
                V dir = n*Cos(angle)+u*Sin(angle);
                float spread = .075f+.068f*Rules.Unit(seed,2);
                float rise = h*(.77f+.28f*Rules.Unit(seed,3));
                V scatter = i < 2 ? V.Zero : n*((i%2 == 0 ? -1 : 1)*(.076f+.076f*Rules.Unit(seed,6)))+
                                                u*(.069f*(Rules.Unit(seed,7)-.5f));
                V foot = i < 2 ? root+dir*.021f-Y*.011f : FarmBed(root+scatter,-.013f);
                V throat = root+scatter+lean+dir*spread+Y*(rise*.81f);
                V tip = throat+dir*(.016f+.044f*ripe)+Y*(.057f+.145f*rise);
                V half = V.Cross(dir,Y)*(.017f+.011f*Rules.Unit(seed,4));
                int husk = Tint(grain,.86f+.20f*Rules.Unit(seed,5));
                int gold = Mix(husk,0xffe495,.48f);
                if (i >= 2)
                {
                    // Neighbouring shoots fill out a small stand along the
                    // drill. Share their shoulder edge between blade and ear.
                    V normal = V.Normalize(V.Cross(throat-foot,half));
                    int blade = Mix(leaf,husk,.58f);
                    foreach (int side in Sides)
                    {
                        V across = half*side;
                        int start = Add(foot,normal*side,Tint(leaf,.48f),Leaf);
                        Add(throat-across,normal*side,blade,Leaf);
                        Add(throat+across,normal*side,husk,Leaf);
                        Add(tip,normal*side,gold,Leaf);
                        Face(start,start+1,start+2);
                        Face(start+1,start+3,start+2);
                    }
                    continue;
                }
                foreach (int side in Sides)
                {
                    Panel(foot-half*.44f,foot+half*.44f,throat+half*.22f,throat-half*.22f,
                          dir*side,Tint(leaf,.54f),Leaf,Tint(husk,.83f));
                    Tri(throat-half,throat+half,throat-(tip-throat)*.26f,dir*side,husk,Leaf,Tint(husk,.65f));
                    Tri(throat-half,throat+half,tip,dir*side,husk,Leaf,gold);
                }
            }
            Bend(first,root,Y,h,.57f);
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
