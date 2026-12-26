using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A yard of dressed boards needs a dry loading face. Bring the
        // shades out over the customer, supporting them at the two door
        // posts and outer stiles. Keep the band of high lights above it.
        internal bool OutfittersShade(V front, V n, float half, float shift, float eave, Frontage face)
        {
            if (!face.Open || !face.Outfitter || half-Abs(shift) < 3.14f) return false;
            V u = V.Cross(Y,n);
            bool windward = face.Weather(n);
            float reach = windward ? 1.047f : 1.364f;
            float width = half-.378f;
            float height = Min(3.573f,face.Transom(eave)-.157f);
            float clear = front.Y+height-StreetLevel(front,n,width+.06f,reach+.038f)-2.217f;
            if (clear < .464f || height < 2.991f) return false;
            float pitch = Min(.477f,clear-.262f);
            V head = front+Y*height, fall = n*reach-Y*pitch;
            V end = head+fall;
            int paint = Mix(0x1f6179,face.Paint,.28f+face.Wear*.29f);
            int ivory = Mix(0xffdda3,face.Quarry,.32f+.41f*face.Wear);
            int wood = Mix(face.Frame,0x61351e,.49f);
            Slab(head,u*(width*2+.083f),Y*.149f,n*.187f,wood);
            Slab(end-n*.066f,u*(width*2+.063f),Y*.084f,n*.087f,Teak);

            const float jamb = Interior.HalfOpening+.163f;
            float drop = Min(.687f,clear-.073f);
            foreach (int s in Sides)
            {
                void Bracket(float x)
                {
                    V crown = head+u*x;
                    V start = crown-Y*drop;
                    V nose = crown+fall-n*.064f;
                    Housed(crown,nose,.084f,wood);
                    Housed(crown,start,.141f,wood);
                    Housed(start,V.Lerp(crown,nose,.77f),.076f,wood);
                    Slab(start,u*.169f,Y*.091f,n*.181f,Brass,Metal);
                }
                Bracket(shift+s*jamb);
                Bracket(s*(width-.061f));
                Cloth(shift+s*jamb,width*s);
            }
            Cloth(shift-jamb,shift+jamb);
            return true;

            // Stitched widths stretch across a single bracket interval.
            // The centre gathers under its own weight. The free scallops
            // are cut from the same cloth and follow the same lower edge.
            void Cloth(float start, float finish)
            {
                int count = (int)Max(3,2*Round((Abs(finish-start)-.52f)/1.18f)+1);
                V At(float x, float t)
                {
                    float sag = Sin(PI*x)*Sin(PI*t);
                    return head+u*(start+x*(finish-start))+fall*t+Y*(.042f-.119f*sag);
                }
                for (int i = 0; i < count; ++i)
                {
                    int dye = (i&1) == 0 ? paint : ivory;
                    V Canvas(float a, float t) => At((i+a)/count,t);
                    V Hem(float a, float t) =>
                        Canvas(a,1)+(n*.016f-Y*(.171f+.069f*Sin(PI*a)))*t;
                    Drape(Canvas,2,3,(a,t) => Tint(dye,1-.184f*t+.031f*Sin(PI*a)));
                    Drape(Hem,2,1,(a,t) => Tint(dye,1-.27f*t));
                }
            }
        }

        // The lee bay keeps its lengths off the soil on two iron dogs.
        // Keep the stock and braces tight to the wall and out of the
        // projection reserved for the shutters of the working light.
        internal void TimberStock(V foot, V n, float width, float high, Frontage face)
        {
            V u = V.Cross(Y,n);
            float half = Min(1.58f,width*.45f);
            float low = Max(.594f,HouseBed(foot+n*.157f)-foot.Y+.217f);
            if (high-low < .868f) return;
            V basePoint = foot+n*.029f+Y*low;
            V top = foot+n*.029f+Y*high;
            int timber = face.Timber ? 0xc38e4d : 0x956950;
            int rows = face.Stores ? 3 : 2;
            foreach (int s in Sides)
            {
                V side = u*(s*half*.686f);
                Slab((top+basePoint)*.5f+side,u*.112f,Y*(high-low+.21f),n*.109f,face.Frame);
                Housed(basePoint+side,top,.077f,face.Frame);
            }
            Slab(top+Y*.052f+n*.075f,u*(2*half+.102f),Y*.052f,n*.244f-Y*.053f,Teak);
            for (int row = 0; row < rows; row++)
            {
                V a = V.Lerp(basePoint,top,row/(float)rows)+n*.116f;
                float rise = Min(.143f,(high-low)/rows*.31f);
                int pieces = face.Stores || face.Timber ? 2 : 1;
                for (int i = 0; i < pieces; i++)
                {
                    float span = half*(1-.032f*(row+2*i));
                    V mid = a+Y*((i+.5f)*rise+.027f)+u*(.036f*Sin(row+2*i));
                    Slab(mid,u*(2*span),Y*(rise-.004f),n*.091f,Tint(timber,.97f+.17f*i-.084f*row));
                }
                foreach (int s in Sides)
                {
                    V bracket = a+u*(s*half*.686f);
                    Slab(bracket-n*.034f,u*.071f,Y*.053f,n*.203f,Iron,Metal);
                    Slab(bracket+n*.063f+Y*.064f,u*.067f,Y*.165f,n*.026f,Iron,Metal);
                    V toe = bracket+n*.077f+Y*.105f;
                    Panel(toe-u*.018f,toe-Y*.022f,toe+u*.018f,toe+Y*.022f,n,Brass,Metal);
                }
            }
        }
    }
}
