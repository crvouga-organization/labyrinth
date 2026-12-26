using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The boarding above a working mill is open to the wind through
        // screened louvres. Put one on either side of the sack line and
        // fit others between the shaft and the ends of the same wall.
        // The shaft can run off centre, even at the door.
        internal void MillEaves(MillShaft shaft, V front, V n, float half, float depth,
                                float eave, Frontage face)
        {
            if (!shaft.Grist.Fitted) return;
            V outside = At(-shaft.Axis,0);
            if (outside == n) return;
            V u = V.Cross(Y,n);
            V foot = At(shaft.Wall,front.Y), across = V.Cross(Y,outside);
            float span = outside == -n ? half : depth;
            float offset = V.Dot(foot-front+n*depth,across);
            float axle = shaft.Axle-front.Y;

            // A pair of housed knees transfers the thrust of the turning
            // axle to the masonry sill. Keep bolt heads and board ends
            // outside the swept journal and the carrier's shoulder.
            float tie = Max(2.47f,axle+.57f);
            foreach (int s in Sides)
            {
                float reach = span-s*offset-.33f;
                float run = Min(1.371f,reach-.062f);
                if (run < .77f) continue;
                V outboard = across*s;
                const float start = MillShaft.HalfWidth+.085f;
                V a = foot+outboard*start+outside*.044f;
                V b = foot+outboard*run+outside*.044f;
                if (axle > .88f)
                {
                    Housed(a+Y*(axle+.147f),b+Y*.315f,.147f,face.Frame);
                    Slab(V.Lerp(a,b,.5f)+Y*.292f,outboard*(run-start+.14f),Y*.144f,outside*.138f,Umber);
                    Housed(b+Y*.292f,b+Y*(axle+.184f),.105f,face.Frame);
                    Slab(b+Y*.445f,outboard*.181f,Y*.163f,outside*.155f,
                         Mix(face.Quarry,0x565049,.36f),Matte);
                    Batten(V.Lerp(a,b,.5f)+Y*(axle+.18f),outboard*(run-start+.14f),Y*.121f,
                           outside*.139f,face.Frame);
                }
                V slot = foot+outboard*((reach+.394f)*.5f);
                if (eave > tie+.84f)
                {
                    float width = reach-.394f;
                    Batten(slot+Y*tie+outside*.033f,outboard*width,Y*.146f,outside*.131f,face.Frame);
                    // Long walls need a middle stud to carry the ends of
                    // the slats. Short, uphill remnants stay in stone.
                    int bays = width > 3.46f ? 2 : 1;
                    for (int j = 0; j < bays; ++j)
                    {
                        float clear = width/bays;
                        V at = slot+outboard*((j+.5f-bays*.5f)*clear);
                        FlourVent(at,outside,clear-.38f,tie+.214f,eave-.232f,face);
                    }
                    if (bays == 2) Housed(slot+Y*tie,slot+Y*eave,.139f,face.Frame);
                }
            }

            // Two ledged shutters face the yard beside the hoist. Leave
            // a full, uninterrupted sack drop in front of the central tie.
            if (eave < 3.69f) return;
            float post = half*.572f;
            foreach (int s in Sides)
            {
                V end = u*s;
                V stop = front+end*post+n*.057f;
                V corner = front+end*(half-.331f)+n*.057f;
                Housed(corner+Y*2.421f,stop+Y*(eave-.061f),.119f,face.Frame);
                FlourVent(front+end*((post+.67f)*.5f),n,post-.92f,2.83f,eave-.22f,face);
            }
            float radius = Min(.469f,Min(shaft.Grist.Radius,(eave-3.02f)*.366f));
            V mark = front+Y*((eave+2.78f)*.5f)+n*.076f;
            // The millwright strikes the same divisions on the pattern
            // above the door as on the pit wheel inside.
            GearPattern(mark,n,radius,shaft.Grist.Teeth,face);
        }

        void FlourVent(V basePoint, V n, float width, float low, float high, Frontage face)
        {
            if (width < .56f) return;
            width = Min(2.35f,width);
            float foot = Max(Max(low,high-1.53f),
                             StreetLevel(basePoint,n,width*.5f+.144f,.29f)-basePoint.Y+2.283f);
            float height = high-foot;
            if (height < .585f) return;
            V u = V.Cross(Y,n);
            V p = basePoint+Y*((high+foot)*.5f);
            bool weather = face.Weather(n);
            int wood = Mix(face.Paint,0xe7c28a,weather ? .32f : .56f);
            int frame = Mix(face.Frame,0x8a4227,.49f);
            Batten(p+n*.041f,u*width,Y*height,n*.052f,Pitch);
            foreach (int s in Sides)
            {
                V edge = u*(s*width*.5f);
                Slab(p+edge+n*.091f,Y*height,u*.106f,n*.214f,frame);
                Slab(p+Y*(s*height*.5f)+n*.108f,u*(width+.235f),Y*.109f,n*.258f,frame);
            }
            int count = (int)Ceiling(height/.214f);
            float pitch = (height-.066f)/count;
            float drop = pitch*(weather ? .97f : .64f);
            V b = p+n*.072f-u*((width-.069f)*.5f);
            V length = u*(width-.069f);
            for (int i = 0; i < count; i++)
            {
                V a = b+Y*(pitch*(i+.5f-count*.5f)+drop*.5f);
                V tip = a+n*.138f-Y*drop;
                Panel(a,a+length,tip+length,tip,n,Teak,Wood,wood);
                Panel(a,tip,tip+length,a+length,-n,Umber,Wood,Tint(wood,.71f));
                Panel(tip-Y*.036f,tip+length-Y*.036f,tip+length,tip,n,Tint(wood,.74f),Wood,wood);
            }
            if (width > 1.66f)
                Housed(p+n*.177f-Y*(height*.5f),p+n*.177f+Y*(height*.5f),.086f,frame);
            V cap = p+Y*(height*.5f+.065f)+n*.133f;
            Slab(cap,u*(width+.305f),Y*.045f,n*.305f-Y*.049f,Tint(wood,1.21f));
        }

        void GearPattern(V p, V n, float radius, int teeth, Frontage face)
        {
            V u = V.Cross(Y,n);
            V Spoke(float i) => (u*Sin(Tau*i/teeth)+Y*Cos(Tau*i/teeth))*radius;
            int chalk = Mix(0xffdfa3,face.Quarry,.14f+face.Wear*.39f);
            int ground = Mix(Red,face.Paint,.16f);
            V ink = p+n*.009f;
            for (int i = 0; i < teeth; i++)
            {
                V a = Spoke(i), b = Spoke(i+1);
                Tri(p,p+a,p+b,n,ground,Wood);
                Panel(p+a,p+b,p+b-n*.051f,p+a-n*.051f,a+b,Umber,Wood);
                Panel(ink+a*.67f,ink+b*.67f,ink+b*.813f,ink+a*.813f,n,chalk,Wood);
                Panel(ink+a*.811f,ink+V.Lerp(a,b,.52f)*.811f,ink+V.Lerp(a,b,.52f)*.953f,
                      ink+a*.953f,n,chalk,Wood);
                if ((i&1) == 0)
                    Tri(ink,ink+a*.681f,ink+V.Lerp(a,b,.54f)*.681f,n,chalk,Wood);
            }
            Spar(ink,ink+n*.036f,.106f,.072f,Brass,Metal,8);
        }
    }
}
