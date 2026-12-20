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

        float Vault(float across) => Floor + Height - Max(0, across - Crown) * Bevel;
        float Cap(Point p) => Vault(Abs(Across(p)));

        // Peel away stock terrain on the four plan boundaries. Partition
        // the inside at the mouth and both shoulders, then on the two
        // intersections with the bed. Every plane cuts each piece once.
        float Offset(CavePoint v, int plane) => plane switch
        {
            0 => Across(v.At) + Radius,
            1 => Radius - Across(v.At),
            2 => Along(v.At) + Apron,
            3 => Depth - Along(v.At),
            4 => Along(v.At),
            5 => Crown + Across(v.At),
            6 => Crown - Across(v.At),
            7 => v.Y - Floor,
            _ => v.Y - Cap(v.At)
        };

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
            for (; plane <= 8; plane++)
            {
                float x = Offset(a,plane), y = Offset(b,plane), z = Offset(c,plane);
                if (plane < 4 && Max(x,Max(y,z)) <= Epsilon)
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
                Piece(a,ab,ac,plane+1,plane < 4 && x < 0,mesh);
                Piece(ab,b,c,plane+1,plane < 4 && x >= 0,mesh);
                Piece(ab,c,ac,plane+1,plane < 4 && x >= 0,mesh);
                return;
            }

            bool covered = Offset(a,4) + Offset(b,4) + Offset(c,4) > 0 &&
                           Offset(a,8) + Offset(b,8) + Offset(c,8) > 0;
            if (covered)
            {
                mesh.Face(CaveFace.Bank,a,b,c);
                mesh.Face(CaveFace.Floor,a.Level(Floor),b.Level(Floor),c.Level(Floor));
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
            if (On(a,b,0) || On(a,b,1) || On(a,b,3))
            {
                var left = covered ? a.Level(Cap(a.At)) : a;
                var right = covered ? b.Level(Cap(b.At)) : b;
                Jamb(Pad(a),left,right,mesh);
                Jamb(Pad(a),right,Pad(b),mesh);
            }
            else if (covered && On(a,b,4))
            {
                // Exposed stone above the throat faces daylight.
                Jamb(a.Level(Cap(a.At)),b,a,mesh);
                Jamb(a.Level(Cap(a.At)),b.Level(Cap(b.At)),b,mesh);
            }
        }
    }
}
