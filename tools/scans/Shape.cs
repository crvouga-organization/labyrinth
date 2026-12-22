using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    // A bare welded shape.
    sealed class Shape
    {
        internal Vector3[] P;
        internal int[] I;
        internal int Triangles => I.Length / 3;

        internal static Shape Of(Model m)
        {
            var weld = Model.Weld(m.P, out int count);
            var p = new Vector3[count];
            for (int i = 0; i < weld.Length; i++) p[weld[i]] = m.P[i];
            var index = new List<int>(m.I.Length);
            for (int f = 0; f < m.I.Length; f += 3)
            {
                int a = weld[m.I[f]], b = weld[m.I[f + 1]], c = weld[m.I[f + 2]];
                if (a != b && b != c && a != c) { index.Add(a); index.Add(b); index.Add(c); }
            }
            return new Shape { P = p, I = index.ToArray() };
        }

        internal Vector3[] Normals()
        {
            // Angle weights keep a fan of slivers from tilting the normal.
            var n = new Vector3[P.Length];
            for (int f = 0; f < I.Length; f += 3)
            {
                Vector3 a = P[I[f]], b = P[I[f + 1]], c = P[I[f + 2]];
                var face = Vector3.Cross(b - a, c - a);
                if (face.LengthSquared() < 1e-24f) continue;
                face = Vector3.Normalize(face);
                n[I[f]] += face * Angle(b - a, c - a);
                n[I[f + 1]] += face * Angle(c - b, a - b);
                n[I[f + 2]] += face * Angle(a - c, b - c);
            }
            for (int i = 0; i < n.Length; i++) n[i] = n[i].LengthSquared() > 1e-16f ? Vector3.Normalize(n[i]) : Vector3.UnitY;
            return n;
        }

        internal static float Angle(Vector3 a, Vector3 b) =>
            MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / MathF.Max(1e-20f, a.Length() * b.Length()), -1, 1));
    }

    // The default hash of a pair of neighbouring indices is nearly always small.
    sealed class Pairs : IEqualityComparer<long>
    {
        internal static readonly Pairs Spread = new();
        public bool Equals(long a, long b) => a == b;
        public int GetHashCode(long v) => (int)((ulong)v * 0x9E3779B97F4A7C15UL >> 32);
    }

    // Quadric error simplification after Garland and Heckbert, "Surface
    // Simplification Using Quadric Error Metrics" (SIGGRAPH 1997), with border
    // planes and memoryless link and flip tests.
    static class Simplify
    {
        struct Quadric
        {
            internal double A, B, C, D, E, F, G, H, I, J, W;
            internal static Quadric Plane(Vector3 n, double d, double w) => new Quadric {
                A = w * n.X * n.X, B = w * n.X * n.Y, C = w * n.X * n.Z, D = w * n.X * d,
                E = w * n.Y * n.Y, F = w * n.Y * n.Z, G = w * n.Y * d,
                H = w * n.Z * n.Z, I = w * n.Z * d, J = w * d * d, W = w };
            internal void Add(in Quadric q)
            {
                A += q.A; B += q.B; C += q.C; D += q.D; E += q.E; F += q.F; G += q.G; H += q.H; I += q.I; J += q.J; W += q.W;
            }
            internal readonly double At(Vector3 p)
            {
                double x = p.X, y = p.Y, z = p.Z;
                return Math.Max(0, x * (A * x + 2 * (B * y + C * z + D)) + y * (E * y + 2 * (F * z + G)) + z * (H * z + 2 * I) + J);
            }
            internal readonly bool Best(out Vector3 p)
            {
                double a = E * H - F * F, b = C * F - B * H, c = B * F - C * E;
                double det = A * a + B * b + C * c, size = (A + E + H) / 3;
                p = default;
                if (Math.Abs(det) < 1e-4 * size * size * size) return false;
                double e = A * H - C * C, f = B * C - A * F, h = A * E - B * B;
                p = new Vector3((float)(-(a * D + b * G + c * I) / det), (float)(-(b * D + e * G + f * I) / det), (float)(-(c * D + f * G + h * I) / det));
                return true;
            }
        }

        // Reduce to a triangle count. A vertex may move, so the result is
        // unwrapped and painted again from the source.
        internal static Shape To(Shape source, int target, out float error)
        {
            var p = (Vector3[])source.P.Clone();
            var index = (int[])source.I.Clone();
            // Work about the centre at unit size, where the weights below make sense.
            Vector3 lo = p[index[0]], hi = lo;
            foreach (int i in index) { lo = Vector3.Min(lo, p[i]); hi = Vector3.Max(hi, p[i]); }
            var centre = (lo + hi) / 2;
            float scale = (hi - lo).Length();
            for (int i = 0; i < p.Length; i++) p[i] = (p[i] - centre) / scale;

            int faces = index.Length / 3, live = faces;
            var q = new Quadric[p.Length];
            var way = new Vector3[p.Length];    // which way the surface merged into a vertex faced
            var head = new int[p.Length]; var tail = new int[p.Length]; var next = new int[index.Length];
            Array.Fill(head, -1); Array.Fill(tail, -1); Array.Fill(next, -1);
            for (int c = 0; c < index.Length; c++)
            {
                int v = index[c];
                if (head[v] < 0) head[v] = c; else next[tail[v]] = c;
                tail[v] = c;
            }
            var dead = new bool[faces];
            var edges = new Dictionary<long, int>(faces * 2, Pairs.Spread);
            for (int f = 0; f < faces; f++)
            {
                Vector3 a = p[index[3 * f]], b = p[index[3 * f + 1]], c = p[index[3 * f + 2]];
                var n = Vector3.Cross(b - a, c - a);
                float area = n.Length();
                if (area > 1e-20f)
                {
                    n /= area;
                    var plane = Quadric.Plane(n, -Vector3.Dot(n, a), area / 2);
                    for (int k = 0; k < 3; k++) { q[index[3 * f + k]].Add(plane); way[index[3 * f + k]] += n * area; }
                }
                for (int k = 0; k < 3; k++)
                {
                    long key = Key(index[3 * f + k], index[3 * f + (k + 1) % 3]);
                    edges[key] = edges.TryGetValue(key, out int seen) ? seen + 1 : 1;
                }
            }
            var border = new bool[p.Length];
            for (int f = 0; f < faces; f++)
                for (int k = 0; k < 3; k++)
                {
                    int i = index[3 * f + k], j = index[3 * f + (k + 1) % 3];
                    if (edges[Key(i, j)] != 1) continue;
                    border[i] = border[j] = true;
                    Vector3 e = p[j] - p[i], n = Vector3.Cross(e, Vector3.Cross(e, p[index[3 * f + (k + 2) % 3]] - p[i]));
                    if (n.LengthSquared() < 1e-24f) continue;
                    n = Vector3.Normalize(n);
                    var wall = Quadric.Plane(n, -Vector3.Dot(n, p[i]), e.LengthSquared() * 4);
                    q[i].Add(wall); q[j].Add(wall);
                }

            var stamp = new int[p.Length];
            var heap = new PriorityQueue<(int A, int B, int Sa, int Sb), (double, int, int)>(edges.Count);
            Vector3 Place(int a, int b, out double cost)
            {
                var sum = q[a]; sum.Add(q[b]);
                Vector3 mid = (p[a] + p[b]) / 2;
                float reach = Vector3.Distance(p[a], p[b]);
                if (sum.Best(out var best) && Vector3.Distance(best, mid) <= 1.5f * reach) { cost = sum.At(best); }
                else
                {
                    best = mid; cost = sum.At(mid);
                    double ca = sum.At(p[a]), cb = sum.At(p[b]);
                    if (ca < cost) { cost = ca; best = p[a]; }
                    if (cb < cost) { cost = cb; best = p[b]; }
                }
                cost += 1e-7 * reach * reach * sum.W;        // even spacing where the surface is flat
                return best;
            }
            void Push(int a, int b)
            {
                if (a > b) (a, b) = (b, a);
                Place(a, b, out double cost);
                heap.Enqueue((a, b, stamp[a], stamp[b]), (cost, a, b));
            }
            foreach (long key in edges.Keys.OrderBy(k => k)) Push((int)(key >> 32), (int)key);
            edges = null;

            var mark = new int[p.Length]; int epoch = 0;
            var ring = new List<int>();
            double worst = 0;
            bool Flips(int v, int other, Vector3 to)
            {
                for (int c = head[v]; c >= 0; c = next[c])
                {
                    int f = c / 3;
                    if (dead[f]) continue;
                    int i = index[f * 3 + (c + 1) % 3], j = index[f * 3 + (c + 2) % 3];
                    if (c % 3 == 0) { i = index[c + 1]; j = index[c + 2]; }
                    else if (c % 3 == 1) { i = index[c + 1]; j = index[c - 1]; }
                    else { i = index[c - 2]; j = index[c - 1]; }
                    if (i == other || j == other) continue;
                    Vector3 before = Vector3.Cross(p[i] - p[v], p[j] - p[v]), after = Vector3.Cross(p[i] - to, p[j] - to);
                    float s = before.Length(), t = after.Length();
                    if (Vector3.Dot(before, after) < .25f * s * t) return true;
                    // Small turns add up. The scan itself never turned over.
                    if (Vector3.Dot(after, way[v] + way[other] + way[i] + way[j]) < 0 && Vector3.Dot(after, before) < s * t * .999f) return true;
                    // Refuse new needles.
                    float longest = MathF.Max((p[i] - p[j]).LengthSquared(), MathF.Max((p[i] - to).LengthSquared(), (p[j] - to).LengthSquared()));
                    if (t < .02f * longest && t < s) return true;
                }
                return false;
            }
            bool Linked(int a, int b)
            {
                epoch++;
                int shared = 0, common = 0;
                for (int c = head[a]; c >= 0; c = next[c])
                {
                    int f = c / 3;
                    if (dead[f]) continue;
                    bool has = false;
                    for (int k = 0; k < 3; k++) { int v = index[3 * f + k]; has |= v == b; if (v != a && v != b) mark[v] = epoch; }
                    if (has) shared++;
                }
                for (int c = head[b]; c >= 0; c = next[c])
                {
                    int f = c / 3;
                    if (dead[f]) continue;
                    for (int k = 0; k < 3; k++) { int v = index[3 * f + k]; if (mark[v] == epoch) { mark[v] = 0; common++; } }
                }
                return shared > 0 && common <= shared && (shared > 1 || border[a] && border[b]);
            }
            while (live > target && heap.TryDequeue(out var e, out var priority))
            {
                int a = e.A, b = e.B;
                if (stamp[a] != e.Sa || stamp[b] != e.Sb) continue;
                var to = Place(a, b, out _);
                if (!Linked(a, b) || Flips(a, b, to) || Flips(b, a, to)) continue;
                worst = Math.Max(worst, priority.Item1 / Math.Max(1e-12, q[a].W + q[b].W));
                p[a] = to; q[a].Add(q[b]); way[a] += way[b];
                border[a] |= border[b];
                for (int c = head[b]; c >= 0; c = next[c])
                {
                    int f = c / 3;
                    if (dead[f]) continue;
                    index[c] = a;
                    if (index[3 * f] == index[3 * f + 1] || index[3 * f + 1] == index[3 * f + 2] || index[3 * f] == index[3 * f + 2]) { dead[f] = true; live--; }
                }
                next[tail[a]] = head[b]; tail[a] = tail[b]; head[b] = -1;
                stamp[a]++; stamp[b] = -1;
                // Drop dead corners and refresh the neighbours.
                ring.Clear(); epoch++;
                int last = -1;
                for (int c = head[a]; c >= 0; c = next[c])
                {
                    if (dead[c / 3]) continue;
                    if (last < 0) head[a] = c; else next[last] = c;
                    last = c;
                    for (int k = 0; k < 3; k++) { int v = index[c / 3 * 3 + k]; if (v != a && mark[v] != epoch) { mark[v] = epoch; ring.Add(v); } }
                }
                if (last < 0) { head[a] = tail[a] = -1; continue; }
                next[last] = -1; tail[a] = last;
                foreach (int v in ring) Push(a, v);
            }
            error = (float)Math.Sqrt(worst) * scale;
            var map = new int[p.Length]; Array.Fill(map, -1);
            var kept = new List<Vector3>(); var faced = new List<int>();
            for (int f = 0; f < faces; f++)
            {
                if (dead[f]) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = index[3 * f + k];
                    if (map[v] < 0) { map[v] = kept.Count; kept.Add(p[v] * scale + centre); }
                    faced.Add(map[v]);
                }
            }
            return new Shape { P = kept.ToArray(), I = faced.ToArray() };
        }

        static long Key(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
    }
}
