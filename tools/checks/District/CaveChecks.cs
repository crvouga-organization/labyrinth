using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        sealed class SectionCheck : ICaveMesh
        {
            internal Cavern Cave;
            internal float Bank, Floor, Arch, Walls;

            public void Face(CaveFace kind, CavePoint a, CavePoint b, CavePoint c)
            {
                V P(CavePoint p) => new V(p.At.X,p.Y,p.At.Z);
                V face = V.Cross(P(b)-P(a),P(c)-P(a));
                Require(face.LengthSquared() > 0,"vanishing cave collider");
                switch (kind)
                {
                    case CaveFace.Bank:
                    case CaveFace.Approach:
                        Require(face.Y > 0,"inverted exposed bank");
                        Bank += face.Y*.5f;
                        break;
                    case CaveFace.Floor:
                        Require(face.Y > 0 && Abs(a.Y-Cave.Floor) < .0002f,"detached floor");
                        Floor += face.Y*.5f;
                        break;
                    case CaveFace.Wall:
                        Require(Abs(face.Y) < .0001f,"leaning cut jamb");
                        Walls += face.Length()*.5f;
                        break;
                    case CaveFace.Ceiling:
                        Point centre = (a.At+b.At+c.At)*(1/3f);
                        float roof = Cave.Roof(centre);
                        Require(face.Y < 0 && Abs(roof-(a.Y+b.Y+c.Y)/3) < .001f,
                                "vault winding or clearance disagreed with the shared section");
                        Arch -= face.Y*.5f;
                        break;
                }
            }
        }

        static void BankRotations()
        {
            var section = new SiteRecord
            {
                Kind = Feature.Cavern, Why = Cause.Dissolution, At = new Point(0,-4), Y = 6,
                Direction = new Point(0,-1), Source = SurveyGrid.Index(default), Radius = 1.5f, Height = 2.6f
            };
            foreach (int turn in new[] { 0,1,3,4,5,6,8,11,12,13,17,19 })
            {
                var frame = new Geography(new Point(-460,480),Point.Forward(.25f*PI*turn/3));
                var cave = new Cavern(section,frame);
                var probe = new SectionCheck { Cave = cave };
                Point step = cave.Mouth-cave.Inward*.15f;
                Require(cave.Roof(step,.31f) <= cave.Roof(cave.Mouth+cave.Inward*.16f) &&
                        !cave.Open(step,cave.Floor,.31f,cave.Height+.1f) &&
                        float.IsPositiveInfinity(cave.Roof(step,.12f)),
                        "head clearance missed the lip while crossing");
                for (float z = .4f; z < cave.Depth-.32f; z += .15f)
                {
                    Point mid = cave.Mouth+cave.Inward*z;
                    Require(cave.Open(mid,cave.Floor,.31f,1.76f),"carrier blocked below a folded shoulder");
                    foreach (int side in new[] { -1,1 })
                    {
                        float reach = cave.Reach(z,side > 0);
                        Point rim = mid+cave.Inward.Right*(reach*side);
                        Require(reach <= cave.Radius && cave.Contains(rim,-.0002f) && !cave.Contains(rim,.0002f),
                                "cave wall lost its projected footprint");
                        Point test = mid+cave.Inward.Right*((reach-.35f)*side);
                        float height = cave.Roof(test,.31f);
                        for (int i = 0; i < 20; i++)
                        {
                            Point edge = test+Point.Forward(i*PI*.1f)*.31f;
                            Require(height <= cave.Roof(edge)+.0002f,"roof let the carrier clip a low seam");
                        }
                        float head = cave.Roof(test);
                        Require(cave.Clip(test,cave.Floor,test,cave.Floor+cave.Height+1,out _,out float end) &&
                                Abs(cave.Floor+end*(cave.Height+1)-head) <= .0005f,
                                "sight disagrees with a sloping roof face");
                    }
                }
                float Surface(Point point) => cave.Floor+1.15f*Max(0,cave.Along(point))+.08f*cave.Across(point);
                var east = new Point(.5f,0);
                var north = east.Right*-1;
                for (int z = -10; z < 10; z++)
                for (int x = -10; x < 10; x++)
                {
                    Point a = cave.Mouth+east*x+north*z, b = a+north, c = b+east, d = a+east;
                    cave.Cut(a,Surface(a),b,Surface(b),d,Surface(d),probe);
                    cave.Cut(d,Surface(d),b,Surface(b),c,Surface(c),probe);
                }
                Require(Abs(probe.Bank-100) < .007f && probe.Arch > 4 &&
                        Abs(probe.Arch-probe.Floor) < .001f && probe.Walls > 14,
                        $"split lost the bank at turn {turn}, plan area {probe.Bank}, vault {probe.Arch}, " +
                        $"floor {probe.Floor}, walls {probe.Walls}");
            }
        }
    }
}
