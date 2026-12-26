using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A ship's cutter, launched from the port waist. These laps run
        // over the rib heads, against a transom and into a raked apron.
        static readonly float[] Moulds = {
            -Tender.HalfLength,-2.92f,-2.66f,-Tender.Span,-1.94f,-1.56f,-1.15f,-Tender.Gap,
            -.41f,0,.41f,Tender.Gap,1.12f,Tender.Toe,1.64f,1.92f,Tender.Span,2.42f,
            2.62f,2.80f,Tender.Head,3.04f,Tender.HalfLength
        };
        const int Fleck = 0xe4d2a8, Boot = 0x933e29, Blue = 0x234d52, Ash = 0xc69c64;
        static readonly (float h, float b, int paint)[] Laps = {
            (-.225f,.035f,Pitch),(-.186f,.46f,Boot),(-.122f,.75f,0xa84a32),(-.044f,.909f,Boot),
            (.046f,.935f,0x9f4527),(.151f,.961f,0x8e3524),(.182f,.965f,Pitch),(.292f,.979f,Fleck),
            (.408f,.986f,0xd7c296),(.511f,.991f,Fleck),(.55f,.995f,0xd29448),(.60f,1,Blue)
        };

        static V Lap(float z, int side, int row)
        {
            var (h,b,_) = Laps[row];
            float t = Rules.Ease((z-Tender.Toe)/(Tender.Head-Tender.Toe));
            float aft = Rules.Ease((-z-1.56f)/(Tender.HalfLength-1.56f));
            float flare = Rules.Clamp((z-Tender.Head)/(Tender.HalfLength-Tender.Head),0,1);
            float rise = .28f*t+.045f*aft;
            float width = Tender.Beam(z)*(1-.70f*flare);
            return new V(side*width*b, h+rise*Rules.Clamp((h+.170f)/.77f,0,1),
                z+.23f*(aft-flare)*(.60f-h));
        }

        internal void ShipTender()
        {
            const int last = 11;
            for (int i = 1; i < Moulds.Length; i++)
            {
                float a = Moulds[i-1], b = Moulds[i];
                foreach (int s in Sides)
                {
                    bool port = s < 0, gate = !port && a >= -Tender.Gap && b <= Tender.Gap;
                    V n = X*s, lap = n*.012f;
                    for (int row = 1; row <= (gate ? 4 : last); row++)
                    {
                        V p = Lap(a,s,row-1), q = Lap(b,s,row-1), r = Lap(b,s,row), t = Lap(a,s,row);
                        if (gate && row == 4) { r.Y = -.006f; t.Y = -.006f; }
                        V edge = lap * (row < 4 ? .4f : 1);
                        int paint = Laps[row].paint;
                        Panel(p+edge,q+edge,r,t,n,Tint(paint,.90f),Wood,paint);
                        Panel(p,q,q+edge,p+edge,-Y,Pitch,Wood);
                        if (row < 4) continue;
                        Panel(p-n*.025f,q-n*.025f,r-n*.025f,t-n*.025f,-n,
                            row == last ? Oak : 0x67533e,Wood,row == last ? Ash : 0x907553);
                        if ((i&1) == 1 && row >= 5 && row % 2 == 1)
                        {
                            V nail = V.Lerp(p,t,.36f)+edge*.53f+Z*.018f;
                            Spar(nail-n*.01f,nail+n*.011f,.009f,.009f,Brass,Metal,5);
                        }
                    }
                    if (gate) continue;
                    V l = Lap(a,s,last), m = Lap(b,s,last);
                    Beam(l-n*.035f+Y*.023f,m-n*.035f+Y*.023f,.112f,Teak,Wood,.06f);
                    Beam(l-n*.022f+Y*.053f,m-n*.022f+Y*.053f,.082f,Ash,Wood,.011f);
                    Beam(l+n*.016f-Y*.073f,m+n*.016f-Y*.073f,.047f,Pitch,Wood,.044f);
                    if (i%2 == 0 && a > -2.84f && a < 2.8f)
                    {
                        V elbow = Lap(a,s,5)-n*.039f;
                        Beam(Lap(a,s,2)-n*.046f,elbow,.049f,Teak,Wood,.032f);
                        Beam(elbow,l-n*.035f,.049f,Teak,Wood,.032f);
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
            Beam(new V(0,-.205f,-2.62f),new V(0,-.205f,2.88f),.125f,Pitch,Wood,.123f);
            Beam(new V(0,-.205f,2.84f),new V(0,.90f,3.112f),.106f,Teak);
            Beam(new V(0,-.195f,2.88f),new V(0,.89f,3.147f),.044f,Copper,Metal,.027f);
            Duckboards();
            SternDrive();
            StowedSweeps();
        }

        void Duckboards()
        {
            // Centre duckboards stay dry under the rubbing strake.
            for (int k = -7; k <= 7; k++)
            {
                float x = k*.15f, end = Abs(k) > 5 ? Tender.Stern-.045f : -2.78f;
                Box(new V(x,-.023f,(end+1.61f)*.5f),.147f,.046f,1.61f-end,
                    k%4 == 0 ? 0xae8456 : k%3 == 0 ? 0x917450 : 0xa68156);
            }
            Box(new V(1.163f,-.035f,0),.12f,.07f,2*Tender.Gap,Teak);
            // The low fore lockers enclose a track for each roller.
            // The fixed stem and its shelf keep the bow watertight.
            foreach (int side in Sides)
            {
                V n = X*side;
                Box(n*.825f+new V(0,.184f,1.875f),.366f,.368f,.98f,Blue);
                Box(n*.823f+new V(0,.382f,1.875f),.373f,.046f,.98f,Oak);
                Box(n*.665f+new V(0,.202f,2.184f),.038f,.404f,.065f,Brass,Metal);
                Box(n*.677f+new V(0,.346f,2.647f),.097f,.692f,.546f,Teak);
                Box(n*.673f+new V(0,.698f,2.647f),.131f,.055f,.555f,Oak);
                Box(n*.634f+new V(0,.42f,2.882f),.028f,.932f,.132f,Iron,Metal);
                Box(n*.611f+new V(0,.40f,2.872f),.018f,.858f,.039f,Brass,Metal);
            }
            Box(new V(0,.419f,2.978f),1.24f,.839f,.09f,Blue);
            for (int i = 0; i < 6; i++) Box(new V(0,.073f+i*.136f,2.926f),1.212f,.132f,.018f,Oak);
            Box(new V(0,Tender.Drop-.052f,(Tender.HalfLength+Tender.Head)/2),
                Tender.Landing*2,Tender.Stringer,Tender.HalfLength-Tender.Head,Pine);
            Box(new V(0,Tender.Drop-.014f,3.112f),1.264f,.028f,.07f,Ash);
            foreach (int s in Sides)
            {
                V head = new V(.49f*s,.906f,3.05f);
                Spar(head,head+Y*.079f,.028f,.03f,Brass,Metal);
                Spar(head+Y*.062f-Z*.073f,head+Y*.062f+Z*.073f,.021f,.021f,Brass,Metal);
                foreach (int end in Sides)
                {
                    V eye = TenderRig.Eye(s,end);
                    V foot = eye-Y*.077f;
                    // Bolt the eye through a knee to the frame and locker.
                    V seat = new V(s*.805f,Tender.Seat,end*Tender.Span);
                    Beam(seat,foot-Y*.024f,.117f,Teak,Wood,.086f);
                    V rub = Lap(end*Tender.Span,s,Laps.Length-1);
                    Beam(rub-X*s*.052f-Y*.091f,foot-Y*.065f,.094f,Oak);
                    Box(foot-Y*.022f,.125f,.06f,.176f,Iron,Metal);
                    Hoop(eye,Z,Y,.071f,.018f,Brass,Metal,14);
                    Beam(foot+Z*.062f,foot-Y*.232f+X*s*.023f,.048f,Iron,Metal,.025f);
                    Beam(foot-Z*.062f,foot-Y*.232f+X*s*.023f,.048f,Iron,Metal,.025f);
                }
            }
            // A fixed port seat leaves the starboard embarkation lane clear.
            Box(new V(-1.014f,.166f,-.094f),.24f,.332f,2.06f,Blue);
            for (int k = 0; k < 2; k++) Box(new V(-1.078f+k*.137f,.37f,-.094f),.132f,.07f,2.072f,k == 0 ? Oak : Ash);
            foreach (int end in Sides)
            {
                float z = end*.83f;
                Box(new V(-.889f,.182f,z),.034f,.36f,.095f,Teak);
                V a = new V(1.166f,0,end*(Tender.Gap+.042f));
                Box(a+Y*.31f,.092f,.62f,.082f,Teak);
                Box(a+Y*.50f,.103f,.058f,.09f,Brass,Metal);
            }
            Coil(new V(-.785f,.014f,-1.497f),.176f);
        }

        void LandingBrow()
        {
            float length = Tender.BrowLength;
            const float half = Tender.Landing-.049f;
            Box(new V(0,-.061f,-length*.5f),2*half,.08f,length,Pitch);
            for (int i = -3; i <= 3; i++)
                Box(new V(i*(half*2/7),-.012f,-length*.5f),half*2/7-.004f,.024f,length,
                    i%3 == 0 ? 0xb7905e : 0x95774f);
            for (int i = 1; i <= 7; i++)
                Box(new V(0,.009f,-length*i/8),2*half,.018f,.042f,Teak);
            foreach (int s in Sides)
            {
                Box(new V(s*half,-.044f,-length*.5f),.034f,.104f,length,Blue);
                for (int k = 0; k < 2; k++)
                {
                    V p = new V(half*s,-.049f,k==0 ? -.054f : .063f-length);
                    Spar(p-X*.038f,p+X*.038f,.052f,.052f,Brass,Metal,10);
                }
            }
        }

        // A small inboard, with a removable, louvred seat over the drive.
        // The rudder stock carries a brass quadrant and the short tiller.
        void SternDrive()
        {
            const float end = -2.72f;
            Box(new V(0,.178f,(Tender.Stern+end)/2),1.82f,.356f,Tender.Stern-end,Blue);
            for (int i = 0; i < 5; i++)
                Box(new V(0,.371f,Tender.Stern-.078f-i*.156f),1.896f,.068f,.153f,i%2 == 0 ? Oak : Ash);
            foreach (int s in Sides)
            {
                V vent = new V(.407f*s,.188f,Tender.Stern+.009f);
                Box(vent,.535f,.235f,.022f,Tar);
                for (int i = -2; i <= 2; i++) Box(vent+Z*.018f+Y*(i*.042f),.506f,.024f,.041f,Teak);
                Box(new V(s*.826f,.176f,Tender.Stern+.004f),.044f,.352f,.034f,Brass,Metal);
                Box(new V(s*.76f,.411f,-2.52f),.052f,.012f,.151f,Brass,Metal);
            }
            Box(new V(0,.33f,-2.963f),1.47f,.66f,.465f,Pine);
            Box(new V(0,.667f,-2.941f),1.58f,.04f,.467f,Teak);
            // The two leads wrap the quadrant and fall through fairleads
            // to the reversing gear. The helm can answer a recall uncrewed.
            foreach (int s in Sides)
            {
                V hole = new V(s*.324f,.686f,-2.948f);
                Spar(hole,hole+Y*.047f,.038f,.038f,Brass,Metal);
                Cord(new V(s*.074f,.717f,Tender.Stock+.151f),hole+Y*.032f,.002f,.009f,Pitch,3);
            }
            V cowl = new V(.506f,.684f,-2.89f);
            Turn(cowl,Metal,12,(0,.115f,Brass),(.026f,.115f,Brass),(.055f,.071f,Brass),
                (.189f,.071f,Copper),(.211f,.096f,Brass),(.24f,.096f,Brass),(.263f,.047f,Gold));
            V lever = new V(-.416f,.686f,-2.843f);
            Box(lever+Y*.043f,.258f,.086f,.26f,Blue);
            Hoop(lever+Y*.082f,Z,Y,.102f,.018f,Brass,Metal);
            Spar(lever,lever+Y*.279f+Z*.072f,.021f,.016f,Iron,Metal);
            Spar(lever+Y*.273f+Z*.07f-X*.056f,lever+Y*.273f+Z*.07f+X*.056f,.03f,.03f,Teak);
            Spar(TenderRig.Hub+Z*.32f,TenderRig.Hub-Z*.057f,.032f,.028f,Brass,Metal);
        }

        void StowedSweeps()
        {
            foreach (int s in Sides)
            {
                V start = new V(-1.071f,.574f+s*.037f,-1.816f);
                V end = start+new V(.129f,0,3.475f), blade = V.Lerp(start,end,.79f);
                Spar(start,blade,.031f,.026f,Ash,Wood,7);
                Spar(start,start+Z*.16f,.022f,.021f,Pitch,Wood,7);
                Beam(blade,end,.127f,Oak,Wood,.028f);
                Beam(V.Lerp(start,end,.91f),V.Lerp(start,end,.942f),.13f,Linen,Wood,.03f);
                Beam(V.Lerp(start,end,.947f),end,.131f,Blue,Wood,.031f);
            }
            foreach (int s in Sides)
            {
                V p = new V(-1.039f,.566f,s*.673f);
                Box(p-Y*.083f,.164f,.163f,.046f,Teak);
                Hoop(p,X,Y,.092f,.011f,Hemp,Rope,11);
                Hoop(p+Z*.032f,X,Y,.092f,.011f,Hemp,Rope,11);
            }
        }
    }
}
