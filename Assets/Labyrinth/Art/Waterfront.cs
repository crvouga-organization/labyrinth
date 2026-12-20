using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    public readonly struct WheelMount
    {
        public readonly Point Center, Axis;
        public readonly float Axle, Radius, Immersion, RadiansPerSecond, Entry;
        public readonly int Paddles;
        internal readonly float HalfSpan;
        readonly MillDrive? drive;

        // Unwrapped radians about Axis, measured from a blade pointing straight down.
        public double Angle(double seconds) => drive?.Angle(seconds) ?? RadiansPerSecond*seconds;

        internal WheelMount(IIsland island)
        {
            if (island is ISettlement settlement)
            {
                MillDrive mill = settlement.Drive;
                drive = mill;
                Center = mill.Center;
                // The surveyed shaft runs east-west. A positive turn about -X
                // carries the submerged blade toward +Z. Cross-flow passes through.
                Axis = new Point(-1,0);
                Axle = mill.Axle;
                Radius = mill.Radius;
                HalfSpan = mill.HalfSpan;
                Paddles = mill.Paddles;
                Entry = mill.Entry;
                RadiansPerSecond = mill.RadiansPerSecond;
                Immersion = Max(0,island.Sample(Center).Water+Radius-Axle);
                return;
            }
            drive = null;
            Center = island.Port.Wheel;
            Surface s = island.Sample(Center);
            // Fit the undershot wheel across the current with 45 mm of bed clearance.
            Point downstream = s.Flow.Length > .0001f ? s.Flow.Unit : new Point(0,1);
            Axis = downstream.Right;
            Radius = 1.96f;
            HalfSpan = .6365f;
            Paddles = 16;
            float stage = Max(s.Water,Max(Harbor.Sea,s.Y));
            float dip = .18f*Radius;
            for (int j = -32; j <= 32; j++)
            {
                float z = Radius*j/32;
                float height = stage+Radius-Sqrt(Max(0,Radius*Radius-z*z));
                for (int i = -6; i <= 6; i++)
                {
                    Point at = Center+downstream*z+Axis*(HalfSpan*i/6);
                    dip = Min(dip,height-island.Sample(at).Y-.045f);
                }
            }
            Immersion = Max(0,dip);
            Axle = stage+Radius-Immersion;
            Entry = Acos(Rules.Clamp(1-Immersion/Radius,-1,1));
            RadiansPerSecond = -.64f*s.Flow.Length/Radius*Sqrt(Immersion/(.18f*Radius));
        }
    }

    public static partial class District
    {
        public static WheelMount Wheel(IIsland island) => new WheelMount(island);
    }

    internal sealed partial class Workshop
    {
        internal void Quay()
        {
            V landing = At(harbor.Landing,Harbor.Deck);
            V toe = landing-Z*Harbor.PierLength;
            const int boards = 50;
            float step = Harbor.PierLength/boards;
            Box((landing+toe)*.5f-Y*.103f,2*Harbor.PierHalfWidth,.135f,Harbor.PierLength,Umber);
            for (int i = 0; i < boards; i++)
            {
                int color = Mix(0x865d48,0xc18d60,Rules.Unit(island.Seed,(ulong)i));
                Point middle = harbor.Landing-new Point(0,Harbor.PierLength-step*(i+.5f));
                Surface support = island.Sample(middle);
                float dirt = Rules.Ease((support.Y-Harbor.Deck+.42f)/.42f);
                color = Mix(color,0xbd9668,dirt*(.22f+.42f*support.Wear));
                Plank(toe+Z*(step*i),Harbor.PierHalfWidth,Harbor.PierHalfWidth,step,color,(ulong)i+122);
            }
            Apron(landing);
            foreach (int s in Sides)
            {
                V start = toe+X*(s*1.57f)+Z*.24f;
                Beam(start-Y*.246f, start+Z*14-Y*.246f,.275f,Pitch);
                for (int i = 0; i <= 5; i++)
                {
                    V p = start+Z*(2.8f*i);
                    V q = p+Z*2.8f;
                    float h = .56f+.15f*Rules.Unit(island.Seed,(ulong)(i+51+s));
                    Turn(p,Wood,9,(-3.8f,.184f,Tar),(-.56f,.179f,Tar),(.08f,.152f,Umber),
                         (h-.136f,.148f,Teak),(h-.042f,.159f,Pine),(h,.161f,Oak));
                    for (int j = 0; j < 3; j++)
                        Spar(p+Y*(.164f+j*.047f),p+Y*(.207f+j*.047f),.173f,.173f,Hemp,Cloth,9,false);
                    if (i >= 5) continue;
                    if (i == 1 && s == 1 || i == 3 && s == -1)
                        Net(p+Y*.467f,q+Y*.467f,1.065f);
                    else Cord(p+Y*.37f,q+Y*.37f,.223f,.029f);
                    Beam(p-Y*.85f,q-Y*.225f,.128f,Umber);
                }
                V post = start+Z*(s == 1 ? 11.2f : 5.6f);
                Spar(post,post+Y*3.15f,.118f,.082f,Teak);
                V arm = post+Y*3.04f-X*(s*.55f);
                Beam(post+Y*3.04f+X*(s*.24f),arm,.123f,Pine);
                Beam(post+Y*2.55f,arm+X*(s*.147f),.078f,Oak);
                Lantern(arm-Y*.682f,1.05f);
                Spar(arm-Y*.155f,arm,.019f,.018f,Iron,Metal);
            }
            Bell(toe+new V(-1.44f,0,.37f),-X);
            Coil(toe+new V(1.12f,0,4.6f),.32f);
            Cask(toe+new V(-1.16f,0,11.94f),.79f);
            Lighthouse(Ground(island.Port.Beacon));
        }

        const float ApronDepth = .38f, ApronOverlap = .012f;
        const int ApronBoards = 12;
        const float ApronStep = 2*Harbor.PierHalfWidth/ApronBoards;
        readonly float[] shoulders = new float[ApronBoards+1];

        // Include the fitted end boards and each object's full footprint when
        // scattering loose stones and growth near the landing.
        bool OnTimber(Point at, float margin)
        {
            Point local = at-harbor.Landing;
            return Abs(local.X) <= Harbor.PierHalfWidth+margin &&
                local.Z >= -Harbor.PierLength-margin && local.Z <= ApronDepth+margin;
        }

        void Apron(V landing)
        {
            // Short individually fitted end boards span the transition from
            // level deck to the bank. Their outboard ends share the deck datum.
            V Shoulder(int i)
            {
                float x = i*ApronStep-Harbor.PierHalfWidth;
                Point at = harbor.Landing+new Point(x,ApronDepth);
                shoulders[i] = island.Sample(at).Y+.012f;
                return At(at,shoulders[i]);
            }
            V d = Shoulder(0);
            for (int i = 0; i < ApronBoards; i++)
            {
                float left = i*ApronStep-Harbor.PierHalfWidth, right = (i+1)*ApronStep-Harbor.PierHalfWidth;
                V a = landing+X*left-Z*ApronOverlap, b = landing+X*right-Z*ApronOverlap;
                V c = Shoulder(i+1);
                float wear = island.Sample(harbor.Landing+new Point(left+ApronStep*.5f,ApronDepth)).Wear;
                int color = Mix(i%2 == 0 ? Oak : 0x98643e,0xc7a270,wear);
                Panel(a,b,c,d,Y,color,Wood,Tint(color,.81f));
                Panel(d,c,c-Y*.178f,d-Y*.178f,Z,Umber,Wood);
                if (i == 0) Panel(a,d,d-Y*.178f,a-Y*.178f,-X,Umber,Wood);
                if (i == ApronBoards-1) Panel(b,c,c-Y*.178f,b-Y*.178f,X,Umber,Wood);
                V peg = V.Lerp((a+b)*.5f,(c+d)*.5f,.227f)+Y*.004f;
                Panel(peg-X*.022f,peg+Z*.019f,peg+X*.022f,peg-Z*.019f,Y,Iron,Metal);
                d = c;
            }
        }

        void Net(V left, V right, float h)
        {
            Cord(left,right,.205f,.019f);
            V Knot(float u, float v) => V.Lerp(left,right,u)-Y*(h*v+u*(1-u)*(.82f+.47f*v));
            for (int i = 0; i < 12; i++)
            {
                float t = i/12f;
                for (int j = 0; j < 5; j++)
                {
                    V a = Knot(t,j*.2f), b = Knot(t+1/12f,j*.2f);
                    V c = Knot(t+1/12f,(j+1)*.2f), d = Knot(t,(j+1)*.2f);
                    Spar(a,c,.006f,.006f,0x947955,Cloth,3,false);
                    Spar(b,d,.006f,.006f,0x92785b,Cloth,3,false);
                }
                if (i%2 == 1)
                {
                    V q = Knot(t,0);
                    Spar(q-Y*.079f,q+Y*.069f,.062f,.054f,i%4 == 1 ? Red : Linen,Wood,6);
                }
            }
        }

        void Lighthouse(V p)
        {
            // Stagger the joints over a continuous, recessed mortar bed.
            // Darken the lowest limewash at the surveyed splash line.
            const int count = 24;
            float Radius(float y) => 1.846f-y*.033f;
            Surface bank = island.Sample(island.Port.Beacon);
            float damp = Rules.Clamp(bank.Moisture*.47f+bank.Flood*.69f,0,1);
            Spar(p,p+Y*13.6f,Radius(0)-.086f,Radius(13.6f)-.086f,0x715d4b,Matte,count,false);
            for (int k = 0; k < 32; k++)
            {
                float h = k*.425f, t = h+.418f;
                float stain = damp*Rules.Ease(1-h/2.7f);
                int c = k < 2 ? 0x948670 : k >= 7 && k < 12 || k >= 22 && k < 27 ? 0xaf4a34 : 0xe4cfaf;
                for (int i = 0; i < count; i++)
                {
                    float u = i+.5f*(k%2);
                    V a = Rad((u+.008f)*Tau/count), b = Rad((u+.992f)*Tau/count);
                    float grain = Rules.Unit(island.Seed,(ulong)(k*count+i));
                    int block = Tint(Mix(c,0x615e48,stain*(.6f+.4f*grain)),.902f+.167f*grain);
                    Panel(p+a*Radius(h)+Y*h,p+b*Radius(h)+Y*h,p+b*Radius(t)+Y*t,p+a*Radius(t)+Y*t,
                          a+b,Tint(block,k < 7 ? .842f : .959f),Matte,block);
                }
            }
            Turn(p,Matte,24,(-5,2.18f,Iron),(.12f,2.13f,0x776956),(.35f,2.04f,0xae9878),(.62f,1.85f,0xc19a69));
            Turn(p,Metal,24,(13.59f,1.4f,Iron),(13.77f,1.53f,Iron),(14.68f,2.12f,Jade),
                 (14.87f,2.15f,Iron),(15.014f,2.08f,Brass),(15.16f,1.39f,Pine),(15.57f,1.28f,Red));
            // A fixed drum with annular prisms and a brighter central belt.
            // One contiguous volume keeps the original night light and reach.
            for (int i = 0; i < 12; i++)
            {
                float h = 15.57f+.205f*i;
                float inner = i < 5 || i >= 7 ? 1.085f : 1.138f;
                int lens = i == 5 || i == 6 ? 0xffebb0 : i < 2 || i >= 10 ? 0xa26937 : 0xffba5d;
                Spar(p+Y*h,p+Y*(h+.061f),inner,1.194f,Tint(lens,.72f),Glass,12,false);
                Spar(p+Y*(h+.061f),p+Y*(h+.205f),1.194f,inner,lens,Glass,12,false);
            }
            foreach (float h in new[] { 15.57f,16.595f,17.005f,18.03f })
                Spar(p+Y*(h-.024f),p+Y*(h+.024f),1.218f,1.218f,Brass,Metal,12,false);
            Turn(p,Metal,24,(18.017f,1.031f,Tar),(18.025f,1.48f,Iron),(18.19f,1.79f,Pine),(18.29f,1.81f,Brass),
                 (18.54f,1.49f,Jade),(19.25f,.69f,0x378981),(19.61f,.24f,Pine),(19.84f,.134f,Brass));
            Spar(p+Y*19.8f,p+Y*20.92f,.061f,.035f,Gold,Metal);
            for (int i = 0; i < 12; i++)
            {
                V u = Rad(Tau*i/12), v = V.Cross(Y,u);
                Beam(p+u*1.2f+Y*15.51f,p+u*1.2f+Y*18.07f,.091f,Tar,Metal);
                Beam(p+u*1.992f+Y*15.01f,p+u*1.992f+Y*16.06f,.066f,Pine,Metal);
                Beam(p+u*1.34f+Y*13.25f,p+u*2.03f+Y*14.69f,.114f,Iron,Metal);
                Beam(p+u*1.803f+Y*18.29f,p+u*.245f+Y*19.656f,.053f,Pine,Metal);
                V knee = p+u*1.97f+Y*14.62f;
                Spar(knee-u*.05f,knee+u*.135f,.093f,.072f,Brass,Metal,6);
                if (i%3 != 0) continue;
                for (int j = 0; j < 3; j++)
                {
                    float y = 4.01f+j*3.63f;
                    V q = p+u*Radius(y)+Y*y;
                    Slab(q,v*.69f,Y*1.46f,u*.157f,0xd3b789,Matte);
                    Slab(q+u*.093f,v*.44f,Y*1.21f,u*.072f,Tar);
                    V sill = q+u*.13f-Y*.58f;
                    Panel(sill-v*.21f,sill+v*.21f,sill+v*.21f+Y*1.16f,sill-v*.21f+Y*1.16f,
                          u,0x172026,Matte,0x5a7b91);
                    Slab(q+u*.139f,v*.034f,Y*1.18f,u*.032f,Pine);
                    Slab(q+u*.135f,v*.478f,Y*.067f,u*.083f,Brass,Metal);
                    Slab(q-Y*.738f,v*.82f,Y*.165f,u*.41f,0xaf7046,Matte);
                }
            }
            foreach (float h in new[] { 15.47f,16.056f }) Hoop(p+Y*h,X,Z,1.994f,.036f,Iron,Metal,24);
            V door = p-X*1.85f;
            Box(door+Y*1.764f,.245f,2.415f,1.49f,Umber);
            Box(door-X*.14f+Y*1.739f,.125f,2.25f,1.26f,Pine);
            for (int i = -3; i <= 3; ++i)
                Box(door-X*.209f+Z*(i*.176f)+Y*1.739f,.031f,2.207f,.171f,
                    Tint(Pine,.83f+Rules.Unit(island.Seed,(ulong)(13+i))*.21f));
            foreach (int s in Sides)
            {
                V rail = door-X*.232f+Y*(1.739f+s*.76f);
                Box(rail,.036f,.097f,1.26f,Iron,Metal);
                foreach (int end in Sides)
                {
                    V q = rail-X*.015f+Z*(end*.517f);
                    Spar(q,q-X*.018f,.027f,.021f,Brass,Metal,6);
                }
            }
            V handle = door-X*.24f+Z*.425f+Y*1.69f;
            Spar(handle+X*.03f,handle-X*.046f,.069f,.046f,Brass,Metal);
            Hoop(handle-X*.067f-Y*.103f,Y,Z,.111f,.019f,Iron,Metal,12);
            for (int i = 0; i < 4; i++)
            {
                V a = door-X*(.33f+i*.33f);
                float height = .61f-i*.157f;
                Box(a+Y*(height*.5f-.65f),.37f,height+1.3f,1.73f,0xb39c7f,Matte);
                Box(a+Y*(height-.04f),.39f,.081f,1.75f,0xcfb594,Matte);
            }
            V lamp = door-X*.18f+Z*.923f+Y*1.942f;
            Beam(lamp+X*.023f,lamp+X*.71f,.061f,Iron,Metal);
            Beam(lamp+X*.074f,lamp+X*.68f-Y*.326f,.047f,Iron,Metal);
            Lantern(lamp,.94f);
        }

        void Bearings(WheelMount mount)
        {
            V axis = At(mount.Axis,0), p = At(mount.Center,mount.Axle);
            V flow = V.Cross(axis,Y);
            foreach (int s in Sides)
            {
                // Keep the bracing in the bearing strip. Each post extends
                // to the surveyed bed even when one bank is much higher.
                V pin = p+axis*(s*(mount.HalfSpan+.158f));
                float fall = mount.Radius-mount.Immersion;
                V cap = pin-Y*.274f;
                float end = mount.Radius*.54f;
                Slab(cap,axis*.163f,Y*.132f,flow*(2*end+.34f),Teak);
                for (int j = -1; j <= 1; ++j)
                {
                    V post = cap+flow*(j*end);
                    float bed = island.Sample(new Point(post.X,post.Z)).Y;
                    float depth = Max(.16f,post.Y-bed+.135f);
                    Slab(post-Y*(depth*.5f),axis*.154f,Y*depth,flow*.197f,Umber);
                    V bolt = post+axis*(s*.077f);
                    Spar(bolt,bolt+axis*(s*.014f),.047f,.038f,Brass,Metal,6);
                    if (j == 0) continue;
                    V foot = post-Y*Min(depth-.055f,fall*.52f);
                    V run = cap+flow*(j*.116f)-foot;
                    Slab(foot+run*.5f,axis*.132f,V.Normalize(V.Cross(axis,run))*.117f,run,Oak);
                }
                Spar(pin-axis*.087f,pin+axis*.087f,.236f,.236f,Iron,Metal,12);
                V ring = pin+axis*(s*.074f);
                Spar(ring,ring+axis*(s*.017f),.201f,.199f,Brass,Metal,12);
            }
            foreach (Plot plot in island.Plots)
            {
                if (plot.Use != Trade.Mill) continue;
                V delta = At(plot.Walls.Center,mount.Axle)-p;
                float run = V.Dot(delta,axis);
                float projection = mount.HalfSpan+.265f;
                if (Abs(run) > projection+.052f)
                    Spar(p+axis*(System.MathF.Sign(run)*projection),p+axis*run,.143f,.143f,Teak);
                break;
            }
        }

        internal void Mill(WheelMount mount)
        {
            V axis = At(mount.Axis,0), flow = V.Cross(axis,Y), p = At(mount.Center,mount.Axle);
            float end = mount.HalfSpan+.392f;
            Spar(p-axis*end,p+axis*end,.172f,.172f,Brass,Metal,12);
            // The drive sets the absolute phase. Build the first blade at zero.
            V Ray(int i) => -Y*Cos(Tau*i/mount.Paddles)+flow*Sin(Tau*i/mount.Paddles);
            float dip = Rules.Ease(mount.Immersion/(.18f*mount.Radius));
            int felloe = Mix(Teak,0x5a3c29,.4f*dip);
            foreach (int s in Sides)
            {
                V hub = p+axis*(s*(mount.HalfSpan-.13f));
                Spar(hub-axis*.13f,hub+axis*.13f,.311f,.311f,Teak,Wood,12);
                V band = hub+axis*(s*.082f);
                Spar(band,band+axis*(s*.043f),.329f,.325f,Iron,Metal,12,false);
                for (int i = 0; i < mount.Paddles; i++)
                {
                    V a = Ray(i), b = Ray(i+1);
                    float r = mount.Radius-.194f;
                    Beam(hub+a*r,hub+b*r,.166f,felloe);
                    Beam(band+a*r,band+b*r,.048f,Brass,Metal);
                    V bolt = band+a*r+axis*(s*.017f);
                    Spar(bolt,bolt+axis*(s*.026f),.041f,.03f,Iron,Metal,6);
                    if (i%2 == 0)
                    {
                        Beam(hub,hub+a*r,.144f,Oak);
                        V ring = hub+axis*(s*.066f);
                        float inner = .57f*r;
                        Beam(ring+a*inner,ring+Ray(i+2)*inner,.075f,Umber);
                        V pin = ring+a*inner+axis*(s*.032f);
                        Spar(pin,pin+axis*(s*.022f),.041f,.037f,Brass,Metal,6);
                    }
                    if (s == 1)
                        Slab(p+a*(mount.Radius-.16f),axis*(mount.HalfSpan*2),a*.318f,
                             V.Cross(a,axis)*.07f,Mix(i%2 == 0 ? Oak : Teak,0x605139,.46f*dip));
                }
            }
        }
    }
}
