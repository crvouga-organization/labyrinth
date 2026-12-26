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
        const float PileSpan = QuayFitting.Span;
        V FirstPile(V toe, int side) => toe+X*(side*QuayFitting.Rail)+Z*QuayFitting.Toe;

        internal void Quay()
        {
            V landing = At(harbor.Landing,Harbor.Deck);
            V toe = landing-Z*harbor.PierLength;
            int boards = harbor.Bays * 10;
            float step = harbor.PierLength/boards;
            Box((landing+toe)*.5f-Y*.103f,2*Harbor.PierHalfWidth,.135f,harbor.PierLength,Umber);
            for (int i = 0; i < boards; i++)
            {
                int color = Mix(0x865d48,0xc18d60,Rules.Unit(island.Seed,(ulong)i));
                Point middle = harbor.Landing-new Point(0,harbor.PierLength-step*(i+.5f));
                Surface support = island.Sample(middle);
                float dirt = Rules.Ease((support.Y-Harbor.Deck+.42f)/.42f);
                color = Mix(color,0xbd9668,dirt*(.22f+.42f*support.Wear));
                Plank(toe+Z*(step*i),Harbor.PierHalfWidth,Harbor.PierHalfWidth,step,color,(ulong)i+122);
            }
            Apron(landing);
            foreach (int s in Sides)
            {
                V start = FirstPile(toe,s);
                const float span = PileSpan;
                Beam(start-Y*.246f, start+Z*(harbor.Bays*span)-Y*.246f,.275f,Pitch);
                for (int i = 0; i <= harbor.Bays; i++)
                {
                    V p = start+Z*(span*i);
                    V q = p+Z*span;
                    float h = QuayFitting.Head(island.Seed,s,i);
                    float bed = island.Sample(new Point(p.X,p.Z)).Y;
                    Pile(p,bed,h,s);
                    if (i >= harbor.Bays) continue;
                    Beam(p-Y*.85f,q-Y*.225f,.128f,Umber);
                    bool opening = false;
                    for (int j = 0; j < harbor.Wharf.Count; j++)
                    {
                        var stage = harbor.Wharf.House(harbor,j);
                        if (stage.Side == s && i == stage.First+1) opening = true;
                    }
                    if (opening) continue;
                    V from = p+Y*Lashing+Z*.15f, to = q+Y*Lashing-Z*.15f;
                    if (i == 1 && s == 1 || i == 3 && s == -1)
                        Net(from,to,1.065f);
                    else Headrope(from,to,.212f,.028f);
                }
                V post = start+Z*(QuayFitting.Mast(harbor, s)*span);
                Spar(post,post+Y*QuayFitting.MastHeight,QuayFitting.MastRadius,.082f,Teak);
                V arm = post+Y*QuayFitting.Yard-X*(s*QuayFitting.Inset);
                Beam(post+Y*QuayFitting.Yard+X*(s*.24f),arm,.123f,Pine);
                Beam(post+Y*2.55f,arm+X*(s*.147f),.078f,Oak);
                Lantern(arm-Y*QuayFitting.Drop,QuayFitting.LampSize);
                Spar(arm-Y*.155f,arm,.019f,.018f,Iron,Metal);
            }
            Bell(toe+new V(-1.44f,0,.37f),-X);
            var beacon = island.Port.Beacon;
            var bank = island.Sample(beacon);
            Lighthouse(At(beacon,bank.Y),bank);
        }

        const float ApronDepth = PlantSupport.ApronDepth, ApronOverlap = .012f;
        const int ApronBoards = 12;
        const float ApronStep = 2*Harbor.PierHalfWidth/ApronBoards;
        readonly float[] shoulders = new float[ApronBoards+1];

        bool OnTimber(Point at, float margin) => PlantSupport.OnTimber(harbor,at,margin);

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

        const float Lashing = .368f;

        // The Environment Agency timber guide describes pile heads and wear
        // in the splash zone. Fit the heel beneath the local bed and tar the
        // bottom of the oak through the waterline. The deck stays level.
        // https://assets.publishing.service.gov.uk/media/602bf1788fa8f5038238ea21/_Manual_on_the_use_of_timber_in_coastal_and_river_engineering_technical_report.pdf#page=207
        internal void Pile(V p, float bed, float h, int outboard)
        {
            float heel = QuayFitting.Heel(bed)-p.Y;
            float wash = Harbor.Sea-p.Y+.19f;
            const int sides = 8;
            Spar(p+Y*heel,p+Y*wash,QuayFitting.HeelRadius,QuayFitting.PileRadius,0x35312b,Wood,sides,false);
            Spar(p+Y*wash,p+Y*.012f,QuayFitting.PileRadius,.154f,0x5b4131,Wood,sides,false);
            Spar(p+Y*.012f,p+Y*(h-.131f),.154f,.157f,0x93613e,Wood,sides,false);
            // An iron collar binds the head. A short pin sits on the
            // landward side, clear of both the lamp and the line.
            Spar(p+Y*(h-.131f),p+Y*(h-.056f),.157f,.161f,0x364248,Metal,sides,false);
            Spar(p+Y*(h-.056f),p+Y*(h-.049f),.161f,.153f,0x907357,Metal,sides,false);
            Turn(p,Wood,sides,(h-.049f,.153f,Teak),(h-.022f,.154f,0x946242),(h,.131f,0xaa7650));
            V shore = -X*outboard;
            V pin = p+Y*(h-.094f)+shore*.149f;
            Spar(pin,pin+shore*.022f,.024f,.018f,0x9d7753,Metal,6);

            // Two turns and a crossing tuck at the height where each loaded
            // line leaves the post. The ends bear on the outside of the wood.
            V tie = p+Y*Lashing;
            foreach (int side in Sides)
            {
                V row = tie+Y*(side*.025f);
                int fibre = side > 0 ? Hemp : 0xb48a57;
                Spar(row-Y*.025f,row,.150f,QuayFitting.PileRadius,fibre,Cloth,sides,false);
                Spar(row,row+Y*.025f,QuayFitting.PileRadius,.150f,fibre,Cloth,sides,false);
            }
            V knot = tie+shore*.14f, crown = tie+shore*.18f;
            Spar(knot-Y*.034f-Z*.031f,knot+Y*.034f+Z*.031f,.019f,.019f,0x9d764c,Cloth,5,false);
            Spar(knot-Y*.035f+Z*.042f,crown,.021f,.021f,0xb4905a,Cloth,5,false);
            Spar(crown,knot+Y*.035f-Z*.042f,.021f,.021f,Hemp,Cloth,5,false);
        }

        // Sample the same loaded curve as the knots. Each section shares
        // corners with both neighbours, including on the inside of the sag.
        void Headrope(V from, V to, float sag, float radius, int spans = 8)
        {
            const int sides = 5;
            V across = V.Normalize(V.Cross(Y,to-from));
            int first = vertices.Count;
            for (int i = 0; i <= spans; i++)
            {
                float t = i/(float)spans;
                V p = V.Lerp(from,to,t)-Y*(4*sag*t*(1-t));
                V up = V.Normalize(V.Cross(to-from-Y*(4*sag*(1-2*t)),across));
                for (int j = 0; j < sides; j++)
                {
                    float turn = Tau*(j/(float)sides+i*.054f);
                    V n = across*Cos(turn)+up*Sin(turn);
                    Add(p+n*radius,n,j%2 == 0 ? 0xae8455 : 0xcfaf7d,Cloth);
                }
                if (i == 0) continue;
                int a = first+(i-1)*sides;
                for (int j = 0; j < sides; j++)
                {
                    int k = (j+1)%sides;
                    Face(a+j,a+k,a+k+sides); Face(a+j,a+k+sides,a+j+sides);
                }
            }
        }

        internal void Net(V left, V right, float h)
        {
            const float sag = .205f;
            Headrope(left,right,sag,.019f,12);
            V Knot(float u, float v) => V.Lerp(left,right,u)-Y*(h*v+u*(1-u)*(4*sag+.47f*v));
            float length = V.Distance(right,left);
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
                    // Bore the painted cork along the lead of the headrope.
                    V lead = V.Normalize(right-left-Y*(4*sag*(1-2*t))) * Min(1,length*.77f);
                    int paint = i%4 == 1 ? 0x9b3f28 : 0xd0ab6f;
                    Spar(q-lead*.096f,q-lead*.062f,.016f,.048f,0x715037,Wood,6,false);
                    Spar(q-lead*.062f,q+lead*.025f,.048f,.055f,paint,Wood,6,false);
                    Spar(q+lead*.025f,q+lead*.049f,.055f,.051f,0xd2bd90,Wood,6,false);
                    Spar(q+lead*.049f,q+lead*.092f,.051f,.016f,0x845937,Wood,6,false);
                }
            }
        }

        internal void Bearings(WheelMount mount)
        {
            V axis = At(mount.Axis,0), p = At(mount.Center,mount.Axle);
            V flow = V.Cross(axis,Y);
            foreach (int s in Sides)
            {
                // Keep the bracing in the bearing strip. Each post extends
                // to the surveyed bed even when one bank is much higher.
                V pin = p+axis*(s*(mount.HalfSpan+MillShaft.Journal));
                float fall = mount.Radius-mount.Immersion;
                V cap = pin-Y*(MillShaft.JournalRadius+.066f);
                float end = mount.Radius*MillShaft.FrameReach;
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
                Shell(pin-axis*.087f,pin+axis*.087f,MillShaft.JournalRadius,.18f,true);
            }
            if (island is ISettlement town) MillBearing(MillShaft.For(town));
        }

        // The iron housing and its bronze bush stay put while the timber
        // turns with the wheel. Both annular faces leave the journal clear.
        void Shell(V a, V b, float radius, float bore, bool seated = false)
        {
            V axis = V.Normalize(b-a), cross = V.Cross(axis,Y), prior = Y;
            // A flat iron shoe carries the round bush on the timber cap.
            if (seated)
                Slab((a+b)*.5f-Y*(radius-.017f),(b-a)*.93f,Y*.034f,cross*.287f,Iron,Metal);
            for (int i = 1; i <= 12; i++)
            {
                float angle = Tau*i/12;
                V next = i == 12 ? Y : Y*Cos(angle)+cross*Sin(angle);
                Panel(a+prior*radius,b+prior*radius,b+next*radius,a+next*radius,prior+next,Iron,Metal);
                Panel(a+prior*bore,b+prior*bore,b+next*bore,a+next*bore,-prior-next,Pitch,Metal);
                foreach (int s in Sides)
                {
                    V at = s < 0 ? a : b;
                    float rim = bore+.023f;
                    Panel(at+prior*radius,at+next*radius,at+next*rim,at+prior*rim,axis*s,Iron,Metal);
                    Panel(at+prior*rim,at+next*rim,at+next*bore,at+prior*bore,axis*s,Brass,Metal);
                }
                prior = next;
            }
        }

        internal V MillBearing(V start, V end, V axis, Residence home, Block room) =>
            MillBearing(new MillShaft(new Point(start.X,start.Z),end.Y,new Point(axis.X,axis.Z),room,
                home.Door,home.Outward,home.Bed,home.Floor));

        internal V MillBearing(MillShaft shaft)
        {
            V tip = At(shaft.Tip,shaft.Axle);
            if (!shaft.Connected) return tip;
            V axis = At(shaft.Axis,0), wall = At(shaft.Wall,shaft.Axle);
            Shell(wall-axis*MillShaft.Outside,wall+axis*shaft.Inset,
                  MillShaft.SleeveRadius,.151f);
            if (!shaft.Bearing) return tip;

            V cross = V.Cross(axis,Y), pin = wall+axis*MillShaft.Pin;
            // Both feet and the heels of the diagonal braces rest on
            // sleepers. The cap bears the bottom flat of the split housing.
            const float cap = .107f;
            float floor = shaft.Axle-shaft.Floor, height = floor-MillShaft.BearingRadius-cap;
            Slab(pin-Y*(MillShaft.BearingRadius+cap*.5f),axis*.273f,Y*cap,cross*.712f,Umber);
            foreach (int s in Sides)
            {
                V foot = pin+cross*(s*.251f)-Y*floor;
                V heel = foot-axis*.363f;
                Slab(foot-axis*.136f+Y*.052f,axis*.638f,Y*.104f,cross*.182f,0x67503b);
                Slab(foot+Y*((height+.104f)*.5f),axis*.184f,Y*(height-.104f),cross*.151f,Teak);
                Beam(heel+Y*.092f,foot+Y*(height-.028f),.079f,Umber);
                V bolt = foot+Y*(height+cap*.5f)+axis*.135f;
                Spar(bolt,bolt+axis*.016f,.032f,.029f,Brass,Metal,6);
            }
            Shell(pin-axis*.131f,pin+axis*.131f,MillShaft.BearingRadius,.151f,true);
            return tip;
        }

        internal void Mill(WheelMount mount)
        {
            V axis = At(mount.Axis,0), flow = V.Cross(axis,Y), p = At(mount.Center,mount.Axle);
            float end = mount.HalfSpan+MillShaft.Projection;
            Spar(p-axis*end,p+axis*end,.172f,.172f,Brass,Metal,12);
            if (island is ISettlement town)
            {
                MillShaft shaft = MillShaft.For(town);
                if (shaft.Connected)
                    Spar(At(shaft.Start,shaft.Axle),At(shaft.Tip,shaft.Axle),
                         MillShaft.Radius,MillShaft.Radius,Teak);
            }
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
