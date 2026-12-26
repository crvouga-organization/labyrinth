using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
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
        static V Lap(float z, int side, int row)
        {
            var (h,b,_) = Laps[row];
            float sheer = Tender.Sheer(z);
            float aft = Rules.Ease((-z-1.466f)/(Tender.HalfLength-1.466f));
            float stem = Rules.Ease((z-2.002f)/(Tender.HalfLength-2.002f));
            float flare = Rules.Clamp((z-Tender.Head)/(Tender.HalfLength-Tender.Head),0,1);
            float scale = Rules.Clamp((h+.21f)/.646f,0,1);
            float width = Tender.Beam(z)*(1-.917f*flare)*(1-(.31f*aft+.451f*stem)*(1-scale));
            return new V(side*width*b, h+sheer*(.161f+.839f*scale), z+(.388f*aft-.376f*stem)*(1-scale));
        }

        internal void ShipTender()
        {
            int last = Laps.Length-1;
            for (int i = 1; i < Moulds.Length; i++)
            {
                float a = Moulds[i-1], b = Moulds[i];
                foreach (int s in Sides)
                {
                    bool gap = s > 0 && a >= -Tender.Gap && b <= Tender.Gap;
                    V n = X*s, lap = n*.014f;
                    for (int row = 1; row <= (gap ? 4 : last); row++)
                    {
                        V p = Lap(a,s,row-1), q = Lap(b,s,row-1), r = Lap(b,s,row), t = Lap(a,s,row);
                        if (gap && row == 4) { r.Y = -.006f; t.Y = -.006f; r.X = t.X = Tender.Hinge; }
                        V edge = lap*(row < 4 ? .45f : 1);
                        int paint = Laps[row].paint;
                        Panel(p+edge,q+edge,r,t,n,Tint(paint,.90f),Wood,paint);
                        Panel(p,q,q+edge,p+edge,-Y,Pitch,Wood);
                        if (row < 4) continue;
                        Panel(p-n*.025f,q-n*.025f,r-n*.025f,t-n*.025f,-n,
                            row == last ? Oak : 0x695340,Wood,row == last ? Ash : 0x997857);
                        if ((i&1) == 1 && row >= 5 && row % 2 == 1)
                        {
                            V nail = V.Lerp(p,t,.36f)+edge*.62f+Z*.018f;
                            Spar(nail-n*.01f,nail+n*.009f,.008f,.008f,Copper,Metal,5);
                        }
                    }
                    if (gap) continue;
                    V l = Lap(a,s,last), m = Lap(b,s,last);
                    Beam(l-n*.021f+Y*.022f,m-n*.021f+Y*.022f,.095f,Teak,Wood,.048f);
                    Beam(l-n*.017f+Y*.044f,m-n*.017f+Y*.044f,.076f,Ash,Wood,.009f);
                    Beam(l+n*.008f-Y*.049f,m+n*.008f-Y*.049f,.039f,0xd2ae70,Wood,.023f);
                    if (a > -2.66f && a < 2.62f)
                    {
                        V elbow = Lap(a,s,5)-n*.039f;
                        Beam(Lap(a,s,2)-n*.046f,elbow,.048f,Teak,Wood,.034f);
                        Beam(elbow,l-n*.052f,.046f,Oak,Wood,.038f);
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
            Beam(new V(0,-.17f,2.508f),new V(0,.938f,2.855f),.078f,Teak);
            Beam(new V(0,-.149f,2.544f),new V(0,.933f,2.889f),.034f,Copper,Metal,.022f);
            Duckboards();
            CutterThwarts();
            CutterGear();
        }

        void Duckboards()
        {
            // Sunlight reaches the bilge through the gaps in the sole.
            for (int k = -6; k <= 6; k++)
            {
                float x = k*.136f;
                float end = Abs(k) == 6 ? Tender.Stern : Abs(k) == 5 ? -1.78f :
                    Abs(k) == 4 ? -2.147f : Abs(k) == 3 ? -2.367f : -2.64f;
                float toe = Abs(k) <= 3 ? Tender.Head : Abs(k) == 6 ? Tender.Toe : 1.631f;
                Box(new V(x,-.021f,(end+toe)*.5f),.132f,.042f,toe-end,
                    k%4 == 0 ? 0xad8456 : k%3 == 0 ? 0x917450 : 0xa68156);
            }
            Box(new V(.934f,-.036f,0),.189f,.07f,2*Tender.Gap,Teak);
            // A short breast hook carries the pins of the landing plank.
            // Its head follows slots on the two sides of the stem.
            for (int i = 0; i < 7; ++i)
                Box(new V(0,.06f+i*.127f,Tender.Head+.036f),
                    .833f+i*.05f,.124f,.043f,i == 6 ? Ash : Teak);
            Box(new V(0,Tender.Drop-.037f,(Tender.HalfLength+Tender.Head)/2),
                Tender.Landing*2,.074f,Tender.HalfLength-Tender.Head,Oak);
            Box(new V(0,Tender.Drop-.014f,Tender.HalfLength-.019f),1.16f,.028f,.039f,Ash);
            foreach (int s in Sides)
            {
                V n = X*s;
                V post = n*(Tender.Landing-.009f)+Z*Tender.Head;
                Beam(post,post+Y*.9f,.053f,Teak);
                Beam(post-n*.023f,post+Y*.857f-n*.023f,.017f,Iron,Metal,.039f);
                V horn = new V(.457f*s,Tender.Drop,2.763f);
                Spar(horn,horn+Y*.066f,.024f,.025f,Brass,Metal);
                Spar(horn+Y*.049f-Z*.066f,horn+Y*.049f+Z*.066f,.017f,.017f,Brass,Metal);
                foreach (int end in Sides)
                {
                    V eye = TenderRig.Eye(s,end);
                    V foot = eye-Y*.077f;
                    // Through-bolts carry the boat's weight to a doubled
                    // frame. The open eye remains aboard when released.
                    V knee = end < 0 ? new V(s*.569f,.071f,Tender.SternEye) :
                        new V(s*(Tender.Landing-.009f),.587f,Tender.Head);
                    Beam(knee,foot-Y*.024f,.079f,Teak,Wood,.068f);
                    V rub = Lap(end < 0 ? Tender.SternEye : Tender.Head,s,Laps.Length-1);
                    Beam(rub-n*.046f-Y*.128f,foot-Y*.065f,.068f,Oak);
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
                Box(new V(0,seat-.026f,Tender.Stern-.085f-i*.161f),1.83f-i*.069f,.052f,.157f,
                    i == 0 ? Ash : i == 1 ? 0xb89060 : Oak);
            foreach (int s in Sides)
            {
                V n = X*s;
                for (int i = 0; i < 3; i++)
                {
                    float width = .392f-.042f*i;
                    Box(n*(Tender.Landing+width*.5f)+new V(0,seat-.026f,Tender.Toe+.085f+i*.167f),
                        width,.052f,.163f,i == 0 ? Ash : Oak);
                }
                for (int end = -1; end <= 1; end += 2)
                {
                    V bed = n*.689f+Z*(end*1.358f);
                    V knee = bed+Y*(seat-.08f);
                    Beam(bed,knee,.081f,Teak);
                    Beam(knee-n*.093f,knee+n*.162f+Y*.118f,.068f,Oak);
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
            Box(new V(0,.023f,-2.147f),.867f,.046f,.128f,Oak);
            Box(new V(0,.073f,-2.196f),.827f,.058f,.053f,Pitch);
            Box(new V(0,.429f,-2.695f),.864f,.055f,.290f,Ash);
            Box(new V(0,.215f,-2.553f),.784f,.412f,.039f,Blue);
        }

        void CutterGear()
        {
            // Coiled painter and two flax fenders lashed to the rail.
            Coil(new V(0,.461f,-2.702f),.127f);
            Cord(new V(.038f,.467f,-2.676f),new V(-.309f,.614f,-2.786f),.039f,.013f,Hemp,5);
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

        void LandingBrow()
        {
            float length = Tender.BrowLength;
            const float half = Tender.Landing-.049f;
            for (int i = -2; i <= 2; i++)
                Box(new V(i*(half*2/5),-.019f,-length*.5f),half*2/5-.004f,.038f,length,
                    i%3 == 0 ? 0xb7905e : 0x95774f);
            for (int i = 1; i <= 6; i++)
                Box(new V(0,.01f,-length*i/7),2*half,.02f,.049f,Teak);
            foreach (int s in Sides)
            {
                Box(new V(s*(half-.03f),-.058f,-length*.5f),.059f,.047f,length,Blue);
                for (int k = 0; k < 2; k++)
                {
                    V p = new V(half*s,-.049f,k==0 ? -.054f : .063f-length);
                    Spar(p-X*.035f,p+X*.035f,.048f,.048f,Brass,Metal,10);
                }
            }
        }
    }
}
