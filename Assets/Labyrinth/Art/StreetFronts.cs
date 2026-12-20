using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void Limewall(V foot, V n, float width, float height, int paint, float wet, bool atGround = true)
        {
            // Each face meets a different part of the graded bank. Keep the
            // same outer plane and thickness as the structural timber.
            V u = V.Cross(Y,n)*(width*.5f), rise = Y*height;
            V a = foot-n*.0205f, b = foot-n*.1555f;
            // Let runoff clear the plinth. Keep the foot behind the framing
            // and the top flush with the original reveal.
            V drip = n*Min(.018f,.004f*height);
            int baseColor = Tint(paint,.93f);
            if (atGround)
            {
                V site = foot+n*.17f;
                Surface bank = island.Sample(new Point(site.X,site.Z));
                float soil = Rules.Ease(bank.Flood*.6f+bank.Moisture*.5f+.34f*wet);
                baseColor = Mix(Tint(paint,.72f),0x5b543f,.54f*soil);
            }
            Panel(a-u+drip,a+u+drip,a+u+rise,a-u+rise,n,baseColor,Matte,paint);
            Panel(b-u,b+u,b+u+rise,b-u+rise,-n,baseColor,Matte,Tint(paint,.84f));
            foreach (int s in Sides)
                Panel(a+u*s+drip,b+u*s,b+u*s+rise,a+u*s+rise,u*s,baseColor,Matte,paint);
            Panel(a-u+drip,a+u+drip,b+u,b-u,-Y,baseColor);
            Panel(a-u+rise,a+u+rise,b+u+rise,b-u+rise,Y,paint);
        }

        void Floorboards(V p, V u, V n, float width, float depth, ulong key)
        {
            // Keep the finished faces on the household's floor level. The
            // joint backing sits just below, leaving a narrow dark reveal.
            Slab(p-Y*.03f,u*(2*width),Y*.052f,n*(2*depth),Umber);
            int count = (int)Rules.Clamp(Ceiling(depth*2/.265f),5,28);
            for (int i = 0; i < count; ++i)
            {
                V start = p+n*((i*2f/count-1)*depth+.003f);
                V span = n*(2*depth/count-.006f);
                float seam = width*(.48f-.95f*Rules.Unit(key,(ulong)(389+i)));
                foreach (int s in Sides)
                {
                    V a = start+u*(seam+.003f*s), b = start+u*(width*s);
                    int c = Tint(Teak,.84f+.28f*Rules.Unit(key,(ulong)(527+i*3+s)));
                    Panel(a,b,b+span,a+span,Y,c,Wood);
                }
            }
        }

        // Some old, unoccupied shells sit over an uncut bank. Retain
        // the projecting ground under a course of stone, leaving the
        // original floor, shuttered house contact and terrain in place.
        void BankCourse(V floor, V u, V n, float w, float d, float wet)
        {
            const float step = .25f;
            int cols = (int)Ceiling(2*w/step), rows = (int)Ceiling(2*d/step);
            float left = w, right = -w, back = d, front = -d, rise = 0;
            for (int i = 0; i <= rows; i++)
            for (int j = 0; j <= cols; j++)
            {
                float x = w*(2f*j/cols-1), z = d*(2f*i/rows-1);
                float height = HouseBed(floor+u*x+n*z)-floor.Y;
                if (height < -.004f) continue;
                rise = Max(rise,height);
                left = Min(left,x-step);
                right = Max(right,x+step);
                back = Min(back,z-step);
                front = Max(front,z+step);
            }
            if (right < left) return;
            left = Max(-w,left); right = Min(w,right);
            back = Max(-d,back); front = Min(d,front);
            V mid = floor+u*((right+left)*.5f)+n*((front+back)*.5f);
            float width = right-left, depth = front-back;
            float baseHeight = Max(.045f,rise+.024f);
            Slab(mid+Y*(baseHeight*.5f),u*width,Y*baseHeight,n*depth,0x594d40,Matte);
            int count = (int)Ceiling(Max(width,depth)/.71f);
            V run = width > depth ? u : n, across = width > depth ? n : u;
            float length = Max(width,depth)/count;
            int stone = Mix(0xac967b,0x706c54,.32f+.48f*wet);
            for (int i = 0; i < count; i++)
            {
                V at = mid+run*((i+.5f-count*.5f)*length)+Y*(baseHeight+.027f);
                Slab(at,run*(length-.008f),Y*.056f,across*(Min(width,depth)+.024f),stone,Matte);
            }
        }

        void Lining(V p, V n, float width, float eave)
        {
            V u = V.Cross(Y,n)*width;
            V top = p+Y*eave;
            Panel(p-u,p+u,top+u,top-u,n,0x584031,Wood,0xad8a60);
            int bays = (int)Rules.Clamp(Ceiling(width*2/.34f),2,24);
            for (int i = 0; i < bays; ++i)
            {
                V start = p+u*(i*2f/bays-1)+n*.011f;
                V end = start+u*(2f/bays-.006f);
                Panel(start,end,end+Y*.91f,start+Y*.91f,n,0x36261d,Wood,i%3 == 1 ? Teak : Umber);
            }
            Slab(p+Y*.912f+n*.018f,u*2,Y*.091f,n*.067f,Umber);
            Slab(p+Y*1.434f+n*.018f,u*2,Y*.074f,n*.128f,Teak);
        }

        // Trampling wears the tread and lower rail first. Older houses
        // can still keep a sound coat of paint when there is money for it.
        internal static float Traffic(Residence? home, Surface lane) =>
            Rules.Ease(.74f*lane.Wear+Min(.68f,(home?.Trips ?? 0)*.047f));

        internal static float Scouring(Residence? home, bool vacant)
        {
            if (vacant) return .74f;
            if (!home.HasValue) return .27f;
            var house = home.Value;
            float exposure = .27f*Rules.Ease((8-house.Founded)/7f);
            float upkeep = .27f*Rules.Ease(.176f*house.Income+.166f*house.Stores);
            return .172f+exposure+.22f*house.Shortfall/house.Residents-upkeep;
        }

        void Step(V door, V u, V n, float traffic)
        {
            V toe = door+n*.288f;
            float bottom = Min(HouseBed(toe),door.Y-.093f);
            foreach (int s in Sides)
                bottom = Min(bottom,HouseBed(toe+u*(s*.697f)));
            float depth = door.Y-bottom+.122f;
            Slab(door+n*.108f-Y*(depth*.5f+.014f),u*1.456f,Y*depth,n*.372f,0x806d53,Matte);
            // Slightly polished lip with the centre hollowed by traffic.
            float Start(float x) => -.012f*traffic*Max(0,1-x*x*2.1f);
            V Nose(float x) => toe+u*(x*.723f)+Y*(.002f+Start(x));
            for (int i = -2; i < 2; i++)
            {
                V a = Nose(i*.5f), b = Nose((i+1)*.5f);
                int stone = i == -1 || i == 0 ? Mix(0xae9272,0xd1bd97,traffic) : 0xa18a6b;
                Panel(a,b,b-n*.334f,a-n*.334f,Y,stone,Matte);
                Panel(a,b,b+n*.021f-Y*.023f,a+n*.021f-Y*.023f,n,stone,Matte,0x887052);
            }
            V sill = door+n*.069f;
            Slab(sill+Y*.009f,u*1.143f,Y*.025f,n*.104f,Teak);
            Slab(sill+n*.053f+Y*.011f,u*1.139f,Y*.022f,n*.023f,Mix(Iron,Brass,traffic),Metal);
        }

        void Entry(V door, V u, V n, int trim, ulong key, float traffic)
        {
            V lintel = door+Y*2.263f;
            Slab(lintel,u*1.546f,Y*.166f,n*.349f,Umber);
            Slab(lintel+Y*.087f+n*.078f,u*1.617f,Y*.063f,n*.326f-Y*.028f,Teak);
            Slab(lintel+Y*.028f+n*.184f,u*1.504f,Y*.041f,n*.052f,0x85583a);
            Step(door,u,n,traffic);
            foreach (int s in Sides)
            {
                V post = door+u*(.641f*s);
                Slab(post+Y*1.095f,u*.15f,Y*2.19f,n*.345f,Umber);
                Slab(post+Y*2.052f,u*.15f,Y*.157f,n*.391f,Teak);
                Slab(post+Y*.099f,u*.15f,Y*.183f,n*.374f,Tint(Umber,.71f));
                V mould = post+u*(s*.036f)+n*.181f;
                Slab(mould+Y*1.076f,u*.035f,Y*1.826f,n*.038f,0x805536);
                V tenon = mould+Y*2.057f-u*(s*.047f);
                Spar(tenon,tenon+n*.032f,.026f,.022f,0x523321,Wood,6);
                V shoulder = post+n*.16f+Y*1.912f;
                Beam(shoulder,shoulder+u*(s*.121f)+Y*.293f,.059f,Teak);
            }

            // Inward-swinging leaf held at 106 degrees against its stop.
            // Keep the inside face of the stops behind the clear jamb line.
            V hinge = door-u*.626f-n*.204f+Y*.053f;
            V along = -n*.96f-u*.28f;
            V face = V.Cross(along,Y);
            V leaf = hinge+along*.555f+Y*1.043f;
            Slab(leaf,along*1.11f,Y*2.086f,face*.056f,0x40312a);
            for (int i = 0; i < 6; i++)
            {
                int paint = Tint(trim,.86f+.173f*Rules.Unit(key,(ulong)i));
                foreach (int s in Sides)
                {
                    V baseLine = hinge+along*(i*.185f+.002f)+face*(s*.032f);
                    V edge = baseLine+along*.181f;
                    V dark = Y*(.157f+.093f*Rules.Unit(key,(ulong)(i+23)));
                    int foot = Mix(paint,0x56412b,.33f+.44f*traffic);
                    Panel(baseLine,edge,edge+dark,baseLine+dark,face*s,foot,Wood,paint);
                    Panel(baseLine+dark,edge+dark,edge+Y*2.084f,baseLine+Y*2.084f,face*s,paint,Wood);
                }
            }
            V brace = hinge-face*.071f;
            Beam(brace+along*.073f+Y*.31f,brace+along*1.04f+Y*1.759f,.084f,Umber);
            foreach (float h in new[] { .31f,1.759f })
            {
                V strap = hinge+Y*h;
                Slab(strap+along*.555f-face*.055f,along*1.101f,Y*.115f,face*.062f,Teak);
                Slab(strap+along*.347f+face*.039f,along*.694f,Y*.063f,face*.023f,Iron,Metal);
                Spar(strap-Y*.081f,strap+Y*.081f,.041f,.041f,0x60523c,Metal,6);
                foreach (float off in new[] { .131f,.612f })
                {
                    V pin = strap+along*off+face*.047f;
                    Spar(pin,pin+face*.012f,.021f,.015f,Brass,Metal,5);
                }
            }
            V latch = hinge+Y*1.038f+along*.931f+face*.046f;
            Slab(latch,along*.091f,Y*.271f,face*.039f,Iron,Metal);
            Slab(latch+along*.034f+face*.026f,along*.337f,Y*.036f,face*.026f,0x655344,Metal);
            V knob = latch+Y*.071f;
            Spar(knob,knob+face*.09f,.031f,.048f,Brass,Metal,6);
            Hoop(knob+face*.087f-Y*.066f,along,Y,.066f,.012f,0x956332,Metal,8);
            V keeper = door+u*.609f+Y*1.094f-n*.186f;
            Slab(keeper,u*.078f,Y*.192f,n*.052f,Iron,Metal);
            Slab(keeper-n*.056f-Y*.016f,u*.037f,Y*.049f,n*.096f,Brass,Metal);
            Slab(keeper-n*.096f+Y*.013f,u*.042f,Y*.058f,n*.029f,Iron,Metal);
        }

        // Retain the shape of the short mat on issued central-bed charts.
        void IssuedMat(V bed, V u, V n, float depth, int trim)
        {
            float length = Min(1.9f,2*depth-.67f);
            Slab(bed+Y*.009f,u*.836f,Y*.018f,n*length,0x6b4231,Cloth);
            V pad = bed+Y*.018f;
            V crown = pad+Y*.036f;
            V half = n*(length*.5f);
            Panel(crown-u*.368f-half,crown+u*.368f-half,crown+u*.368f+half,crown-u*.368f+half,Y,0xb28b63,Cloth);
            foreach (int s in Sides)
            {
                V end = half*s;
                Panel(pad+end-u*.42f,pad+end+u*.42f,crown+end+u*.368f,crown+end-u*.368f,n*s,Umber,Cloth,0xb28b63);
                Panel(pad+u*(s*.42f)-half,pad+u*(s*.42f)+half,crown+u*(s*.368f)+half,
                      crown+u*(s*.368f)-half,u*s,Umber,Cloth,0xd8a47b);
            }
            V Edge(int i, float z)
            {
                bool side = i == 0 || i == 6;
                float x = side ? (i-3)*.141f : (i-3)*.187f;
                float loft = side ? -.021f : .016f+.011f*Cos(1.86f*i)*Sin(4*PI*z);
                return crown+n*(z*length)+u*x+Y*loft;
            }
            void Band(float a, float b, int color)
            {
                for (int i = 0; i < 6; i++)
                    Panel(Edge(i,a),Edge(i+1,a),Edge(i+1,b),Edge(i,b),Y,color,Cloth,Tint(color,.92f));
            }
            Band(-.234f,-.193f,Linen);
            Band(-.193f,-.063f,trim);
            Band(-.063f,.137f,trim);
            Band(.137f,.321f,trim);
            Band(.321f,.341f,0xe7b465);
            Band(.341f,.389f,trim);
            Band(.389f,.41f,Linen);
            Band(.41f,.491f,trim);
            V head = crown-n*(length*.5f-.212f);
            V Pillow(float x, float z) => head+u*(x*.312f)+n*(z*.173f)+
                Y*(.008f+.091f*(1-x*x)*(1-z*z));
            for (int i = -2; i < 2; ++i)
            for (int j = -2; j < 2; ++j)
            {
                float x = i*.5f, z = j*.5f;
                Panel(Pillow(x,z),Pillow(x+.5f,z),Pillow(x+.5f,z+.5f),Pillow(x,z+.5f),Y,
                      j == -2 ? 0xccb284 : Linen,Cloth,j == 1 ? 0xccb284 : Linen);
            }
        }

        void Roof(V heel, float rise, V across, V run, float w, float d, Trade trade,
                  int plaster, int trim, int roof, ulong key)
        {
            // Narrow lots shed rain down the sides. A wide fishing shed presents
            // a long eave to its net rack. Grain stores leave the hoist end open.
            bool crosswise = trade == Trade.Mill || trade == Trade.Fish && w > d*1.07f ||
                             trade == Trade.Market && Rules.Unit(key,64) < .54f;
            if (crosswise) { (across,run) = (-run,across); (w,d) = (d,w); }
            bool hip = trade == Trade.Garden || trade == Trade.Fish && w < d && Rules.Unit(key,65) < .42f;
            float shift = (Rules.Unit(key,8)-.5f)*(trade == Trade.Fish && !hip ? .71f : .197f);
            V summit = heel+Y*rise+across*(w*shift);
            float length = (d+.376f)*(hip ? .253f+.4f*Rules.Unit(key,62) : 1);
            foreach (int s in Sides)
            {
                if (hip)
                    HipEnd(summit+run*(s*length),heel,summit,run*s,across*w,d,roof,Rules.Stream(key,(ulong)(s+51)));
                else
                    Loft(heel+run*(s*d),summit+run*(s*d),run*s,w,plaster,trim,trade);
                // Stores keep grain and hearths dry. A stall's canvas and
                // board already shelter its front, so collect behind it.
                bool collect = trade == Trade.Inn || trade == Trade.Mill || trade == Trade.Grain ||
                               trade == Trade.Market || trade == Trade.Garden;
                if (crosswise && s < 0 && trade == Trade.Market) collect = false;
                RoofSide(summit,heel+across*(s*w),run,d,length,roof,Rules.Stream(key,(ulong)(s+15)),collect);
                if (trade == Trade.Mill || trade == Trade.Grain)
                {
                    V peak = summit+run*(s*length);
                    V tip = peak+run*(s*.616f)-Y*.124f;
                    Beam(peak-Y*.19f-run*(s*.67f),tip,.137f,Teak);
                    Beam(peak-run*(s*.376f)-Y*Min(.81f,rise),tip-run*(s*.202f),.096f,Umber);
                    Spar(tip-across*.064f,tip+across*.064f,.128f,.128f,Iron,Metal);
                    Hoop(tip-Y*.242f,across,Y,.14f,.021f,Hemp,Cloth,10);
                }
            }
            Beam(summit-run*length,summit+run*length,.154f,Umber);
            int caps = (int)Rules.Clamp(Ceiling(2*length/.45f),3,22);
            for (int i = 0; i < caps; i++)
            {
                V a = summit+run*(length*(2f*i/caps-1));
                V b = summit+run*(length*(2f*(i+1)/caps-1));
                int clay = Tint(roof,.92f+.23f*Rules.Unit(key,(ulong)(208+i)));
                V Bend(int k) => across*Cos(PI*k/5f)+Y*Sin(PI*k/5f);
                for (int j = 0; j < 5; j++)
                {
                    V l = Bend(j), r = Bend(j+1);
                    Panel(a+l*.14f,b+l*.155f,b+r*.155f,a+r*.14f,l+r,clay,Matte);
                    if (i == 0) Tri(a,a+l*.14f,a+r*.14f,-run,Tint(clay,.66f));
                    if (i == caps-1) Tri(b,b+l*.155f,b+r*.155f,run,Tint(clay,.66f));
                }
            }
            if (trade == Trade.Grain) return;
            float side = Rules.Unit(key,24) > .5f ? 1 : -1;
            V chimney = summit+across*(w*.398f*side)-run*(d*(Rules.Unit(key,29)-.5f));
            chimney += Y*(Rules.Unit(key,31)*.43f-.157f);
            Chimney(chimney,across,run,trade == Trade.Inn,heel.Y);
        }

        void Loft(V foot, V ridge, V n, float w, int plaster, int trim, Trade trade)
        {
            V x = V.Cross(Y,n);
            V a = foot-x*w, b = foot+x*w;
            float h = ridge.Y-foot.Y;
            bool boarded = trade == Trade.Grain || trade == Trade.Mill || trade == Trade.Fish;
            int c = boarded ? Tint(trim,.72f) : plaster;
            Tri(a,b,ridge,n,c,Wood,Tint(c,.69f));
            int count = (int)Rules.Clamp(Ceiling(h/(boarded ? .178f : .249f)),3,16);
            for (int i = 0; i < count; i++)
            {
                // Overlapped weatherboards follow both pitches of the loft.
                float t = i/(float)count, next = (i+.989f)/count;
                V l = V.Lerp(a,ridge,t)+n*.037f, r = V.Lerp(b,ridge,t)+n*.037f;
                V lt = V.Lerp(a,ridge,next)+n*.007f, rt = V.Lerp(b,ridge,next)+n*.007f;
                int board = Tint(c,(i%2 == 0 ? 1.04f : .96f)*(1-.21f*t));
                Panel(l,r,rt,lt,n,board,Wood,Tint(board,.72f));
                Panel(l-n*.036f,r-n*.036f,r,l,-Y,Tint(board,.61f),Wood);
            }
            foreach (int s in Sides)
            {
                V joint = foot+x*(s*w*.47f);
                V strut = V.Lerp(foot+x*(s*w),ridge,.484f);
                Beam(joint,strut,.086f,Teak);
                Beam(joint,foot+Y*(h*.31f),.071f,Umber);
            }
            if (h < .832f)
            {
                Beam(foot,ridge,.104f,Teak);
                return;
            }
            V light = foot+Y*(h*.369f)+n*.088f;
            float r0 = Min(.366f,h*.204f);
            if (trade == Trade.Inn || trade == Trade.Market)
            {
                Spar(light-n*.065f,light,r0,r0,Iron,Matte,12);
                Hoop(light,x,Y,r0,.037f,Oak,Wood,12);
                foreach (int s in Sides)
                {
                    V d = (Y+x*s)*(.671f*r0);
                    Beam(light+n*.014f-d,light+n*.014f+d,.044f,Brass,Metal);
                }
            }
            else
            {
                Slab(light,x*(r0*2.18f),Y*(r0*2.03f),n*.087f,Umber);
                Slab(light+n*.056f,x*(r0*1.85f),Y*(r0*1.77f),n*.047f,Tar);
                for (int i = -1; i < 2; i++)
                    Slab(light+n*.086f+Y*(i*r0*.476f),x*(r0*1.933f),Y*.054f,n*.105f,Oak);
            }
        }

        void HipEnd(V ridge, V heel, V summit, V n, V half, float depth, int tile, ulong key)
        {
            V shift = n*(depth+.376f)+Y*.066f;
            V a = RoofEdge(summit,heel-half)+shift, b = RoofEdge(summit,heel+half)+shift;
            Tri(a-Y*.07f,b-Y*.07f,ridge-Y*.07f,-n,Umber,Wood);
            int rows = (int)Rules.Clamp(Ceiling(((a+b)*.5f-ridge).Length()/.386f),5,13);
            for (int i = 0; i < rows; i++)
            {
                float t = i/(float)rows, w = (i+1f)/rows;
                V lo = V.Lerp(ridge,a,t), hi = V.Lerp(ridge,b,t);
                V l = V.Lerp(ridge,a,w), r = V.Lerp(ridge,b,w);
                V lip = Y*.035f;
                if (i == 0) Tri(l+lip,r+lip,ridge,Y,tile);
                else
                {
                    int count = (int)Rules.Clamp(Ceiling((l-r).Length()/.665f),1,15);
                    for (int j = 0; j < count; j++)
                    {
                        float x = (float)j/count, y = (j+1f)/count;
                        int clay = Tint(tile,.841f+.239f*Rules.Unit(key,(ulong)(i*32+j)));
                        Panel(V.Lerp(lo,hi,x),V.Lerp(lo,hi,y),V.Lerp(l,r,y)+lip,V.Lerp(l,r,x)+lip,
                              Y,Tint(clay,.81f),Matte,clay);
                    }
                }
                Panel(l,r,r+lip,l+lip,n,Tint(tile,.79f));
            }
            Beam(a,b,.153f,Umber);
        }

        void Chimney(V cap, V u, V n, bool kitchen, float ceiling)
        {
            float chimneyHeight = cap.Y+.688f-ceiling;
            Slab(cap+Y*(.688f-.5f*chimneyHeight),u*.61f,Y*chimneyHeight,n*.538f,0x916853,Matte);
            for (int i = 0; i < 5; i++)
                Slab(cap+Y*(i*.216f-.396f),u*.63f,Y*.19f,n*.559f,
                     i%2 == 0 ? 0xb27b58 : 0xbf906d,Matte);
            Slab(cap+Y*.664f,u*.746f,Y*.143f,n*.663f,0xd4ac82,Matte);
            if (!kitchen)
            {
                Slab(cap+Y*.741f,u*.47f,Y*.02f,n*.412f,Pitch,Matte);
                return;
            }
            foreach (int s in Sides)
            {
                V pot = cap+u*(s*.172f)+Y*.721f;
                Turn(pot,Matte,7,(0,.17f,Pitch),(.27f,.121f,Copper),(.31f,.155f,Teak),
                     (.355f,.15f,0xb8724d),(.359f,.121f,Pitch));
            }
        }

        void WindowBox(V pane, V n, ulong key)
        {
            V u = V.Cross(Y,n);
            V box = pane-Y*.653f+n*.228f;
            Slab(box,u*1.119f,Y*.221f,n*.319f,Teak);
            Slab(box+Y*.106f,u*1.161f,Y*.061f,n*.357f,Oak);
            Slab(box+Y*.141f,u*1.052f,Y*.012f,n*.276f,Pitch,Matte);
            foreach (int s in Sides)
            {
                V heel = box+u*(s*.387f);
                Slab(heel,u*.068f,Y*.23f,n*.347f,Iron,Metal);
                Beam(heel-Y*.297f-n*.218f,heel-Y*.117f+n*.081f,.073f,Umber);
            }
            int first = vertices.Count;
            for (int i = 0; i < 13; i++)
            {
                V root = box+u*((i-6)*.076f)+Y*.14f+n*(.122f*Rules.Unit(key,(ulong)(i+97))-.036f);
                float h = .136f+.182f*Rules.Unit(key,(ulong)(i+67));
                for (int j = 0; j < 5; j++)
                {
                    float angle = j*.61f-1.23f+i*.143f;
                    V dir = u*Sin(angle)+n*Cos(angle);
                    V curl = dir*(.145f+.053f*Sin(j*1.68f+i));
                    V ridge = root+curl*.47f+Y*(h*.56f);
                    V outmost = root+curl+Y*(j%2 == 0 ? h*.66f : h*.27f);
                    V spread = V.Cross(Y,dir)*(.036f+.013f*Sin(i+j));
                    int light = j%2 == 0 ? 0x749040 : 0x448347;
                    Tri(root,ridge-spread-Y*.026f,outmost,n+Y*.7f,0x284732,Leaf,light);
                    Tri(root,ridge+spread-Y*.026f,outmost,n+Y*.7f,0x376240,Leaf,light);
                }
                if (i%2 != 0) continue;
                V bloom = root+n*.134f+Y*h+u*(.031f*Sin(i));
                Panel(root-u*.008f,root+u*.008f,bloom+u*.005f,bloom-u*.005f,n,0x2c5943,Leaf,0x608341);
                int petal = i%3 == 0 ? 0xffde92 : 0xe86736;
                V face = V.Normalize(n+Y*(.32f+.23f*Sin(i*1.17f)));
                V up = V.Cross(face,u);
                for (int j = 0; j < 7; j++)
                {
                    float a = j*Tau/7+i;
                    V d = u*Cos(a)+up*Sin(a);
                    V v = V.Cross(face,d);
                    V tip = bloom+d*(.053f+.007f*Sin(i+j))+face*(.019f+.006f*Cos(j));
                    Panel(bloom-v*.007f,bloom+v*.007f,tip+v*.021f,tip-v*.021f,face,0xa9471e,Leaf,petal);
                    Tri(bloom+d*.017f+v*.009f,bloom+d*.017f-v*.009f,bloom+face*.02f,face,0x824a1f,Leaf,Gold);
                }
            }
            Bend(first,box+Y*.14f,Y,.322f,.25f);
        }

        void Shopfront(V front, V u, V n, float half, float shift, float eave, int trim, Trade trade)
        {
            // Hang the trade board on the wider jamb. Shorten the adjoining
            // shade by its bracket width so the cloth cannot cut the board.
            var sign = trade == Trade.Inn ? parts.Inn : parts.Fishmonger;
            float side = shift > 0 ? -1 : 1;
            V pin = front + u*(side*(half-.22f)) + Y*Min(2.98f,eave);
            float floor = front.Y;
            for (int i = 0; i <= 3; i++)
            {
                V point = pin+n*(i*sign.Max.Z/3);
                floor = Max(floor,island.Sample(new Point(point.X,point.Z)).Y);
            }
            float scale = Min(1,(pin.Y-floor-2.18f)/-sign.Min.Y);
            float reserved = 0;
            if (scale >= .33f && half+Abs(shift) > 1.12f)
            {
                Place(sign,pin,u*scale,Y*scale,n*scale,paint:trim);
                reserved = .22f+sign.Max.X*scale+.07f;
            }
            V root = front+Y*Min(2.659f,eave)-u*(side*reserved*.5f);
            Awning(root,n,half*1.892f-reserved,.984f,trim,front.Y);
        }

        void Sign(V foot, V n, bool inn)
        {
            V u = V.Cross(Y,n);
            V arm = foot+n*1.038f;
            Beam(foot,arm,.096f,Umber);
            Beam(foot-Y*.37f,arm-n*.27f,.062f,Teak);
            V disc = arm-n*.351f-Y*.51f;
            foreach (int s in Sides)
            {
                V hook = disc+n*(s*.182f);
                Beam(hook,hook+Y*.51f,.026f,Iron,Metal);
            }
            Spar(disc-u*.057f,disc+u*.057f,.367f,.367f,inn ? Pine : Red,Wood,12);
            foreach (int s in Sides)
            {
                V face = disc+u*(s*.058f);
                Hoop(face,n,Y,.312f,.019f,Gold,Metal,12);
                if (inn)
                {
                    foreach (int j in Sides)
                    {
                        V wing = face+n*(j*.253f)+Y*.092f;
                        Tri(wing,face-Y*.138f,face+Y*.024f,u*s,Linen,Wood);
                        Tri(wing,face+Y*.024f,face+Y*.109f-n*(j*.032f),u*s,Gold,Wood);
                    }
                }
                else
                {
                    for (int j = 0; j < 6; j++)
                    {
                        V ray = n*Cos(j*Tau/6)+Y*Sin(j*Tau/6);
                        V across = V.Cross(u,ray);
                        Panel(face+ray*.043f,face+ray*.152f-across*.046f,face+ray*.271f,
                              face+ray*.152f+across*.046f,u*s,Gold,Wood,Linen);
                    }
                }
            }
        }

        void DryingRack(V rack, V u, float halfSpan, V n, bool stocked)
        {
            foreach (int s in Sides)
            {
                V pin = rack+u*(s*halfSpan);
                Beam(pin-n*.254f,pin+n*.064f,.072f,Teak);
                Beam(pin-n*.22f-Y*.31f,pin,.052f,Oak);
            }
            Beam(rack-u*halfSpan,rack+u*halfSpan,.056f,Hemp,Wood);
            Net(rack-u*halfSpan,rack+u*halfSpan,.923f);
            if (!stocked) return;
            for (int i = 0; i < 6; i++)
            {
                V hanger = rack+u*((i-2.5f)*halfSpan*.287f)+n*.078f;
                V tail = hanger-Y*(.279f+.106f*Sin(1.2f*i));
                float length = .41f+.048f*Sin(1.75f*i);
                V tie = tail-Y*(length*.212f);
                Cord(hanger-n*.08f,tie+n*.01f,0,.008f,Hemp,1);
                Spar(tie+Y*.006f,tie-Y*.006f,.013f,.013f,Hemp,Cloth,6);
                Fish(tail,-Y,n,length,true);
            }
        }

        // The drying line and display ledge share a forked tail, dark back
        // and pale belly. Drying draws in the flanks and warms the skin.
        void Fish(V tail, V along, V n, float length, bool dried = false)
        {
            V u = along*length, v = V.Cross(n,u), w = n*(length*(dried ? .71f : 1));
            const int back = 0x103842, belly = 0xf1e2bb, silver = 0xa3c5c6, fin = 0x995439;
            int ring = vertices.Count;
            void Band(float t, float height, float width, float rake, float light)
            {
                for (int i = 0; i < 8; ++i)
                {
                    float a = Cos(i*Tau/8), b = Sin(i*Tau/8);
                    int c = i == 0 ? back : i == 1 || i == 7 ? 0x316f6f :
                        i == 2 || i == 6 ? silver : i == 4 ? belly : 0xd8e7db;
                    V normal = V.Normalize(v*(a*width/height)+w*b+u*rake);
                    if (dried) c = Mix(c,0xba734c,.32f);
                    int k = Add(tail+u*t+v*(a*height)+w*(b*width),normal,Tint(c,light),Leaf);
                    if (k < ring+8) continue;
                    int j = i == 7 ? k-7 : k+1;
                    Face(k-8,j-8,k);
                    Face(k,j-8,j);
                }
            }
            Band(.21f,.022f,.018f,-.19f,.83f);
            Band(.42f,.076f,.052f,-.14f,.99f);
            Band(.65f,.113f,.073f,.011f,1.03f);
            Band(.797f,.091f,.063f,.129f,.94f);
            Band(.926f,.054f,.036f,.313f,.89f);
            int nose = Add(tail+u-v*.011f,along,0x975f47,Leaf);
            int root = Add(tail+u*.167f,-along,fin,Leaf);
            for (int i = 0; i < 8; ++i)
            {
                int a = ring+i, b = ring+(i+1)%8;
                Face(a+32,b+32,nose);
                Face(b,a,root);
            }
            foreach (int side in Sides)
            {
                V face = n*side;
                V fork = tail+u*.103f;
                foreach (int s in Sides)
                    Panel(tail+u*.219f,tail+u*.144f+v*(s*.057f),tail+v*(s*.118f),fork,face,back,Leaf,fin);
                Tri(tail+u*.463f+v*.079f,tail+u*.66f+v*.108f,tail+u*.382f+v*.171f,face,back,Leaf,fin);
                Tri(tail+u*.719f+w*(.064f*side)+v*.029f,tail+u*.741f+w*(.071f*side)-v*.009f,
                    tail+u*.508f+w*(.093f*side)-v*.064f,face,back,Leaf,0x939574);
                V flap = tail+u*.764f+w*(.071f*side);
                Tri(flap+v*.029f,flap+u*.013f+v*.018f,tail+u*.814f-v*.085f+w*(.037f*side),
                    face,back,Leaf,fin);
                // Short barred markings follow the change in section from
                // the slim tail to the shoulder.
                for (int i = 0; i < 8; ++i)
                {
                    float t = i/7f;
                    V spot = tail+u*(.372f+.295f*t);
                    float high = .07f+.043f*t, wide = .052f+.021f*t;
                    V top = spot+v*(high*.84f)+w*(wide*.63f*side);
                    V end = spot+v*(high*(.15f+.11f*(i%3)))+w*(wide*side);
                    Tri(top-u*.009f,top+u*.012f,end+u*.027f,face,back,Leaf,0x538783);
                }
                V eye = tail+u*.876f+v*.018f+w*(.049f*side);
                V l = (u-w*(.178f*side))*.032f, h = (v-w*(.277f*side))*.032f;
                for (int i = 0; i < 7; i++)
                {
                    V Edge(int k) => l*Cos(Tau*k/7)+h*Sin(Tau*k/7);
                    Tri(eye+Edge(i),eye+Edge(i+1),eye,face,0xedb465,Leaf,belly);
                }
                eye += w*(.006f*side);
                Panel(eye-l*.67f,eye+h*.67f,eye+l*.67f,eye-h*.67f,face,0x101010,Metal);
            }
        }

        void FishBoard(V p, V n, bool stocked)
        {
            V u = V.Cross(Y,n);
            // Let the back of the slab lap the sill, then set all three
            // bodies down on the board clear of the glass and its frame.
            V counter = p+Y*.859f+n*.324f;
            Slab(counter,u*1.046f,Y*.086f,n*.345f,Oak);
            foreach (int s in Sides)
            {
                V edge = counter+u*(s*.412f);
                Beam(edge-n*.324f-Y*.414f,edge+n*.123f-Y*.059f,.086f,Teak);
                Slab(edge+Y*.071f,u*.053f,Y*.109f,n*.343f,Umber);
            }
            if (!stocked) return;
            for (int i = 0; i < 3; i++)
            {
                float length = .403f+.024f*i;
                V spot = counter-u*(i == 1 ? .144f : .293f)+n*(i*.1f-.079f);
                Fish(spot+Y*(.043f+length*.073f),u,Y,length);
            }
        }
    }
}
