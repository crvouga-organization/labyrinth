using System;
using System.Numerics;

namespace Labyrinth.Scanning
{
    // Bounding volumes over a triangle list. Built by median split, so equal
    // input always gives an equal tree.
    sealed class Tree
    {
        struct Node { internal Vector3 Lo, Hi; internal int First, Count; }  // Count 0: children at First, First+1
        internal readonly Vector3[] A, E1, E2;
        internal readonly int[] Order;
        readonly Node[] nodes;
        int used = 1;

        internal Tree(Vector3[] p, int[] index)
        {
            int n = index.Length / 3;
            A = new Vector3[n]; E1 = new Vector3[n]; E2 = new Vector3[n]; Order = new int[n];
            var centre = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 a = p[index[3 * i]], b = p[index[3 * i + 1]], c = p[index[3 * i + 2]];
                A[i] = a; E1[i] = b - a; E2[i] = c - a; Order[i] = i; centre[i] = (a + b + c) / 3;
            }
            nodes = new Node[Math.Max(2, 2 * n)];
            nodes[0] = new Node { First = 0, Count = n };
            Split(0, centre);
            // Store triangles in leaf order for the cache.
            var a2 = new Vector3[n]; var b2 = new Vector3[n]; var c2 = new Vector3[n];
            for (int i = 0; i < n; i++) { int o = Order[i]; a2[i] = A[o]; b2[i] = E1[o]; c2[i] = E2[o]; }
            A = a2; E1 = b2; E2 = c2;
        }

        void Split(int id, Vector3[] centre)
        {
            var work = new System.Collections.Generic.Stack<int>();
            work.Push(id);
            var keys = new float[Order.Length];
            while (work.Count > 0)
            {
                ref var node = ref nodes[work.Pop()];
                Vector3 lo = new(float.MaxValue), hi = new(float.MinValue), clo = lo, chi = hi;
                for (int i = node.First; i < node.First + node.Count; i++)
                {
                    int t = Order[i];
                    Vector3 a = A[t], b = a + E1[t], c = a + E2[t];
                    lo = Vector3.Min(lo, Vector3.Min(a, Vector3.Min(b, c)));
                    hi = Vector3.Max(hi, Vector3.Max(a, Vector3.Max(b, c)));
                    clo = Vector3.Min(clo, centre[t]); chi = Vector3.Max(chi, centre[t]);
                }
                node.Lo = lo; node.Hi = hi;
                if (node.Count <= 4) continue;
                var size = chi - clo;
                int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
                if (size[axis] <= 0) continue;
                for (int i = node.First; i < node.First + node.Count; i++) keys[i] = centre[Order[i]][axis];
                Array.Sort(keys, Order, node.First, node.Count);
                int half = node.Count / 2, child = used;
                used += 2;
                nodes[child] = new Node { First = node.First, Count = half };
                nodes[child + 1] = new Node { First = node.First + half, Count = node.Count - half };
                node.First = child; node.Count = 0;
                work.Push(child); work.Push(child + 1);
            }
        }

        static float Enter(in Node n, Vector3 o, Vector3 inv, float far)
        {
            Vector3 a = (n.Lo - o) * inv, b = (n.Hi - o) * inv;
            Vector3 lo = Vector3.Min(a, b), hi = Vector3.Max(a, b);
            float t0 = MathF.Max(MathF.Max(lo.X, lo.Y), MathF.Max(lo.Z, 0));
            float t1 = MathF.Min(MathF.Min(hi.X, hi.Y), MathF.Min(hi.Z, far));
            return t0 <= t1 ? t0 : float.MaxValue;
        }

        internal struct Hit { internal float Distance, U, V; internal int Triangle; }

