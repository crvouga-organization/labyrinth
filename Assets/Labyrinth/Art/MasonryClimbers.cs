using System;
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
        sealed partial class WallSurface
        {
            readonly Chunk stone;
            readonly Dictionary<Bay,List<int>> bays = new Dictionary<Bay,List<int>>();
            readonly struct Bay : IEquatable<Bay>
            {
                readonly int x, z;

                public Bay(int x, int z) { this.x = x; this.z = z; }
                public bool Equals(Bay other) => x == other.x && z == other.z;
                public override bool Equals(object obj) => obj is Bay b && Equals(b);
                public override int GetHashCode() => unchecked(x*73856093 ^ z*19349663);
            }

            readonly List<(V Low,V High)> spans = new List<(V,V)>();
            readonly List<(V A,V B,V C)> nearby = new List<(V,V,V)>();
            public readonly List<V> Path = new List<V>();

            // One section between consecutive leaves, metres.
            public const float Rise = .145f, Offset = .021f, Half = .009f;
            const float Reach = .085f, Join = .0002f;
            const float Pad = .044f+Reach+Offset+Half;
            static int BayAt(float x) => (int)Floor(x/1.5f);

            V Corner(int i)
            {
                ref readonly var v = ref stone.Vertices[stone.Indices[i]];
                return new V(v.X,v.Y,v.Z);
            }

            // A climber can spend dozens of steps in one bay. Cache
            // those triangles and one neighbour for the side sprays.
            readonly struct Facet
            {
                public readonly V A, B, C, Low, High;
                public readonly bool Supports;

                public Facet(V a, V b, V c, bool supports)
                {
                    A = a; B = b; C = c;
                    Low = V.Min(a,V.Min(b,c));
                    High = V.Max(a,V.Max(b,c));
                    Supports = supports;
                }
            }

            List<int> active, previous;
            Facet[] view = Array.Empty<Facet>(), neighbour = Array.Empty<Facet>();
            ReadOnlySpan<Facet> Read(List<int> faces)
            {
                if (active != faces)
                {
                    if (faces == previous) return neighbour.AsSpan(0,faces.Count);
                    (view,neighbour) = (neighbour,view);
                    previous = active;
                    if (faces.Count > view.Length)
                        view = new Facet[Math.Max(2*view.Length,faces.Count)];
                    int count = 0;
                    foreach (int i in faces)
                        view[count++] = new Facet(Corner(i),Corner(i+1),Corner(i+2),
                            stone.Vertices[stone.Indices[i]].Material == Matte);
                    active = faces;
                }
                return view.AsSpan(0,faces.Count);
            }

            public WallSurface(Chunk stone)
            {
                this.stone = stone;
                // Query one bucket at the start of each section. Extend
                // bounds by a full step sideways and out from the face.
                for (int i = 0; i < stone.Indices.Length; i += 3)
                {
                    V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                    V lo = V.Min(a,V.Min(b,c)), hi = V.Max(a,V.Max(b,c));
                    for (int z = BayAt(lo.Z-Pad); z <= BayAt(hi.Z+Pad); z++)
                    for (int x = BayAt(lo.X-Pad); x <= BayAt(hi.X+Pad); x++)
                    {
                        var bay = new Bay(x,z);
                        if (!bays.TryGetValue(bay,out var list))
                            bays[bay] = list = new List<int>();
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
                bays.TryGetValue(new Bay(BayAt(p.X),BayAt(p.Z)),out var local) ? local : null;

            public bool Climb(Workshop shop, V root, V n, V side, float sway)
            {
                var local = At(root);
                if (local == null) return false;
                spans.Clear();
                nearby.Clear();
                Path.Clear();
                float top = root.Y+Rise;
                V section = side-Y*(sway/Rise);
                foreach (ref readonly var f in Read(local))
                {
                    if (f.High.Y < root.Y || f.Low.Y > top) continue;
                    V a = f.A, b = f.B, c = f.C;
                    nearby.Add((a,b,c));
                    if (!f.Supports || V.Dot(V.Cross(b-a,c-a),n) <= 0 ||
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

        void WallVine(V root, V n, float height, float spread, float light, int leaf,
                      float damp, float lateral, float rise)
        {
            V side = V.Cross(Y,n), edge = side*WallSurface.Half;
            V offset = n*WallSurface.Offset;
            // Leave the flex in the sprays. Each turn of the ribbon
            // shares its two corners with the following section.
            int pair = -1;
            int old = Tint(leaf,.54f);
            float bearing = Atan2(n.X,n.Z)+Tau*(1-light);
            float richness = damp*(.32f+.68f*light);
            // Approximate the internodes spent reaching the first grip
            // above local grade. Branches continue around that spiral.
            float phase = Tau*lateral+Divergence*rise/WallSurface.Rise;
            float interval = 1.43f-.71f*richness;
            int shoot = 0, buds = 0;
            float branch = .65f+.51f*(1+Cos(phase));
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
                V previous = root;
                foreach (V next in wallSurface.Path)
                {
                    V width = edge*(1-.37f*growth*growth);
                    Add(next+offset-width,n,fresh,Leaf);
                    Add(next+offset+width,n,fresh,Leaf);
                    Face(pair,pair+1,pair+3); Face(pair,pair+3,pair+2);
                    pair += 2;
                    previous = root;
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
                V back = V.Normalize(previous-root);
                if (wallSurface.Fit(bud,n,back,ref tip,ref across,out float flex))
                    smallLeaves.Add(new Spray(bud,tip,across,baseColour,rim,flex));

                // Where the vine established to one side of its patch,
                // early side shoots reach back into the open space.
                // A damp, well-lit vine can carry more of them.
                if (i*WallSurface.Rise < branch || growth > .91f) continue;
                if (shoot == 0)
                    buds = 2+(int)Round(1.72f*damp+Sin(phase*2));
                // Several consecutive buds share a lateral opening.
                // The lower and upper sprays droop and lift respectively.
                float fan = buds == 1 ? 0 : 2f*shoot/(buds-1)-1;
                float lift = .41f*Cos(phase)-.42f+.71f*growth;
                V direction = Sin(phase)+lateral*.7f > 0 ? side : -side;
                float length = Min(1.09f,spread*(.81f+.17f*richness+.13f*Cos(phase*2)));
                float tilt = lift+.39f*fan;
                float size = length*(1-.27f*fan*fan);
                V end = bud+V.Normalize(direction+Y*tilt)*size+n*(.147f+.036f*fan);
                V branchEdge = V.Normalize(Y-direction*tilt)*(.31f*size+.023f);
                if (wallSurface.Fit(bud,n,back,ref end,ref branchEdge,out flex) &&
                    V.DistanceSquared(end,bud) > .12f*.12f)
                    smallLeaves.Add(new Spray(bud,end,branchEdge,baseColour,rim,flex));
                if (++shoot < buds) continue;
                shoot = 0;
                branch += interval*(1+.37f*Sin(phase));
                phase += Divergence;
            }
        }
    }
}
