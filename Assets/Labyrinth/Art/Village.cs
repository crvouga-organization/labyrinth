using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static readonly int[] Limewash = { 0xe9c694,0xe6bc81,0xc4d0af,0xefd8ac,0xd6a275,0xe8ca8b };
        static readonly int[] Paint = { 0x337e72,0xaf4b31,0x2c6073,0x38857b,0x6b834c,0x965032 };
        static readonly int[] Tile = { 0x96503a,0xb75b39,0x5f6267,0x5b6960,0x914331,0x975e42 };

        internal void Village(WheelMount mount)
        {
            var port = island.Port;
            for (int i = 0; i < island.Plots.Count; i++) House(island.Plots[i],i);
            Bridge(port.Bridge);
            Bearings(mount);
            V well = Ground(port.Well);
            Turn(well,Matte,14,(-.73f,.895f,Iron),(.14f,.927f,0x817264),(.78f,.842f,0xb19777),
                 (.84f,.944f,0xd2ad82),(.93f,.918f,0xdab687));
            Spar(well+Y*.93f,well+Y*.942f,.67f,.665f,Tar,Matte,14);
            foreach (int s in Sides)
            {
                V a = well+X*(s*.795f);
                Beam(a,a+Y*2.49f,.145f,Teak);
                Slab(well+X*(s*.533f)+Y*2.71f,X*1.079f-Y*(s*.632f),Y*.119f,Z*1.832f,Red);
            }
            Spar(well-X*1.112f+Y*1.789f,well+X*1.112f+Y*1.789f,.109f,.109f,Oak);
            Cord(well+Y*1.72f,well+Y*.936f,0,.016f,Hemp,1);
            Point face = port.Counter-port.Market;
            if (face.Length < .01f) face = port.Landing-port.Market;
            face = face.Length > .01f ? face.Unit : new Point(0,-1);
            Stall(Ground(port.Market),At(face,0),!port.Abandoned);
        }

        void House(Plot plot, int index)
        {
            Residence? home = null;
            if (island is ISettlement settlement)
                foreach (Residence household in settlement.Homes)
                    if (household.Plot == index) { home = household; break; }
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
            if (faded)
            {
                trim = Mix(trim,0x706556,.6f);
                roof = Mix(roof,0x756459,.49f);
                finish = Mix(finish,0xbbb097,.57f);
            }
            var air = island.Climate;
            float wet = Rules.Ease((air.RainMm-36)/182)*air.Humidity;
            roof = Mix(roof,0x55513d,.22f*wet);
            const float halfOpening = .566f;
            Point along = new Point(across.X,across.Z);
            float shift = Rules.Clamp((home?.Door ?? plot.Door).Dot(along)-wall.Center.Dot(along),
                                      -w+halfOpening,w-halfOpening);
            Point at = home?.Door ?? wall.Center+new Point(outwards.X,outwards.Z)*d+along*shift;
            Point jamb = along*.5f;
            float sill = home?.Sill ?? .065f+Max(island.Sample(at).Y,
                Max(island.Sample(at+jamb).Y,island.Sample(at-jamb).Y));
            float floor = home?.Floor ?? sill+.028f;
            V basePoint = At(wall.Center,sill);
            float height = Max(3.05f,wall.Top-sill);
            bool upperFloor = plot.Use == Trade.Inn && height > 4.8f;
            float eave = Rules.Clamp((upperFloor ? .76f : .55f+.17f*Rules.Unit(key,61))*height,2.395f,height-.49f);
            V front = basePoint+outwards*d;
            V door = At(at,sill);
            // The door and room share the resident's clear passage, sill and floor.
            Slab(basePoint-Y*1.548f,across*(2*w),Y*3.096f,outwards*(2*d),0x877665,Matte);
            Floorboards(At(wall.Center,floor)-outwards*.1f,across,outwards,w-.062f,d-.1f,key);
            Limewall(basePoint-outwards*d,-outwards,2*w-.042f,eave,finish,wet);
            Lining(basePoint-outwards*(d-.16f),outwards,w-.159f,eave);
            // A recessed transom over the clear passage separates the two
            // painted bays. It has a timber face on one-storey houses.
            float header = eave-2.18f;
            if (header < 1.8f)
                Slab(door+Y*(2.18f+header*.5f)-outwards*.103f,across*(2*halfOpening),
                     Y*header,outwards*.105f,Tint(trim,.78f),Wood);
            else Limewall(door+Y*2.18f-outwards*.026f,outwards,2*halfOpening,header,finish,wet,false);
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
            if (header > 1.12f)
            {
                float level = 2.345f;
                foreach (int s in Sides)
                {
                    V corner = basePoint+Y*level+(across*w+outwards*d)*s;
                    Beam(corner,corner-across*(2*w*s),.113f,Teak);
                    Beam(corner,corner-outwards*(2*d*s),.113f,Teak);
                }
                if (!upperFloor)
                {
                    foreach (int s in Sides)
                    {
                        V foot = door+across*(s*halfOpening);
                        float brace = Min((eave-level)*.77f,w-halfOpening-s*shift);
                        if (brace > .46f)
                            Beam(foot+Y*level,foot+Y*eave+across*(s*brace),.095f,Teak);
                    }
                }
            }
            Slab(basePoint+Y*eave,across*(2*w),Y*.128f,outwards*(2*d),Umber);
            foreach (int s in Sides)
            {
                V end = basePoint+outwards*(s*d);
                V side = basePoint+across*(s*w);
                V gable = end+Y*eave;
                float bay = w-halfOpening-s*shift;
                Limewall(side,across*s,2*d-.308f,eave,finish,wet);
                Lining(side-across*(s*.16f),-across*s,d-.159f,eave);
                if (bay > .001f)
                {
                    V panel = front+across*(s*(w-bay*.5f));
                    Limewall(panel,outwards,bay,eave,finish,wet);
                    Footing(panel,outwards,bay*.5f,Rules.Stream(key,(ulong)(28+s)),yard.Flood,false);
                    Beam(panel+Y*.244f-across*(bay*.5f),panel+Y*.244f+across*(bay*.5f),.127f,Umber);
                    if (bay > .97f)
                    {
                        V pane = panel+Y*1.412f;
                        // Reserve the door post and the corner timber on this bay.
                        float clear = bay-.30f;
                        Window(pane,outwards,trim,faded,bay < 1.86f,clear);
                        if (!faded && s < 0 && (plot.Use == Trade.Inn || plot.Use == Trade.Market) &&
                            (parts == null || clear >= 1.161f))
                            WindowBox(pane,outwards,key);
                        if (upperFloor) Window(panel+Y*3.12f,outwards,trim,faded,true,clear);
                    }
                }
                if (s < 0)
                {
                    Footing(end,-outwards,w,Rules.Stream(key,20),yard.Flood);
                    Beam(end-across*w+Y*.244f,end+across*w+Y*.244f,.127f,Umber);
                }
                Footing(side,across*s,d,Rules.Stream(key,(ulong)(25+s)),yard.Flood);
                Beam(gable-across*w,gable+across*w,.165f,Umber);
                Beam(side+Y*eave-outwards*d,side+Y*eave+outwards*d,.15f,Teak);
                Beam(side-outwards*d+Y*.244f,side+outwards*d+Y*.244f,.132f,Umber);
                foreach (int r in Sides)
                {
                    V post = end+across*(r*w);
                    Beam(post,post+Y*eave,.142f,Umber);
                    Beam(post+Y*(eave-.673f),post+Y*eave-across*(r*.61f),.104f,Teak);
                }
                int bays = d > 2.5f ? 2 : 1;
                for (int i = 0; i < bays; i++)
                {
                    V casement = side+outwards*(d*((i+.5f)*2/bays-1))+Y*1.448f;
                    Window(casement,across*s,trim,faded,false,2*d/bays-.15f);
                    if (upperFloor) Window(casement+Y*1.67f,across*s,trim,faded,true,2*d/bays-.15f);
                    if (!faded && (plot.Use == Trade.Garden || plot.Use == Trade.Inn && i == 0))
                        WindowBox(casement,across*s,key);
                }
                if (bays > 1)
                    Beam(side+Y*.26f,side+Y*eave,.136f,Umber);
                else
                    foreach (int r in Sides)
                        Beam(side+outwards*(r*d)+Y*(eave-.764f),
                             side+outwards*(r*(d-.683f))+Y*eave,.104f,Teak);
            }
            Roof(basePoint+Y*eave,height-eave,across,outwards,w,d,plot.Use,finish,trim,roof,key);
            V back = basePoint-outwards*d;
            Window(back+Y*1.454f,-outwards,trim,faded,false,2*w-.15f);
            if (plot.Use == Trade.Garden && !faded) WindowBox(back+Y*1.454f,-outwards,key);
            V bed = home.HasValue ? At(home.Value.Bed,floor) :
                At(at,floor)-outwards*Min(2,2*d-.45f);
            Entry(door,across,outwards,bed,d,trim,key);
            if (!faded)
            {
                V hook = door+across*.812f+Y*2.173f;
                Beam(hook,hook+outwards*.389f,.083f,Umber);
                Lantern(hook+outwards*.284f-Y*.448f,.734f);
            }
            if (plot.Use == Trade.Fish || plot.Use == Trade.Market || plot.Use == Trade.Inn)
            {
                if (parts != null) Shopfront(front,across,outwards,w,shift,eave,trim,plot.Use);
                else Awning(front+Y*2.659f,outwards,w*1.892f,.984f,trim);
            }
            if (plot.Use == Trade.Fish)
            {
                V rack = basePoint-across*(w+.238f)+Y*1.932f;
                DryingRack(rack,outwards,d*.74f,-across,!faded);
                if (w-shift > 1.74f) FishBoard(front+across*((w+shift+halfOpening)*.5f),outwards,!faded);
            }
            else if (parts == null && (plot.Use == Trade.Inn || plot.Use == Trade.Market))
            {
                Sign(front+across*(w-.274f)+Y*2.675f,outwards,plot.Use == Trade.Inn);
            }
        }

        static V RoofEdge(V ridge, V heel)
        {
            V edge = ridge+(heel-ridge)*1.153f+Y*.089f;
            edge.Y = Max(edge.Y,heel.Y-.097f);
            return edge;
        }

        void RoofSide(V ridge, V heel, V run, float halfDepth, float length, int tile, ulong key)
        {
            V edge = heel-ridge;
            V end = RoofEdge(ridge,heel);
            int rows = (int)Rules.Clamp(Ceiling((end-ridge).Length()/.386f),5,14);
            int cols = (int)Rules.Clamp(Ceiling((halfDepth*2+.7f)/.665f),6,15);
            V Corner(float t,float u) => V.Lerp(ridge,end,t)+run*((u*2-1)*(length+(halfDepth+.376f-length)*t))+
                Y*(.066f*Pow(2*u-1,4)*t);
            V sink = Y*.083f;
            Panel(Corner(0,0)-sink,Corner(0,1)-sink,Corner(1,1)-sink,Corner(1,0)-sink,-Y,Umber,Wood);
            for (int i = 0; i < rows; i++)
            {
                float a = (float)i/rows, b = (i+1f)/rows;
                for (int j = 0; j < cols; j++)
                {
                    float l = j/(float)cols, r = (j+1f)/cols;
                    float firing = Rules.Unit(key,(ulong)(i*32+j));
                    int c = Tint(tile,.841f+.239f*firing);
                    V left = Corner(a,l), right = Corner(a,r);
                    V near = Corner(b,l), far = Corner(b,r);
                    // Two pans to each cut. Only the projecting eaves need
                    // the full rolled silhouette. Further up, the same
                    // shoulder is shaded on the uninterrupted overlap.
                    if (i+1 < rows)
                    {
                        V lip = Y*.042f;
                        Panel(left,right,far+lip,near+lip,Y,Tint(c,.81f),Matte,c);
                        Panel(near,far,far+lip,near+lip,edge,Tint(c,.61f),Matte);
                        continue;
                    }
                    V roll = Y*.032f;
                    V drop = Y*(.038f+.007f*firing);
                    V crown = V.Lerp(left,right,.191f)+roll, rim = V.Lerp(near,far,.191f)+roll;
                    Panel(left,crown,rim+drop,near+drop,Y,Tint(c,.78f),Matte,Tint(c,1.04f));
                    Panel(crown,right,far+drop,rim+drop,Y,Tint(c,.83f),Matte,c);
                    Panel(near,rim,rim+drop,near+drop,edge,Tint(c,.55f),Matte);
                    Panel(rim,far,far+drop,rim+drop,edge,Tint(c,.58f),Matte);
                }
            }
            foreach (int s in Sides)
                Beam(ridge+run*(s*length),end+run*(s*(halfDepth+.376f))+Y*.081f,.154f,Teak);
            Beam(end-run*(halfDepth+.4f),end+run*(halfDepth+.4f),.158f,Umber);
            for (int i = 0; i < 5; i++)
            {
                V at = run*((i-2)*halfDepth*.444f)-Y*.117f;
                Beam(heel+at,end+at,.103f,Teak);
            }
        }

        void Window(V p, V n, int trim, bool closed, bool narrow = false, float clear = float.PositiveInfinity)
        {
            V u = V.Cross(Y,n);
            if (parts != null)
            {
                var frame = closed ? parts.Shutter : narrow ? parts.Loft : parts.Casement;
                if (narrow) clear = Min(clear,parts.Loft.Max.X-parts.Loft.Min.X);
                if (clear > 0)
                    Place(frame,p,u*Min(1,clear/(frame.Max.X-frame.Min.X)),Y,n,paint:trim);
                return;
            }
            float w = narrow ? .589f : .844f;
            Slab(p,u*(w+.139f),Y*1.181f,n*.098f,Umber);
            V pane = p+n*.079f;
            Panel(pane-u*(w*.5f)-Y*.499f,pane+u*(w*.5f)-Y*.499f,
                  pane+u*(w*.5f)+Y*.499f,pane-u*(w*.5f)+Y*.499f,n,
                  closed ? trim : 0x21353c,Matte,closed ? Tint(trim,.83f) : 0x729899);
            Slab(p-Y*.579f+n*.057f,u*(w+.31f),Y*.117f,n*.339f,Teak);
            Slab(p-Y*.627f+n*.177f,u*(w+.336f),Y*.031f,n*.104f,Oak);
            if (!closed)
            {
                Slab(p+n*.109f,u*.048f,Y*1.03f,n*.046f,Oak);
                foreach (int s in Sides)
                    Slab(p+n*.109f+Y*(s*.167f),u*w,Y*.043f,n*.046f,Oak);
                if (narrow) return;
            }
            foreach (int s in Sides)
            {
                float span = closed ? w*.5f-.008f : .347f;
                V q = p+u*(s*(closed ? w*.25f : w*.5f+.248f))+n*(closed ? .122f : .057f);
                Slab(q,u*span,Y*1.134f,n*.083f,trim);
                // Recessed joints run the full height of the three boards.
                V front = q+n*.043f;
                foreach (int r in Sides)
                {
                    V joint = front+u*(span*r/6);
                    Panel(joint-u*.004f-Y*.566f,joint+u*.004f-Y*.566f,
                          joint+u*.004f+Y*.566f,joint-u*.004f+Y*.566f,n,Umber,Wood);
                }
                Beam(front-u*(s*.13f)+Y*.35f,front+u*(s*.13f)-Y*.35f,.052f,Tint(trim,.78f));
                foreach (int r in Sides)
                {
                    V rail = front+n*.022f+Y*(r*.319f);
                    Slab(rail,u*(span+.008f),Y*.071f,n*.047f,Tint(trim,.697f));
                    V hinge = rail+u*(s*(closed ? 1 : -1)*(span*.5f-.047f))+n*.026f;
                    V pin = u*.059f;
                    Panel(hinge-pin-Y*.023f,hinge+pin-Y*.023f,hinge+pin+Y*.023f,hinge-pin+Y*.023f,n,Iron,Metal);
                    hinge += n*.003f;
                    pin = u*.016f;
                    Panel(hinge-pin-Y*.042f,hinge+pin-Y*.042f,hinge+pin+Y*.042f,hinge-pin+Y*.042f,n,Brass,Metal);
                }
            }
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
                if (fall > .2f)
                    Place(parts.Awning,root,u*(width/2.4f),Y*fall,n*(length/1.3f),paint:color);
                return;
            }
            // The boltrope holds the back tight. Each unsupported width
            // develops a shallow pocket between its sewn edges.
            V Edge(float x, float t) => root+u*((x-.5f)*width)+n*(length*t)-
                Y*(.184f*t+.096f*Sin(PI*t)+.117f*t*Sin(PI*x)+.017f*t*Abs(Sin(12*PI*x)));
            V Hem(float x) => Edge(x,1)+n*.017f-Y*(.101f+.06f*Abs(Sin(12*PI*x)));
            V Front(int k) => k%2 == 0 ? Edge(k/48f,1) : (Edge((k-1)/48f,1)+Edge((k+1)/48f,1))*.5f;
            for (int i = 0; i < 12; i++)
            {
                int c = i%2 == 0 ? color : 0xf4d9a7;
                foreach (int s in Sides)
                {
                    for (int k = 0; k < 2; ++k)
                    for (int j = 0; j < 3; j++)
                    {
                        float a = (2*i+k)/24f, b = (2*i+k+1)/24f;
                        float v = j/3f, w = (j+1)/3f;
                        Panel(Edge(a,v),Edge(b,v),Edge(b,w),Edge(a,w),Y*s,c,Cloth,Tint(c,.86f));
                    }
                    for (int k = 0; k < 4; ++k)
                    {
                        float a = (4*i+k)/48f, b = (4*i+k+1)/48f;
                        Panel(Front(4*i+k),Front(4*i+k+1),Hem(b),Hem(a),n*s,Tint(c,.86f),Cloth,c);
                    }
                }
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
                Slab(face+u*(i*.17f)+Y*.438f,u*.163f,Y*.768f,n*.068f,i%3 == 0 ? 0x256a63 : Jade);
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
            bool east = bridge.Half.X > bridge.Half.Z;
            V along = east ? X : Z, cross = east ? Z : X;
            float span = Max(bridge.Half.X,bridge.Half.Z), width = Min(bridge.Half.X,bridge.Half.Z);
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
                V edge = p+cross*((width-.084f)*s);
                Beam(edge-along*span-Y*.245f,edge+along*span-Y*.245f,.238f,Umber);
                Beam(edge-along*span+Y*.986f,edge+along*span+Y*.986f,.13f,Teak);
                for (int j = -3; j <= 3; j++)
                {
                    V a = edge+along*(span*j/3);
                    float bottom = j%2 == 0 ? Min(a.Y-.521f,island.Sample(new Point(a.X,a.Z)).Y-.236f) : a.Y-.32f;
                    Beam(new V(a.X,bottom,a.Z),a+Y*1.088f,.155f,Pine);
                    if (j%2 == 0)
                    {
                        float brace = Min(.868f,a.Y-bottom-.12f);
                        foreach (int r in Sides)
                            Beam(a-Y*brace,a+along*(r*span*.231f)-Y*.235f,.121f,Teak);
                        Slab(a-Y*.479f,along*.184f,Y*.138f,cross*.187f,Iron,Metal);
                    }
                    Box(a+Y*1.1f,.184f,.08f,.184f,Brass,Metal);
                    if (j < 3) Beam(a+Y*.182f,a+along*(span/3)+Y*.861f,.081f,Oak);
                }
            }
        }
    }
}
