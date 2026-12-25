using Labyrinth.Contracts;
using static System.MathF;
using Ship = Labyrinth.Contracts.ShipLayout;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Only cut locations live here. The common boarding and beam rules own every width.
        static readonly float[] Cuts = { -Harbor.ShipHalfLength, -9.6f,-8.4f,-6.95f,-5.1f,-2.35f,1.5f,
            4.5f,6,7,7.8f,8.4f,8.9f,9.3f,9.65f,10,Harbor.ShipHalfLength };
        static readonly int[] Strakes = { 0x3d352c, 0x4a4136, 0x38332c, 0x3f382f, 0x332f2a, 0xa98d58, 0x4b4437 };
        static readonly float[] Levels = { -1.94f,-1.43f,-.83f,-.47f,-.396f,-.11f,-.052f,0 };
        static readonly float[] Spans = { .07f,.72f,.947f,.986f,.993f,1,1,1 };

        // A broad floor carries the hold boards. The bottom strakes turn
        // in to the keel below them, leaving the launch's fine lines alone.
        static readonly float[] ShipLevels = { Harbor.Sea-Harbor.Deck-Ship.Draught, -2.31f,-.83f,-.47f,-.396f,-.11f,-.052f,0 };
        static readonly float[] ShipSpans = { .07f,.90f,.947f,.986f,.993f,1,1,1 };
        static readonly int[] ShipPaint = { 0x3d352c, 0x8e3926, 0x99422d, 0xd3c99c, 0x245d59, 0xb1915b, 0x336762 };

        internal void Schooner()
        {
            V hull = At(harbor.Ship, Harbor.Deck);
            Vessel(hull, false);
            Rig(hull+Pennants.Fore, Pennants.ForeHeight, Red, 6.42f);
            Rig(hull+Pennants.Main, Pennants.MainHeight, Jade, -8.49f);
            Cord(hull+new V(0,11.58f,.33f), hull+new V(0,13.78f,-5.27f), .29f, .024f);
            Cradle(At(harbor.Cradle, Harbor.Deck));
            Gallery(hull + At(Ship.Trophies, 0));
            Cabin(hull);
            V stores = hull-X*2.31f-Z*1.85f;
            Cask(stores-Z*1.02f, .94f);
            Cask(stores, 1.04f);
            Crate(stores+Z*1.01f, .88f);
            foreach (int side in Sides)
            {
                Coil(hull+X*(side*2.15f)+Z*6.62f, .34f);
                V cleat = hull+X*(side*1.92f)+Z*7.88f;
                Mooring(cleat);
                V lead = hull+X*(side*2.15f)+Z*6.62f+Y*.036f;
                Cord(lead+X*.324f,cleat+X*.094f+Y*.207f,.047f,.024f,Hemp,6);
            }
            // Bell pull on the outer cheek, within reach of the recall station.
            // It is a ship's bell, not the harbour's. The rail carries it below
            // the eye, so nobody on deck has it between them and the shore.
            Bell(hull+new V(1.6f,0,9.43f), X, .62f, .99f);
            Lantern(hull+new V(-1.62f,1.02f,9.42f), .88f);
            Beam(hull+new V(-1.62f,.37f,9.42f), hull+new V(-1.62f,1.05f,9.42f), .14f,Pine);
        }

        void Mooring(V root)
        {
            // A bolted timber pad takes the strain. Both horns turn up to
            // retain the line and are burnished where the turns ride.
            Box(root+Y*.061f,.237f,.122f,.492f,0x69432e);
            Box(root+Y*.131f,.203f,.021f,.448f,0x644531,Metal);
            Turn(root,Metal,10,(.14f,.1f,0x47514c),(.175f,.089f,0x694b2e),
                 (.215f,.07f,0x94623a),(.279f,.08f,0xb88242));
            V saddle = root+Y*.284f;
            foreach (int side in Sides)
            {
                V elbow = saddle+Z*(side*.14f), end = elbow+Z*(side*.153f)+Y*.034f;
                Spar(saddle,elbow,.076f,.049f,0x9e6e43,Metal,10,false);
                Spar(elbow,end,.049f,.039f,0xbe8a55,Metal,10);
                Spar(end,end+Z*(side*.019f)+Y*.008f,.039f,.027f,0x886342,Metal,10);
                V bolt = root+Y*.141f+Z*(side*.164f);
                Spar(bolt,bolt+Y*.006f,.034f,.034f,0x4f5144,Metal,8,false);
                Spar(bolt+Y*.006f,bolt+Y*.024f,.025f,.023f,0x84684d,Metal,6);
                Hoop(root+Y*(.218f+side*.023f),X,Z,.106f,.022f,0xb29265,Cloth,12);
            }
        }

        static float Breadth(float z, bool boat)
        {
            return boat ? Harbor.LaunchBeam(z) : Harbor.Beam(z);
        }

        void Vessel(V o, bool boat)
        {
            float length = boat ? Harbor.BoatHalfLength : Harbor.ShipHalfLength;
            int n = boat ? 18 : Cuts.Length - 1;
            float Cut(int i) => boat ? (i/(float)n*2-1)*length : Cuts[i];
            float Sheer(float z)
            {
                float t = z/length;
                return boat ? .24f+.19f*t*t+.05f*t : .26f+.17f*t*t*t*t;
            }
            var spans = boat ? Spans : ShipSpans;
            var colors = boat ? Strakes : ShipPaint;
            float keel = island == null ? ShipLevels[0] : Ship.Keel(harbor)-Harbor.Deck;
            V Skin(float z, int side, int level) => o + new V(side*Breadth(z,boat)*spans[level],
                level == 7 ? Sheer(z) : boat ? .77f*Levels[level] : Max(keel, ShipLevels[level]),
                z*(.88f+.12f*spans[level]));
            foreach (int s in Sides)
            {
                for (int i = 0; i < n; i++)
                {
                    float a = Cut(i), b = Cut(i+1);
                    for (int k = 0; k < 7; k++)
                    {
                        int c = boat && k == 6 ? Red : colors[k];
                        Panel(Skin(a,s,k), Skin(b,s,k), Skin(b,s,k+1), Skin(a,s,k+1), X*s,
                              Tint(c,.76f), Wood, Tint(c,.95f+.1f*Rules.Unit((ulong)i, (ulong)k)));
                    }
                    V left = Skin(a,s,7)-X*(s*.08f), right = Skin(b,s,7)-X*(s*.08f);
                    V foot = left-Y*Sheer(a), end = right-Y*Sheer(b);
                    Panel(foot-X*(s*.07f),end-X*(s*.07f),right-X*(s*.07f),left-X*(s*.07f),-X*s,
                          Tar,Wood,boat ? Jade : 0x426f67);
                    Gunwale(left,right,s,boat ? 0x6d4c38 : 0x6e4c37,i == 0,i+1 == n);
                    float height = boat ? .69f : .894f;
                    if (!boat)
                    {
                        Gunwale(foot+Y*height,end+Y*height,s,0x794832,i == 0,i+1 == n);
                    }
                    if (boat && i%3 != 0) continue;
                    if (boat)
                    {
                        float q = Cut(i+3);
                        end = o+X*(s*(Breadth(q,true)-.08f))+Z*q;
                    }
                    // Offset the feet normal to the turning planks so the
                    // posts remain inside the sides of the narrowing bow.
                    float turn = (Breadth(b,boat)-Breadth(a,boat))/(b-a);
                    V heel = X*(s*.08f*(1-Sqrt(1+turn*turn)));
                    int posts = boat ? 1 : (int)Ceiling((b-a)/1.45f);
                    for (int j = 0; j < posts; j++)
                    {
                        V p = V.Lerp(foot,end,j/(float)posts), q = V.Lerp(foot,end,(j+1f)/posts);
                        RailPost(p,height,heel);
                        if (!boat)
                        {
                            V cap = p+Y*(height+.047f);
                            Spar(cap,cap+Y*.003f,.022f,.019f,0x725b40,Metal,6);
                        }
                        float h = boat ? .61f : .656f;
                        Cord(p+Y*h, q+Y*h, boat ? .14f : .048f, .019f, Hemp, 4);
                    }
                    if (i == n-(boat ? 3 : 1)) RailPost(end-Z*.073f,height);
                }
                // Close below the step. Both faces of the launch are flush at deck level.
                float z = length*s;
                for (int k = 0; k < 7; k++)
                {
                    V l = Skin(z,-1,k+1), r = Skin(z,1,k+1);
                    if (k == 6 && (boat || s > 0)) { l.Y = o.Y-.012f; r.Y = l.Y; }
                    Panel(Skin(z,-1,k), Skin(z,1,k), r,l,Z*s, colors[k],Wood);
                }
                if (boat || s > 0)
                    Box(o+Z*(z-.055f*s)-Y*.011f, 2*Harbor.GangwayHalfWidth,.026f,.11f,Brass,Metal);
            }
            if (!boat)
            {
                V stern = o-Z*(length-.08f);
                Box(stern+Y*.89f,2*Harbor.Beam(-length),.098f,.15f,Teak);
                Box(stern+Y*.399f,2*Harbor.Beam(-length),.09f,.15f,Red);
                for (int i = -1; i <= 1; i++) RailPost(stern+X*i,.89f);
            }
            // A continuous covering board follows the hull. It backs the
            // caulked seams 4 mm below the actual walking plane.
            for (int i = 0; i < n; i++)
            {
                V a = o+Z*Cut(i)-Y*.004f, b = o+Z*Cut(i+1)-Y*.004f;
                V u = X*Breadth(Cut(i),boat), v = X*Breadth(Cut(i+1),boat);
                // Cut both the top boards and their continuous backing.
                // A covering panel under the cut would seal the stair.
                if (boat || Cut(i+1) <= Ship.End || Cut(i) >= Ship.Head)
                    Panel(a-u,a+u,b+v,b-v,Y,0x654738,Wood,0x513931);
                else
                {
                    float aft = Max(Cut(i), Ship.End), fore = Min(Cut(i+1), Ship.Head);
                    V c = o+Z*aft-Y*.004f, d = o+Z*fore-Y*.004f;
                    V w = X*Harbor.Beam(aft), t = X*Harbor.Beam(fore);
                    if (Cut(i) < aft) Panel(a-u,a+u,c+w,c-w,Y,0x654738,Wood);
                    if (Cut(i+1) > fore) Panel(d-t,d+t,b+v,b-v,Y,0x654738,Wood);
                    Panel(c-w,c+X*Ship.Inner,d+X*Ship.Inner,d-t,Y,0x654738,Wood);
                    Panel(c+X*Ship.Outer,c+w,d+t,d+X*Ship.Outer,Y,0x654738,Wood);
                }
                foreach (int s in Sides)
                {
                    V p = a+u*s-X*(s*.156f), q = b+v*s-X*(s*.156f);
                    V lip = Y*.046f-X*(s*.039f);
                    Panel(p,q,q+lip,p+lip,-X*s,0x463123,Wood,0x9a704a);
                    Panel(p+lip,q+lip,q+Y*.046f,p+Y*.046f,Y,0x976b48,Wood,0x735036);
                }
                Panel(Skin(Cut(i),-1,0),Skin(Cut(i),1,0),Skin(Cut(i+1),1,0),Skin(Cut(i+1),-1,0),-Y,Tar,Wood);
            }
            LayDeck(o,boat,length);
        }

        void LayDeck(V o, bool boat, float length)
        {
            // Fit the boards fore-and-aft to the same beam as the rails.
            // Scribe the plank end to the sheer. A blunt end goes into the
            // covering board where following the curve would make a thin tip.
            float spacing = boat ? .172f : .19f, king = .135f, joist = boat ? .48f : .64f;
            float limit = length-.033f;
            float End(int sign, float edge)
            {
                if (Breadth(sign*limit,boat) >= edge) return sign*limit;
                float a = 0, b = limit;
                for (int i = 0; i < 14; i++)
                {
                    float mid = (a+b)*.5f;
                    if (Breadth(sign*mid,boat) >= edge) a = mid; else b = mid;
                }
                return sign*a;
            }
            int rows = (int)((Breadth(0,boat)-.22f-king)/spacing);
            for (int row = -rows; row <= rows; row++)
            {
                float width = row == 0 ? 2*king : spacing;
                float x = System.Math.Sign(row)*(king+(Abs(row)-.5f)*spacing);
                float edge = Abs(x)+width*.5f+.22f;
                float start = End(-1,edge), end = End(1,edge);
                float heel = Min(width*.85f,start-End(-1,edge-width));
                float toe = Min(width*.85f,End(1,edge-width)-end);
                // Adjacent butt joints land three frames apart. Merge tiny
                // offcuts at the narrowing bow and stern into the next board.
                float joint = -length+((row*3+5)&7)*joist;
                while (joint < start+1) joint += 8*joist;
                bool opening = !boat && x > Ship.Inner && x < Ship.Outer;
                int cut = 0;
                while (start < end)
                {
                    if (opening && start == Ship.End)
                    {
                        start = Ship.Head;
                        while (joint < start + 1) joint += 8*joist;
                    }
                    float stop = joint+1 > end ? end : joint;
                    if (opening && start < Ship.End && stop > Ship.End-1) stop = Ship.End;
                    ulong id = (ulong)((row+rows)*32+cut++);
                    float grain = .87f+.17f*Rules.Unit(189,id);
                    // Abrasion inside the boarding lane lifts the grey fibres.
                    float wear = Rules.Clamp(1-Abs(x)/Harbor.GangwayHalfWidth,0,1);
                    int color = Mix(boat ? 0x93694b : 0x9f795a,0xb5a080,.48f*wear);
                    if (row == 0) color = Mix(color,0x85674d,.52f);
                    V p = o+X*x;
                    V a = p+Z*(start+.004f), b = p+Z*(stop-.004f), u = X*(width*.5f-.004f);
                    V aft = cut == 1 ? Z*heel : V.Zero, fore = stop == end ? Z*toe : V.Zero;
                    Panel(a-u-(row > 0 ? aft : V.Zero),a+u-(row < 0 ? aft : V.Zero),
                          b+u+(row < 0 ? fore : V.Zero),b-u+(row > 0 ? fore : V.Zero),
                          Y,Tint(color,grain),Wood,Tint(color,grain*.925f));
                    foreach (int s in Sides)
                    {
                        V nail = (s > 0 ? a : b)+Z*(s*.062f)+Y*.001f;
                        foreach (int k in Sides)
                        {
                            V plug = nail+u*(k*.52f);
                            Panel(plug-X*.012f,plug+Z*.013f,plug+X*.012f,plug-Z*.013f,
                                Y,0x654937,Wood,0x80624b);
                        }
                    }
                    start = stop;
                    if (stop == joint) joint += 8*joist;
                }
            }
        }

        // Sweep the same rounded section through every joint. Independent
        // boxes leave wedges of sky between the rails at the bow.
        static readonly (float x, float y)[] Section =
        {
            (-.079f,-.023f),(-.079f,.019f),(-.073f,.033f),(-.059f,.042f),
            (0,.047f),(.059f,.042f),(.073f,.033f),(.079f,.019f),
            (.079f,-.023f),(.061f,-.043f),(-.061f,-.043f)
        };

        void Gunwale(V p, V q, int side, int color, bool aft, bool forward)
        {
            V u = X*side;
            for (int i = 0; i < Section.Length; i++)
            {
                var a = Section[i]; var b = Section[(i+1)%Section.Length];
                V start = u*a.x+Y*a.y, end = u*b.x+Y*b.y;
                int Tone(float h) => Tint(color,.94f+4.7f*h);
                Panel(p+start,q+start,q+end,p+end,start+end,Tone(a.y),Wood,Tone(b.y));
                if (aft) Tri(p,p+start,p+end,-Z,Umber,Wood);
                if (forward) Tri(q,q+start,q+end,Z,Umber,Wood);
            }
            // A thin bronze rub strip protects the timber from fairleads.
            V band = -u*.0805f-Y*.002f;
            Panel(p+band,q+band,q+band+Y*.011f,p+band+Y*.011f,-u,0x725737,Metal,0xb58551);
        }

        void RailPost(V p, float height, V heel = default)
        {
            Spar(p+heel,p+Y*height,.077f,.063f,Umber,Wood,7);
            foreach (float y in new[] { height-.136f, height-.015f })
                Spar(p+Y*y,p+Y*(y+.047f),.079f,.078f,Brass,Metal,7,false);
        }

        void Plank(V a, float left, float right, float depth, int c, ulong key)
        {
            V b = a+Z*depth;
            foreach (int s in Sides)
            {
                V l = a+X*(s*left), r = b+X*(s*right);
                // The caulk is flush. An open, dark crevice aliases at a distance.
                V bevel = Z*.013f;
                Panel(a,b-bevel,r-bevel,l,Y,c,Wood,Tint(c,.71f));
                Panel(b-bevel,r-bevel,r,b,Y,Tint(c,.75f),Wood,Tint(c,.518f));
                Panel(a,l,l-Y*.033f,a-Y*.033f,-Z,Tint(c,.69f),Wood);
                Panel(b,r,r-Y*.033f,b-Y*.033f,Z,Tint(c,.67f),Wood);
                V nail = (l+r)*.5f-X*(s*.226f)+Y*.002f;
                Panel(nail-X*.023f,nail+Z*.019f,nail+X*.023f,nail-Z*.019f,Y,Pitch,Metal);
                for (ulong i = 1; i <= 3; i++)
                {
                    float w = Min(left,right);
                    V grain = a+X*(w*s*(.2f+.57f*Rules.Unit(key,i)))+
                              Z*(depth*(.1f+.8f*Rules.Unit(key,i+12)))+Y*.0015f;
                    Tri(grain-X*(w*.18f),grain+Z*(.009f+.007f*Rules.Unit(key,i+20)),
                        grain+X*(w*.19f),Y,Tint(c,i == 1 ? 1.08f : .74f),Wood,c);
                }
            }
        }

        internal void Launch()
        {
            V deck = Y*Harbor.Deck;
            Vessel(deck,true);
            V mast = deck+Pennants.Boat;
            Spar(mast,mast+Y*6.1f,.158f,.065f,Oak,Wood,12);
            for (int i = 0; i < 4; i++)
            {
                float h = .27f+i*.63f;
                Spar(mast+Y*h,mast+Y*(h+.086f),.173f-i*.009f,.166f-i*.009f,Brass,Metal,10);
            }
            V yard = mast+Y*2.53f-Z*.145f;
            Spar(yard-X*.55f,yard+X*2.79f,.088f,.058f,Pine);
            Furl(yard-X*.47f,yard+X*2.62f,Y,.082f,.158f,6,Red);
            V peak = mast+Y*5.93f;
            Cord(peak,yard+X*2.66f,.06f,.021f);
            Cord(peak,deck+new V(-1.79f,.59f,3),.12f,.019f,Tar);
            Cord(peak,deck+new V(1.81f,.59f,-3),.09f,.019f,Tar);
            Pennant(mast+Y*Pennants.BoatHeight,Pennants.BoatScale,Red);
            Coil(deck+new V(1.39f,0,-1.98f),.298f);
            foreach (int s in Sides)
            {
                V foot = deck+X*(s*1.58f);
                Box(foot+Y*.32f,.386f,.088f,2.42f,Oak);
                foreach (int e in Sides) Box(foot+Z*e+Y*.16f,.21f,.32f,.125f,Pine);
                V rowlock = foot+X*(s*.27f)+Y*.42f;
                Hoop(rowlock,X,Y,.108f,.026f,Brass,Metal,10);
                Spar(rowlock-Z*2.32f,rowlock+Z*1.82f,.043f,.061f,Oak);
                Beam(rowlock+Z*1.82f,rowlock+Z*2.66f,.195f,Red,Wood,.061f);
                V stem = deck+X*(s*1.482f)+Z*4.243f;
                Turn(stem,Wood,8,(0,.078f,Pine),(.648f,.081f,Pine),(.799f,.092f,Teak),(.854f,.069f,Oak));
                Spar(stem+Y*.733f,stem+Y*.797f,.1f,.095f,Gold,Metal);
                Cord(stem+Y*.713f,deck+new V(s*1.789f,.614f,3),.129f,.022f);
                for (int j = 0; j < 3; j++)
                    Spar(stem+Y*(.523f+j*.047f),stem+Y*(.566f+j*.047f),.099f,.098f,Hemp,Cloth,8,false);
            }
        }
    }
}
