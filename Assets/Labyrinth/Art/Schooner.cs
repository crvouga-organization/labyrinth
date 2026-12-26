using Labyrinth.Contracts;
using static System.MathF;
using Ship = Labyrinth.Contracts.ShipLayout;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The stemhead projects beyond the forward collision rail. The
        // triangular space under its solid breast hook is inaccessible.
        static readonly float StemRun = Harbor.Beam(Harbor.ShipHalfLength)*1.05f;

        // Work up from the keel to the covering board. The upper courses
        // follow the sheer while the soles and the load waterline stay level.
        static readonly (float y, float breadth, float lift, int paint)[] Courses =
        {
            (Harbor.Sea-Harbor.Deck-Ship.Draught,.055f,0,0x442f27),
            (-Ship.Drop-.09f,.90f,0,0x793925),(-1.57f,.947f,0,0x893927),
            (Harbor.Sea-Harbor.Deck,.976f,0,0x923f2a),
            (-.61f,.985f,.2f,0x292f30),(-.44f,.992f,.36f,0x323b3a),
            (-.27f,.998f,.56f,0x283336),(-.10f,1,.74f,0x313c3d),
            (.073f,1,1,0x63432d),(.09f,1,1,0xd2ae70),
            (.194f,1,1,0x473426),(.218f,1,1,0x293435),
            (.373f,1,1,0x324042),(.53f,1,1,0)
        };

        void CoastalSchooner(V o)
        {
            const float length = Harbor.ShipHalfLength;
            const int wale = 9;
            const float gateAft = Tender.Station-Tender.Gap, gateFore = Tender.Station+Tender.Gap;
            int last = Courses.Length-1;
            float Rise(float z)
            {
                float t = z/length;
                return t*t*(.22f+.08f*t);
            }
            V Skin(float z, int s, int k)
            {
                var c = Courses[k];
                float y = c.y+c.lift*Rise(z);
                // A little overhang at each end. Keep the full floor
                // breadth amidships and tuck up only beyond the hold.
                float end = Max(0,(Abs(z)-7.5f)/(length-7.5f));
                float rake = z > 0 ? .46f : -.49f;
                // Fair the outer planking across the flat last half metre
                // of the deck, retaining every millimetre of walking width.
                const float shoulder = length-1.2f;
                float breadth = Harbor.Beam(z);
                if (z > shoulder)
                    breadth = Max(breadth,Harbor.Beam(length)+(length-z)*
                        (Harbor.Beam(shoulder)-Harbor.Beam(length))/(length-shoulder));
                return o+new V(s*breadth*c.breadth,y,z+end*end*rake*y);
            }
            V Counter(float t, int k)
            {
                V p = Skin(-length,1,k);
                return new V(o.X+(p.X-o.X)*t,p.Y,p.Z-.29f*(1-t*t));
            }
            var stations = new System.Collections.Generic.SortedSet<float>(Cuts)
                { Ship.End, Ship.Head, gateAft, gateFore };
            foreach (int s in Sides)
            {
                float prev = -length;
                foreach (float z in stations)
                {
                    if (z > prev) Bay(prev,z,s);
                    prev = z;
                }
                V Stem(int k)
                {
                    float y = Skin(length,s,k).Y-o.Y;
                    return o+new V(s*.069f,y,length+StemRun+.83f*y);
                }
                for (int k = 0; k < last; k++)
                {
                    V a = Skin(length,s,k), b = Stem(k);
                    V c = Stem(k+1), d = Skin(length,s,k+1);
                    if (s > 0) Panel(b-X*.138f,b,c,c-X*.138f,Z,Teak,Wood);
                    Strake(a,b,c,d,X*s,k);
                }
                V foot = Skin(length,s,0), end = Stem(0);
                Panel(foot,end,new V(o.X,end.Y,end.Z),new V(o.X,foot.Y,foot.Z),-Y,Tar,Wood);
                V rail = Skin(length,s,last), point = Stem(last);
                V deck = o+Z*length;
                Panel(deck,deck+X*(s*Harbor.Beam(length)),rail,rail-X*(s*Harbor.Beam(length)),-Z,Umber,Wood,Teak);
                Panel(rail,point,point-X*(s*.069f),rail-X*(s*Harbor.Beam(length)),Y,Oak,Wood);
                Gunwale(rail+Y*.06f-X*(s*.072f),point+Y*.06f-X*(s*.062f),s,Oak,false,true);
            }
            void Strake(V a, V b, V c, V d, V outward, int k)
            {
                if (k == wale)
                {
                    V offset = outward*.037f;
                    Panel(a,b,b+offset,a+offset,-Y,Umber,Wood);
                    Panel(d,c,c+offset,d+offset,Y,0xe7c78c,Wood);
                    a += offset; b += offset; c += offset; d += offset;
                }
                int shade = Courses[k].paint;
                Panel(a,b,c,d,outward,Tint(shade,.76f),Wood,shade);
            }
            void Bay(float a, float b, int s)
            {
                V outboard = X*s;
                bool gate = s < 0 && a >= gateAft && b <= gateFore;
                V bottom = Skin(a,s,0), toe = Skin(b,s,0);
                Panel(bottom,toe,new V(o.X,toe.Y,toe.Z),new V(o.X,bottom.Y,bottom.Z),-Y,Tar,Wood);
                for (int k = 0; k < last; k++)
                {
                    V l = Skin(a,s,k), r = Skin(b,s,k);
                    V u = Skin(a,s,k+1), v = Skin(b,s,k+1);
                    if (gate)
                    {
                        if (l.Y >= o.Y) break;
                        u.Y = Min(o.Y,u.Y);
                        v.Y = Min(o.Y,v.Y);
                    }
                    Strake(l,r,v,u,outboard,k);
                }
                V edge = o+Z*a+outboard*Harbor.Beam(a), end = o+Z*b+outboard*Harbor.Beam(b);
                V p = edge-Y*.004f, q = end-Y*.004f;
                V back = o+Z*a-Y*.004f, front = o+Z*b-Y*.004f;
                if (s > 0 && a >= Ship.End && b <= Ship.Head)
                {
                    Panel(back,front,front+X*Ship.Inner,back+X*Ship.Inner,Y,Umber,Wood);
                    back += X*Ship.Outer; front += X*Ship.Outer;
                }
                Panel(back,front,q,p,Y,0x624432,Wood,0x885f41);
                if (gate)
                {
                    V sill = Y*.002f;
                    Panel(edge+sill,end+sill,end+sill+X*.24f,edge+sill+X*.24f,Y,0x836244,Wood,0xb09366);
                    return;
                }
                // The raised inboard edge of the waterway covers the
                // nibbed ends and drains towards the open waist.
                V waterway = -outboard*.228f+Y*.018f;
                Panel(edge+waterway,end+waterway,end-outboard*.12f+Y*.033f,
                    edge-outboard*.12f+Y*.033f,Y,0xa6794c,Wood,0x735034);
                Panel(edge+waterway,end+waterway,q-outboard*.228f,p-outboard*.228f,
                    -outboard,Umber,Wood);
                V upper = Skin(a,s,last), next = Skin(b,s,last);
                V inset = outboard*.12f;
                Panel(edge-inset,end-inset,next-inset,upper-inset,-outboard,0x46382d,Wood,0x9c7650);
                Panel(upper,next,next-inset,upper-inset,Y,Teak,Wood);
                V cap = upper-outboard*.072f, finish = next-outboard*.072f;
                cap.Y = finish.Y = o.Y+.89f;
                Gunwale(cap,finish,s,0x976b42,a == -length || (s < 0 && a == gateFore),
                    b == length || (s < 0 && b == gateAft));
                int frames = b-a < .15f ? 0 : (int)Ceiling((b-a)/1.24f);
                for (int n = 0; n < frames; n++)
                {
                    float t = (n+.5f)/frames;
                    Beam(V.Lerp(edge,end,t)-inset,V.Lerp(cap,finish,t),.096f,Teak);
                }
                if (s < 0 && (b == gateAft || a == gateFore))
                {
                    V post = b == gateAft ? end-Z*.08f : edge+Z*.08f;
                    Box(post+X*.08f+Y*.45f,.16f,.90f,.16f,Oak);
                }
            }

            // A cambered counter closes the stern. Its crown turns into
            // the side caps, with the rudder hung under the overhang.
            for (int j = -5; j < 5; j++)
            {
                float a = j*.2f, b = (j+1)*.2f;
                for (int k = 0; k < last; k++)
                    Panel(Counter(a,k),Counter(b,k),Counter(b,k+1),Counter(a,k+1),-Z,
                        Tint(Courses[k].paint,.8f),Wood,Courses[k].paint);
                V l = Counter(a,last), r = Counter(b,last);
                V u = o+X*(Harbor.Beam(-length)*a)-Z*length;
                V v = o+X*(Harbor.Beam(-length)*b)-Z*length;
                Panel(u,v,r,l,Z,Umber,Wood,Teak);
                Beam(l,r,.116f,Oak);
                Beam(l,l+Y*.15f,.09f,Teak);
                Beam(l+Y*.15f,r+Y*.15f,.14f,Oak);
                V p = Counter(a,0), q = Counter(b,0);
                Panel(p,q,q+Z*(.29f*(1-b*b)),p+Z*(.29f*(1-a*a)),-Y,Tar,Wood);
            }
            V stock = o-Z*(length+.16f);
            Spar(stock-Y*2.31f,stock+Y*.15f,.084f,.112f,Umber);
            // Oak blade, narrow at the head and fuller at the heel.
            V rudder = stock-Y*.51f;
            V[] blade = { rudder,rudder-Z*.41f,rudder-Y*.37f-Z*.68f,
                rudder-Y*1.57f-Z*.78f,rudder-Y*1.76f-Z*.64f,rudder-Y*1.76f };
            V cheek = X*.067f;
            for (int i = 0; i < blade.Length; i++)
            {
                V a = blade[i], b = blade[(i+1)%blade.Length];
                Panel(a-cheek,a+cheek,b+cheek,b-cheek,V.Cross(X,b-a),0x603220,Wood);
                foreach (int s in Sides)
                    Tri(a+cheek*s,b+cheek*s,rudder-Y*.88f-Z*.31f+cheek*s,
                        X*s,0x813e27,Wood,0x673627);
            }
            foreach (float y in new[] { -.71f,-1.85f })
                Beam(stock+Y*y-Z*.58f,stock+Y*y+Z*1.2f,.158f,Iron,Metal);
            V stem = o+Z*(length+StemRun);
            Beam(stem-Y*.66f-Z*.548f,stem+Y*1.29f+Z*1.071f,.19f,Teak);
            foreach (int s in Sides)
            {
                V bitt = o+Z*(length-.055f)+X*(s*.208f);
                Box(bitt+Y*.633f,.157f,1.266f,.193f,Teak);
                Box(bitt+Y*1.17f,.17f,.066f,.21f,Iron,Metal);
            }
            LayDeck(o,false,length);
            HarbourRig(o);
        }
    }
}
