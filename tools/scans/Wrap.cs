using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace Labyrinth.Scanning
{
    // One closed skin over a thing made of many loose pieces. Cells the surface
    // touches are full, the air is whatever a flood from outside can reach, and
    // the border between them is smoothed and drawn back onto the scan.
    static class Wrap
    {
        internal static Shape Of(Model m, Source source, int cells)
        {
            var (lo, hi) = m.Box();
            var size = hi - lo;
            float cell = MathF.Max(size.X, MathF.Max(size.Y, size.Z)) / cells;
            int nx = (int)MathF.Ceiling(size.X / cell) + 4, ny = (int)MathF.Ceiling(size.Y / cell) + 4, nz = (int)MathF.Ceiling(size.Z / cell) + 4;
            var origin = (lo + hi) / 2 - new Vector3(nx, ny, nz) * cell / 2;
            var state = new byte[nx * ny * nz];                  // 1 touched, 2 air
            int At(int x, int y, int z) => (z * ny + y) * nx + x;
            for (int f = 0; f < m.I.Length; f += 3)
            {
                Vector3 a = m.P[m.I[f]], e = m.P[m.I[f + 1]] - a, g = m.P[m.I[f + 2]] - a;
                int steps = 1 + (int)(MathF.Max(e.Length(), MathF.Max(g.Length(), (e - g).Length())) / (cell * .45f));
                for (int i = 0; i <= steps; i++)
                    for (int j = 0; i + j <= steps; j++)
                    {
                        var c = (a + e * (i / (float)steps) + g * (j / (float)steps) - origin) / cell;
                        state[At((int)c.X, (int)c.Y, (int)c.Z)] = 1;
                    }
            }
            var ways = new (int X, int Y, int Z)[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
            var work = new Stack<(int X, int Y, int Z)>(); work.Push((0, 0, 0)); state[0] = 2;
            while (work.TryPop(out var c))
                foreach (var w in ways)
                {
                    int x = c.X + w.X, y = c.Y + w.Y, z = c.Z + w.Z;
                    if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz || state[At(x, y, z)] != 0) continue;
                    state[At(x, y, z)] = 2; work.Push((x, y, z));
                }

            var places = new Dictionary<(int, int, int), int>(); var p = new List<Vector3>(); var index = new List<int>();
            int Corner(int x, int y, int z)
            {
                if (!places.TryGetValue((x, y, z), out int i)) { places.Add((x, y, z), i = p.Count); p.Add(origin + new Vector3(x, y, z) * cell); }
                return i;
            }
            for (int z = 1; z < nz - 1; z++)
                for (int y = 1; y < ny - 1; y++)
                    for (int x = 1; x < nx - 1; x++)
                    {
                        if (state[At(x, y, z)] == 2) continue;
                        foreach (var w in ways)
                        {
                            if (state[At(x + w.X, y + w.Y, z + w.Z)] != 2) continue;
                            var n = new Vector3(w.X, w.Y, w.Z);
                            var u = w.X != 0 ? Vector3.UnitY : w.Y != 0 ? Vector3.UnitZ : Vector3.UnitX; var v = Vector3.Cross(n, u);
                            var mid = new Vector3(x + .5f, y + .5f, z + .5f) + n * .5f;
                            int Place(float s, float t) { var q = mid + u * (s * .5f) + v * (t * .5f); return Corner((int)MathF.Round(q.X), (int)MathF.Round(q.Y), (int)MathF.Round(q.Z)); }
                            int a = Place(-1, -1), b = Place(1, -1), c = Place(1, 1), d = Place(-1, 1);
                            index.AddRange(new[] { a, b, c, a, c, d });
                        }
                    }
            var at = p.ToArray(); var near = Enumerable.Range(0, at.Length).Select(_ => new SortedSet<int>()).ToArray();
            for (int f = 0; f < index.Count; f += 3) for (int k = 0; k < 3; k++) { int a = index[f + k], b = index[f + (k + 1) % 3]; near[a].Add(b); near[b].Add(a); }
            void Smooth(float share)
            {
                var next = new Vector3[at.Length];
                for (int i = 0; i < at.Length; i++) next[i] = Vector3.Lerp(at[i], near[i].Aggregate(Vector3.Zero, (s, j) => s + at[j]) / near[i].Count, share);
                at = next;
            }
            for (int round = 0; round < 3; round++)
            {
                Smooth(.6f); Smooth(.6f);
                Parallel.For(0, at.Length, Paint.Threads, i =>
                {
                    if (source.Tree.Nearest(at[i], cell * 2.5f, null, out var hit)) at[i] = Vector3.Lerp(at[i], source.Point(hit), .9f);
                });
            }
            Smooth(.15f);
            return new Shape { P = at, I = index.ToArray() };
        }
    }
}
