using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The runner ascends an inclined, tapered polygon. A straight
        // path between its leaves would cut a chord through the trunk.
        // Stop on every intercepted edge, including the change in taper.
        void HostVine(Trunk bole, float height, int green)
        {
            V axis = V.Normalize(bole.Fork-bole.Start), u = Across(axis), v = V.Cross(axis,u);
            float Angle(V ray) => Atan2(V.Dot(ray,v),V.Dot(ray,u));
            float pitch = Max(.184f,height/16f), side = Tau/bole.Sides;
            float start = bole.Foot.Y, heading = Angle(bole.Reach);
            int old = Tint(green,.67f);
            V from = default, wing = default;
            void Grip(float level, float angle, bool first)
            {
                V n = u*Cos(angle)+v*Sin(angle);
                // A 7 mm lift keeps the 18 mm ribbon clear even on the
                // tightest turn of a five-sided palm. Its underside bears
                // on the same contact as the root of an epiphyte.
                V next = bole.Grip(level,n)+n*.007f;
                V edge = V.Cross(axis,n)*.009f;
                if (!first)
                {
                    if (V.DistanceSquared(from,next) < 1e-8f) return;
                    Panel(from-wing,from+wing,next+edge,next-edge,n,old,Leaf);
                }
                from = next; wing = edge;
            }
            Grip(start,heading,true);
            for (int i = 1; i*pitch <= height; i++)
            {
                float end = bole.Foot.Y+i*pitch;
                if (end > bole.Fork.Y) break;
                V ray = Turn(bole.Reach,i*.52f);
                float turn = Angle(ray);
                // The projected bearing increases through the seam at pi.
                turn += Tau*Ceiling((heading-turn)/Tau);
                float waist = (bole.Waist.Y-start)/(end-start);
                for (float corner = (Floor(heading/side)+1)*side; corner < turn; corner += side)
                {
                    float t = (corner-heading)/(turn-heading);
                    if (waist > 0 && waist < t)
                    {
                        Grip(bole.Waist.Y,heading+(turn-heading)*waist,false);
                        waist = 0;
                    }
                    Grip(start+(end-start)*t,corner,false);
                }
                if (waist > 0 && waist < 1) Grip(bole.Waist.Y,heading+(turn-heading)*waist,false);
                Grip(end,turn,false);

                V tip = from+V.Cross(Y,ray)*(i%2 == 0 ? .18f : -.18f)+ray*.074f+Y*.06f;
                if (!bole.Crowded(from,tip,.118f+WindReach(.23f)))
                    smallLeaves.Add(new Spray(from,tip,Y*.118f,Tint(green,.81f),Tint(green,1.18f),.23f));
                start = end;
                heading = turn;
            }
        }
    }
}
