using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void Limewall(V foot, V n, float width, float height, int paint, float wet, bool atGround = true, int facing = Matte)
        {
            // Each face meets a different part of the graded bank. Keep the
            // same inner face. Recess the daub behind the cut edges.
            V u = V.Cross(Y,n)*(width*.5f), rise = Y*height;
            V a = foot-n*.0325f, b = foot-n*.1555f;
            // Let runoff clear the plinth. Keep the foot behind the framing
            // and the top inside the head of the frame.
            V drip = n*Min(.011f,.004f*height);
            int baseColor = Tint(paint,.93f);
            if (atGround)
            {
                V site = foot+n*.17f;
                Surface bank = island.Sample(new Point(site.X,site.Z));
                float soil = Rules.Ease(bank.Flood*.6f+bank.Moisture*.5f+.34f*wet);
                baseColor = Mix(Tint(paint,.72f),0x5b543f,.54f*soil);
            }
            Panel(a-u+drip,a+u+drip,a+u+rise,a-u+rise,n,baseColor,facing,paint);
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
                // The moulding finishes flush with the outer arris of
                // the surveyed jamb. Rebate the upright to receive it.
                Slab(post+Y*1.095f-n*.011f,u*.15f,Y*2.19f,n*.323f,Umber);
                Slab(post+Y*2.052f,u*.15f,Y*.157f,n*.391f,Teak);
                Slab(post+Y*.099f,u*.15f,Y*.183f,n*.374f,Tint(Umber,.71f));
                V mould = post+u*(s*.036f)+n*(Interior.HalfJambDepth-.0135f);
                Slab(mould+Y*1.076f,u*.035f,Y*1.826f,n*.027f,0x805536);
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

        void WindowBox(V pane, V n, ulong key)
        {
            V u = V.Cross(Y,n);
            // Seat a narrow trough against the sill. Keep the iron
            // straps and rim inside the projection of the door trim.
            V box = pane-Y*.701f+n*.071f;
            // Batter the ends below the rim. A turning hand passes
            // the bottom corner before the shoulder reaches the sill.
            // Each strap still has 15 mm of timber outside its edge.
            V foot = box-Y*.1105f, rim = box+Y*.1105f;
            V lower = u*.436f, upper = u*.55f, edge = n*.0965f;
            int damp = Tint(Teak,.84f);
            Panel(foot-lower-edge,foot+lower-edge,foot+lower+edge,foot-lower+edge,-Y,damp,Wood);
            foreach (int s in Sides)
            {
                V end = foot+lower*s, head = rim+upper*s;
                Panel(end-edge,end+edge,head+edge,head-edge,u*s,damp,Wood,Teak);
                Panel(foot-lower+edge*s,foot+lower+edge*s,rim+upper+edge*s,rim-upper+edge*s,n*s,damp,Wood,Teak);
            }
            Slab(box+Y*.106f,u*1.161f,Y*.061f,n*.209f,Oak);
            Slab(box+Y*.141f,u*1.052f,Y*.012f,n*.17f,Pitch,Matte);
            foreach (int s in Sides)
            {
                V heel = box+u*(s*.387f);
                Slab(heel,u*.068f,Y*.23f,n*.207f,Iron,Metal);
                Beam(heel-Y*.297f-n*.093f,heel-Y*.117f+n*.057f,.073f,Umber);
            }
            WindowGarden(box+Y*.147f,u,n,key);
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
                // Fold the gilded relief out of the painted timber.
                // The tips sit in the board. The ridges catch the light.
                V fold = face+u*(s*.013f);
                V seat = disc+u*(s*.057f);
                if (inn)
                {
                    foreach (int j in Sides)
                    {
                        V wing = seat+n*(j*.253f)+Y*.092f;
                        Tri(wing,fold-Y*.138f,fold+Y*.024f,u*s,Linen,Wood);
                        Tri(wing,fold+Y*.024f,fold+Y*.109f-n*(j*.032f),u*s,Gold,Wood);
                    }
                }
                else
                {
                    for (int j = 0; j < 6; j++)
                    {
                        V ray = n*Cos(j*Tau/6)+Y*Sin(j*Tau/6);
                        V across = V.Cross(u,ray);
                        V heel = fold+ray*.152f-across*.046f, crown = fold+ray*.152f+across*.046f;
                        Tri(heel,crown,seat+ray*.043f,u*s,Gold,Wood,Linen);
                        Tri(heel,crown,seat+ray*.271f,u*s,Linen,Wood,Gold);
                    }
                }
            }
        }

        // Use the gap between the narrow light and corner post. Keep
        // the pegs and the loads shallower than the fixed window sill.
        internal void PegRail(V bay, V n, float width, int side, Frontage face)
        {
            V u = V.Cross(Y,n);
            // Stay inside the downpipe and its straps, 30 cm in all
            // from the corner. Keep the other end off the window head.
            V root = bay+u*(side*(width*.25f+.061f-Inset(width)*.5f))+Y*1.994f;
            V peg = root+n*.129f;
            Batten(root+n*.024f,u*.461f,Y*.129f,n*.104f,face.Frame);
            if (face.Job == MarketRole.Sailor || face.Job == MarketRole.Farmer && face.Stores)
            {
                Spar(peg-n*.136f,peg+n*.074f+Y*.017f,.031f,.039f,Oak,Wood,6);
                if (face.Job == MarketRole.Sailor) Hank(peg,u,n,.167f,.422f,Hemp,face.Paint);
                else GrainSieve(peg,u,n);
                return;
            }
            foreach (int s in Sides)
            {
                V hook = peg+u*(s*.106f);
                Spar(hook-n*.114f,hook+n*.061f+Y*.017f,.022f,.026f,Teak,Wood,5);
                if (face.Job != MarketRole.Fisher) continue;
                float length = .537f+.057f*s;
                V tail = hook-Y*(.18f+s*.045f)+n*.016f;
                Cord(hook+Y*.015f,tail-Y*(length*.212f),0,.012f,Hemp,1);
                Fish(tail,-Y,n,length,true);
            }
            switch (face.Job)
            {
                case MarketRole.Hunter: BowRack(peg,u,n,face); break;
                case MarketRole.Forester: Axe(peg,u,n); break;
                case MarketRole.Merchant:
                    if (face.Outfitter) ClimbingLine(peg-Y*.187f,u,Y,n,.203f,face.Paint,false);
                    else Samples(peg,u,n,face.Paint);
                    break;
                case MarketRole.Farmer: Rake(peg,u,n); break;
            }
        }

        // The bow and the fletching come from the same bench inside.
        // Suspend the nock and the quiver from separate pegs.
        void BowRack(V peg, V u, V n, Frontage face)
        {
            V grip = peg-u*.027f-Y*.648f;
            V stringAt = grip-u*.168f;
            V Tip(int s) => stringAt+Y*(s*.681f);
            Strand(Tip(-1),Tip(1),.006f,Linen);
            Strand(Tip(1),peg-u*.106f,.014f,Hemp);
            foreach (int s in Sides)
            {
                V arm = grip+Y*(s*.29f);
                V bend = arm+Y*(s*.238f)-u*.065f;
                Spar(grip,arm,.024f,.019f,Oak,Wood,5,false);
                Spar(arm,bend,.019f,.016f,Oak,Wood,5,false);
                Spar(bend,Tip(s),.016f,.011f,Teak,Wood,5);
            }
            Spar(grip-Y*.112f,grip+Y*.112f,.029f,.029f,face.Paint,Cloth,6,false);
            V pin = peg+u*.106f;
            V lip = pin-Y*.336f+u*.018f;
            V foot = lip-Y*.452f-u*.024f;
            Strand(pin,lip-u*.064f,.009f,Hemp);
            Strand(pin,lip+u*.064f,.009f,Hemp);
            Spar(foot,lip,.064f,.076f,face.Hides ? 0x834630 : Linen,Cloth,7);
            Spar(lip,lip-Y*.061f,.081f,.08f,face.Paint,Cloth,7,false);
            for (int j = -1; j <= 1; ++j)
            {
                V feather = lip+u*(j*.059f)+Y*(.21f+.035f*j);
                Strand(lip+u*(j*.032f),feather,.008f,Oak);
                foreach (int s in Sides)
                    Tri(feather,feather-Y*.112f,feather+u*(s*.022f)-Y*.024f,n,j == 0 ? Red : Linen,Cloth);
            }
        }

        void Axe(V peg, V u, V n)
        {
            // Hang a felling axe by its head. Widen the blade down
            // to the bright cutting edge and fit the helve through it.
            V eye = peg+Y*.082f;
            V heel = eye-u*.09f-Y*.397f;
            Spar(eye+Y*.112f,heel,.041f,.031f,Oak,Wood,6);
            Spar(heel,heel-Y*.482f+u*.051f,.03f,.038f,Oak,Wood,6);
            Slab(eye+u*.035f,u*.213f,Y*.103f,n*.099f,Iron,Metal);
            // A short square poll and a long, flared cheek. Both
            // edges of the bevel meet on the same curved cutting line.
            V Edge(int i) => eye-u*(.224f-.012f*i*i)+Y*(.103f*i-.031f);
            V Root(int i, int s) => eye-u*.068f+Y*(.052f*i)+n*(s*.048f);
            V Bevel(int i, int s) => Edge(i)+u*.026f+n*(s*.009f);
            foreach (int s in Sides)
            {
                for (int i = -1; i < 1; ++i)
                {
                    V a = Bevel(i,s), b = Bevel(i+1,s);
                    Panel(Root(i,s),a,b,Root(i+1,s),n*s,Tar,Metal,Iron);
                    Panel(a,Edge(i),Edge(i+1),b,n*s,0xd1d2bf,Metal,0xb8bcb3);
                }
                Panel(Root(s,1),Root(s,-1),Bevel(s,-1),Bevel(s,1),Y*s,Tar,Metal,Iron);
                Tri(Bevel(s,1),Bevel(s,-1),Edge(s),Y*s,Iron,Metal,0xb8bcb3);
            }
        }

        void Samples(V peg, V u, V n, int paint)
        {
            // Show the dye of the stock in the light. Loop short
            // lengths over a rod on the two pegs.
            V top = peg+Y*.052f;
            Spar(top-u*.218f,top+u*.218f,.027f,.027f,Oak,Wood,6);
            for (int i = -1; i <= 1; ++i)
            {
                V hook = top+u*(i*.124f);
                int dye = i == 0 ? paint : i < 0 ? 0xb45027 : 0xe5ba72;
                V toe = hook-Y*(.765f+.126f*i)-n*.061f;
                for (int j = -2; j <= 1; ++j)
                {
                    V Crease(int k) => u*(k*.03f)+n*(.012f*Sin(2*k+1));
                    V Fold(int k) => hook+n*.037f+u*(k*.03f);
                    V Hem(int k) => toe+Crease(k)+Y*(.015f*Cos(k*2+i));
                    V a = Fold(j), b = Fold(j+1);
                    V l = Hem(j), r = Hem(j+1);
                    V selvedge = -n*.041f+Y*.028f;
                    Panel(a,b,b+selvedge,a+selvedge,Y+n,dye,Cloth);
                    Panel(l,r,b,a,n,dye,Cloth,Tint(dye,.8f));
                    V stripe = Y*.035f+n*.009f;
                    Panel(l+stripe,r+stripe,r+stripe+Y*.012f,l+stripe+Y*.012f,n,Linen,Cloth);
                }
            }
        }

        void Rake(V peg, V u, V n)
        {
            // The crosspiece of the hay rake rests across the two pins.
            V head = peg+Y*.055f;
            Beam(head-u*.202f,head+u*.202f,.066f,Oak);
            for (int i = -3; i <= 3; ++i)
            {
                V tine = head+u*(i*.058f);
                Spar(tine,tine+Y*.088f+n*.047f,.014f,.008f,Teak,Wood,4);
            }
            Spar(head,head-Y*1.42f-u*.112f,.026f,.019f,Oak,Wood,7);
            foreach (int s in Sides)
                Beam(head-Y*.264f-u*.02f,head+u*(s*.159f),.021f,Teak);
        }

        // On a broad grain store the loading hatch is round the corner.
        // Leave the hand sieve at the entrance by its loop. The wooden
        // rim protects the woven bottom from the stone of the wall.
        void GrainSieve(V peg, V u, V n)
        {
            V p = peg-Y*.424f;
            const int count = 16;
            V Radial(int j) => u*Cos(Tau*j/count)+Y*Sin(Tau*j/count);
            foreach (int s in Sides)
                Cord(peg+Y*.031f,p+u*(s*.142f)+Y*.137f,0,.012f,Hemp,1);
            V foot = p-n*.046f, mouth = p+n*.065f;
            for (int j = 0; j < count; ++j)
            {
                V a = Radial(j), b = Radial(j+1);
                V l = foot+a*.191f, r = foot+b*.191f;
                V x = mouth+a*.208f, y = mouth+b*.208f;
                Panel(l,r,y,x,a+b,Teak,Wood,Oak);
                Panel(l,r,mouth+b*.187f,mouth+a*.187f,-a-b,Umber,Wood,Teak);
                Panel(x,y,mouth+b*.187f,mouth+a*.187f,n,Oak,Wood,Hemp);
                Tri(l,r,foot,n,0x8d663c,Cloth,Hemp);
            }
            for (int i = -4; i <= 4; i++)
            {
                float d = i*.038f;
                V across = u*Sqrt(.191f*.191f-d*d);
                V a = foot+Y*d+n*.008f;
                Panel(a-across,a+across,a+across+Y*.009f,a-across+Y*.009f,n,Hemp,Cloth);
            }
        }

        // A heavy line falls into a long bight. Each turn goes over the
        // pin. Share the tube at the bends so cut ends never show there.
        void Hank(V peg, V u, V n, float radius, float drop, int fibre, int tie)
        {
            const int count = 16, sides = 4;
            for (int s = -1; s <= 1; s++)
            {
                float r = radius+s*.037f, h = drop+s*.021f;
                int start = vertices.Count;
                for (int i = 0; i < count; i++)
                {
                    // Bend round the pin above, and round a much larger
                    // arc below. Never bend tighter than the line itself.
                    bool pin = i <= 5;
                    float angle = pin ? i*PI/5 : PI+(i-6)*PI/9;
                    V normal = u*Cos(angle)+Y*Sin(angle);
                    V centre = peg+n*(.034f*s);
                    if (!pin) centre -= Y*(2*h-r-.053f);
                    V at = centre+normal*(pin ? .053f : r);
                    int dye = Tint(fibre,.96f+.073f*s);
                    for (int j = 0; j < sides; j++)
                    {
                        V face = normal*Cos(j*Tau/sides)+n*Sin(j*Tau/sides);
                        Add(at+face*.021f,face,dye,Cloth);
                        int a = start+i*sides+j, b = start+i*sides+(j+1)%sides;
                        int step = i+1 == count ? sides*(1-count) : sides;
                        Face(a,a+step,b+step);
                        Face(a,b+step,b);
                    }
                }
            }
            V throat = peg-Y*(drop*.202f);
            Spar(throat-u*(.61f*radius),throat+u*(.61f*radius),.061f,.057f,tie,Cloth,6);
            V loose = throat+n*.04f;
            Cord(loose,loose+u*.043f-Y*(drop*.81f),.054f,.015f,fibre,2);
            Cord(loose,loose-u*.014f-Y*(drop*1.03f),.044f,.015f,fibre,2);
        }

        bool CuringBay(V foot, V n, float width, float top, Frontage face)
        {
            V u = V.Cross(Y,n);
            V rail = foot+Y*top+n*.14f;
            float half = Min(.91f,width*.471f);
            if (face.Outfitter && face.Open && width > 1.47f)
            {
                TimberStock(foot,n,width,top,face);
                return true;
            }
            switch (face.Job)
            {
                case MarketRole.Fisher:
                    DryingRack(rail,u,half,n,face.Open);
                    break;
                case MarketRole.Sailor:
                    Batten(rail-n*.105f,u*(half*2),Y*.194f,n*.134f,face.Frame);
                    for (int j = -1; j <= 1; j++)
                    {
                        V peg = rail+u*(j*half*.74f);
                        Spar(peg-n*.106f,peg+n*.093f+Y*.016f,.029f,.038f,Oak,Wood,6);
                        if (!face.Open) continue;
                        Hank(peg,u,n,.126f,.302f-.058f*j,j == 0 ? Hemp : 0x93623e,face.Paint);
                    }
                    break;
                case MarketRole.Hunter:
                    if (!face.Open || !face.Hides) return false;
                    HideFrame(foot+Y*1.446f,n,half*2,1.297f,face.Frame);
                    break;
                default: return false;
            }
            return true;
        }

        // Tension the hide to a frame. High points take the load through
        // short ties. The softer parts draw back from the uprights.
        void HideFrame(V centre, V n, float width, float height, int wood)
        {
            V u = V.Cross(Y,n);
            V p = centre+n*.114f, half = u*(width*.5f), up = Y*(height*.5f);
            foreach (int s in Sides)
            {
                V heel = p+half*s;
                Beam(heel-up,heel+up,.071f,wood);
                Beam(p-half+up*s,p+half+up*s,.063f,Teak);
                Beam(heel+up*s,heel+up*s-n*.183f,.073f,wood);
            }
            const int count = 16;
            V Peg(int i)
            {
                float t = (i%4)*.5f-1;
                switch (i/4)
                {
                    case 0: return p-up+half*t;
                    case 1: return p+half+up*t;
                    case 2: return p+up-half*t;
                    default: return p-half-up*t;
                }
            }
            V Edge(int i)
            {
                bool flank = i/4%2 == 1;
                float pull = i%4 == 0 ? .824f : i%4 == 2 ? (flank ? .587f : .841f) : flank ? .736f : .646f;
                V edge = V.Lerp(p,Peg(i),pull+.054f*Sin(i*7));
                if (i%4 == 0) edge += (half-up)*.072f;
                return edge+n*(.016f*Sin(3*i));
            }
            // Keep the belly soft between the stretched points. Mark
            // the fold along the spine and the pale dressed edges.
            V Fold(int i)
            {
                float t = i*Tau/count;
                return p-half*(.47f*Cos(t+PI*.25f))-up*(.557f*Sin(t+PI*.25f))+n*(.033f+.008f*Cos(4*t));
            }
            for (int i = 0; i < count; ++i)
            {
                int j = (i+1)%count;
                V a = Edge(i);
                Panel(a,Edge(j),Fold(j),Fold(i),n,0xd79c65,Cloth,0xab683c);
                Tri(Fold(i),Fold(j),p+n*.057f,n,0xab683c,Cloth,0x864422);
                Spar(Peg(i),a,.009f,.008f,Hemp,Cloth,3,false);
            }
        }

        void DryingRack(V rack, V u, float halfSpan, V n, bool stocked)
        {
            foreach (int s in Sides)
            {
                V pin = rack+u*(s*halfSpan);
                Beam(pin-n*.176f,pin+n*.048f,.072f,Teak);
                Beam(pin-n*.159f-Y*.276f,pin,.052f,Oak);
            }
            Beam(rack-u*halfSpan,rack+u*halfSpan,.061f,Teak);
            if (!stocked) return;
            // A headrope stretched between the two ends carries a short
            // net. Subdivide at the knots so both diagonals share the sag.
            int count = (int)Ceiling(halfSpan/.113f);
            V Knot(float t, float v) =>
                rack+u*((2*t-1)*halfSpan)-Y*(v*.875f+t*(1-t)*(.617f+.284f*v));
            for (int i = 0; i < count; ++i)
            {
                float a = (float)i/count, b = (i+1f)/count;
                V left = Knot(a,0), right = Knot(b,0);
                Spar(left,right,.016f,.016f,Hemp,Cloth,5,false);
                if (i%2 == 0)
                    Spar(V.Lerp(left,right,.28f),V.Lerp(left,right,.72f),.043f,.052f,
                         i%4 == 0 ? 0xbd6744 : 0xdbaf79,Wood,5);
                for (int j = 0; j < 4; j++)
                {
                    float lo = j*.25f, hi = (j+1)*.25f;
                    Spar(Knot(a,lo),Knot(b,hi),.006f,.006f,Hemp,Cloth,3,false);
                    Spar(Knot(b,lo),Knot(a,hi),.006f,.006f,Hemp,Cloth,3,false);
                }
            }
            for (int i = -1; i <= 1; i++)
            {
                V hanger = rack+u*(i*halfSpan*.643f);
                V tail = hanger+n*.078f-Y*(.364f+.104f*Sin(1.2f*i));
                float length = .46f+.048f*Sin(1.75f*i);
                Cord(hanger,tail-Y*(length*.212f),0,.012f,Hemp,1);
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
            // Rest a draining board on the sill. Face the cut side
            // towards the lane and stop the catch against the low rail.
            // Keep even the wet edge inside a full casement's reach.
            V fall = n*.167f-Y*.105f;
            V up = V.Normalize(V.Cross(fall,u));
            V crown = p+Y*.963f+n*.048f;
            V bed = crown+fall*.5f;
            Slab(bed-up*.028f,u*1.013f,up*.056f,fall,Oak);
            Slab(crown+fall-Y*.005f,u*1.034f,Y*.073f,n*.029f,Teak);
            foreach (int s in Sides)
            {
                V edge = p+u*(s*.403f);
                Beam(edge+Y*.459f,edge+n*.169f+Y*.838f,.061f,Teak);
                Slab(bed+u*(s*.484f)-up*.015f,u*.043f,up*.102f,fall,Umber);
            }
            if (!stocked) return;
            Fish(bed-u*.438f+up*(.409f*.073f),u,up,.409f);
            Fish(bed+u*.441f+up*(.446f*.073f),-u,up,.446f);
        }
    }
}
