using static System.MathF;

namespace Labyrinth.Contracts
{
    public enum CaveFace : byte { Bank, Approach, Floor, Wall, Ceiling }

    // U and V are weights for the second and third input corner. They
    // let a renderer keep its original normals and colours on the bank.
    public readonly struct CavePoint
    {
        public readonly Point At;
        public readonly float Y, U, V;
        internal CavePoint(Point at, float y, float u, float v)
        {
            At = at;
            Y = y;
            U = u;
            V = v;
        }

        internal CavePoint Level(float y) => new CavePoint(At, y, U, V);
    }

    public interface ICaveMesh
    {
        void Face(CaveFace kind, CavePoint a, CavePoint b, CavePoint c);
    }

    public readonly partial struct Cavern
    {
        // Split an upward terrain triangle into the intact bank, daylight
        // approach and surfaces below the bank. Cross(b-a,c-a) faces air.
        // A reused destination needs no temporary lists or geometry buffers.
        public void Cut(Point a, float ay, Point b, float by, Point c, float cy, ICaveMesh mesh) =>
            Split(new CavePoint(a, ay, 0, 0), new CavePoint(b, by, 1, 0),
                  new CavePoint(c, cy, 0, 1), 0, mesh);

        float Cap(Point p, float radius = 0)
        {
            if (Bedded) return Floor + cut.Cap(Across(p),Along(p),radius);
            float x = Across(p), u = Joint(Along(p),x);
            float r = radius * Sqrt(1 + dip*dip);
            float l = x-radius, h = x+radius;
            return Min(Min(Crest(l,false),Crest(h,true)),
                       Min(Min(Limit(l,u-r,0),Limit(l,u-r,1)), Min(Limit(h,u+r,2),Limit(h,u+r,3))));
        }

        // Peel away stock terrain at the edges of the plan. Partition
        // the interior at the mouth and along the changes of roof slope
        // before testing against the actual bank. Each cut is planar.
        const int MouthPlane = 8;
        int RoofPlane => Bedded ? 19 : 15;

        float Offset(CavePoint v, int plane)
        {
            float z = Along(v.At), x = Across(v.At);
            if (plane < 4) return Side(z,plane) + (plane < 2 ? x : -x);
            if (Bedded && plane > MouthPlane) return cut.Hinge(x,z,v.Y-Floor,plane);
            float u = Joint(z,x);
            return plane switch
            {
                4 => z + Apron,
                5 => Depth - z,
                6 => Side(z,4) + x,
                7 => Side(z,5) - x,
                MouthPlane => z,
                9 => u + throwLeft,
                10 => u + throwLeft + Radius * (.36f / (1.66f - .31f)),
                11 => throwRight - u,
                12 => throwRight - u + Radius * (.18f / (1.20f - .64f)),
                13 => x,
                14 => v.Y - Floor,
                _ => v.Y - Cap(v.At)
            };
        }

        // One or two float steps at the outer survey boundary. Visit a
        // shared edge in the same direction from either of its two faces.
        const float Epsilon = .00016f;
        static CavePoint Crossing(CavePoint a, CavePoint b, float x, float y)
        {
            if (Abs(x) <= Epsilon) return a;
            if (Abs(y) <= Epsilon) return b;
            if (a.At.X > b.At.X || a.At.X == b.At.X && a.At.Z > b.At.Z)
            {
                (a,b) = (b,a);
                (x,y) = (y,x);
            }
            float t = x / (x - y);
            return new CavePoint(a.At + (b.At - a.At) * t, a.Y + (b.Y - a.Y) * t,
                                 a.U + (b.U - a.U) * t, a.V + (b.V - a.V) * t);
        }

        static bool Upright(CavePoint a, CavePoint b, CavePoint c) =>
            (b.At.Z - a.At.Z) * (c.At.X - a.At.X) - (b.At.X - a.At.X) * (c.At.Z - a.At.Z) > 1e-9f;

        void Piece(CavePoint a, CavePoint b, CavePoint c, int next, bool intact, ICaveMesh mesh)
        {
            if (!Upright(a,b,c)) return;
            if (intact) mesh.Face(CaveFace.Bank,a,b,c);
            else Split(a,b,c,next,mesh);
        }

        void Split(CavePoint a, CavePoint b, CavePoint c, int plane, ICaveMesh mesh)
        {
            for (; plane <= RoofPlane; plane++)
            {
                float x = Offset(a,plane), y = Offset(b,plane), z = Offset(c,plane);
                if (plane < MouthPlane && Max(x,Max(y,z)) <= Epsilon)
                {
                    mesh.Face(CaveFace.Bank,a,b,c);
                    return;
                }
                if (Min(x,Min(y,z)) >= -Epsilon || Max(x,Max(y,z)) <= Epsilon) continue;
                // Put the single opposite corner first without changing winding.
                if ((x < 0) == (y < 0)) { (a,b,c) = (c,a,b); (x,y,z) = (z,x,y); }
                else if ((x < 0) == (z < 0)) { (a,b,c) = (b,c,a); (x,y,z) = (y,z,x); }
                var ab = Crossing(a,b,x,y);
                var ac = Crossing(a,c,x,z);
                Piece(a,ab,ac,plane+1,plane < MouthPlane && x < 0,mesh);
                Piece(ab,b,c,plane+1,plane < MouthPlane && x >= 0,mesh);
                Piece(ab,c,ac,plane+1,plane < MouthPlane && x >= 0,mesh);
                return;
            }

            bool covered = Offset(a,MouthPlane) + Offset(b,MouthPlane) + Offset(c,MouthPlane) > 0 &&
                           Offset(a,RoofPlane) + Offset(b,RoofPlane) + Offset(c,RoofPlane) > 0;
            if (covered)
            {
                mesh.Face(CaveFace.Bank,a,b,c);
                mesh.Face(CaveFace.Floor,a.Level(FloorAt(a.At)),b.Level(FloorAt(b.At)),c.Level(FloorAt(c.At)));
                mesh.Face(CaveFace.Ceiling,a.Level(Cap(a.At)),c.Level(Cap(c.At)),b.Level(Cap(b.At)));
            }
            else mesh.Face(CaveFace.Approach,Pad(a),Pad(b),Pad(c));
            Edge(a,b,covered,mesh);
            Edge(b,c,covered,mesh);
            Edge(c,a,covered,mesh);
        }

        CavePoint Pad(CavePoint a) => a.Level(FloorAt(a.At,a.Y));
        bool On(CavePoint a, CavePoint b, int plane) =>
            Abs(Offset(a,plane)) <= Epsilon && Abs(Offset(b,plane)) <= Epsilon;

        static void Jamb(CavePoint a, CavePoint b, CavePoint c, ICaveMesh mesh)
        {
            float rise = a.At.Equals(b.At) ? a.Y-b.Y : a.At.Equals(c.At) ? a.Y-c.Y : b.Y-c.Y;
            Point edge = a.At.Equals(b.At) ? c.At-a.At : b.At-a.At;
            if (rise * rise * edge.Squared > 1e-14f) mesh.Face(CaveFace.Wall,a,b,c);
        }

        void Edge(CavePoint a, CavePoint b, bool covered, ICaveMesh mesh)
        {
            if (On(a,b,0) || On(a,b,1) || On(a,b,2) || On(a,b,3) || On(a,b,5) ||
                On(a,b,6) || On(a,b,7))
            {
                var left = covered ? a.Level(Cap(a.At)) : a;
                var right = covered ? b.Level(Cap(b.At)) : b;
                Jamb(Pad(a),left,right,mesh);
                Jamb(Pad(a),right,Pad(b),mesh);
            }
            else if (covered && On(a,b,MouthPlane))
            {
                // Exposed stone above the throat faces daylight.
                Jamb(a.Level(Cap(a.At)),b,a,mesh);
                Jamb(a.Level(Cap(a.At)),b.Level(Cap(b.At)),b,mesh);
            }
        }
    }
}
