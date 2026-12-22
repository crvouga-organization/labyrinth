using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    // Fewer triangles over the same texels. A vertex only ever moves onto a
    // neighbour, taking over its texture place on each side of a seam.
    static class Reduce
    {
        internal static Level To(Level l, int target)
        {
            var weld = Model.Weld(l.P, out int places);
            var at = new Vector3[places];
            for (int i = 0; i < weld.Length; i++) at[weld[i]] = l.P[i];
            var lo = at.Aggregate(Vector3.Min); var hi = at.Aggregate(Vector3.Max);
            float scale = (hi - lo).Length();
            for (int i = 0; i < places; i++) at[i] = (at[i] - lo) / scale;
            var index = (int[])l.I.Clone();
            int live = l.Triangles;
            var dead = new bool[live];
            var faces = new List<int>[places];
            for (int i = 0; i < places; i++) faces[i] = new List<int>();
            var error = new double[places, 11];
            var sides = new Dictionary<(int, int), int>(); var wedges = new Dictionary<(int, int), int>();
            for (int f = 0; f < dead.Length; f++)
                for (int k = 0; k < 3; k++)
                {
                    int i = index[3 * f + k], j = index[3 * f + (k + 1) % 3];
                    faces[weld[i]].Add(f);
                    var e = Edge(weld[i], weld[j]); sides[e] = sides.GetValueOrDefault(e) + 1;
                    var u = Edge(i, j); wedges[u] = wedges.GetValueOrDefault(u) + 1;
                }
            void Plane(int v, Vector3 n, float d, double w)
            {
                double x = n.X, y = n.Y, z = n.Z;
                double[] q = { x * x, x * y, x * z, x * d, y * y, y * z, y * d, z * z, z * d, (double)d * d, 1 };
                for (int i = 0; i < 11; i++) error[v, i] += w * q[i];
            }
            for (int f = 0; f < dead.Length; f++)
            {
                int a = weld[index[3 * f]], b = weld[index[3 * f + 1]], c = weld[index[3 * f + 2]];
                var n = Vector3.Cross(at[b] - at[a], at[c] - at[a]);
                float area = n.Length();
                if (area < 1e-14f) continue;
                n /= area;
                foreach (int v in new[] { a, b, c }) Plane(v, n, -Vector3.Dot(n, at[a]), area / 2);
                for (int k = 0; k < 3; k++)
                {
                    int i = index[3 * f + k], j = index[3 * f + (k + 1) % 3];
                    int p = weld[i], q = weld[j];
                    double w = sides[Edge(p, q)] == 1 ? 3 : wedges[Edge(i, j)] == 1 ? .6 : 0;
                    if (w == 0) continue;
                    var e = at[q] - at[p]; var m = Vector3.Cross(e, n);
                    if (m.LengthSquared() < 1e-14f) continue;
                    m = Vector3.Normalize(m);
                    Plane(p, m, -Vector3.Dot(m, at[p]), w * e.LengthSquared()); Plane(q, m, -Vector3.Dot(m, at[p]), w * e.LengthSquared());
                }
            }
            double Cost(int from, int to)
            {
                double x = at[to].X, y = at[to].Y, z = at[to].Z;
                double E(int i) => error[from, i] + error[to, i];
                double v = x * (E(0) * x + 2 * (E(1) * y + E(2) * z + E(3))) + y * (E(4) * y + 2 * (E(5) * z + E(6))) + z * (E(7) * z + 2 * E(8)) + E(9);
                return Math.Max(0, v) + 1e-6 * Vector3.DistanceSquared(at[from], at[to]) * E(10);
            }
            var stamp = new int[places];
            var heap = new PriorityQueue<(int From, int To, int A, int B), (double, int, int)>();
            void Push(int a, int b)
            {
                heap.Enqueue((a, b, stamp[a], stamp[b]), (Cost(a, b), a, b));
                heap.Enqueue((b, a, stamp[b], stamp[a]), (Cost(b, a), b, a));
            }
            foreach (var (a, b) in sides.Keys.OrderBy(k => k)) Push(a, b);

            var map = new Dictionary<int, int>();
            bool Allowed(int from, int to)
            {
                map.Clear();
                int shared = 0;
                foreach (int f in faces[from])
                {
                    int mine = -1, theirs = -1;
                    for (int k = 0; k < 3; k++) { int i = index[3 * f + k]; if (weld[i] == from) mine = i; else if (weld[i] == to) theirs = i; }
                    if (theirs < 0) continue;
                    shared++;
                    if (map.TryGetValue(mine, out int other) && other != theirs) return false;
                    map[mine] = theirs;
                }
                if (shared == 0) return false;
                var near = new HashSet<int>(); int edges = 0;
                foreach (int f in faces[from])
                    for (int k = 0; k < 3; k++)
                    {
                        int i = index[3 * f + k];
                        if (weld[i] == from && !map.ContainsKey(i)) return false;
                        if (weld[i] != from && weld[i] != to) near.Add(weld[i]);
                    }
                // A border vertex may only slide along its border.
                bool border = false;
                foreach (int v in near.Append(to)) { int n = faces[from].Count(f => Has(f, v)); if (n == 1) border = true; }
                if (border && shared != 1) return false;
                foreach (int v in near) if (faces[to].Any(f => Has(f, v))) edges++;
                if (edges > shared) return false;
                foreach (int f in faces[from])
                {
                    if (Has(f, to)) continue;
                    int k = 0; while (weld[index[3 * f + k]] != from) k++;
                    int i = index[3 * f + (k + 1) % 3], j = index[3 * f + (k + 2) % 3], own = index[3 * f + k];
                    Vector3 before = Vector3.Cross(at[weld[i]] - at[from], at[weld[j]] - at[from]), after = Vector3.Cross(at[weld[i]] - at[to], at[weld[j]] - at[to]);
                    if (Vector3.Dot(before, after) < .3f * before.Length() * after.Length() || after.Length() < 1e-12f) return false;
                    float u = Cross(l.T[i] - l.T[own], l.T[j] - l.T[own]), v = Cross(l.T[i] - l.T[map[own]], l.T[j] - l.T[map[own]]);
                    if (u * v <= 0 || MathF.Abs(v) < .02f) return false;
                }
                return true;
            }
            bool Has(int f, int v) => weld[index[3 * f]] == v || weld[index[3 * f + 1]] == v || weld[index[3 * f + 2]] == v;
            double worst = 0;
            while (live > target && heap.TryDequeue(out var e, out var priority))
            {
                if (stamp[e.From] != e.A || stamp[e.To] != e.B || !Allowed(e.From, e.To)) continue;
                worst = Math.Max(worst, priority.Item1 / Math.Max(1e-12, error[e.From, 10] + error[e.To, 10]));
                foreach (int f in faces[e.From])
                {
                    if (Has(f, e.To)) { dead[f] = true; live--; continue; }
                    for (int k = 0; k < 3; k++) if (weld[index[3 * f + k]] == e.From) index[3 * f + k] = map[index[3 * f + k]];
                    faces[e.To].Add(f);
                }
                var gone = faces[e.From].Where(f => dead[f]).ToArray();
                foreach (int f in gone) for (int k = 0; k < 3; k++) faces[weld[index[3 * f + k]]].Remove(f);
                faces[e.From].Clear();
                for (int i = 0; i < 11; i++) error[e.To, i] += error[e.From, i];
                stamp[e.From] = -1; stamp[e.To]++;
                var ring = new SortedSet<int>();
                foreach (int f in faces[e.To]) for (int k = 0; k < 3; k++) ring.Add(weld[index[3 * f + k]]);
                ring.Remove(e.To);
                foreach (int v in ring) Push(e.To, v);
            }
            return Pick(l, Enumerable.Range(0, dead.Length).Where(f => !dead[f]).SelectMany(f => new[] { index[3 * f], index[3 * f + 1], index[3 * f + 2] }).ToArray(),
                l.Error + (float)Math.Sqrt(worst) * scale);
        }

        internal static Level Pick(Level l, int[] index, float error)
        {
            var map = new Dictionary<int, int>(); var keep = new List<int>();
            var to = new int[index.Length];
            for (int i = 0; i < index.Length; i++)
            {
                if (!map.TryGetValue(index[i], out int v)) { map.Add(index[i], v = keep.Count); keep.Add(index[i]); }
                to[i] = v;
            }
            return new Level { P = keep.Select(i => l.P[i]).ToArray(), N = keep.Select(i => l.N[i]).ToArray(), G = keep.Select(i => l.G[i]).ToArray(),
                T = keep.Select(i => l.T[i]).ToArray(), C = keep.Select(i => l.C[i]).ToArray(), I = to, Error = error };
        }

        static (int, int) Edge(int a, int b) => a < b ? (a, b) : (b, a);
        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    }
}
