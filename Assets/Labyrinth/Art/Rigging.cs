using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // The schooner is baked in world space. The launch moves as one local
    // frame. Locate the free cloth from the same hoists in those two frames.
    public readonly struct Pennants
    {
        internal static readonly V Fore = new V(0,0,.85f), Main = new V(0,0,-4.65f);
        internal static readonly V Boat = new V(-1.12f,0,-3.15f);
        internal const float ForeHeight = 11.95f, MainHeight = 14.15f;
        internal const float BoatHeight = 6.07f, BoatScale = .68f;
        internal static V Rake(float h) => new V(0,h,-Max(0,h-1.9f)*.052f);

        internal static V Hem(float t, float h) =>
            new V(2.26f*t,-.56f*h-.28f*t+.073f*Sin(t*2*PI),.18f*Sin(8*t)-.34f*t);

        readonly V fore, main, boat;
        public Pennants(Harbor harbor)
        {
            var hull = new V(harbor.Ship.X,Harbor.Deck,harbor.Ship.Z);
            fore = hull+Fore+Rake(ForeHeight);
            main = hull+Main+Rake(MainHeight);
            boat = Boat+V.UnitY*(Harbor.Deck+BoatHeight);
        }

        // Recover the distance along a hem once during upload. Check the
        // actual folds so a stay, yard lashing or coil cannot move with it.
        public byte Flex(in Vertex v, byte group)
        {
            if (v.Material != 3 || group > 1) return 0;
            V p = new V(v.X,v.Y,v.Z);
            V d = group == 1 ? (p-boat)/BoatScale : p-(p.Y > main.Y-1 ? main : fore);
            if (d.X <= .001f || d.X > 2.261f || d.Y < -.95f || d.Y > .1f) return 0;
            float t = Min(1,d.X/2.26f);
            V top = Hem(t,0);
            if (Abs(d.Z-top.Z) > .001f) return 0;
            float row = (top.Y-d.Y)/.28f;
            if (row < -.005f || row > 2.005f || Abs(row-Round(row)) > .005f) return 0;
            return (byte)Round(t*255);
        }
    }

    internal sealed partial class Workshop
    {
        void Rig(V foot, float height, int dye, float stay)
        {
            V mast(float h) => foot+Pennants.Rake(h);
            V head = mast(height), collar = mast(.754f*height);
            Spar(foot,collar,.213f,.126f,Oak,Wood,12);
            Spar(collar,head,.127f,.061f,Teak,Wood,10);
            Turn(foot,Metal,12,(0,.25f,Pine),(.24f,.245f,Pine),(.3f,.239f,Brass));
            for (int i = 0; i < 5; i++)
                Hoop(foot+Y*(.73f+i*.049f),X,Z,.223f,.025f,Hemp,Cloth,16);
            for (int i = 0; i < 4; i++)
            {
                float y = .53f+.83f*i;
                Spar(mast(y),mast(y+.075f),.224f-.005f*i,.217f-.005f*i,Brass,Metal,12);
            }
            Spar(collar-Y*.18f,collar+Y*.18f,.195f,.173f,dye);
            Beam(collar-X*1.28f,collar+X*1.28f,.127f,Pine);
            V o = At(harbor.Ship,Harbor.Deck);
            foreach (int s in Sides)
            {
                V tip = collar+X*(1.22f*s);
                Beam(collar-Y*.63f,tip,.084f,Teak);
                Cord(head-Y*.42f,tip,.045f,.02f);
                Cord(head-Y*1.21f,o+new V((Harbor.Beam(stay)-.084f)*s,.89f,stay),.083f,.025f,Tar);
                V Pin(int i)
                {
                    float z = foot.Z-o.Z-1.39f+i*1.15f;
                    return o+new V((Harbor.Beam(z)-.08f)*s,.93f,z);
                }
                for (int i = 0; i < 3; i++)
                {
                    V a = Pin(i), b = V.Lerp(a,collar,.055f);
                    Spar(a,collar,.028f,.018f,Tar,Rope,5,false);
                    V axis = V.Normalize(b-a);
                    Spar(b-axis*.185f,b+axis*.054f,.076f,.091f,Teak);
                    Spar(b-axis*.099f,b-axis*.031f,.088f,.095f,Brass,Metal);
                }
                for (int i = 2; i < 18; i++)
                {
                    float t = i*.042f;
                    Cord(V.Lerp(Pin(0),collar,t),V.Lerp(Pin(2),collar,t),.023f,.013f,Hemp,3);
                }
            }
            // Load the four boundary curves from the same spar positions as the lines.
            V Sail(float u, float v)
            {
                V boom = mast(height*.246f)+new V(.64f,.37f,-4.35f)*u;
                V gaff = mast(height*.529f)+new V(.52f,2.32f,-3.52f)*u;
                float load = Sin(PI*u)*Sin(PI*v);
                // The leech and both spars hold their original four curves.
                // Wrinkles leave the loaded corners and flatten in the belly.
                float crease = Sin(Tau*(4*u+.31f*v))*(.059f-.038f*load) +
                               .027f*Sin(Tau*(u+3*v))*(1-load);
                return V.Lerp(boom,gaff,v)+new V(.66f+crease,-.19f,0)*load;
            }
            for (int edge = 0; edge <= 1; edge++)
            {
                V a = Sail(0,edge), b = Sail(1,edge);
                V run = V.Normalize(b-a);
                Spar(a,b+run*.17f,.106f,.071f,Teak,Wood,9);
                for (int k = 1; k <= 5; k++)
                {
                    V q = V.Lerp(a,b,k*.18f);
                    Spar(q-run*.044f,q+run*.044f,.113f,.113f,Hemp,Cloth);
                }
            }
            Cord(head-Y*.6f,Sail(1,1),.073f,.023f);
            Cord(collar,Sail(.53f,1),.047f,.017f,Tar);
            Cord(Sail(1,0),Sail(1,1),0,.026f,Hemp,1);
            // Share corners within a bolt so both billow and woven light are
            // continuous. All reef bands and seams run with the actual cloth.
            // A pair of close samples on either side keeps the reef stripe
            // crisp without adding another translucent layer.
            const int cols = 28;
            float Width(int j) => j switch
            {
                0 => 0, 1 => .023f, 2 => .026f, 26 => .974f, 27 => .977f, 28 => 1,
                _ => (j-2)/24f
            };
            float[] cuts =
            {
                0,.021f,.024f,.0625f,.125f,.166f,.169f,.201f,.204f,.216f,.219f,.25f,.3125f,
                .375f,.4375f,.5f,.5625f,.625f,.6875f,.75f,.8125f,.875f,.9375f,.976f,.979f,1
            };
            int rows = cuts.Length-1;
            foreach (int side in Sides)
            {
                for (int j = 0; j <= cols; ++j)
                for (int k = 0; k <= rows; ++k)
                {
                    float u = Width(j), v = cuts[k];
                    V du = Sail(u+.001f,v)-Sail(u-.001f,v);
                    V dv = Sail(u,v+.001f)-Sail(u,v-.001f);
                    V normal = V.Normalize(V.Cross(du,dv))*side;
                    int cloth = ((j-2)/3)%2 == 0 ? 0xe5d1a9 : 0xd9c09a;
                    if (j < 2 || j > cols-2 || k < 2 || k > rows-2 || k == 6 || k == 7) cloth = Mix(dye,0x9a8d76,.40f);
                    else if (k == 8 || k == 9) cloth = Mix(cloth,Gold,.72f);
                    int color = Tint(cloth,((j-2)%3 == 0 ? .924f : 1)*(.88f+.12f*v));
                    int a = Add(Sail(u,v),normal,color,Cloth);
                    if (j == 0 || k == 0) continue;
                    int b = a-1, c = a-rows-2, d = a-rows-1;
                    if (side < 0) { Face(c,d,a); Face(c,a,b); }
                    else { Face(c,b,a); Face(c,a,d); }
                }
                for (int k = 3; k < 24; k += 3)
                {
                    V at = Sail(k/24f,.185f)+X*(side*.002f);
                    V tail = at-Y*.176f+Z*((k%5-2)*.018f)+X*(side*.064f);
                    Spar(at,tail,.008f,.006f,Hemp,Cloth,4,false);
                }
            }
            Pennant(head,1,dye);
        }

        void Pennant(V top, float size, int color)
        {
            V Hem(int i, float h)
            {
                float t = (i/14f)*(1-.29f*(1-Abs(2*h-1)));
                return top+Pennants.Hem(t,h)*size;
            }
            for (int i = 0; i < 14; i++)
            for (int j = 0; j < 2; j++)
            foreach (int s in Sides)
            {
                // The fly has flogged itself to rags.
                if (i == 13 && j == 1) continue;
                float v = j*.5f;
                int c = Mix(i == 2 || i == 3 ? Gold : color,0xa39a86,.34f+.02f*i);
                if (i > 9) c = Tint(c,1-.045f*(i-9));
                Panel(Hem(i,v),Hem(i+1,v),Hem(i+1,v+.5f),Hem(i,v+.5f),Z*s,c,Cloth,Tint(c,.84f));
            }
        }

        void Cradle(V hub)
        {
            Turn(hub,Metal,28,(0,.462f,Iron),(.04f,.47f,Iron),(.059f,.458f,Gold),
                 (.082f,.42f,Copper),(.096f,.398f,Brass),(Harbor.Lip,.357f,Pine));
            V seat = hub+Y*(Harbor.Lip+.002f);
            for (int i = 0; i < 36; i++)
            {
                V a = Rad(i*Tau/36), b = Rad((i+1)*Tau/36);
                Panel(seat+a*.24f,seat+b*.24f,seat+b*.26f,seat+a*.26f,Y,Gold,Metal);
            }
            for (int i = 0; i < 6; i++)
            {
                V r = Rad(i*Tau/6), t = V.Cross(Y,r);
                V pivot = hub+r*.414f+Y*.09f, claw = hub+r*(Harbor.CargoRadius+.092f)+Y*.29f;
                Beam(pivot,claw,.087f,Copper,Metal);
                Beam(pivot+r*.046f,claw+r*.046f,.025f,Gold,Metal);
                Spar(pivot-t*.076f,pivot+t*.076f,.049f,.049f,Brass,Metal,10);
                Spar(claw-t*.061f,claw+t*.061f,.047f,.047f,Gold,Metal,10);
                Panel(seat+r*.025f,seat+r*.126f+t*.048f,seat+r*.216f,seat+r*.126f-t*.048f,Y,Brass,Metal,Gold);
            }
        }

        void Gallery(V p)
        {
            Box(p+Y*.33f,.705f,.66f,3.82f,Pine);
            Box(p+Y*.104f,.73f,.2f,3.88f,Teak);
            Box(p-X*.334f+Y*1.06f,.06f,.82f,3.88f,Tar);
            foreach (float y in new[] { .651f,1.5f })
            {
                Box(p+Y*y,.74f,.095f,3.88f,Teak);
                Box(p+Y*y+X*.37f,.016f,.026f,3.88f,Gold,Metal);
            }
            // Empty mounts only. The crew snapshot owns the actual trophies.
            for (int i = 0; i <= 4; i++)
            {
                V a = p+Z*((i-2)*.925f)+Y*.694f;
                Spar(a+X*.304f,a+X*.304f+Y*.766f,.051f,.04f,Brass,Metal);
                foreach (float h in new[] { .023f,.671f })
                {
                    V cap = a+X*.304f+Y*h;
                    Spar(cap,cap+Y*.058f,.071f,.061f,Gold,Metal);
                }
                if (i == 4) continue;
                V basePoint = a+Z*.4625f;
                Turn(basePoint,Metal,16,(0,.269f,Iron),(.029f,.259f,Copper),(.052f,.237f,Gold),
                     (.057f,.215f,Pine));
                V escutcheon = basePoint-X*.292f+Y*.369f;
                Hoop(escutcheon,Y,Z,.296f,.018f,Copper,Metal);
                for (int k = -4; k <= 4; k++)
                {
                    float angle = k*PI/8;
                    V r = Y*Cos(angle)+Z*Sin(angle), t = V.Cross(X,r);
                    Panel(escutcheon+r*.301f,escutcheon+r*.328f+t*.021f,
                          escutcheon+r*(k%2 == 0 ? .372f : .355f),
                          escutcheon+r*.328f-t*.021f,X,Brass,Metal,Gold);
                }
                Box(basePoint+X*.356f-Y*.291f,.026f,.179f,.56f,Brass,Metal);
                Box(basePoint+X*.373f-Y*.291f,.012f,.134f,.469f,Pine,Metal);
                foreach (int s in Sides)
                {
                    V rivet = basePoint+X*.369f-Y*.291f+Z*(s*.251f);
                    Spar(rivet,rivet+X*.012f,.019f,.016f,Gold,Metal,6);
                    V end = basePoint+X*.358f+Z*(s*.341f)-Y*.29f;
                    Panel(end-Y*.084f,end+Z*.035f,end+Y*.084f,end-Z*.035f,X,Copper,Metal,Gold);
                }
            }
        }

        void Cabin(V p)
        {
            Box(p+Y*1.04f,3.55f,2.08f,2.88f,Pine);
            V front = p+Z*1.455f;
            for (int i = 0; i < 8; i++)
                Box(front+X*((i-3.5f)*.139f)+Y*.97f,.133f,1.91f,.078f,Tint(Teak,.88f+.03f*i));
            foreach (int s in Sides)
            {
                Box(front+X*(s*.62f)+Y*.99f,.127f,1.98f,.157f,Umber);
                Spar(front+X*(s*.115f)+Y,front+X*(s*.115f)+Y+Z*.1f,.064f,.058f,Gold,Metal);
                V window = front+X*(s*1.18f)+Y*1.22f;
                Spar(window,window+Z*.035f,.328f,.328f,Iron,Metal,16);
                // Two lights fill the ring between them. Their corners end
                // under the brass, and somebody may have left a lamp inside.
                foreach (bool tall in new[] { false,true })
                {
                    V half = X*(tall ? .166f : .272f), rise = Y*(tall ? .272f : .166f), at = window+Z*(tall ? .037f : .039f);
                    Panel(at-half-rise,at+half-rise,at+half+rise,at-half+rise,Z,0x182632,Matte,0x5a7b91);
                }
                Hoop(window+Z*.051f,X,Y,.314f,.046f,Brass,Metal);
                foreach (V axis in new[] { X,Y })
                    Beam(window-axis*.28f+Z*.044f,window+axis*.28f+Z*.044f,.027f,Gold,Metal);
                for (int k = 0; k < 5; k++)
                {
                    V a = p+X*(s*k*.383f)+Y*(2.39f-.013f*k*k);
                    V b = p+X*(s*(k+1)*.383f)+Y*(2.39f-.013f*(k+1)*(k+1));
                    Slab((a+b)*.5f,b-a,Y*.131f,Z*3.125f,k == 4 ? Teak : Red);
                    Beam(a+Z*1.57f,b+Z*1.57f,.062f,Brass,Metal);
                }
            }
            // One lamp burns by the door for whoever comes home after dark.
            V hook = front+new V(.78f,1.93f,.1f), drop = hook+Z*.21f;
            Beam(hook-Z*.05f,drop+Z*.03f,.034f,Iron,Metal);
            Beam(hook-Y*.17f,drop-Y*.012f,.024f,Iron,Metal);
            Spar(drop-Y*.09f,drop,.009f,.009f,Iron,Metal,5,false);
            Lantern(drop-Y*.44f,.58f);
        }

        void Coil(V floor, float r)
        {
            // Lay five turns on the deck. The three strands revolve once
            // every 29 cm along the rope, independently of the coil radius.
            // Equal arc steps keep the outer lay as round as the eye.
            const int steps = 208, sides = 9;
            const float width = .252f, turns = 5;
            float inner = r-width, length = (inner+r)*.5f*Tau*turns;
            int first = vertices.Count;
            for (int i = 0; i <= steps; i++)
            {
                float t = i/(float)steps, radius = Sqrt(inner*inner+t*(r*r-inner*inner));
                float a = Tau*turns*(radius-inner)/width;
                V radial = X*Cos(a)+Z*Sin(a);
                V center = floor+Y*.0245f+radial*radius;
                for (int j = 0; j < sides; j++)
                {
                    float b = Tau*j/sides;
                    float strand = 3*(b-Tau*t*length/.29f);
                    V normal = radial*Cos(b)-Y*Sin(b);
                    V tangent = -radial*Sin(b)-Y*Cos(b);
                    V p = center+normal*(.0228f+.0018f*Cos(strand));
                    V n = V.Normalize(normal+tangent*(.36f*Sin(strand)));
                    float tone = (.83f+.14f*Cos(strand))*(.8f+.25f*n.Y);
                    Add(p,n,Tint(0xcba977,tone),Cloth);
                    if (i == 0) continue;
                    int lo = first+(i-1)*sides, k = (j+1)%sides;
                    Face(lo+j,lo+sides+j,lo+sides+k);
                    Face(lo+j,lo+sides+k,lo+k);
                }
            }
        }

        void Crate(V p, float size)
        {
            Box(p+Y*(size*.5f),size,size,size,Oak);
            foreach (int s in Sides)
            {
                V a = p+X*(s*size*.513f);
                Box(a+Y*.066f,.061f,.128f,size,Teak);
                Box(a+Y*(size-.066f),.061f,.128f,size,Teak);
                Beam(a-Z*(size*.41f)+Y*.12f,a+Z*(size*.41f)+Y*(size-.12f),.081f,Teak);
                V end = p+Z*(s*size*.511f);
                foreach (int j in Sides)
                    Box(end+X*(j*size*.446f)+Y*(size*.5f),.087f,size,.061f,Teak);
                for (int j = 1; j < 5; j++)
                    Box(end+Y*(size*j*.2f),size*.836f,.012f,.024f,Umber);
                Box(end+Y*(size*.81f),size*.372f,.073f,.038f,Pitch);
                V rope = p+Z*(size*s*.289f);
                Cord(rope-X*(size*.51f),rope-X*(size*.51f)+Y*(size+.015f),0,.021f,Hemp,1);
                Cord(rope+X*(size*.51f),rope+X*(size*.51f)+Y*(size+.015f),0,.021f,Hemp,1);
                Cord(rope-X*(size*.51f)+Y*(size+.015f),rope+X*(size*.51f)+Y*(size+.015f),0,.021f,Hemp,1);
            }
        }

        void Cask(V p, float h)
        {
            for (int j = 0; j < 14; j++)
            {
                V a = Rad(j*Tau/14), b = Rad((j+1)*Tau/14);
                int c = Tint(Oak,.77f+.3f*Rules.Unit(344,(ulong)j));
                for (int i = 0; i < 4; i++)
                {
                    float r = h*(.355f+QuayFitting.Swell*Sin(PI*i/4)), t = h*(.355f+QuayFitting.Swell*Sin(PI*(i+1)/4));
                    V u = p+Y*(i*h*.25f), v = u+Y*(h*.25f);
                    Panel(u+a*r,u+b*r,v+b*t,v+a*t,a+b,Tint(c,.87f),Wood,c);
                }
            }
            foreach (float y in new[] { .108f,.47f,.852f,.968f })
            {
                float r = h*(QuayFitting.HoopWidth+QuayFitting.Swell*Sin(PI*y));
                Spar(p+Y*(h*y-.024f),p+Y*(h*y+.024f),r,r,Iron,Metal,14,false);
            }
            Spar(p+Y*(h-.018f),p+Y*h,h*.357f,h*.354f,Teak,Wood,14);
            V bung = p+Y*h+X*(.173f*h);
            Spar(bung,bung+Y*.024f,.048f,.043f,Hemp);
        }

        // A cast bell on a bracketed post. Size scales the casting, and the lip
        // hangs `mouth` metres above the deck.
        void Bell(V p, V outboard, float size = 1, float mouth = 1.315f, int paint = Pine)
        {
            V post = p+outboard*.081f;
            float top = mouth+.625f*size;
            Box(post+Y*(top*.5f),.138f,top,.145f,paint);
            Box(post+Y*.142f,.219f,.284f,.207f,Teak);
            Box(post+Y*(top+.005f),.183f,.072f,.201f,Brass,Metal);
            foreach (float y in new[] { .279f,top-.51f*size,top-.184f*size })
            {
                Box(post+Y*y,.166f,.044f,.173f,Brass,Metal);
                V pin = post+Y*y-Z*.092f;
                Spar(pin,pin-Z*.014f,.023f,.018f,Gold,Metal,6);
            }
            float strip = top-.51f*size-.35f;
            foreach (int s in Sides)
                Box(post+Y*(.335f+strip*.5f)-Z*.072f+X*(s*.046f),.013f,strip,.012f,Jade);
            Beam(post+Y*(top-.06f),post+Y*(top-.06f)+Z*(.359f*size+.13f),.105f,Teak);
            Beam(post+Y*(top-.36f*size),post+Y*(top-.061f)+Z*(.28f*size),.062f,Brass,Metal);
            V rim = post+Z*(.359f*size)+Y*mouth;
            const int bronze = 0xb47e44;
            (float,float,int) Cast(float h, float r, int color) => (h*size,r*size,color);
            Turn(rim,Metal,24,Cast(0,.242f,bronze),Cast(.014f,.248f,0xe5b475),Cast(.035f,.24f,0xcc8c45),
                 Cast(.072f,.193f,bronze),Cast(.115f,.169f,0x987448),Cast(.18f,.151f,0xa37e4c),
                 Cast(.281f,.136f,0xb5874e),Cast(.329f,.124f,0xc49a62),Cast(.356f,.103f,0x817352),
                 Cast(.38f,.063f,0x576457),Cast(.397f,.051f,bronze),Cast(.503f,.037f,Iron));
            // The voice of the bell comes from a hollow casting. The dark
            // interior, struck lip and suspended clapper are visible from below.
            for (int i = 0; i < 24; i++)
            {
                V a = Rad(i*Tau/24)*size, b = Rad((i+1)*Tau/24)*size, roof = Y*(.293f*size);
                Panel(rim+a*.242f,rim+b*.242f,rim+b*.213f,rim+a*.213f,-Y,
                      0xd7ab6a,Metal,0x86633f);
                Panel(rim+a*.213f,rim+b*.213f,rim+b*.098f+roof,rim+a*.098f+roof,
                      -a-b,0x705236,Metal,0x302724);
                Tri(rim+a*.098f+roof,rim+b*.098f+roof,rim+roof,-Y,0x302724,Metal);
            }
            Spar(rim,rim+Y*(.299f*size),.019f*size,.013f*size,0x503824,Metal,8,false);
            Hoop(rim+Y*(.117f*size),X,Z,.172f*size,.013f*size,Copper,Metal,20);
            Hoop(rim+Y*(.129f*size),X,Z,.168f*size,.008f*size,Gold,Metal,20);
            Hoop(rim+Y*(.278f*size),X,Z,.139f*size,.011f*size,Gold,Metal,20);
            for (int j = 0; j < 12; j++)
            {
                V n = Rad(j*Tau/12), v = V.Cross(Y,n)*size;
                V leaf = rim+Y*(.203f*size)+n*(.159f*size);
                V stalk = (Y*.051f-n*.011f)*size;
                Panel(leaf-stalk,leaf-v*.023f,leaf+stalk,leaf+v*.023f,n,Copper,Metal,Gold);
            }
            Turn(rim,Metal,12,Cast(-.078f,.036f,Tar),Cast(-.056f,.055f,0x66452d),Cast(-.012f,.058f,0x927351),
                 Cast(.023f,.041f,0x7e603a),Cast(.045f,.017f,0x543922));
            V clapper = rim-Y*(.057f*size);
            Cord(clapper,clapper-Y*.299f+Z*.038f,.021f,.022f*size,Hemp,3);
            Hoop(clapper-Y*.367f+Z*.038f,Y,Z,.069f,.019f*size,Hemp,Cloth,10);
            for (int j = 0; j < 3; j++)
            {
                V a = clapper+Z*.037f-Y*(.275f-j*.023f);
                Spar(a,a+Y*.021f,.036f*size,.033f*size,j == 1 ? Red : Teak,Cloth,8,false);
            }
        }

        // A sail rolled up along its yard. Each lashing draws the roll tight,
        // and between two of them it swells and hangs a little. The free edge of
        // the cloth runs along the outside in a dyed hem, and shallow folds
        // follow it. The roll opens again past the last lashing, where the end of
        // the cloth was tucked in. `up` is the side of the yard it lies on.
        void Furl(V from, V to, V up, float yard, float roll, int bays, int dye, int around = 30, int steps = 8)
        {
            V axis = V.Normalize(to-from), side = V.Cross(up,axis);
            float length = (to-from).Length();
            // Metres along the yard, how fat the roll is there, and how slack.
            var rows = new System.Collections.Generic.List<(float at, float fat, float slack)>();
            foreach (var (away, fat) in new[] { (.092f,.20f),(.128f,.80f),(.108f,.97f),(.052f,.86f) })
                rows.Add((-away,fat,0));
            for (int i = 0; i <= bays*steps; i++)
            {
                float s = Sin(PI*i/steps), slack = Pow(s*s,.7f);
                rows.Add((length*i/(bays*steps),.70f+.30f*slack,slack));
            }
            foreach (var (away, fat) in new[] { (.052f,.86f),(.108f,.97f),(.128f,.80f),(.092f,.20f) })
                rows.Add((length+away,fat,0));
            V Core(float at, float slack) => from+axis*at+up*(yard*.6f+roll*.60f-.030f*slack)+
                side*(.016f*Sin(4.1f*at+1)+.018f*slack);
            float Hem(float at) => .95f+.30f*Sin(1.9f*at+.6f)+.12f*Sin(6.3f*at);
            // Once round, from the free edge to where it goes under again. The
            // hem ends in a seam, so two columns share that place.
            float Turned(int j) => j <= 1 ? j*.055f : .055f+.945f*(j-2)/(around-2);
            float Fold(int i, int j)
            {
                var (at, fat, slack) = rows[i];
                float a = Hem(at)+Turned(j)*Tau;
                return .060f*Sin(3*a+3.1f*at)+.050f*Sin(5*a-4.7f*at+1)+(.018f+.050f*(1-slack))*Sin(8*a+2+1.7f*at)*Min(1,fat);
            }
            V On(int i, int j)
            {
                var (at, fat, slack) = rows[i];
                float u = Turned(j), a = Hem(at)+u*Tau;
                float r = roll*(fat*(1+Fold(i,j))+.13f*(1-u));
                return Core(at,slack)+(up*Cos(a)+side*Sin(a))*r;
            }
            int first = vertices.Count, wide = around+1;
            for (int i = 0; i < rows.Count; i++)
            for (int j = 0; j <= around; j++)
            {
                V run = On(System.Math.Min(rows.Count-1,i+1),j)-On(System.Math.Max(0,i-1),j),
                  turn = On(i,System.Math.Min(around,j < 2 ? 3 : j+1))-On(i,j < 3 ? 0 : j-1);
                V n = V.Normalize(V.Cross(run,turn));
                float worn = Rules.Unit((ulong)(i/5*131+j/4),0x7361696c), fold = Fold(i,j);
                // Salt has bleached the ridges, and mildew stays in the folds.
                int cloth = Mix(0xe6e0d2,0xb9b1a0,.6f*worn+.3f*(1-rows[i].slack));
                if (j <= 1) cloth = Mix(dye,0xb0a797,.38f+.2f*worn);
                cloth = Tint(cloth,Rules.Clamp(.92f+3.4f*fold,.62f,1));
                if (j == around || rows[i].fat < .5f) cloth = Tint(cloth,.5f);
                Add(On(i,j),n,cloth,Cloth);
            }
            for (int i = 1; i < rows.Count; i++)
            {
                for (int j = 1; j <= around; j++)
                {
                    if (j == 2) continue;
                    int a = first+(i-1)*wide+j-1, b = a+wide, c = b+1, d = a+1;
                    Face(a,b,c); Face(a,c,d);
                }
                // The thickness of the free edge.
                Panel(On(i-1,around),On(i,around),On(i,0),On(i-1,0),On(i-1,0)-On(i-1,1),
                      Tint(Mix(dye,0x9a8d76,.5f),.7f),Cloth);
            }
            foreach (int e in Sides)
            {
                int i = e < 0 ? 0 : rows.Count-1;
                V mid = Core(rows[i].at,0);
                for (int j = 0; j < around; j++) if (j != 1) Tri(On(i,j),On(i,j+1),mid,axis*e,0x4a4336,Cloth);
            }
            // Two turns of line round the roll and the yard, drawn hard, with the
            // ends left hanging from the hitch.
            for (int k = 0; k <= bays; k++)
            {
                float at = length*k/bays;
                V heart = Core(at,0), wood = from+axis*at;
                float r = roll*.80f, gauge = .0125f;
                for (int turn = 0; turn < 2; turn++)
                {
                    V Round(int i)
                    {
                        float a = i*Tau/12;
                        V d = up*Cos(a)+side*Sin(a);
                        V p = V.Dot(heart,d)+r > V.Dot(wood,d)+yard ? heart+d*(r+gauge*.6f) : wood+d*(yard+gauge*.6f);
                        return p+axis*((turn-.5f)*.034f+.012f*Cos(a+turn*2));
                    }
                    for (int i = 0; i < 12; i++) Spar(Round(i),Round(i+1),gauge,gauge,Hemp,Rope,5,false);
                }
                V hitch = heart+side*(r+.012f);
                Spar(hitch-axis*.026f,hitch+axis*.026f,.024f,.022f,Hemp,Rope,6);
                foreach (int s in Sides)
                {
                    float hang = .13f+.10f*Rules.Unit((ulong)(k*2+s+1),0x656e6473);
                    Cord(hitch+axis*(s*.014f),hitch+axis*(s*.030f)+side*.020f-Y*hang,.012f,.008f,Hemp,3);
                }
            }
        }

        // One width of cloth, the same from both sides, with its folds in the
        // light. The dye may change along it.
        void Drape(System.Func<float,float,V> at, int across, int down, System.Func<float,float,int> dye)
        {
            foreach (int face in Sides)
            {
                int first = vertices.Count, wide = across+1;
                for (int j = 0; j <= down; j++)
                for (int i = 0; i <= across; i++)
                {
                    float u = i/(float)across, v = j/(float)down;
                    V run = at(Min(1,u+.02f),v)-at(Max(0,u-.02f),v), fall = at(u,Min(1,v+.02f))-at(u,Max(0,v-.02f));
                    V n = V.Normalize(V.Cross(run,fall))*face;
                    Add(at(u,v),n,n.Y < -.2f ? Tint(dye(u,v),.86f) : dye(u,v),Cloth);
                }
                for (int j = 1; j <= down; j++)
                for (int i = 1; i <= across; i++)
                {
                    int a = first+(j-1)*wide+i-1, b = a+1, c = b+wide, d = a+wide;
                    if (face > 0) { Face(a,b,c); Face(a,c,d); } else { Face(a,c,b); Face(a,d,c); }
                }
            }
        }

        void Lantern(V p, float size)
        {
            V axis = Y*size;
            V Seat(float y) => p+axis*y;
            void Lip(float y, float top, float a, float b, int tone) =>
                Spar(Seat(y),Seat(top),a*size,b*size,tone,Metal,8,false);
            Spar(Seat(0),Seat(.034f),.081f*size,.094f*size,0x423832,Metal);
            Lip(.034f,.065f,.094f,.18f,0x40635b);
            Lip(.065f,.083f,.18f,.152f,Brass);
            // Keep the original glass envelope and one contiguous run for
            // the fitted point light. Soot collects at the chimney and foot.
            void GlassBand(float y, float top, float a, float b, int low, int high)
            {
                for (int j = 0; j < 8; j++)
                {
                    V u = Rad(Tau*j/8)*size, v = Rad(Tau*(j+1)/8)*size;
                    Panel(Seat(y)+u*a,Seat(y)+v*a,Seat(top)+v*b,Seat(top)+u*b,u+v,low,Glass,high);
                }
            }
            GlassBand(.083f,.159f,.152f,.161f,0x8e5128,Glow);
            GlassBand(.159f,.242f,.161f,.173f,Glow,0xffdf93);
            GlassBand(.242f,.347f,.173f,.181f,0xffdf93,0xf7ad48);
            GlassBand(.347f,.423f,.181f,.166f,0xf7ad48,0x704026);
            Lip(.423f,.447f,.166f,.215f,Iron);
            Lip(.447f,.465f,.215f,.215f,Brass);
            Lip(.465f,.494f,.215f,.17f,0x497068);
            Lip(.494f,.552f,.17f,.074f,0x2f544f);
            Lip(.552f,.578f,.074f,.061f,Tar);
            Spar(Seat(.578f),Seat(.602f),.091f*size,.043f*size,Copper,Metal);
            for (int i = 0; i < 8; i++)
            {
                V r = Rad(i*PI*.25f)*size;
                Spar(Seat(.076f)+r*.156f,Seat(.43f)+r*.193f,.009f*size,.012f*size,
                     i%2 == 0 ? 0x493931 : Brass,Metal,4,false);
            }
        }
    }
}
