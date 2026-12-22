using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static bool WorkBay(Interior room, V pane) =>
            room.Window.Distance(new Point(pane.X,pane.Z)) < .001f;

        void WindowWall(V p, V n, float width, float h, int paint, float wet, Interior room, int facing = Matte)
        {
            if (!room.Bench.Face.Equals(new Point(-n.X,-n.Z)))
            {
                Limewall(p,n,width,h,paint,wet,true,facing);
                return;
            }
            const float span = Interior.WindowWidth;
            V at = At(room.Window,room.Sill), u = V.Cross(Y,n);
            float offset = V.Dot(at-p,u);
            foreach (int s in Sides)
            {
                float length = (width-span)*.5f-s*offset;
                Limewall(at+u*(s*(span+length)*.5f),n,length,h,paint,wet,true,facing);
            }
            float head = room.WindowHead-room.Sill;
            Limewall(at,n,span,room.WindowFoot-room.Sill,paint,wet,true,facing);
            Limewall(at+Y*head,n,span,h-head,paint,wet,false,facing);
        }

        // With the shutters pinned back the bench looks straight out.
        // A full-depth oak frame joins the limewash to the inner reveal.
        void OpenLight(V pane, V n, int trim)
        {
            V u = V.Cross(Y,n);
            V middle = pane-n*.053f;
            foreach (int s in Sides)
            {
                Slab(middle+Y*(s*.552f),u*1.102f,Y*.102f,n*(s > 0 ? .403f : .542f),s > 0 ? Umber : Oak);
                Slab(middle+u*(s*(Interior.WindowWidth*.5f+.037f)),u*.074f,Y*1.019f,n*.336f,
                     Mix(trim,Umber,.48f));
                Slab(middle+u*(s*.517f)-n*.121f,u*.116f,Y*1.144f,n*.107f,trim);
                V pin = pane+u*(s*Pintle)+n*.129f;
                if (parts == null) Shutter(pin,u,n,s,trim);
                else
                {
                    float angle = ShutterAngle(pane,n,s);
                    float ca = Cos(angle), sa = Sin(angle)*s;
                    Place(s < 0 ? parts.LeftLeaf : parts.RightLeaf,pin,u*ca+n*sa,Y,n*ca-u*sa,paint:trim);
                }
            }
            Slab(middle+Y*.619f+n*.115f,u*1.198f,Y*.054f,n*.225f-Y*.036f,Teak);
            Slab(middle-Y*.588f-n*.253f,u*1.163f,Y*.048f,n*.049f,Teak);
        }
    }
}
