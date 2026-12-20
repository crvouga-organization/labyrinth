using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    public static partial class District
    {
        public const float LeverPivot = .126f, LiftDrum = .205f, LowerTie = .29f;
        public const float SkidOffset = Foundations.BallastHalf*.61f;
        public const int PolishedIron = 0xa57c53;
        public static int Sleepers(float length) => (int)Ceiling(length/.52f);

        public const float TransferInset = .65f, TransferHeight = 1.45f, TransferBack = .55f;
        public const float TransferRadius = .322f, TransferAxle = .054f, TransferDrum = .286f;

        // Only the layered masonry has recessed bearing seats. Issued
        // charts without an atlas retain solid arch rings over the guides.
        public static bool HasGuideSockets(IIsland island) => island is ILayeredIsland { Atlas: { } };

        public static Point TransferPin(Portal gate, int side, int face) =>
            gate.Along(face * TransferBack) + gate.Outward.Right * (side * (gate.HalfWidth + TransferInset));

        // Follow the inboard tangent. The release pays down on one face,
        // the opposite face takes up. A metre wound is a metre paid.
        public static float TransferAngle(float lift, int side) => -side * lift / TransferDrum;

        // The release faces the weighing bed. Its mate faces the loaded
        // return on the jamb nearer the lock. Signs are in portal space.
        public static bool TransferSeat(in Works works, Portal gate, out int side, out int face)
        {
            side = face = 0;
            if (gate.HalfWidth <= 0 || works.Lock.HalfWidth <= 0 || works.Shortcut.HalfWidth <= 0)
                return false;
            if (gate.Center.Equals(works.Lock.Center)) face = -1;
            else if (gate.Center.Equals(works.Shortcut.Center)) face = 1;
            else return false;
            Point toward = face < 0 ? works.Pan : works.Lock.Center;
            side = (toward - gate.Center).Dot(gate.Outward.Right) < 0 ? -1 : 1;
            return true;
        }
    }

    internal sealed partial class Workshop
    {
        // Linkages disappear under a cover at the foot of the nearer
        // jamb. The return rod turns on a bell crank outside the throat.
        // Keep even the inspection slots flush with the actual bed.
        void RodCover(Portal gate, Point origin, float half, bool back = false)
        {
            Point d = gate.Outward;
            float across = (origin - gate.Center).Dot(d.Right);
            Point toe = gate.Center + d.Right * ((across < 0 ? -1 : 1) * (gate.HalfWidth + .35f));
            float face = back ? 1 : -1;
            Point end = toe + d * (face * (Stonework.Thickness * .5f - .058f));
            // Make the end captive beneath the edge of the platform.
            Point start = origin - d * (face * (back ? half : half-.025f));
            if (!back) { RodSpan(start,end); return; }

            Point corner = toe + d * Max((start - gate.Center).Dot(d), Stonework.Thickness + .19f);
            RodSpan(start,corner - (corner - start).Unit * .134f);
            RodSpan(corner - d * .134f,end);
            // The cap follows the grade too. It laps the straight sections
            // on each side of the elbow but never rises over the lip.
            V hub = OnBed(corner,.010f);
            V Rim(int i, float radius) =>
                OnBed(corner + Horizontal(Rad(i * Tau / 12)) * radius,.010f);
            for (int i = 0; i < 12; i++)
            {
                V a = Rim(i,.249f), b = Rim(i+1,.249f);
                V p = Rim(i,.066f), q = Rim(i+1,.066f);
                Inlay(a,b,p,0x424239);
                Inlay(b,p,q,0x5e715d);
                Inlay(p,q,hub,0xb38357);
            }
        }

        // A cover can bridge a crease even if its four corners touch the
        // paving. Check where its edges cross the half-metre bed triangles,
        // including their NW-SE diagonals. Split only where the grade would
        // expose the underside or lift the face above the bearing.
        void Inlay(V a, V b, V c, int color, int depth = 0)
        {
            bool Bend(V u, V v, V axis, out V middle)
            {
                middle = default;
                float from = V.Dot(u,axis), to = V.Dot(v,axis);
                const float cell = Foundations.Cell;
                float first = cell * (Floor(Min(from,to)/cell)+1);
                for (float line = first; line < Max(from,to); line += cell)
                {
                    float t = (line-from)/(to-from);
                    V point = u + (v-u)*t;
                    float bed = StoneBed(Horizontal(point));
                    float rise = point.Y - bed;
                    if (rise >= .001f && rise <= Foundations.Lip-.0005f) continue;
                    float lo = u.Y - StoneBed(Horizontal(u));
                    float hi = v.Y - StoneBed(Horizontal(v));
                    middle = new V(point.X,bed+lo+(hi-lo)*t,point.Z);
                    return true;
                }
                return false;
            }
            bool Split(V u, V v, V w)
            {
                if (!Bend(u,v,X,out V mid) && !Bend(u,v,Z,out mid) && !Bend(u,v,X+Z,out mid)) return false;
                Inlay(u,mid,w,color,depth+1);
                Inlay(mid,v,w,color,depth+1);
                return true;
            }
            if (depth < 6 && (Split(a,b,c) || Split(b,c,a) || Split(c,a,b))) return;
            Tri(a,b,c,Y,color,Metal);
        }

        void RodSpan(Point start, Point end)
        {
            Point run = end - start;
            if (run.Length < .03f) return;
            Point right = run.Unit.Right;
            int bays = (int)Ceiling(run.Length / .29f);
            for (int i = 0; i < bays; i++)
            {
                Point a = start + run * (i / (float)bays);
                Point b = start + run * ((i + 1) / (float)bays);
                var ground = island.Sample((a+b)*.5f);
                int metal = Mix(0x885535,0x385747,ground.Moisture);
                int rod = Mix(0xb4834e,0x7f8a6d,ground.Moisture);
                int iron = ground.Depth > 0 ? 0x273830 : 0x484039;
                void Strip(float l, float r, float left, float rightY, int color, float to = 1)
                {
                    Point c = a + (b-a)*to;
                    V p = OnBed(a+right*l,left), q = OnBed(a+right*r,rightY);
                    V s = OnBed(c+right*r,rightY), t = OnBed(c+right*l,left);
                    Inlay(p,q,s,color);
                    Inlay(s,t,p,color);
                }
                Strip(-.166f,.166f,.003f,.003f,0x201e1b);
                Strip(-.025f,.025f,.006f,.006f,iron);
                foreach (int side in Sides)
                {
                    Strip(.047f*side,.068f*side,.004f,.008f,rod);
                    Strip(.068f*side,.09f*side,.008f,.004f,metal);
                    Strip(.108f*side,.149f*side,.008f,.008f,metal);
                    Strip(.149f*side,.19f*side,.008f,.003f,iron);
                }
                if (i % 2 == 0)
                    Strip(-.179f,.179f,.0095f,.0095f,iron,.42f);
            }
        }

        internal void Bearings(in Works works)
        {
            BearingBeds(works);
            LinkCovers(works);
        }

        internal void LinkCovers(in Works works)
        {
            if (works.Lock.HalfWidth > 0) RodCover(works.Lock,works.Pan,Foundations.PanHalf);
            if (works.Sluice.HalfWidth > 0)
            {
                RodCover(works.Sluice,works.Plate,Foundations.PlateHalf);
                RodCover(works.Sluice,works.Latch,.14f,back:true);
            }
        }

        internal void BearingBeds(in Works works)
        {
            // Embedded sleepers, nails and skids show only their faces.
            void FacePlate(V p, V across, V along, int color, int material = Metal)
            {
                V u = across*.5f, v = along*.5f;
                Panel(p-u-v,p-u+v,p+u+v,p+u-v,Y,color,material);
            }

            if (works.Lock.HalfWidth > 0)
            {
                Point d = works.Pan - works.Ballast;
                float length = Foundations.RunnerLength(d.Length);
                V along = At(d.Unit,0), right = At(d.Unit.Right,0);
                V top = At(works.Pan,works.Lock.Base+Foundations.Lip) -
                        along*(Foundations.PanHalf + length*.5f);
                V span = right*(2*Foundations.RunnerHalf);
                FacePlate(top-Y*.011f,span,along*length,0x29312c,Matte);
                int sleepers = District.Sleepers(length);
                float pitch = length/sleepers;
                for (int i = 0; i < sleepers; i++)
                {
                    V tie = top+along*(pitch*(i+.5f)-length*.5f);
                    Point p = new Point(tie.X, tie.Z);
                    var soil = island.Sample(p);
                    int oak = Mix(0x805434,0x443628,soil.Moisture);
                    FacePlate(tie-Y*.004f,span,along*(pitch-.016f),
                        Tint(oak,.89f+.15f*Abs(Sin(i*1.78f))),Wood);
                    foreach (int side in Sides)
                    {
                        V staple = tie+right*(side*District.SkidOffset);
                        V pin = staple+right*(side*.132f);
                        FacePlate(staple-Y*.002f,right*.354f,along*.124f,0x3c4a42);
                        FacePlate(pin,(right+along)*.025f,(along-right)*.025f,0xcb925c);
                    }
                }
                foreach (int side in Sides)
                {
                    V rail = top+right*(side*District.SkidOffset);
                    FacePlate(rail,right*.069f,along*length,District.PolishedIron);
                    foreach (int edge in Sides)
                        FacePlate(rail+right*(edge*.049f)-Y*.0007f,
                            right*(edge*.029f)-Y*.0014f,along*length,0x383831);
                }
            }
            if (works.Sluice.HalfWidth > 0)
            {
                V pivot = Ground(works.Latch)+Y*District.LeverPivot;
                V across = At(works.Sluice.Outward.Right,0), away = At(works.Sluice.Outward,0);
                V foot = pivot - Y*District.LeverPivot;
                Slab(foot-Y*.046f+away*.184f,across*.558f,Y*.114f,away*.735f,0x2a302b,Metal);
                // Two narrow keepers guide the drawbar below the crank.
                foreach (float distance in new[] { -.099f, .144f })
                {
                    V guide = foot + away*distance;
                    Slab(guide+Y*.046f, across*.121f, Y*.021f, away*.045f, 0x927047, Metal);
                    foreach (int side in Sides)
                        Slab(guide+Y*.027f+across*(side*.046f), across*.023f, Y*.043f,
                             away*.043f, 0x41504a, Metal);
                }
                foreach (int side in Sides)
                {
                    V pin = pivot+across*(.156f*side);
                    Slab(pin-Y*.052f,across*.052f,Y*.21f,away*.149f,0x426855,Metal);
                    Spar(pin,pin+across*(.056f*side),.063f,.041f,Brass,Metal,6);
                    V bar = foot + across*(.24f*side) + Y*.023f;
                    V start = bar-away*.172f, end = bar+away*.544f;
                    V u = across*.032f, baseY = Y*.026f;
                    FacePlate((start+end)*.5f,u*2,end-start,0x896444);
                    foreach (int edge in Sides)
                    {
                        V a = start+u*edge, b = end+u*edge;
                        V cap = edge < 0 ? start : end;
                        Panel(a,b,b-baseY,a-baseY,across*edge,0x514336,Metal);
                        Panel(cap-u,cap+u,cap+u-baseY,cap-u-baseY,away*edge,0x514336,Metal);
                    }
                    foreach (float x in new[] { -.12f,.48f })
                        FacePlate(bar+away*x+Y*.002f,across*.042f,away*.042f,0xddb071);
                }
            }
        }

        // A pair of arch rings leaves a slot between them for the rising leaf.
        // The springers, guide channels and plinths all bear outside the clear span.
        void Gatehouse(Portal gate, bool entrance, bool inner)
        {
            if (gate.HalfWidth <= 0) return;
            Point origin = gate.Center;
            GateSize leaf = entrance ? GateSize.Outer : inner ? GateSize.Sluice : GateSize.Grille;
            float clearance = gate.HalfWidth, slot = leaf.HalfDepth + .04f;
            float front = entrance ? 1.28f : .985f;
            float spring = entrance ? 3.36f : inner ? 2.62f : 2.93f;
            float arch = inner ? 1.27f : 1.48f;
            float header = spring + arch + .86f;
            V foot = At(origin,gate.Base);
            V u = At(gate.Outward.Right,0), forward = At(gate.Outward,0);
            var site = island.Sample(origin);
            int stone = Mix(0xb99971,0x788679,.23f + site.Moisture*.52f);
            int pale = Mix(stone,0xeec486,.49f), baseStone = Mix(stone,0x3f503d,.52f);
            ulong key = BlockKey(origin);
            foreach (int side in Sides)
            {
                V outwards = u*side;
                V heel = foot + outwards*(clearance+.53f);
                Slab(heel + Y*((header-.38f)*.5f),u*.922f,Y*(header+.38f),forward*(2*front-.14f),baseStone,Matte);
                Slab(heel + Y*.124f + outwards*.126f,u*1.29f,Y*.51f,forward*(2*front+.32f),baseStone,Matte);
                Slab(heel + Y*.441f + outwards*.09f,u*1.212f,Y*.124f,forward*(2*front+.25f),Tint(stone,.78f),Matte);
                Slab(heel + Y*(spring-.24f) + outwards*.068f,u*1.17f,Y*.16f,forward*(2*front+.17f),stone,Matte);
                Slab(heel + Y*(spring-.077f) + outwards*.15f,u*1.345f,Y*.177f,forward*(2*front+.33f),pale,Matte);
                Slab(heel + Y*(header+.03f),u*1.43f,Y*.37f,forward*(2*front+.44f),stone,Matte);
                // Dress the inside of the jamb up to the spring. The wall
                // end is rebated behind it. Even the most projecting arris
                // sits behind the two iron guides and outside the clear span.
                float jamb = front-.07f;
                V reveal = foot+outwards*(clearance+.064f)-forward*jamb+Y*.5f;
                for (int row = 0; row < 5; row++)
                {
                    float height = (spring-.5f)/5;
                    ulong id = Rules.Stream(key,(ulong)(row+60+7*side));
                    int tint = Mix(baseStone,stone,.13f+.14f*row);
                    float width = jamb*(.71f+.49f*Rules.Unit(id,1));
                    V seat = reveal+Y*(height*row);
                    Ashlar(seat,forward,-outwards,width,height,tint,id);
                    Ashlar(seat+forward*width,forward,-outwards,2*jamb-width,height,
                           Tint(tint,.85f+.28f*Rules.Unit(id,2)),Rules.Stream(id,7));
                }
                foreach (int face in Sides)
                {
                    V n = forward*face;
                    V guide = foot + outwards*(clearance+.039f) + n*(slot+.036f);
                    // A rubbed strip runs all the way down the channel. Back it
                    // with iron let into the stone. The projecting fasteners
                    // must remain outside the swept section of the shutter.
                    Slab(guide+Y*(spring*.5f),u*.069f,Y*spring,n*.095f,0x3a433f,Metal);
                    Slab(guide-outwards*.032f+n*.025f+Y*(spring*.5f),u*.011f,Y*spring,n*.034f,0x9f6c47,Metal);
                    Slab(guide+outwards*.051f+Y*.131f,u*.165f,Y*.262f,n*.169f,0x65503a,Metal);
                    Slab(guide+outwards*.057f+Y*.286f,u*.182f,Y*.049f,n*.175f,0x645c43,Metal);
                    float joint = (spring-.64f)/5;
                    for (int row = 0; row < 5; row++)
                    {
                        float h = .5f + joint*row;
                        V p = heel + n*(front-.056f) + Y*h;
                        int c = Mix(baseStone,stone,.28f+.16f*row);
                        ulong id = Rules.Stream(key,(ulong)(row + 9 + side*7 + face));
                        Ashlar(p-outwards*.52f,outwards,n,1.14f,joint,Tint(c,.83f+.29f*Rules.Unit(id,9)),id,pier:true);
                        if (row == 1 || row == 4)
                        {
                            V staple = guide + Y*(h+joint*.48f);
                            Slab(staple+outwards*.023f,u*.103f,Y*.113f,n*.179f,0x73513a,Metal);
                            V pin = staple + n*.047f;
                            Spar(pin-outwards*.017f,pin-outwards*.037f,.032f,.025f,0x9f7c52,Metal,6);
                        }
                    }
                    // A recessed vertical flute and worn fillets carry the thrust
                    // down to the broader foot without narrowing the doorway.
                    V pier = heel + n*front + Y*.504f;
                    float fluted = spring-.84f;
                    Slab(pier+Y*(fluted*.5f),u*.43f,Y*fluted,n*.124f,Tint(stone,.72f),Matte);
                    foreach (int s in Sides)
                    {
                        V rib = pier + u*(.236f*s) + n*.065f;
                        Spar(rib,rib+Y*fluted,.066f,.058f,Tint(pale,.88f),Matte,6,false);
                    }
                    Slab(pier+Y*.094f+n*.045f,u*.69f,Y*.188f,n*.16f,stone,Matte);
                    Slab(pier+Y*(fluted-.069f)+n*.045f,u*.59f,Y*.136f,n*.151f,pale,Matte);
                    V mark = pier + Y*(.79f*fluted) + n*.066f;
                    Relief(mark,u,n,.161f,stone,pale);
                    JointGrowth(heel+outwards*.422f+n*(front+.08f)+Y*(.441f+.124f*.5f),u,n,
                                Rules.Stream(key,(ulong)(20+side*3+face)),site,baseStone);
                }
            }
            foreach (int face in Sides)
            {
                V n = forward*face;
                V center = foot + n*front;
                V root = center + Y*spring;
                float deep = front-slot;
                const int pieces = 13;
                V Arc(float a, float r) => root + u*(Cos(a)*(clearance+r)) + Y*(Sin(a)*(arch+r));
                float Joint(int j) => PI*(j+(j == 0 || j == pieces ? 0 :
                    .19f*(Rules.Unit(key,(ulong)j+174)-.5f)))/pieces;
                // Mortared spandrels just behind individually tapered voussoirs.
                for (int i = 0; i < pieces; i++)
                {
                    float a = Joint(i), b = Joint(i+1);
                    bool keystone = i == pieces/2;
                    ulong id = Rules.Stream(key,(ulong)i+41);
                    V p = Arc(a,0), q = Arc(b,0);
                    V r = Arc(b,.55f), s = Arc(a,.55f);
                    int color = keystone ? pale : Tint(stone,.88f+.25f*Rules.Unit(id,2));
                    V reveal = n*(keystone ? .212f : .086f+.052f*Rules.Unit(id,3));
                    float loss = keystone ? 0 : .13f*Rules.Unit(id,4);
                    V x = V.Lerp(p,q,.024f+loss) + reveal, y = V.Lerp(q,p,.046f) + reveal;
                    V z = V.Lerp(r,s,.033f+loss*.48f) + reveal, w = V.Lerp(s,r,.033f) + reveal;
                    Panel(p-n*deep,q-n*deep,q,p,-Y,baseStone,Matte,stone);
                    Panel(p,q,y,x,-Y,Tint(color,.53f),Matte,Tint(color,.83f));
                    Panel(q,r,z,y,n,baseStone,Matte,color);
                    Panel(p,s,w,x,n,baseStone,Matte,color);
                    Panel(r,s,w,z,Y,Tint(color,.69f),Matte,pale);
                    Panel(x,y,z,w,n,Tint(color,.83f),Matte,color);
                    V capL = s + Y*(header+gate.Base-s.Y), capR = r + Y*(header+gate.Base-r.Y);
                    Panel(s,r,capR,capL,n,Tint(stone,.68f),Matte,Tint(stone,.93f));
                    // The rising shutter leaves the rear of each spandrel
                    // visible from the other side. Close the rear face right
                    // up to the intrados, leaving the actual slot clear.
                    V innerL = p-n*deep, innerR = q-n*deep;
                    V highL = innerL+Y*(header+gate.Base-p.Y), highR = innerR+Y*(header+gate.Base-q.Y);
                    Panel(innerL,innerR,highR,highL,-n,Tint(baseStone,.79f),Matte,baseStone);
                    if (keystone) Relief((x+y+z+w)*.25f,u,n,.185f,baseStone,stone);
                }
                Slab(center+Y*(header-.13f)-n*(deep*.5f),u*(2*clearance+2.43f),
                     Y*.21f,n*(deep+.25f),baseStone,Matte);
                Slab(center+Y*(header+.127f)-n*(deep*.5f),u*(2*clearance+2.69f),
                     Y*.32f,n*(deep+.415f),stone,Matte);
                V lip = center+Y*(header+.287f)+n*.255f;
                // Each coping stone returns over the top of the lintel.
                // Suspend the vines from surviving corners of the two end stones.
                float length = 2*clearance+2.81f;
                int count = 2*(int)Ceiling(length*.57f)+1;
                for (int i = 0; i < count; i++)
                {
                    ulong id = Rules.Stream(key,(ulong)(200+face*32+i));
                    float x = length*(i/(float)count-.5f);
                    float w = length/count-.009f;
                    float h = .064f+.064f*Rules.Unit(id,3);
                    float depth = deep+.51f-.018f*Rules.Unit(id,4);
                    V frontEdge = lip+u*(x+.0045f)-n*(deep+.51f-depth);
                    int cap = Mix(pale,0x646749,.57f*Rules.Unit(id,5));
                    Slab(frontEdge+u*(w*.5f)+Y*(h*.5f)-n*(depth*.5f),u*w,Y*h,n*depth,cap,Matte);
                    if (i == 0 || i+1 == count)
                    {
                        V rootAt = frontEdge+u*(w*(.17f+.66f*Rules.Unit(id,6)))+Y*h;
                        HangingVine(rootAt,i == 0 ? -u : u,n,id);
                    }
                }
                for (int i = -7; i <= 7; i++)
                {
                    ulong id = Rules.Stream(key,(ulong)(321+face*20+i));
                    float remnant = Rules.Unit(id,1);
                    if (remnant < .07f+.14f*site.Moisture) continue;
                    float height = .068f+.127f*Rules.Ease(remnant*1.66f);
                    V tooth = center + u*(i*clearance/6.4f) + n*.14f + Y*(header-height*.27f);
                    Slab(tooth,u*(.124f+.05f*Rules.Unit(id,2)),Y*height,n*.151f,Tint(stone,1.12f),Matte);
                }
            }
        }

        // The same carved water-leaf appears in the keystone and the pier heads.
        void Relief(V center, V u, V n, float radius, int bed, int vein)
        {
            V hub = center + n*.028f;
            for (int i = 0; i < 8; i++)
            {
                float angle = i*Tau/8;
                V ray = u*Sin(angle) + Y*Cos(angle);
                V side = (u*Cos(angle) - Y*Sin(angle))*(radius*.229f);
                V tip = center + ray*radius;
                V mid = center + ray*(radius*.54f) + n*.011f;
                V ridge = mid + n*.036f;
                Tri(hub,mid-side,ridge,n,bed,Matte,vein);
                Tri(mid-side,tip,ridge,n,bed,Matte,vein);
                Tri(tip,mid+side,ridge,n,vein);
                Tri(mid+side,hub,ridge,n,vein);
            }
        }
    }
}
