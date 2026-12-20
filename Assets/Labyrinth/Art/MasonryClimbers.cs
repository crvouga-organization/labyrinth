using System.Collections.Generic;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        Chunk climbingStone;
        WallSurface wallSurface;

        // A four-metre sample owns a root. The way up belongs to the
        // fitted wall. Keep thin, sloping bevels even where no plant
        // can start, and test obstructions in all materials.
        sealed class WallSurface
        {
            readonly Chunk stone;
            readonly Dictionary<(int,int),List<int>> bays = new Dictionary<(int,int),List<int>>();
            readonly List<(V Low,V High)> spans = new List<(V,V)>();
            readonly List<(V A,V B,V C)> nearby = new List<(V,V,V)>();
            public readonly List<V> Path = new List<V>();

            // One section between consecutive leaves, metres.
            public const float Rise = .145f, Offset = .021f, Half = .009f;
            const float Reach = .085f, Join = .0002f;
            static int BayAt(float x) => (int)Floor(x/1.5f);

            V Corner(int i)
            {
                ref readonly var v = ref stone.Vertices[stone.Indices[i]];
                return new V(v.X,v.Y,v.Z);
            }

            public WallSurface(Chunk stone)
            {
                this.stone = stone;
                // Query one bucket at the start of each section. Extend
                // bounds by a full step sideways and out from the face.
                const float pad = .044f+Reach+Offset+Half;
                for (int i = 0; i < stone.Indices.Length; i += 3)
                {
                    V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                    V lo = V.Min(a,V.Min(b,c)), hi = V.Max(a,V.Max(b,c));
                    for (int z = BayAt(lo.Z-pad); z <= BayAt(hi.Z+pad); z++)
                    for (int x = BayAt(lo.X-pad); x <= BayAt(hi.X+pad); x++)
                    {
                        if (!bays.TryGetValue((x,z),out var list))
                            bays[(x,z)] = list = new List<int>();
                        list.Add(i);
                    }
                }
            }

            // Slice a triangle with a plane through p. Height orders
            // the two intersections, including at an exact vertex.
            static bool Cut(V a, V b, V c, V p, V plane, out V lo, out V hi)
            {
                float x = V.Dot(a-p,plane), y = V.Dot(b-p,plane), z = V.Dot(c-p,plane);
                lo = hi = default;
                if (x > 0 && y > 0 && z > 0 || x < 0 && y < 0 && z < 0) return false;
                if (x > y) { (x,y) = (y,x); (a,b) = (b,a); }
                if (y > z) { (y,z) = (z,y); (b,c) = (c,b); }
                if (x > y) { (x,y) = (y,x); (a,b) = (b,a); }
                if (z == x) return false;
                lo = a+(c-a)*(x/(x-z));
                hi = y == 0 ? b : y > 0 ? a+(b-a)*(x/(x-y)) : b+(c-b)*(y/(y-z));
                if (lo.Y > hi.Y) (lo,hi) = (hi,lo);
                return true;
            }

            static V Level(V a, V b, float y) => a+(b-a)*((y-a.Y)/(b.Y-a.Y));

            // Intersect the actual 18 mm ribbon with each nearby stone.
            // Clip the resulting segment to the ends of this strip and
            // measure both signed widths in the plane of the runner.
            bool Clear(V a, V b, V n, V side)
            {
                V d = (b-a)/(b.Y-a.Y);
                V plane = n-Y*V.Dot(d,n);
                V width = side-Y*V.Dot(d,side);
                foreach (var t in nearby)
                {
                    if (!Cut(t.A,t.B,t.C,a,plane,out V lo,out V hi) || hi.Y < a.Y || lo.Y > b.Y) continue;
                    if (lo.Y < a.Y) lo = Level(lo,hi,a.Y);
                    if (hi.Y > b.Y) hi = Level(lo,hi,b.Y);
                    float left = V.Dot(lo-a,width), right = V.Dot(hi-a,width);
                    if (Min(left,right) <= Half && Max(left,right) >= -Half) return false;
                }
                return true;
            }

            public List<int> At(V p) =>
                bays.TryGetValue((BayAt(p.X),BayAt(p.Z)),out var local) ? local : null;

            public bool Climb(Workshop shop, V root, V n, V side, float sway)
            {
                var local = At(root);
                if (local == null) return false;
                spans.Clear();
                nearby.Clear();
                Path.Clear();
                float top = root.Y+Rise;
                V section = side-Y*(sway/Rise);
                foreach (int i in local)
                {
                    V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                    if (Max(a.Y,Max(b.Y,c.Y)) < root.Y || Min(a.Y,Min(b.Y,c.Y)) > top) continue;
                    nearby.Add((a,b,c));
                    if (stone.Vertices[stone.Indices[i]].Material != Matte ||
                        V.Dot(V.Cross(b-a,c-a),n) <= 0 ||
                        !Cut(a,b,c,root,section,out V lo,out V hi) || hi.Y-lo.Y < .00001f) continue;
                    spans.Add((lo,hi));
                }

                // Walk the section from its previous contact. Only
                // accommodate roundoff where adjacent facets meet.
                V from = root;
                while (from.Y < top-Join)
                {
                    V next = from;
                    foreach (var s in spans)
                    {
                        if (s.Low.Y > from.Y+Join || s.High.Y <= next.Y) continue;
                        V start = Level(s.Low,s.High,Max(from.Y,s.Low.Y));
                        if (V.DistanceSquared(from,start) > Join*Join) continue;
                        next = s.High.Y > top ? Level(s.Low,s.High,top) : s.High;
                    }
                    if (next.Y <= from.Y || Abs(V.Dot(next-root,n)) > Reach ||
                        shop.WorkDistance(Horizontal(next)) < .88f) return false;
                    if (V.DistanceSquared(from,next) > Join*Join) Path.Add(next);
                    from = next;
                }
                if (Path.Count == 0) return false;
                V heel = root+n*Offset;
                foreach (V at in Path)
                {
                    V tip = at+n*Offset;
                    if (!Clear(heel,tip,n,side)) return false;
                    heel = tip;
                }
                return true;
            }
        }

        void WallVine(V root, V n, float height, float spread, float light, int leaf)
        {
            V side = V.Cross(Y,n), edge = side*WallSurface.Half;
            V offset = n*WallSurface.Offset;
            // Leave the flex in the sprays. Each turn of the ribbon
            // shares its two corners with the following section.
            int pair = -1;
            int old = Tint(leaf,.54f);
            float bearing = Atan2(n.X,n.Z)+Tau*(1-light);
            for (int i = 1; i*WallSurface.Rise <= height; i++)
            {
                // On a dark wall favour a steeper ascent to open light.
                float sway = (.022f+.022f*light)*Sin(i*.743f);
                if (!wallSurface.Climb(this,root,n,side,sway) &&
                    !wallSurface.Climb(this,root,n,side,0)) break;
                if (pair < 0)
                {
                    pair = Add(root+offset-edge,n,old,Leaf);
                    Add(root+offset+edge,n,old,Leaf);
                }
                float growth = i*WallSurface.Rise/height;
                int fresh = Tint(leaf,.54f+.19f*growth);
                foreach (V next in wallSurface.Path)
                {
                    V width = edge*(1-.37f*growth*growth);
                    Add(next+offset-width,n,fresh,Leaf);
                    Add(next+offset+width,n,fresh,Leaf);
                    Face(pair,pair+1,pair+3); Face(pair,pair+3,pair+2);
                    pair += 2;
                    root = next;
                }

                // Alternate the growth around the shoot. Older branches
                // droop under their load, new ones lift towards the sky.
                // Broad grapes reach farther sideways than black ivy.
                float angle = bearing+i*Divergence;
                float reach = spread*(.19f+.06f*Cos(angle))*(1-.38f*growth*growth);
                float pitch = growth*.8f+.36f*Cos(angle)-.35f;
                V bud = root+offset;
                V along = side*Sin(angle);
                V tip = bud+(along+Y*pitch)*reach+n*(.135f-.051f*Abs(Sin(angle)));
                V across = (Y-along*pitch)*(.47f*reach+.037f);
                int baseColour = Tint(leaf,.62f+.22f*growth);
                int rim = Tint(leaf,.82f+.19f*growth+.12f*Cos(angle));
                smallLeaves.Add(new Spray(bud,tip,across,baseColour,rim,.19f));
            }
        }
    }
}
