using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    public static partial class District
    {
        public const float LeverPivot = .126f;

        public const float TransferInset = .65f, TransferHeight = 1.45f, TransferBack = .55f;
        public const float TransferRadius = .322f, TransferAxle = .054f;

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
        // The slide occupies the existing strip from the back edge of the
        // stone to the near lip of the pan. Both brass runners are flush.
        internal void Bearings(in Works works)
        {
            if (works.Lock.HalfWidth > 0)
            {
                Point d = works.Pan - works.Ballast;
                float length = Foundations.RunnerLength(d.Length);
                V along = At(d.Unit,0), right = At(d.Unit.Right,0);
                V top = At(works.Pan,works.Lock.Base+Foundations.Lip) -
                        along*(Foundations.PanHalf + length*.5f);
                Slab(top-Y*.087f,right*(2*Foundations.RunnerHalf),Y*.146f,along*length,0x454e42,Matte);
                int sleepers = (int)Ceiling(length/.52f);
                for (int i = 0; i < sleepers; i++)
                {
                    V tie = top+along*(length*((i+.5f)/sleepers-.5f));
                    Slab(tie-Y*.019f,right*(2*Foundations.RunnerHalf),Y*.024f,
                         along*(length/sleepers-.028f),i%3 == 0 ? Umber : Pitch);
                }
                foreach (int side in Sides)
                {
                    V rail = top+right*(side*Foundations.BallastHalf*.61f);
                    Slab(rail-Y*.012f,right*.137f,Y*.022f,along*length,Iron,Metal);
                    Slab(rail-Y*.005f,right*.074f,Y*.01f,along*length,Brass,Metal);
                }
            }
            if (works.Sluice.HalfWidth > 0)
            {
                V pivot = Ground(works.Latch)+Y*District.LeverPivot;
                V across = At(works.Sluice.Outward.Right,0), away = At(works.Sluice.Outward,0);
                Slab(pivot-Y*.159f+away*.184f,across*.55f,Y*.126f,away*.73f,Iron,Metal);
                foreach (int side in Sides)
                {
                    V pin = pivot+across*(.145f*side);
                    Slab(pin-Y*.052f,across*.052f,Y*.21f,away*.149f,Jade,Metal);
                    Spar(pin,pin+across*(.043f*side),.046f,.038f,Brass,Metal);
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
