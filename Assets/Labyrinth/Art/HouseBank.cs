using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        const float BankLift = .35f;

        // Do not bring a whole street into close detail when only
        // its sloping bank is near the eye. Keep the low stonework
        // with the fitted ground. Only this workshop holds the grid.
        Workshop pitching;
        Chunk TakeBank()
        {
            var bed = pitching;
            pitching = null;
            return bed?.Take();
        }

        // A raised house leaves a bank at the outside of its level working
        // apron. Pitch back only where the loose fill falls away sharply.
        // Stop when the old slope takes over, or feet use it as an approach.
        void BankStones(V p, V n, V u, float width, ulong key, int stone)
        {
            if (width < .28f) return;
            int cell = SurveyGrid.Index(island.Frame.ToGeographic(new Point(p.X,p.Z)));
            if (cell >= 0) stone = Mix(stone,QuarryStone(geology[cell].Rock),.46f);
            // Work out from the level apron, stopping within the grading
            // margin. Confirm the actual rise and traffic at each bed.
            const float step = .336f;
            key = Rules.Stream(key,0x42414e4b);
            int blocks = (int)Ceiling(2*width/.64f);
            for (int row = 0; row < 7; row++)
            {
                float run = 1.42f+step*row;
                int count = blocks+(row&1);
                float a = -width;
                for (int j = 1; j <= count; j++)
                {
                    ulong slot = (ulong)(row*128+j*6);
                    float stagger = j == count ? 0 : .39f*(Rules.Unit(key,slot)-.5f);
                    float b = width*(2*(j+stagger)/count-1);
                    float length = b-a;
                    V at = p+u*((a+b)*.5f)+n*(run+step*.5f);
                    a = b;
                    V head = at-n*(step*.5f), toe = at+n*(step*.5f);
                    float up = HouseBed(head), down = HouseBed(toe);
                    if (up-down < .41f*step) continue;
                    float backed = up-BearingBed(head,up);
                    float loose = down-BearingBed(toe,down);
                    if (backed < BankLift || backed-loose < .15f*step) continue;
                    Surface surface = island.Sample(new Point(at.X,at.Z));
                    if (surface.Wear > .34f || surface.Depth > 0) continue;
                    float light = .87f+.25f*Rules.Unit(key,slot+1);
                    int colour = Tint(Mix(stone,0x56564b,.34f*surface.Moisture),light);
                    PitchStone(at,n,u,length,step,loose,colour,key,slot);
                }
            }
        }

        // Stone tops follow the actual contact triangles. Bury their
        // bevels in the bank and keep the crown below tread height.
        void PitchStone(V at, V n, V u, float span, float run, float loose,
                        int stone, ulong key, ulong slot)
        {
            float half = span*.5f, depth = run*.5f;
            float rise = .018f+.010f*Rules.Unit(key,slot+2);
            const float burial = .016f;
            // The joints taper to earth at the foot of the bank and
            // beside a worn path. Sink the corners individually.
            bool Pin(ref V corner, out float height)
            {
                Surface g = island.Sample(new Point(corner.X,corner.Z));
                float bed = HouseBed(corner);
                height = rise-.026f*Rules.Ease(g.Wear/.48f);
                corner.Y = bed-burial;
                return g.Depth <= 0 && g.Wear < .5f && Abs(bed-g.Y) < .02f;
            }
            V Face(V point, float height)
            {
                point.Y = HouseBed(point)+Max(-.009f,height);
                return point;
            }
            V a = at-u*half-n*depth, b = at+u*half-n*depth;
            V c = at+u*half+n*depth, d = at-u*half+n*depth;
            if (!Pin(ref a,out float h0) || !Pin(ref b,out float h1) ||
                !Pin(ref c,out float h2) || !Pin(ref d,out float h3)) return;
            float toe = .037f*Rules.Ease((BankLift-loose)/.26f);
            if (Max(Max(h0,h1),Max(h2,h3)-toe) < .006f) return;
            float cut = .023f+.061f*Rules.Unit(key,slot+3);
            float nick = .019f+.052f*Rules.Unit(key,slot+4);
            V topA = Face(a+u*cut+n*nick,h0), topB = Face(b-u*.029f+n*cut,h1);
            V topC = Face(c-u*nick-n*.031f,h2-toe), topD = Face(d+u*.037f-n*cut,h3-toe);

            // Corners can all sit in the soil while a slab bridges a
            // narrow mill race. Test the actual diagonals and edges too.
            bool Flush(V l, V r)
            {
                V mid = (l+r)*.5f;
                return Abs(mid.Y-HouseBed(mid)) < .035f;
            }
            if (!Flush(a,b) || !Flush(b,c) || !Flush(c,d) || !Flush(d,a) ||
                !Flush(topA,topB) || !Flush(topB,topC) || !Flush(topC,topD) || !Flush(topD,topA) ||
                !Flush(topA,topC) || !Flush(topB,topD)) return;
            // Looking down, every bevel points into the bank. The
            // outside edge can be higher than the inset one on a steep
            // slope. Use the sky side, and reject a twisted shoulder.
            bool Folded(V l, V r, V s, V t) =>
                V.Dot(V.Cross(r-l,s-l),V.Cross(s-l,t-l)) <= 0 ||
                V.Dot(V.Cross(s-r,t-r),V.Cross(t-r,l-r)) <= 0;
            if (Folded(a,b,topB,topA) || Folded(b,c,topC,topB) ||
                Folded(c,d,topD,topC) || Folded(d,a,topA,topD)) return;
            pitching ??= new Workshop(island) { shadeMeshes = false };
            int edge = Tint(stone,.57f);
            pitching.Panel(topA,topB,topC,topD,Y,stone,Matte,Tint(stone,.88f));
            pitching.Panel(a,b,topB,topA,Y,edge,Matte,stone);
            pitching.Panel(b,c,topC,topB,Y,edge,Matte,stone);
            pitching.Panel(c,d,topD,topC,Y,edge,Matte,stone);
            pitching.Panel(d,a,topA,topD,Y,edge,Matte,stone);
        }
    }
}
