using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Reserve this face even in a vacant mill. The wall is framed
        // around the sleeve, so a central stud, a shutter or the inner
        // lining cannot run across the turning timber.
        MillShaft HouseDrive(Trade trade)
        {
            if (trade != Trade.Mill || !(island is ISettlement town)) return default;
            var shaft = MillShaft.For(town);
            return shaft.Connected ? shaft : default;
        }

        const float Cheek = MillShaft.SleeveRadius+.015f;
        void DriveWall(MillShaft shaft, V face, float width, float height, int paint, float wet,
                       ulong key, float corner, int facing = Matte)
        {
            V n = At(-shaft.Axis,0), u = V.Cross(Y,n);
            V foot = At(shaft.Wall,face.Y);
            float offset = V.Dot(foot-face,u);
            float level = shaft.Axle-face.Y;
            foreach (int s in Sides)
            {
                float run = width-s*offset-Cheek;
                V edge = foot+u*(s*Cheek);
                V mid = edge+u*(s*run*.5f);
                if (run > corner)
                    Limewall(mid-u*(s*corner*.5f),n,run-corner,height,paint,wet,true,facing);
                if (run > .159f)
                    Lining(mid-u*(s*.0795f)-n*.16f,-n,(run-.159f)*.5f,height);
                if (run > .01f) Footing(mid,n,run*.5f,key,wet);
                V post = edge+u*(s*.065f)-n*.052f;
                Slab(post+Y*(height*.5f),u*.13f,Y*height,n*.258f,Umber);
            }

            // A masonry pier carries the sill between the two cheeks.
            // A low earlier wheel may stop within the wall in a blind
            // socket. Leave its interior face intact below the lining.
            float low = level-Cheek, high = level+Cheek;
            float bottom = Min(HouseBed(foot+n*.09f)-face.Y-.18f,low-.15f);
            float plinth = Min(low,.29f);
            Slab(foot+Y*((plinth+bottom)*.5f),u*(2*Cheek),Y*(plinth-bottom),n*.164f,0x78695a,Matte);
            void Infill(float a, float b)
            {
                if (b > a+.001f)
                    Slab(foot-n*.05f+Y*((a+b)*.5f),u*(2*Cheek),Y*(b-a),n*.235f,Teak);
            }
            Infill(plinth,low);
            Infill(high,height);
            if (!shaft.Bearing)
                Slab(foot+Y*level-n*.124f,u*(2*Cheek),Y*(2*Cheek),n*.126f,Pitch);

            // Match the twelve flats of the iron sleeve exactly. Four
            // extra corner triangles close the square mortise on each
            // face. The drive itself supplies the bush and the spindle.
            V p = At(shaft.Wall,shaft.Axle);
            const float lip = Cheek+.012f;
            V prior = Y, cornerA = prior*lip;
            for (int i = 1; i <= 12; i++)
            {
                float angle = Tau*i/12;
                V next = i == 12 ? Y : Y*Cos(angle)+u*Sin(angle);
                V cornerB = next*(lip/Max(Abs(next.Y),Abs(next.Z)));
                foreach (int s in Sides)
                {
                    if (s < 0 && !shaft.Bearing) continue;
                    V at = p+n*(s > 0 ? .078f : -.185f);
                    Panel(at+prior*MillShaft.SleeveRadius,at+next*MillShaft.SleeveRadius,
                          at+cornerB,at+cornerA,n*s,Iron,Metal);
                    if (i%3 == 2)
                    {
                        V diagonal = new V(0,System.Math.Sign(prior.Y),System.Math.Sign(prior.Z));
                        Tri(at+cornerA,at+cornerB,at+diagonal*lip,n*s,Iron,Metal);
                        V pin = at+diagonal*.223f;
                        Spar(pin,pin+n*(s*.012f),.022f,.019f,Brass,Metal,6);
                    }
                }
                prior = next;
                cornerA = cornerB;
            }
        }
    }
}
