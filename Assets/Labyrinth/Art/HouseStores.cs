using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Same rope and hook at the lintel and on the outfitter's board.
        // Lay the turns flat at the counter with the hook inside the coil.
        // The three seizings hold the hank together when it hangs up.
        void ClimbingLine(V centre, V u, V v, V face, float radius, int dye, bool backed = true)
        {
            const int count = 10;
            int fibre = Market.For(island).LocalShafts ? 0xcc9951 : 0xdab884;
            V Radial(int i) => u*Cos(Tau*i/count)+v*Sin(Tau*i/count);
            V axis = face*(radius*.19f);
            for (int i = 0; i < count; ++i)
            {
                V a = Radial(i)*radius, b = Radial(i+1)*radius;
                V rim = a+b;
                // The coils sit flush on the counter or against the
                // stock board. Only a line hung outside shows both faces.
                V k = centre+axis, back = centre-axis;
                Panel(k+a,k+b,k+b*.618f,k+a*.618f,face,Hemp,Rope,fibre);
                if (!backed)
                    Panel(back+a,back+b,back+b*.618f,back+a*.618f,-face,Hemp,Rope,fibre);
                Panel(back+a,back+b,k+b,k+a,rim,Teak,Rope,fibre);
                Panel(back+a*.618f,back+b*.618f,k+b*.618f,k+a*.618f,-rim,Teak,Rope,fibre);
                if (i == 0 || i == 3 || i == 7)
                {
                    V start = centre+a*.573f, end = centre+a*1.039f;
                    V edge = (b-a)*.118f, binding = axis*1.061f;
                    Panel(start-edge+binding,start+edge+binding,end+edge+binding,end-edge+binding,
                          face,dye,Cloth,Tint(dye,.83f));
                    foreach (int s in Sides)
                    {
                        V lip = s > 0 ? end : start;
                        Panel(lip-edge-binding,lip+edge-binding,lip+edge+binding,lip-edge+binding,
                              a*s,Tint(dye,.67f),Cloth,dye);
                    }
                    if (!backed)
                        Panel(start-edge-binding,start+edge-binding,end+edge-binding,end-edge-binding,
                              -face,dye,Cloth);
                }
            }
            // A hook on a board lies flat against it. Draw the two
            // bevels that meet along the spine. A hanging hook can
            // also be seen from behind and keeps its full section.
            void Shank(V a, V b, float width, int metal, bool tip)
            {
                if (!backed) { Beam(a,b,width,metal,Metal); return; }
                V edge = V.Normalize(V.Cross(b-a,face))*(width*.5f);
                V ridge = face*(width*.82f);
                Panel(a-edge,b-edge,b+ridge,a+ridge,face-edge,Tint(metal,.74f),Metal,metal);
                Panel(a+ridge,b+ridge,b+edge,a+edge,face+edge,metal,Metal,Tint(metal,1.14f));
                if (tip) Tri(b-edge,b+edge,b+ridge,b-a,metal,Metal);
            }
            V basePoint = backed ? centre-axis+face*.001f : centre;
            V tail = basePoint+v*(radius*.678f), head = basePoint-v*(radius*.464f);
            Shank(head,tail,.036f,Iron,false);
            foreach (int s in Sides)
            {
                V toe = basePoint+u*(s*radius*.465f)-v*(radius*.203f);
                Shank(head,toe,.034f,Iron,false);
                Shank(toe,toe+v*(radius*.247f)-u*(s*.023f),.026f,0xa7a58e,true);
            }
        }

        // The rope and firepot come straight from the opening offer.
        // Keep the fuse cold at the far end from the lamp. A snare from
        // the second shelf is laid out with the toggle still unarmed.
        void Outfit(V top, V u, V n, int dye)
        {
            V p = top+u*.633f-n*.054f;
            int glaze = Mix(0xb64224,dye,.23f);
            Turn(p,Fired,8,(0,.108f,Teak),(.092f,.157f,glaze),(.218f,.131f,glaze),
                 (.253f,.059f,0xad703a),(.289f,.067f,0x6a4127));
            V fuse = p+Y*.284f;
            Strand(fuse,fuse+u*.042f+Y*.093f,.016f,Hemp);
            Strand(fuse+u*.042f+Y*.093f,fuse+u*.093f+Y*.086f,.013f,Umber);
            V trap = top+u*.143f+n*.065f;
            // The loose snare lies flat. Its two continuous edges meet
            // at each bend and sit clear of the board's worn surface.
            V Loop(int i, float r = 0) => trap+u*((.163f+r)*Cos(i*Tau/10))+n*((.208f+r)*Sin(i*Tau/10))+Y*.006f;
            for (int i = 0; i < 10; ++i)
                Panel(Loop(i,-.012f),Loop(i+1,-.012f),Loop(i+1,.012f),Loop(i,.012f),Y,Teak,Rope,Hemp);
            Beam(Loop(1),Loop(1)+u*.201f-n*.029f,.031f,Teak);
            Slab(Loop(1)+u*.052f+n*.017f,u*.047f,Y*.036f,n*.087f,Brass,Metal);
            ClimbingLine(top-u*.425f+Y*.045f+n*.047f,u,n,Y,.239f,Red);
        }

        // Hang the eleven-rung ladder from the long rail. Use the
        // whole clear bay between the window and the corner post.
        void WallLadder(V p, V half, V n)
        {
            V rise = Y*.168f;
            foreach (int s in Sides)
            {
                Slab(p+rise*s,half*2,Y*.061f,n*.075f,Oak);
                Slab(p+half*(.81f*s)-rise-Y*.057f,V.Normalize(half)*.074f,Y*.049f,n*.173f,Iron,Metal);
            }
            for (int i = -5; i <= 5; ++i)
            {
                V rung = p+half*(i/6f);
                Housed(rung-rise,rung+rise,.044f,Teak);
            }
        }

        // Let the bench occupant keep the window. A shallow peg rail
        // uses the dry strip of rear wall on the seller's side. Its stock
        // stays between the window head and the end post, above the dado.
        void Stores(Interior room, int frame, int dye)
        {
            var bay = room.Service;
            V n = At(room.Outward,0), u = V.Cross(Y,n);
            if (V.Dot(u,At(bay.Host-room.Door,0)) < 0) u = -u;
            bool smith = bay.Seller == Person.Smith, garden = bay.Work == Trade.Garden;
            V back = At(room.Door-room.Outward*room.Depth,room.Floor)+n*.187f;
            float start = smith ? 1.177f : 1.12f;
            // When the dresser sits on this wall, end the stock board
            // before the hot plate. Leave the pipe open to the ceiling.
            if (room.RangeSide != 0 && room.Cupboard.Face.Equals(room.Outward))
                start = Max(start,V.Dot(At(room.RangeCenter,0)-back,u)+Interior.RangeWidth*.5f+.216f);
            float end = room.HalfWidth-(smith ? 1.32f : .478f);
            if (bay.Forge.Length > 0)
            {
                var shelfBoard = bay.JacketRack;
                back = At(shelfBoard.Center,room.Floor)-n*(shelfBoard.Depth*.5f-.005f);
                start = -.5f*(shelfBoard.Length-.092f);
                end = -start;
            }
            V centre = back+u*((start+end)*.5f);
            V rail = centre+Y*1.952f;
            V half = u*((end-start)*.5f);
            int paint = Mix(frame,smith ? 0x874b2c : garden ? 0x3c6244 : 0x34594f,.67f);
            V basePoint = centre+Y*1.025f;
            Panel(basePoint-half,basePoint+half,rail+half,rail-half,n,Tint(paint,.55f),Wood,paint);
            Batten(rail,half*2,Y*.145f,n*.11f,Teak);
            foreach (int s in Sides)
                Batten((basePoint+rail)*.5f+half*s,Y*1.016f,u*.092f,n*.116f,frame);
            V shelf = basePoint+n*.067f;
            Slab(shelf,half*2,Y*.064f,n*.192f,Oak);
            if (smith)
            {
                // Mend mail on a wooden last. Hang a leather jerkin
                // beside it where its seams are visible in the side light.
                V row = rail+n*.091f-Y*.186f;
                foreach (int s in Sides)
                {
                    V peg = row+half*(s*.481f);
                    int hide = Market.For(island).LocalHides ? 0xb06136 : 0x9a7451;
                    int coat = s < 0 ? hide : 0x8f9192, mat = s < 0 ? Cloth : Metal;
                    Beam(peg-n*.108f,peg+n*.043f,.038f,Oak);
                    V buckle = peg-Y*.098f+n*.011f;
                    V belt = buckle-Y*.397f;
                    foreach (int t in Sides)
                    {
                        V shoulder = buckle+u*(t*.274f);
                        V hem = belt+u*(t*.2f);
                        Beam(peg,shoulder,.021f,Teak);
                        Panel(buckle,shoulder,hem,belt,n,coat,mat,Tint(coat,.64f));
                        Panel(belt,hem,hem-Y*.184f+u*(t*.049f),belt-Y*.184f,n,
                              Tint(coat,.53f),mat,coat);
                    }
                    V throat = buckle+n*.007f;
                    Tri(throat-u*.077f,throat+u*.077f,throat-Y*.108f,n,Pitch,Cloth,Gold);
                    Batten(belt+n*.016f,u*.419f,Y*.044f,n*.032f,Teak);
                    Slab(belt+n*.032f,u*.067f,Y*.059f,n*.026f,Brass,Metal);
                }
                return;
            }
            if (!garden)
            {
                WallLadder(rail+n*.111f,half,n);
                foreach (int s in Sides)
                {
                    // Reserve the low peg for a short line. Keep the
                    // stem of either hook clear of the ladder above it.
                    float radius = s < 0 ? .197f : .251f;
                    V pin = rail+half*(s*.71f)+n*(radius*.19f-.001f)-Y*(s < 0 ? .49f : .36f);
                    Beam(pin-n*.108f,pin+n*.071f,.054f,Oak);
                    ClimbingLine(pin-Y*(radius*.723f),u,Y,n,radius,s < 0 ? dye : Red);
                    V pot = shelf+half*(s*.39f)+Y*.032f+n*.012f;
                    Turn(pot,Fired,6,(0,.062f,Teak),(.126f,.085f,0xaa4828),(.161f,.034f,Teak),
                         (.199f,.037f,0xb9784a));
                }
                // Short planks for the pool crossing sit below the
                // ladder. The full stock is on the long trestle.
                for (int i = 0; i < 3; ++i)
                {
                    V board = shelf+Y*(.07f+i*.076f);
                    Slab(board,u*(.824f-i*.056f),Y*.075f,n*.172f,i == 1 ? Teak : Oak);
                }
                return;
            }

            // Cut linen and bandages below drying stems. These are
            // hung by their stalks, with the leaves at different heights.
            foreach (int s in Sides)
            {
                V pile = shelf+half*(s*.588f);
                for (int i = 0; i < 3; i++)
                    Batten(pile+Y*(.079f+i*.088f),u*(.58f-i*.057f),Y*.087f,n*.169f,
                           i == 1 ? Hemp : Linen);
                for (int i = 0; i < 3; i++)
                {
                    V knot = rail+half*(s*(.154f+i*.326f))+n*.053f;
                    V b = knot-Y*(.326f+.047f*i)+u*(.021f*s);
                    V edge = u*.082f;
                    Panel(knot-edge*.27f,knot+edge*.27f,b+edge,b-edge,n,Hemp,Cloth,Jade);
                    for (int j = -1; j <= 1; ++j)
                    {
                        V stem = b+u*(j*.054f);
                        Tri(stem-edge*.448f,stem+edge*.448f,stem-Y*(.113f-j*.024f)-u*(j*.049f),n,
                            i == 0 ? 0x91a553 : 0x628458,Cloth,j == 0 ? Pine : Hemp);
                    }
                }
            }
        }
    }
}
