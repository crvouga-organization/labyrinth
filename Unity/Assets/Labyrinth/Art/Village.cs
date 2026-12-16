using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static readonly int[] Limewash = { 0xe9c694,0xe6bc81,0xc4d0af,0xefd8ac,0xd6a275,0xe8ca8b };
        static readonly int[] Paint = { 0x337e72,0xaf4b31,0x2c6073,0x38857b,0x6b834c,0x965032 };
        static readonly int[] Tile = { 0x96503a,0xb75b39,0x586877,0x40736e,0x914331,0x975e42 };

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
            Block wall = plot.Walls;
            Point offset = plot.Door-wall.Center;
            bool sideDoor = Abs(offset.X)-wall.Half.X > Abs(offset.Z)-wall.Half.Z;
            float w = sideDoor ? wall.Half.Z : wall.Half.X;
            float d = sideDoor ? wall.Half.X : wall.Half.Z;
            V outwards = sideDoor ? (offset.X > 0 ? X : -X) : (offset.Z > 0 ? Z : -Z);
            V across = V.Cross(Y,outwards);
            int use = (int)plot.Use;
            ulong key = Rules.Stream(island.Seed^0x486f757365UL,(ulong)index);
            int finish = Tint(Limewash[(use+index)%6],.945f+.082f*Rules.Unit(key,2));
            int trim = Paint[use], roof = Tile[(int)(Rules.Stream(key,4)%6)];
            bool faded = island.Port.Abandoned;
            if (faded) { trim = Mix(trim,0x706556,.6f); roof = Mix(roof,0x756459,.49f); }
            float sill = island.Sample(plot.Door).Y+.059f;
            V basePoint = At(wall.Center,sill);
            float height = Max(3.05f,wall.Top-sill);
            float eave = Rules.Clamp(.66f*height,2.395f,height-.49f);
            V front = basePoint+outwards*d;
            V summit = basePoint+Y*height+across*(w*(Rules.Unit(key,8)-.5f)*.31f);
            // The foundation extends into the slope. Dry upper plaster sits behind
            // the sill plate, with darker splash colour on the exposed downhill side.
            Slab(basePoint-Y*1.421f,across*(2*w),Y*3.324f,outwards*(2*d),0x877665,Matte);
            Slab(basePoint+Y*((eave+.214f)*.5f),across*(2*w-.042f),Y*(eave-.214f),
                 outwards*(2*d-.042f),finish,Matte);
            foreach (int s in Sides)
            {
                V end = basePoint+outwards*(s*d);
                V side = basePoint+across*(s*w);
                V gable = end+Y*eave;
                Tri(gable-across*w,gable+across*w,summit+outwards*(s*d),outwards*s,finish,Matte,Tint(finish,.72f));
                Beam(gable-across*w,gable+across*w,.165f,Umber);
                Beam(side+Y*eave-outwards*d,side+Y*eave+outwards*d,.15f,Teak);
                Beam(end-across*w+Y*.244f,end+across*w+Y*.244f,.127f,Umber);
                Beam(side-outwards*d+Y*.244f,side+outwards*d+Y*.244f,.132f,Umber);
                foreach (int r in Sides)
                {
                    V post = end+across*(r*w);
                    Beam(post,post+Y*eave,.142f,Umber);
                    Beam(post+Y*(eave-.673f),post+Y*eave-across*(r*.61f),.104f,Teak);
                }
                V ridge = summit+outwards*(s*d);
                Beam(ridge,gable,.107f,Umber);
                for (int i = 0; i < 3; i++)
                    Slab(gable+Y*(.245f+.115f*i)+outwards*(s*.061f),across*(.562f-i*.083f),
                         Y*.076f,outwards*.047f,Iron);
                int bays = d > 2.5f ? 2 : 1;
                for (int i = 0; i < bays; i++)
                    Window(side+outwards*(d*((i+.5f)*2/bays-1))+Y*1.448f,across*s,trim,faded);
                if (w > 1.64f)
                    Window(front+across*(s*(w+.421f)*.56f)+Y*1.412f,outwards,trim,faded,w < 2.13f);
                RoofSide(summit,side+Y*eave,outwards,d,roof,Rules.Stream(key,(ulong)(s+15)));
            }
            Beam(summit-outwards*(d+.42f),summit+outwards*(d+.42f),.177f,Tint(roof,1.15f));
            V chimney = summit+across*(w*.441f)-outwards*(d*.39f);
            Slab(chimney-Y*.327f,across*.61f,Y*2.03f,outwards*.538f,0x9f7760,Matte);
            Slab(chimney+Y*.664f,across*.746f,Y*.143f,outwards*.663f,0xbc9270,Matte);
            Slab(chimney+Y*.741f,across*.47f,Y*.02f,outwards*.412f,Pitch,Matte);
            V door = front+across*V.Dot(At(offset,0),across);
            Slab(door+Y*1.072f,across*1.232f,Y*2.144f,outwards*.116f,Pitch);
            for (int i = 0; i < 6; i++)
                Slab(door+across*((i-2.5f)*.173f)+Y*1.013f+outwards*.076f,
                     across*.166f,Y*2.022f,outwards*.075f,Tint(trim,.91f+.117f*Rules.Unit(key,(ulong)i)));
            foreach (float h in new[] { .38f,1.72f })
                Slab(door+Y*h+outwards*.118f-across*.315f,across*.447f,Y*.064f,outwards*.038f,Iron,Metal);
            V latch = door+Y*1.055f+across*.339f+outwards*.132f;
            Spar(latch,latch+outwards*.082f,.063f,.048f,Brass,Metal);
            Slab(door+outwards*.229f-Y*.088f,across*1.397f,Y*.18f,outwards*.518f,0xbb9e7a,Matte);
            if (!faded)
            {
                V hook = door+across*.744f+Y*2.173f;
                Beam(hook,hook+outwards*.389f,.083f,Umber);
                Lantern(hook+outwards*.284f-Y*.448f,.734f);
            }
            if (plot.Use == Trade.Fish || plot.Use == Trade.Market || plot.Use == Trade.Inn)
                Awning(front+Y*2.292f,outwards,w*1.892f,.984f,trim);
            if (plot.Use == Trade.Fish)
            {
                V rack = basePoint-across*(w+.142f)+Y*1.932f;
                Net(rack-outwards*(d*.74f),rack+outwards*(d*.74f),1.212f);
            }
        }

        void RoofSide(V ridge, V heel, V run, float halfDepth, int tile, ulong key)
        {
            V edge = heel-ridge;
            V lap = edge*1.153f;
            V end = ridge+lap+Y*.089f;
            Slab((ridge+end)*.5f-Y*.083f,end-ridge,Y*.154f,run*(2*halfDepth+.778f),Umber);
            int rows = (int)Rules.Clamp(Ceiling(lap.Length()/.386f),5,14);
            int cols = (int)Rules.Clamp(Ceiling((halfDepth*2+.7f)/.652f),6,15);
            V Corner(float t,float u) => ridge+lap*t+run*((u*2-1)*(halfDepth+.376f))+
                Y*(.089f*t+.066f*Pow(2*u-1,4)*t);
            for (int i = 0; i < rows; i++)
            {
                float a = (float)i/rows, b = (i+1f)/rows;
                for (int j = 0; j < cols; j++)
                {
                    float l = j/(float)cols, r = (j+1f)/cols;
                    int c = Tint(tile,.855f+.254f*Rules.Unit(key,(ulong)(i*32+j)));
                    V near = Corner(b,l), far = Corner(b,r);
                    Panel(Corner(a,l),Corner(a,r),far+Y*.054f,near+Y*.054f,Y,Tint(c,.77f),Matte,c);
                    Panel(near,far,far+Y*.054f,near+Y*.054f,edge,Tint(c,.65f),Matte);
                }
            }
            foreach (int s in Sides)
                Beam(ridge+run*(s*(halfDepth+.38f)),end+run*(s*(halfDepth+.38f))+Y*.081f,.138f,Teak);
            Beam(end-run*(halfDepth+.4f),end+run*(halfDepth+.4f),.119f,Umber);
        }

        void Window(V p, V n, int trim, bool closed, bool narrow = false)
        {
            V u = V.Cross(Y,n);
            float w = narrow ? .589f : .844f;
            Slab(p,u*(w+.139f),Y*1.181f,n*.098f,Umber);
            Slab(p+n*.052f,u*w,Y*.998f,n*.054f,closed ? trim : 0x365560);
            Slab(p+n*.109f,u*.048f,Y*1.03f,n*.046f,Oak);
            Slab(p+n*.109f,u*w,Y*.049f,n*.046f,Oak);
            Slab(p-Y*.579f+n*.057f,u*(w+.31f),Y*.117f,n*.339f,Teak);
            if (closed || narrow) return;
            foreach (int s in Sides)
            {
                V q = p+u*(s*(w*.5f+.248f))+n*.057f;
                Slab(q,u*.347f,Y*1.134f,n*.083f,trim);
                foreach (int r in Sides)
                    Slab(q+n*.052f+Y*(r*.319f),u*.355f,Y*.071f,n*.047f,Tint(trim,.697f));
            }
        }

        void Awning(V root, V n, float width, float length, int color)
        {
            V u = V.Cross(Y,n);
            V Edge(float x, float t) => root+u*((x-.5f)*width)+n*(length*t)-
                Y*(.184f*t+.096f*Sin(PI*t)+.117f*Sin(PI*x));
            for (int i = 0; i < 12; i++)
            {
                float a = i/12f, b = (i+1)/12f;
                int c = i%2 == 0 ? color : 0xf4d9a7;
                foreach (int s in Sides)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        float v = j/3f, w = (j+1)/3f;
                        Panel(Edge(a,v),Edge(b,v),Edge(b,w),Edge(a,w),Y*s,c,Cloth,Tint(c,.86f));
                    }
                    V l = Edge(a,1), r = Edge(b,1);
                    Panel(l,r,r-Y*.107f,l-Y*.107f,n*s,c,Cloth);
                    Tri(l-Y*.107f,r-Y*.107f,(l+r)*.5f-Y*.182f,n*s,c,Cloth);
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
            foreach (int s in Sides) Awning(ridge,n*s,2.797f,1.279f,Red);
            V counter = p+n*.581f;
            Slab(counter+Y*.421f,u*2.312f,Y*.841f,n*.748f,Pine);
            Slab(counter+Y*.877f,u*2.488f,Y*.104f,n*.898f,Oak);
            if (!stocked) return;
            for (int i = 0; i < 3; i++)
            {
                V bin = counter+u*((i-1)*.744f)+Y*.968f;
                Slab(bin,u*.699f,Y*.102f,n*.57f,Umber);
                for (int j = 0; j < 6; j++)
                {
                    V a = bin+u*((j%3-1)*.183f)+n*((j/3-.5f)*.214f)+Y*.063f;
                    int c = i == 0 ? 0xc64829 : i == 1 ? 0xdfab35 : 0x7f9849;
                    Turn(a,Matte,6,(0,.051f,c),(.065f,.1f,c),(.149f,.059f,c));
                }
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
                V edge = p+cross*((width-.084f)*s);
                Beam(edge-along*span-Y*.245f,edge+along*span-Y*.245f,.238f,Umber);
                Beam(edge-along*span+Y*.986f,edge+along*span+Y*.986f,.13f,Teak);
                for (int j = -3; j <= 3; j++)
                {
                    V a = edge+along*(span*j/3);
                    Beam(a-Y*(j%2 == 0 ? 3.4f : .32f),a+Y*1.088f,.155f,Pine);
                    Box(a+Y*1.1f,.184f,.08f,.184f,Brass,Metal);
                    if (j < 3) Beam(a+Y*.182f,a+along*(span/3)+Y*.861f,.081f,Oak);
                }
            }
        }
    }
}
