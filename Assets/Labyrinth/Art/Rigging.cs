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
                    Spar(a,collar,.028f,.018f,Tar,Cloth,6,false);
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
                    if (j < 2 || j > cols-2 || k < 2 || k > rows-2 || k == 6 || k == 7) cloth = dye;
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
                float v = j*.5f;
                int c = i == 2 || i == 3 ? Gold : color;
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

        void Bell(V p, V outboard)
        {
            V post = p+outboard*.081f;
            Box(post+Y*.97f,.138f,1.94f,.145f,Pine);
            Box(post+Y*.142f,.219f,.284f,.207f,Teak);
            Box(post+Y*1.945f,.183f,.072f,.201f,Brass,Metal);
            foreach (float y in new[] { .279f,1.43f,1.756f })
            {
                Box(post+Y*y,.166f,.044f,.173f,Brass,Metal);
                V pin = post+Y*y-Z*.092f;
                Spar(pin,pin-Z*.014f,.023f,.018f,Gold,Metal,6);
            }
            foreach (int s in Sides)
                Box(post+Y*.873f-Z*.072f+X*(s*.046f),.013f,1.074f,.012f,Jade);
            Beam(post+Y*1.88f,post+Y*1.88f+Z*.52f,.105f,Teak);
            Beam(post+Y*1.58f,post+Y*1.879f+Z*.28f,.062f,Brass,Metal);
            V rim = post+Z*.359f+Y*1.315f;
            const int bronze = 0xb47e44;
            Turn(rim,Metal,24,(0,.242f,bronze),(.014f,.248f,0xe5b475),(.035f,.24f,0xcc8c45),
                 (.072f,.193f,bronze),(.115f,.169f,0x987448),(.18f,.151f,0xa37e4c),
                 (.281f,.136f,0xb5874e),(.329f,.124f,0xc49a62),(.356f,.103f,0x817352),
                 (.38f,.063f,0x576457),(.397f,.051f,bronze),(.503f,.037f,Iron));
            // The voice of the bell comes from a hollow casting. The dark
            // interior, struck lip and suspended clapper are visible from below.
            for (int i = 0; i < 24; i++)
            {
                V a = Rad(i*Tau/24), b = Rad((i+1)*Tau/24);
                Panel(rim+a*.242f,rim+b*.242f,rim+b*.213f,rim+a*.213f,-Y,
                      0xd7ab6a,Metal,0x86633f);
                Panel(rim+a*.213f,rim+b*.213f,rim+b*.098f+Y*.293f,rim+a*.098f+Y*.293f,
                      -a-b,0x705236,Metal,0x302724);
                Tri(rim+a*.098f+Y*.293f,rim+b*.098f+Y*.293f,rim+Y*.293f,-Y,0x302724,Metal);
            }
            Spar(rim,rim+Y*.299f,.019f,.013f,0x503824,Metal,8,false);
            Hoop(rim+Y*.117f,X,Z,.172f,.013f,Copper,Metal,20);
            Hoop(rim+Y*.129f,X,Z,.168f,.008f,Gold,Metal,20);
            Hoop(rim+Y*.278f,X,Z,.139f,.011f,Gold,Metal,20);
            for (int j = 0; j < 12; j++)
            {
                V n = Rad(j*Tau/12), v = V.Cross(Y,n);
                V leaf = rim+Y*.203f+n*.159f;
                V stalk = Y*.051f-n*.011f;
                Panel(leaf-stalk,leaf-v*.023f,leaf+stalk,leaf+v*.023f,n,Copper,Metal,Gold);
            }
            Turn(rim,Metal,12,(-.078f,.036f,Tar),(-.056f,.055f,0x66452d),(-.012f,.058f,0x927351),
                 (.023f,.041f,0x7e603a),(.045f,.017f,0x543922));
            Cord(rim-Y*.057f,rim-Y*.356f+Z*.038f,.021f,.022f,Hemp,3);
            Hoop(rim-Y*.424f+Z*.038f,Y,Z,.069f,.019f,Hemp,Cloth,10);
            for (int j = 0; j < 3; j++)
            {
                V a = rim+Z*.037f-Y*(.332f-j*.023f);
                Spar(a,a+Y*.021f,.036f,.033f,j == 1 ? Red : Teak,Cloth,8,false);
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
