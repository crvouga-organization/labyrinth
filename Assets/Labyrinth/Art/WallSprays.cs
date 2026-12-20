using System;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        sealed partial class WallSurface
        {
            // Clip a stone or beam face to the tapered volume of the
            // spray. Its two tip corners move independently in the wind.
            static int Clip(Span<V> src, int count, Span<V> dst, V normal, float offset)
            {
                if (count == 0) return 0;
                int size = 0;
                V a = src[count-1];
                float d = V.Dot(a,normal)+offset;
                for (int i = 0; i < count; ++i)
                {
                    V b = src[i];
                    float f = V.Dot(b,normal)+offset;
                    if (d*f < 0) dst[size++] = a+(b-a)*(d/(d-f));
                    if (f >= 0) dst[size++] = b;
                    a = b;
                    d = f;
                }
                return size;
            }

            // Coordinates in the plane of the spray run from 0 at the
            // bud to 1 at the tip, with transverse extent ±1 at the tip.
            readonly struct Blade
            {
                readonly V origin, along, across, normal, low, high;
                readonly float length, width, rise;
                const float Epsilon = Join;

                static float Travel(V axis, float metres) =>
                    metres*Sqrt(axis.X*axis.X+axis.Z*axis.Z);

                public Blade(V bud, V tip, V edge, float response)
                {
                    V d = tip-bud;
                    V axis = V.Cross(d,edge);
                    float square = axis.LengthSquared();
                    if (square <= 1e-10f) { this = default; return; }
                    origin = bud;
                    along = V.Cross(edge,axis)/square;
                    across = V.Cross(axis,d)/square;
                    normal = axis/Sqrt(square);
                    // The two terms of District Wind contribute up to
                    // 85 and 26 mm at full flex, quantised to a byte.
                    float shift = .111f*(response+.5f/255);
                    V move = new V(shift,0,shift);
                    V extent = V.Abs(edge);
                    V heel = extent*Spray.Breadth(1);
                    low = V.Min(bud-heel,tip-extent-move)-new V(Epsilon);
                    high = V.Max(bud+heel,tip+extent+move)+new V(Epsilon);
                    float dx = Travel(along,shift);
                    // All flex vanishes at the pinned edge. The original
                    // length fraction cannot exceed the new one / (1-dx).
                    length = 1+dx;
                    width = (1-Spray.Breadth(1)+Travel(across,shift))/(1-dx);
                    rise = Travel(normal,shift)/(1-dx);
                }

                V Local(V p)
                {
                    V v = p-origin;
                    return new V(V.Dot(v,along),V.Dot(v,across),V.Dot(v,normal));
                }

                bool Touches(V a, V b, V c)
                {
                    if (Max(a.Y,Max(b.Y,c.Y)) < low.Y || Min(a.Y,Min(b.Y,c.Y)) > high.Y ||
                        Max(a.X,Max(b.X,c.X)) < low.X || Min(a.X,Min(b.X,c.X)) > high.X ||
                        Max(a.Z,Max(b.Z,c.Z)) < low.Z || Min(a.Z,Min(b.Z,c.Z)) > high.Z) return false;
                    // Six half spaces can add at most six corners.
                    Span<V> s = stackalloc V[9], t = stackalloc V[9];
                    s[0] = Local(a); s[1] = Local(b); s[2] = Local(c);
                    int n = Clip(s,3,t,new V(rise,0,1),Epsilon);
                    n = Clip(t,n,s,new V(rise,0,-1),Epsilon);
                    if (n == 0) return false;
                    n = Clip(s,n,t,V.UnitX,Epsilon);
                    n = Clip(t,n,s,-V.UnitX,length+Epsilon);
                    n = Clip(s,n,t,new V(width,1,0),Spray.Breadth(1)+Epsilon);
                    return Clip(t,n,s,new V(width,-1,0),Spray.Breadth(1)+Epsilon) > 0;
                }

                public bool Clear(WallSurface wall)
                {
                    if (length < 1 || length >= 1.9f) return false;
                    // Bays include the reach of a single climbing step.
                    // A broad side spray can straddle two or more bays.
                    V mid = (low+high)*.5f;
                    for (int z = BayAt(Min(mid.Z,low.Z+Pad)); z <= BayAt(Max(mid.Z,high.Z-Pad)); ++z)
                    for (int x = BayAt(Min(mid.X,low.X+Pad)); x <= BayAt(Max(mid.X,high.X-Pad)); ++x)
                    {
                        if (!wall.bays.TryGetValue((x,z),out var faces)) continue;
                        foreach (int i in faces)
                            if (Touches(wall.Corner(i),wall.Corner(i+1),wall.Corner(i+2))) return false;
                    }
                    return true;
                }
            }

            public bool Fit(V bud, V normal, V back, ref V tip, ref V edge, out float flex)
            {
                flex = .19f;
                if (new Blade(bud,tip,edge,flex).Clear(this)) return true;
                // Limit tip movement in narrow crevices before trimming.
                flex = .046f;
                if (new Blade(bud,tip,edge,flex).Clear(this)) return true;
                V side = V.Cross(Y,normal);
                V d = tip-bud;
                if (V.Dot(side,d) < 0) side = -side;
                // Continue sideways under an overhang. A blade that
                // cannot turn tries a progressively shorter span.
                float span = d.Length();
                float width = edge.Length();
                flex = .012f;
                for (int i = 0; i < 4; ++i)
                {
                    V axis = i < 2 ? side*(i == 0 ? .84f : -.84f)+normal*.33f :
                        normal*.49f-Y*.32f+side*.45f;
                    tip = bud+axis*span;
                    edge = Y*width*.67f;
                    if (new Blade(bud,tip,edge,flex).Clear(this)) return true;
                    span *= .61f;
                    width *= .54f;
                }
                // A rebated course can pinch the spray above and
                // below while leaving a long open seam to either side.
                for (float fold = 1; fold >= .25f; fold *= .5f)
                {
                    edge = normal*(.012f*fold);
                    tip = bud+side*(.047f*fold);
                    if (new Blade(bud,tip,edge,flex).Clear(this)) return true;
                    tip = bud-side*(.047f*fold);
                    if (new Blade(bud,tip,edge,flex).Clear(this)) return true;
                }
                // A lintel may leave room only below the bud. Follow
                // the supported approach to unfold against the stem.
                for (float fold = 1; fold >= .125f; fold *= .5f)
                {
                    edge = side*(.023f*fold);
                    tip = bud+back*(.072f*fold);
                    if (new Blade(bud,tip,edge,flex).Clear(this)) return true;
                    tip = bud+(back*.072f-normal*.021f)*fold;
                    if (new Blade(bud,tip,edge,flex).Clear(this)) return true;
                }
                return false;
            }
        }
    }
}