        // Accept returns false to look through a triangle, for cutouts and backs.
        internal bool Cast(Vector3 o, Vector3 d, float far, out Hit hit, Func<int, float, float, bool> accept = null, bool any = false)
        {
            hit = new Hit { Distance = far, Triangle = -1 };
            var inv = new Vector3(1 / d.X, 1 / d.Y, 1 / d.Z);
            Span<int> stack = stackalloc int[96];
            int top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                ref readonly var node = ref nodes[stack[--top]];
                if (Enter(node, o, inv, hit.Distance) == float.MaxValue) continue;
                if (node.Count == 0)
                {
                    float a = Enter(nodes[node.First], o, inv, hit.Distance), b = Enter(nodes[node.First + 1], o, inv, hit.Distance);
                    if (a <= b)
                    {
                        if (b != float.MaxValue) stack[top++] = node.First + 1;
                        if (a != float.MaxValue) stack[top++] = node.First;
                    }
                    else
                    {
                        if (a != float.MaxValue) stack[top++] = node.First;
                        stack[top++] = node.First + 1;
                    }
                    continue;
                }
                for (int i = node.First; i < node.First + node.Count; i++)
                {
                    var p = Vector3.Cross(d, E2[i]);
                    float det = Vector3.Dot(E1[i], p);
                    if (MathF.Abs(det) < 1e-20f) continue;
                    float f = 1 / det;
                    var s = o - A[i];
                    float u = f * Vector3.Dot(s, p);
                    if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(s, E1[i]);
                    float v = f * Vector3.Dot(d, q);
                    if (v < 0 || u + v > 1) continue;
                    float t = f * Vector3.Dot(E2[i], q);
                    if (t < 0 || t >= hit.Distance) continue;
                    if (accept != null && !accept(Order[i], u, v)) continue;
                    hit = new Hit { Distance = t, U = u, V = v, Triangle = Order[i] };
                    if (any) return true;
                }
            }
            return hit.Triangle >= 0;
        }

        // Nearest surface point, for texels whose ray finds nothing sensible.
        internal bool Nearest(Vector3 p, float reach, Func<int, bool> accept, out Hit hit)
        {
            hit = new Hit { Distance = reach * reach, Triangle = -1 };
            Span<int> stack = stackalloc int[96];
            int top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                ref readonly var node = ref nodes[stack[--top]];
                if (Gap(node, p) >= hit.Distance) continue;
                if (node.Count == 0)
                {
                    float a = Gap(nodes[node.First], p), b = Gap(nodes[node.First + 1], p);
                    stack[top++] = a <= b ? node.First + 1 : node.First;
                    stack[top++] = a <= b ? node.First : node.First + 1;
                    continue;
                }
                for (int i = node.First; i < node.First + node.Count; i++)
                {
                    if (accept != null && !accept(Order[i])) continue;
                    var (u, v) = Closest(p - A[i], E1[i], E2[i]);
                    float d = (A[i] + E1[i] * u + E2[i] * v - p).LengthSquared();
                    if (d < hit.Distance) hit = new Hit { Distance = d, U = u, V = v, Triangle = Order[i] };
                }
            }
            hit.Distance = MathF.Sqrt(hit.Distance);
            return hit.Triangle >= 0;
        }

        static float Gap(in Node n, Vector3 p) => (Vector3.Clamp(p, n.Lo, n.Hi) - p).LengthSquared();

        static (float, float) Closest(Vector3 p, Vector3 e, Vector3 f)
        {
            float d1 = Vector3.Dot(e, p), d2 = Vector3.Dot(f, p);
            if (d1 <= 0 && d2 <= 0) return (0, 0);
            var bp = p - e; float d3 = Vector3.Dot(e, bp), d4 = Vector3.Dot(f, bp);
            if (d3 >= 0 && d4 <= d3) return (1, 0);
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return (d1 / (d1 - d3), 0);
            var cp = p - f; float d5 = Vector3.Dot(e, cp), d6 = Vector3.Dot(f, cp);
            if (d6 >= 0 && d5 <= d6) return (0, 1);
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return (0, d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { float w = (d4 - d3) / (d4 - d3 + (d5 - d6)); return (1 - w, w); }
            float k = 1 / (va + vb + vc);
            return (vb * k, vc * k);
        }
    }
}
