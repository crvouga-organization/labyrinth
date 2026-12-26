using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    public static partial class District
    {
        // Project the continuous side from the same moulds as the hull.
        // Older cutters had a finer entry. Read the third seam at the
        // guide to keep the rake of a previously fitted cutter.
        public static void CutterPlanks(Chunk hull, System.Action<V,V,V> face) => Workshop.PortPlanks(hull,face);
    }

    internal sealed partial class Workshop
    {
        // Narrow hung transom, hollow entry and a high, raked forefoot.
        // A clinker lap projects past the seam of the strake below it.
        static readonly float[] Moulds = {
            -Tender.HalfLength,-2.766f,-2.584f,-2.337f,Tender.LockZ,Tender.SternEye,
            -1.42f,Tender.Stern,-Tender.Gap,-.414f,0,.414f,Tender.Gap,Tender.Toe,
            1.42f,1.74f,-Tender.SternEye,2.287f,2.482f,Tender.Head,Tender.BowEye,Tender.HalfLength
        };
        const int Fleck = 0xe4d2a8, Boot = 0x933e29, Blue = 0x273638, Ash = 0xc69c64;
        static readonly (float h, float b, int paint)[] Laps = {
            (-.211f,.035f,Pitch),(-.186f,.413f,0x793925),(-.128f,.688f,0x893927),
            (-.036f,.831f,Boot),(.067f,.914f,0x8f3724),(.160f,.959f,0x923f2a),
            (.225f,.976f,0x292f30),(.299f,.984f,0x323b3a),(.367f,.995f,0x283336),
            (.395f,1,0xd2ae70),(.436f,1,0x313c3d)
        };
        static V Lap(float z, int side, int row, bool original = false)
        {
            var (h,b,_) = Laps[row];
            float sheer = Tender.Sheer(z);
            float aft = Rules.Ease((-z-1.466f)/(Tender.HalfLength-1.466f));
            float stem = Rules.Ease((z-2.002f)/(Tender.HalfLength-2.002f));
            float flare = Rules.Clamp((z-Tender.Head)/(Tender.HalfLength-Tender.Head),0,1);
            float scale = Rules.Clamp((h+.21f)/.646f,0,1);
            float y = h+sheer*(.161f+.839f*scale);
            // Keep the multiplication order of the issued moulds.
            float width = Tender.Beam(z)*(1-.917f*flare)*(1-(.31f*aft+.451f*stem)*(1-scale));
            if (original || z <= Tender.Toe)
                return new V(side*width*b,y,z+(.388f*aft-.376f*stem)*(1-scale));
            // The head runs between two uprights. Carry the planks
            // around their feet and the stowed stringers, then round
            // them into the stem forward of the pins.
            float bed = Rules.Ease((y+Tender.Stringer+.052f)/.031f);
            float slot = Rules.Ease((z-Tender.Toe)/.612f)*bed;
            float shoulder = Tender.Landing+.59f*(Tender.Beam(z)-Tender.Landing);
            float reach = Max(width*b,slot*shoulder*(.996f+.004f*scale)*(1-.917f*flare));
            float rake = stem*(1-bed+.43f*flare*bed);
            // The pivot is on the upper face. Cut the shoulder ahead
            // of the forward sweep of its lower edge.
            float pin = (.038f*Tender.Drop/Tender.BrowLength+.006f+.023f*scale)*stem*bed*(1-flare);
            return new V(side*reach,y,z+pin-.376f*rake*(1-scale));
        }

        static (V p,V q,V r,V t,V edge) Plank(float a, float b, int side, int row, bool original = false)
        {
            V p = Lap(a,side,row-1,original), q = Lap(b,side,row-1,original);
            V r = Lap(b,side,row,original), t = Lap(a,side,row,original);
            return (p,q,r,t,X*side*.014f*(row < 4 ? .45f : 1));
        }

        internal static void PortPlanks(Chunk hull, System.Action<V,V,V> face)
        {
            V seam = Lap(Tender.Head,-1,3,true);
            bool original = false;
            foreach (var v in hull.Vertices)
                if (V.DistanceSquared(new V(v.X,v.Y,v.Z),seam) < 1e-8f) { original = true; break; }
            for (int i = 1; i < Moulds.Length; i++)
            for (int row = 1; row < Laps.Length; row++)
            {
                var (p,q,r,t,edge) = Plank(Moulds[i-1],Moulds[i],-1,row,original);
                face(p+edge,q+edge,r);
                face(p+edge,r,t);
            }
        }

        // Bevel the lining towards each end where the two planks meet.
        static V Lining(V plank, V n) => plank-n*Min(.025f,Abs(plank.X)*.5f);

        internal void ShipTender()
        {
            int last = Laps.Length-1;
            for (int i = 1; i < Moulds.Length; i++)
            {
                float a = Moulds[i-1], b = Moulds[i];
                foreach (int s in Sides)
                {
                    bool gap = s > 0 && a >= -Tender.Gap && b <= Tender.Gap;
                    V n = X*s;
                    for (int row = 1; row <= (gap ? 4 : last); row++)
                    {
                        var (p,q,r,t,edge) = Plank(a,b,s,row);
                        if (gap && row == 4) { r.Y = -.006f; t.Y = -.006f; r.X = t.X = Tender.Hinge; }
                        int paint = Laps[row].paint;
                        Panel(p+edge,q+edge,r,t,n,Tint(paint,.90f),Wood,paint);
                        Panel(p,q,q+edge,p+edge,-Y,Pitch,Wood);
                        Panel(Lining(p,n),Lining(q,n),Lining(r,n),Lining(t,n),-n,
                            row == last ? Oak : 0x695340,Wood,row == last ? Ash : 0x997857);
                        if ((i&1) == 1 && row >= 5 && row % 2 == 1)
                        {
                            V nail = V.Lerp(p,t,.36f)+edge*.62f+Z*.018f;
                            Spar(nail-n*.01f,nail+n*.009f,.008f,.008f,Copper,Metal,5);
                        }
                    }
                    if (gap) continue;
                    V l = Lap(a,s,last), m = Lap(b,s,last);
                    // Narrow the capping around the working head. Keep
                    // the overhang outside the travel of the raised plank.
                    bool nose = b > Tender.Head-.35f;
                    V rail = n*(nose ? .005f : -.021f)+Y*.022f;
                    Beam(l+rail,m+rail,nose ? .066f : .095f,Teak,Wood,.048f);
                    V rim = n*(nose ? .005f : -.017f)+Y*.044f;
                    Beam(l+rim,m+rim,nose ? .047f : .076f,Ash,Wood,.009f);
                    Beam(l+n*.008f-Y*.049f,m+n*.008f-Y*.049f,.039f,0xd2ae70,Wood,.023f);
                    if (a > -2.66f && a < 2.62f)
                    {
                        // Leave the guide slot clear even when the
                        // cleated plank is flat between the thwarts.
                        V Rib(V p) => a <= Tender.Toe ? p :
                            new V(s*Max(Abs(p.X),Tender.Landing-.017f),p.Y,p.Z);
                        V elbow = Rib(Lap(a,s,5)-n*.039f);
                        Beam(Rib(Lap(a,s,2)-n*.046f),elbow,.048f,Teak,Wood,.034f);
                        Beam(elbow,Rib(l-n*.052f),.046f,Oak,Wood,.038f);
                        Spar(l-n*.043f+Y*.048f,l-n*.043f+Y*.055f,.01f,.01f,Brass,Metal,6);
                    }
                }
            }

            foreach (int s in Sides)
            for (int row = 1; row <= last; row++)
            {
                float z = s*Tender.HalfLength;
                V a = Lap(z,-1,row-1), b = Lap(z,1,row-1), c = Lap(z,1,row), d = Lap(z,-1,row);
                Panel(a,b,c,d,Z*s,Laps[row].paint,Wood);
                Panel(a-Z*s*.041f,b-Z*s*.041f,c-Z*s*.041f,d-Z*s*.041f,-Z*s,Oak,Wood);
            }
            Beam(new V(0,-.21f,-2.516f),new V(0,-.21f,2.578f),.104f,Pitch,Wood,.118f);
            Beam(new V(0,-.153f,-2.523f),new V(0,.681f,-2.853f),.073f,Teak);
            V forefoot = new V(0,-.165f,2.508f);
            V knee = new V(0,-.096f,Tender.HalfLength-.141f);
            V stemHead = new V(0,.938f,Tender.HalfLength-.025f);
            Beam(forefoot,knee,.092f,Teak);
            Beam(knee,stemHead,.078f,Teak);
            Beam(knee+Z*.036f,stemHead+Z*.034f,.034f,Copper,Metal,.022f);
            Duckboards();
            CutterThwarts();
            CutterGear();
        }

        // At the lower edge of a board, intersect each mould with its
        // horizontal plane. Cut both ends to the inside of the lining.
        static V MouldSection(int station, float y)
        {
            float z = Moulds[station];
            V a = Lap(z,1,0);
            for (int row = 1; row < Laps.Length; row++)
            {
                V b = Lap(z,1,row);
                if (b.Y >= y) return Lining(V.Lerp(a,b,(y-a.Y)/(b.Y-a.Y)),X);
                a = b;
            }
            return Lining(a,X);
        }

        static float EndOfBoard(float edge, float y, int end)
        {
            int i = System.Array.IndexOf(Moulds,0f);
            V a = MouldSection(i,y);
            for (i += end; i >= 0 && i < Moulds.Length; i += end)
            {
                V b = MouldSection(i,y);
                if (b.X < edge) return a.Z+(b.Z-a.Z)*(edge-a.X)/(b.X-a.X);
                a = b;
            }
            return a.Z;
        }

        static float CrossCut(float z, float y)
        {
            V a = MouldSection(0,y);
            for (int i = 1; i < Moulds.Length; i++)
            {
                V b = MouldSection(i,y);
                if (b.Z >= z) return a.X+(b.X-a.X)*(z-a.Z)/(b.Z-a.Z);
                a = b;
            }
            return a.X;
        }

        void Duckboards()
        {
            // Nine boards end at the travelling heel. A lower oak
            // shoe takes the end as it runs forward under load.
            float heel = Tender.Head-Tender.BrowLength;
            const float pitch = (2*BrowHalf+.004f)/9;
            for (int k = -6; k <= 6; k++)
            {
                float x = k*pitch, edge = Abs(x)+pitch*.5f;
                float end = EndOfBoard(edge,-.044f,-1)+.043f;
                float toe = Abs(k) <= 4 ? heel-.003f : EndOfBoard(edge,-.044f,1)-.016f;
                Box(new V(x,-.023f,(end+toe)*.5f),pitch-.004f,.042f,toe-end,
                    k%4 == 0 ? 0xad8456 : k%3 == 0 ? 0x917450 : 0xa68156);
            }
            Box(new V(0,-.064f,(heel+Tender.Toe)*.5f),2*BrowHalf,.044f,Tender.Toe-heel+.04f,Oak);
            // A sill under the washboard carries the lower hinge.
            Box(new V(Tender.Hinge-.102f,-.02f,0),.215f,.038f,2*Tender.Gap,Teak);
            // A short breast hook carries the pins of the landing plank.
            // Its head follows slots on the two sides of the stem.
            const float bulkhead = Tender.Head+.055f;
            for (int i = 0; i < 7; ++i)
            {
                float y = .06f+i*.127f;
                float half = CrossCut(bulkhead+.012f,y-.062f)+.011f;
                Box(new V(0,y,bulkhead),2*half,.124f,.023f,i == 6 ? Ash : Teak);
            }
            // Undercut the lip by the pitch of the raised brow. Its
            // lower edge sweeps forward as the head pin climbs the slot.
            const float bevel = .074f*Tender.Ramp;
            Slab(new V(0,Tender.Drop-.037f,(Tender.HalfLength+Tender.Head)/2),
                X*(Tender.Landing*2),Y*.074f-Z*bevel,Z*(Tender.HalfLength-Tender.Head-bevel),Oak);
            Box(new V(0,Tender.Drop-.014f,Tender.HalfLength-.023f),1.16f,.028f,.047f,Ash);
            foreach (int s in Sides)
            {
                V n = X*s;
                V band = n*.294f+Z*(bulkhead-.017f);
                Box(band+Y*.433f,.049f,.829f,.012f,Iron,Metal);
                for (int i = 0; i < 7; ++i)
                {
                    V bolt = band+Y*(.06f+i*.127f);
                    Spar(bolt-Z*.005f,bolt-Z*.011f,.013f,.012f,Brass,Metal,6);
                }
                V post = n*(Tender.Landing-.009f)+Z*Tender.Head;
                Beam(post,post+Y*.9f,.053f,Teak);
                Beam(post-n*.014f,post+Y*.857f-n*.014f,.017f,Iron,Metal,.039f);
                V horn = new V(.457f*s,Tender.Drop,2.763f);
                Spar(horn,horn+Y*.066f,.024f,.025f,Brass,Metal);
                Spar(horn+Y*.049f-Z*.066f,horn+Y*.049f+Z*.066f,.017f,.017f,Brass,Metal);
                foreach (int end in Sides)
                {
                    V eye = TenderRig.Eye(s,end);
                    V foot = eye-Y*.077f;
                    // Through-bolts carry the boat's weight to a doubled
                    // frame. The open eye remains aboard when released.
                    V knee = end < 0 ? new V(s*.435f,.071f,Tender.SternEye) :
                        new V(s*(Tender.Landing+.014f),.587f,Tender.Head);
                    Beam(knee,foot-Y*.024f,.079f,Teak,Wood,.068f);
                    V rub = Lap(end < 0 ? Tender.SternEye : Tender.Head,s,Laps.Length-1);
                    Beam(rub-n*(end < 0 ? .046f : 0)-Y*.128f,foot-Y*.065f,.068f,Oak);
                    Box(foot-Y*.022f,.095f,.046f,.152f,Iron,Metal);
                    Hoop(eye,Z,Y,.071f,.018f,Brass,Metal,14);
                    Beam(foot+Z*.055f,foot-Y*.232f+n*.021f,.043f,Iron,Metal,.024f);
                    Beam(foot-Z*.055f,foot-Y*.232f+n*.021f,.043f,Iron,Metal,.024f);
                }
            }
        }

        void CutterThwarts()
        {
            // Three transverse boards on oak knees. Split the fore pair
            // around the brow so two riders can sit clear of its track.
            const float seat = Tender.Seat;
            for (int i = 0; i < 3; i++)
            {
                float z = Tender.Stern-.085f-i*.161f;
                float width = Min(1.83f-i*.069f,2*CrossCut(z-.079f,seat-.052f));
                Box(new V(0,seat-.026f,z),width,.052f,.157f,i == 0 ? Ash : i == 1 ? 0xb89060 : Oak);
            }
            foreach (int s in Sides)
            {
                V n = X*s;
                for (int i = 0; i < 3; i++)
                {
                    float z = Tender.Toe+.085f+i*.167f;
                    float width = Min(.392f-.042f*i,CrossCut(z+.082f,seat-.052f)-Tender.Landing);
                    Box(n*(Tender.Landing+width*.5f)+new V(0,seat-.026f,z),
                        width,.052f,.163f,i == 0 ? Ash : Oak);
                }
                for (int end = -1; end <= 1; end += 2)
                {
                    V bed = n*.689f+Z*(end*1.358f);
                    V knee = bed+Y*(seat-.08f);
                    Beam(bed,knee,.081f,Teak);
                    Beam(knee-n*.093f,knee+n*.162f+Y*.032f,.068f,Oak);
                    Beam(knee+Y*.016f-Z*.19f,knee+Y*.016f+Z*.19f,.087f,Teak);
                    foreach (int k in Sides)
                    {
                        V rivet = bed+n*.048f+Y*seat+Z*(k*.146f);
                        Spar(rivet,rivet+Y*.009f,.013f,.011f,Brass,Metal,6);
                    }
                }
                V mounting = new V(s*Tender.LockX,Tender.LockY,Tender.LockZ);
                V socket = mounting-Y*.082f;
                V timber = Lap(Tender.LockZ,s,Laps.Length-1);
                Box(timber-n*.029f+Y*.038f,.13f,.076f,.219f,Teak);
                Box(timber-n*.029f+Y*.081f,.135f,.022f,.213f,Iron,Metal);
                Spar(timber+Y*.045f,socket,.033f,.025f,Brass,Metal);
                Hoop(mounting,Z,Y,.066f,.014f,Brass,Metal,14);
            }
            Box(new V(0,.023f,-2.147f),2*CrossCut(-2.211f,0),.046f,.128f,Oak);
            Box(new V(0,.073f,-2.196f),2*CrossCut(-2.223f,.044f),.058f,.053f,Pitch);
            Box(new V(0,.429f,-2.555f),2*CrossCut(-2.71f,.401f),.055f,.31f,Ash);
            Box(new V(0,.215f,-2.431f),2*CrossCut(-2.451f,.009f),.412f,.039f,Blue);
        }

        void CutterGear()
        {
            // Coiled painter and two flax fenders lashed to the rail.
            Coil(new V(0,.461f,-2.555f),.127f);
            Cord(new V(.038f,.467f,-2.529f),new V(-.309f,.614f,-2.639f),.039f,.013f,Hemp,5);
            foreach (int i in Sides)
            {
                float z = i*.573f;
                V top = new V(-1.117f,.38f,z);
                V end = top-Y*.233f;
                Cord(new V(-.967f,.448f,z),top+Y*.015f,.011f,.013f,Hemp,4);
                Spar(top,end,.054f,.066f,Hemp,Rope,8);
                for (int k = 0; k < 5; k++)
                    Hoop(top-Y*(.022f+.047f*k),X,Z,.059f,.013f,k%2 == 0 ? 0xb69661 : Hemp,Rope,9);
            }
            // The only open run above the sole is the two-part washboard.
            foreach (int end in Sides)
            {
                V bolt = new V(Tender.Hinge,0,end*(Tender.Gap+.044f));
                Box(bolt+Y*.229f,.07f,.458f,.074f,Teak);
                Box(bolt+Y*.403f,.084f,.058f,.09f,Brass,Metal);
            }
        }

        const float BrowHalf = Tender.Landing-.049f;

        void LandingBrow()
        {
            float length = Tender.BrowLength;
            const float half = BrowHalf;
            for (int i = -2; i <= 2; i++)
                Box(new V(i*(half*2/5),-.019f,-length*.5f),half*2/5-.004f,.038f,length,
                    i%3 == 0 ? 0xb7905e : 0x95774f);
            const float rail = half*.735f;
            for (int i = 1; i <= 6; i++)
            {
                V cleat = new V(0,.01f,-length*i/7);
                Box(cleat,2*half,.02f,.049f,Teak);
                foreach (int s in Sides)
                {
                    V bolt = cleat+X*(s*rail)+Y*.009f;
                    Spar(bolt,bolt+Y*.006f,.011f,.009f,Brass,Metal,6);
                }
            }
            foreach (int s in Sides)
            {
                float bearer = Tender.Head-Tender.Toe-.04f;
                Box(new V(s*rail,-.058f,-bearer*.5f),.059f,.047f,bearer,Blue);
                for (int k = 0; k < 2; k++)
                {
                    V p = new V(half*s,-.049f,k==0 ? -.054f : .063f-length);
                    Spar(p-X*.035f,p+X*.035f,.048f,.048f,Brass,Metal,10);
                }
            }
        }
    }
}
