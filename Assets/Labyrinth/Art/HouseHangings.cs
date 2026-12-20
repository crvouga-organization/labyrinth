using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The sleeper has the closed bay nearest the bolster. Hang a
        // short gathered cloth there for privacy without shutting out
        // all the light above it. Keep the working bay uncovered.
        void BedScreen(V pane, V n, Interior room, int cloth)
        {
            V delta = At(room.Pillow,room.PillowY)-pane;
            V u = V.Cross(Y,n);
            if (V.Dot(n,delta) > 1.26f || Abs(V.Dot(u,delta)) > 1.1f) return;
            V pin = pane+n*.326f;
            int top = Mix(cloth,0xffd989,.53f);
            Beam(pin-u*.576f,pin+u*.576f,.024f,Brass,Metal);
            foreach (int s in Sides)
                Beam(pin+u*(s*.493f),pin+u*(s*.493f)-n*.107f,.036f,Teak);
            V Pleat(int i, float length)
            {
                V hook = pin+u*((i-6)*.083f);
                float belly = i%2==0 ? .016f : .054f;
                return hook-Y*(length*(1-.041f*Cos(i*PI))-.018f)+n*(belly+.009f*length);
            }
            for (int i = 0; i < 12; i++)
            {
                V a = Pleat(i,0), b = Pleat(i+1,0);
                V c = Pleat(i,.39f), d = Pleat(i+1,.39f);
                Panel(a,b,d,c,n,top,Cloth,cloth);
                Panel(c,d,Pleat(i+1,.43f),Pleat(i,.43f),n,Hemp,Cloth,Linen);
            }
        }

        // Hang outdoor clothing inside the door, clear of its swing. The
        // short worn side of a work apron faces the tool hand. Long trips
        // in a wet place warrant a shoulder cape over the apron.
        void Pegs(Residence h, Interior room, MarketRole role, int dye, float wear)
        {
            if (h.Work == Trade.Mill) return; // clear both the shaft and the front cupboard
            V u = At(room.Outward,0), n = -V.Cross(Y,u);
            V wall = At(room.Door,h.Floor)-n*(room.HalfWidth-.202f);
            float bay = room.Depth*(room.Depth > 5 ? .25f : .50f);
            V hook = wall-u*((bay-.35f)*.5f)+Y*1.741f;
            int twill = Mix(dye,0xe6a96c,.18f+.29f*wear);
            Slab(hook,u*.494f,Y*.116f,n*.068f,Teak);
            V stud = hook+n*.129f;
            Spar(hook,stud,.018f,.027f,Hemp,Wood,6);
            bool cape = h.WorkMetres > 38 && island.Climate.RainMm > 62;
            int cover = Market.For(island).LocalHides ? 0x7c472f : 0xc29b54;
            float width = cape ? .278f : .208f;
            float drop = role == MarketRole.Gardener ? .88f : 1.044f;
            V apron = hook+n*.092f-Y*.23f;
            foreach (int s in Sides)
                Strand(stud-Y*.009f-n*.029f,apron+u*(s*.119f),.012f,Hemp);
            V Fold(int i,float t)
            {
                float x = (i-4)*.25f;
                float flap = (i%2)*.041f;
                return apron+u*(x*(.126f+(width-.126f)*t))
                       +n*(flap+.014f*t)-Y*((drop+.064f*x-.71f*flap)*t);
            }
            for (int i = 0; i < 8; ++i)
            {
                V a = Fold(i,0), b = Fold(i+1,0);
                V c = Fold(i,.79f), d = Fold(i+1,.79f);
                Panel(a,b,d,c,n,twill,Cloth,Tint(twill,.77f));
                Panel(c,d,Fold(i+1,.826f),Fold(i,.826f),n,Linen,Cloth,Hemp);
                Panel(Fold(i,.826f),Fold(i+1,.826f),Fold(i+1,1),Fold(i,1),n,twill,Cloth,
                      Mix(twill,Pitch,.67f*wear));
                if (cape)
                {
                    V neck = stud+u*((i-3.5f)*.022f)+n*.024f-Y*.067f;
                    V left = Fold(i,.18f)+u*((i-4)*.032f)+n*.064f;
                    V right = Fold(i+1,.18f)+u*((i-3)*.032f)+n*.064f;
                    Panel(neck-u*.011f,neck+u*.011f,right,left,n,Tint(cover,.75f),Cloth,cover);
                }
            }
            if (role == MarketRole.Farmer || role == MarketRole.Gardener)
            {
                // A broad plaited field hat, drying crown out.
                Spar(stud,stud+n*.022f,.243f,.257f,0xd4a65e,Cloth,10);
                Spar(stud+n*.025f,stud+n*.065f,.135f,.12f,dye,Cloth,9,false);
                Spar(stud+n*.065f,stud+n*.158f,.12f,.087f,0xf1c479,Cloth,9);
            }
        }
    }
}
