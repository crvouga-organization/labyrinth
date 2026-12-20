using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A surveyed bank triangle may span both sides of a board edge. Split it
        // there so fitting the covered part leaves the exposed samples in place.
        readonly Dictionary<(int, int, int), int> timberCuts = new Dictionary<(int, int, int), int>();
        readonly List<int> timberFaces = new List<int>();

        void GroundFace(int a, int b, int c)
        {
            Vertex p = vertices[a], q = vertices[b], r = vertices[c];
            Point at = harbor.Landing;
            if (Max(p.X, Max(q.X, r.X)) < at.X - Harbor.PierHalfWidth ||
                Min(p.X, Min(q.X, r.X)) > at.X + Harbor.PierHalfWidth ||
                Max(p.Z, Max(q.Z, r.Z)) < at.Z - Harbor.PierLength ||
                Min(p.Z, Min(q.Z, r.Z)) > at.Z + ApronDepth)
            {
                Face(a, b, c);
                return;
            }
            SplitBank(a, b, c, 0);
        }

        void SplitBank(int a, int b, int c, int edge)
        {
            if (a == b || a == c || b == c) return;
            for (; edge < 5; edge++)
            {
                bool across = edge < 2;
                float line = edge switch
                {
                    0 => harbor.Landing.X - Harbor.PierHalfWidth,
                    1 => harbor.Landing.X + Harbor.PierHalfWidth,
                    2 => harbor.Landing.Z - Harbor.PierLength,
                    3 => harbor.Landing.Z + ApronDepth,
                    _ => harbor.Landing.Z - ApronOverlap
                };
                float Offset(int i) => (across ? vertices[i].X : vertices[i].Z) - line;
                float x = Offset(a), y = Offset(b), z = Offset(c);
                if (Min(x, Min(y, z)) >= -.0001f || Max(x, Max(y, z)) <= .0001f) continue;

                // Move the lone corner to the front without changing winding.
                if ((x < 0) == (y < 0)) (a, b, c) = (c, a, b);
                else if ((x < 0) == (z < 0)) (a, b, c) = (b, c, a);
                int Cut(int i, int j)
                {
                    if (i > j) (i, j) = (j, i);
                    if (Abs(Offset(i)) <= .0001f) return i;
                    if (Abs(Offset(j)) <= .0001f) return j;
                    var key = (i, j, edge);
                    if (timberCuts.TryGetValue(key, out int existing)) return existing;
                    Vertex u = vertices[i], v = vertices[j];
                    float t = Offset(i) / (Offset(i) - Offset(j));
                    V p = V.Lerp(new V(u.X, u.Y, u.Z), new V(v.X, v.Y, v.Z), t);
                    if (across) p.X = line;
                    else p.Z = line;
                    int index = vertices.Count;
                    vertices.Add(new Vertex(u, v, t, p));
                    timberCuts.Add(key, index);
                    return index;
                }
                int ab = Cut(a, b), ac = Cut(a, c);
                SplitBank(a, ab, ac, edge + 1);
                SplitBank(ab, b, c, edge + 1);
                SplitBank(ab, c, ac, edge + 1);
                return;
            }
            Vertex p = vertices[a], q = vertices[b], r = vertices[c];
            // At a far pier two cuts can round to the same point even
            // though they came from different edges. Never register a
            // collapsed footprint for seating or for a water-side root.
            if ((q.Z-p.Z)*(r.X-p.X) <= (q.X-p.X)*(r.Z-p.Z)) return;
            Point center = new Point((p.X + q.X + r.X) / 3, (p.Z + q.Z + r.Z) / 3);
            if (OnTimber(center, .0002f)) timberFaces.Add(indices.Count);
            Face(a, b, c);
        }

        void SeatTimber()
        {
            // Use only the boards over this face. A low corner on a riverbank
            // must not excavate the opposite end of the landing.
            foreach (int face in timberFaces)
            {
                Vertex a = vertices[indices[face]], b = vertices[indices[face + 1]], c = vertices[indices[face + 2]];
                float origin = harbor.Landing.X - Harbor.PierHalfWidth;
                int start = (int)Rules.Clamp(Floor((Min(a.X, Min(b.X, c.X)) - origin) / ApronStep), 0, ApronBoards);
                int end = (int)Rules.Clamp(Ceiling((Max(a.X, Max(b.X, c.X)) - origin) / ApronStep), 0, ApronBoards);
                float low = shoulders[start];
                for (int j = start + 1; j <= end; j++) low = Min(low, shoulders[j]);
                for (int k = face; k < face + 3; k++)
                {
                    int i = indices[k];
                    Vertex v = vertices[i];
                    float z = v.Z - harbor.Landing.Z + ApronOverlap;
                    float t = Rules.Clamp(z / (ApronDepth + ApronOverlap), 0, 1);
                    float ceiling = Harbor.Deck + (low - Harbor.Deck) * t - (z <= .0002f ? .052f : .009f);
                    if (v.Y > ceiling) vertices[i] = new Vertex(v, ceiling);
                }
            }
            timberCuts.Clear();
            timberFaces.Clear();
        }
    }
}
