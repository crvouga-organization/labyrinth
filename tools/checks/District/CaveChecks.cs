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
                        Require(face.Y < 0,"vault faces into solid stone");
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
                float Surface(Point point) => cave.Floor+1.15f*Max(0,cave.Along(point))+.08f*cave.Across(point);
                var east = new Point(.5f,0);
                var north = east.Right*-1;
                for (int z = -10; z < 10; z++)
                for (int x = -10; x < 10; x++)
                {
                    Point a = cave.Mouth+east*x+north*z, b = a+north, c = b+east, d = a+east;
                    cave.Cut(a,Surface(a),b,Surface(b),c,Surface(c),probe);
                    cave.Cut(a,Surface(a),c,Surface(c),d,Surface(d),probe);
                }
                Require(Abs(probe.Bank-100) < .007f && probe.Arch > 4 &&
                        Abs(probe.Arch-probe.Floor) < .001f && probe.Walls > 14,
                        $"split lost the bank at turn {turn}, plan area {probe.Bank}, vault {probe.Arch}, " +
                        $"floor {probe.Floor}, walls {probe.Walls}");
            }
        }
    }
}
