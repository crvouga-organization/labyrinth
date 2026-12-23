using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    // A drawable level: one vertex per corner that differs across a seam.
    sealed class Level
    {
        internal Vector3[] P, N, G;          // G: tangent along +u
        internal Vector2[] T;                // texels in the model's own rectangle, y down
        internal Vector4[] C;                // wind, occlusion, phase, thickness
        internal int[] I;
        internal float Error;
        internal int Triangles => I.Length / 3;
    }

    // Grows charts that face roughly one way, lays each flat on its mean
    // plane and packs them. No chart is mirrored or stretched past the limit.
    static class Unwrap
    {
        sealed class Chart
        {
            internal readonly List<int> Faces = new();
            internal Vector3 U, V, N;
            internal Vector2[] Corner;               // three per face, metres
            internal Vector2 Size;
        }

        internal static Level Fit(Shape s, int width, int height, int gutter, float spread, out float density, out int pieces)
        {
            int faces = s.Triangles;
            var flat = new Vector3[faces]; var area = new float[faces]; var centre = new Vector3[faces];
            for (int f = 0; f < faces; f++)
            {
                Vector3 a = s.P[s.I[3 * f]], b = s.P[s.I[3 * f + 1]], c = s.P[s.I[3 * f + 2]];
                var n = Vector3.Cross(b - a, c - a);
                area[f] = n.Length() / 2; flat[f] = area[f] > 1e-14f ? Vector3.Normalize(n) : Vector3.UnitY; centre[f] = (a + b + c) / 3;
            }
            var across = new int[faces * 3]; Array.Fill(across, -1);
            var open = new Dictionary<long, int>(Pairs.Spread);
            for (int c = 0; c < s.I.Length; c++)
            {
                int i = s.I[c], j = s.I[c / 3 * 3 + (c + 1) % 3 % 3];
                j = s.I[c % 3 == 2 ? c - 2 : c + 1];
                if (open.Remove((long)j << 32 | (uint)i, out int twin)) { across[c] = twin; across[twin] = c; }
                else open[(long)i << 32 | (uint)j] = c;
            }
            var charts = Grow(s, flat, area, centre, across, spread);
            // A chart longer than the sheet would hold every other one back.
            float hope = MathF.Sqrt(.7f * width * height / charts.Sum(c => c.Size.X * c.Size.Y)), limit = .62f * Math.Max(width, height) / hope;
            for (int i = 0; i < charts.Count; i++)
            {
                var c = charts[i];
                if (MathF.Max(c.Size.X, c.Size.Y) <= limit || c.Faces.Count < 8) continue;
                bool wide = c.Size.X > c.Size.Y;
                var near = new List<int>(); var far = new List<int>();
                for (int f = 0; f < c.Faces.Count; f++)
                {
                    var m = (c.Corner[3 * f] + c.Corner[3 * f + 1] + c.Corner[3 * f + 2]) / 3;
                    ((wide ? m.X < c.Size.X / 2 : m.Y < c.Size.Y / 2) ? near : far).Add(c.Faces[f]);
                }
                if (near.Count == 0 || far.Count == 0) continue;
                charts.RemoveAt(i--);
                foreach (var part in Connected(near, across).Concat(Connected(far, across)).ToList()) charts.Add(Lay(s, part, flat, area));
            }
            charts = charts.OrderByDescending(c => MathF.Max(c.Size.X, c.Size.Y)).ThenByDescending(c => c.Size.X * c.Size.Y).ThenBy(c => c.Faces.Min()).ToList();
            // Take the largest scale that fits. Fitting is not monotonic, so
            // step down from the bound instead of halving.
            float lo = MathF.Sqrt(width * height / charts.Sum(c => c.Size.X * c.Size.Y)) * 1.15f;
            (int X, int Y, int Turn)[] where = null;
            for (int step = 0; step < 90 && where == null; step++) where = Pack(charts, lo *= .975f, width, height, gutter);
            if (where == null) throw new InvalidOperationException("Charts do not fit");
            density = lo; pieces = charts.Count;
            var normals = s.Normals();
            var round = new List<int>[s.P.Length];
            for (int c = 0; c < s.I.Length; c++) (round[s.I[c]] ??= new List<int>()).Add(c / 3);
            // One normal serves all faces about a vertex unless it would point
            // into one of them. Such a face only shares with those that turn
            // its way, or a thin wall would be lit from behind.
            Vector3 Normal(int v, int f)
            {
                const float least = .4f;
                if (Vector3.Dot(normals[v], flat[f]) >= least) return normals[v];
                Vector3 sum = default;
                foreach (int o in round[v])
                {
                    if (area[o] <= 1e-14f || Vector3.Dot(flat[o], flat[f]) < least) continue;
                    int k = s.I[3 * o] == v ? 0 : s.I[3 * o + 1] == v ? 1 : 2;
                    sum += flat[o] * Shape.Angle(s.P[s.I[3 * o + (k + 1) % 3]] - s.P[v], s.P[s.I[3 * o + (k + 2) % 3]] - s.P[v]);
                }
                return sum.LengthSquared() > 1e-12f ? Vector3.Normalize(sum) : flat[f];
            }
            var made = new Dictionary<(int, int, Vector3), int>();
            var p = new List<Vector3>(); var n2 = new List<Vector3>(); var t = new List<Vector2>(); var index = new List<int>();
            for (int c = 0; c < charts.Count; c++)
            {
                var chart = charts[c];
                for (int f = 0; f < chart.Faces.Count; f++)
                    for (int k = 0; k < 3; k++)
                    {
                        int v = s.I[3 * chart.Faces[f] + k];
                        var normal = Normal(v, chart.Faces[f]);
                        if (!made.TryGetValue((c, v, normal), out int to))
                        {
                            made.Add((c, v, normal), to = p.Count);
                            p.Add(s.P[v]); n2.Add(normal);
                            t.Add(At(chart, chart.Corner[3 * f + k], where[c], lo, gutter));
                        }
                        index.Add(to);
                    }
            }
            var level = new Level { P = p.ToArray(), N = n2.ToArray(), T = t.ToArray(), I = index.ToArray(), C = new Vector4[p.Count] };
            Tangents(level);
            return level;
        }

        static Vector2 At(Chart c, Vector2 uv, (int X, int Y, int Turn) at, float scale, int gutter)
        {
            uv *= scale;
            var size = c.Size * scale;
            for (int q = 0; q < at.Turn; q++) { uv = new Vector2(uv.Y, size.X - uv.X); size = new Vector2(size.Y, size.X); }
            return new Vector2(at.X + gutter + uv.X, at.Y + gutter + uv.Y);
        }

        internal static void Tangents(Level l)
        {
            l.G = new Vector3[l.P.Length];
            for (int f = 0; f < l.I.Length; f += 3)
            {
                int a = l.I[f], b = l.I[f + 1], c = l.I[f + 2];
                Vector3 e = l.P[b] - l.P[a], g = l.P[c] - l.P[a];
                Vector2 s = l.T[b] - l.T[a], q = l.T[c] - l.T[a];
                float det = s.X * q.Y - s.Y * q.X;
                if (MathF.Abs(det) < 1e-10f) continue;
                var t = (e * q.Y - g * s.Y) * MathF.Sign(det);
                l.G[a] += t; l.G[b] += t; l.G[c] += t;
            }
            for (int i = 0; i < l.G.Length; i++)
            {
                var t = l.G[i] - l.N[i] * Vector3.Dot(l.N[i], l.G[i]);
                if (t.LengthSquared() < 1e-20f) t = Vector3.Cross(MathF.Abs(l.N[i].Y) < .9f ? Vector3.UnitY : Vector3.UnitX, l.N[i]);
                l.G[i] = Vector3.Normalize(t);
            }
        }

        static List<Chart> Grow(Shape s, Vector3[] flat, float[] area, Vector3[] centre, int[] across, float spread)
        {
            int faces = flat.Length;
            var owner = new int[faces]; Array.Fill(owner, -1);
            var groups = new List<List<int>>();
            var means = new List<Vector3>();
            // Start from the largest unclaimed face and take the neighbour that turns least.
            foreach (int seed in Enumerable.Range(0, faces).OrderByDescending(f => area[f]).ThenBy(f => f))
            {
                if (owner[seed] >= 0) continue;
                int id = groups.Count;
                var list = new List<int>(); groups.Add(list);
                var mean = Vector3.Zero;
                var queue = new PriorityQueue<int, (float, int)>();
                queue.Enqueue(seed, (0, seed));
                while (queue.TryDequeue(out int f, out _))
                {
                    if (owner[f] >= 0) continue;
                    var axis = mean == Vector3.Zero ? flat[seed] : Vector3.Normalize(mean);
                    if (Vector3.Dot(axis, flat[f]) < spread) continue;
                    owner[f] = id; list.Add(f); mean += flat[f] * area[f];
                    for (int k = 0; k < 3; k++)
                    {
                        int twin = across[3 * f + k];
                        if (twin < 0 || owner[twin / 3] >= 0) continue;
                        int g = twin / 3;
                        float turn = 1 - Vector3.Dot(axis, flat[g]);
                        queue.Enqueue(g, (turn + .15f * Vector3.Distance(centre[g], centre[seed]) / MathF.Sqrt(area[seed] + 1e-12f) * .02f, g));
                    }
                }
                means.Add(Vector3.Normalize(mean));
            }
            // Let the larger charts compete for every face, then move each chart's
            // plane to its new mean (Cohen-Steiner, Alliez and Desbrun,
            // "Variational Shape Approximation", 2004). Slivers disappear.
            float all = area.Sum();
            for (int round = 0; round < 6; round++)
            {
                var strong = Enumerable.Range(0, groups.Count).Where(g => groups[g].Sum(f => area[f]) > all * .012f).ToList();
                if (strong.Count == 0) break;
                var seeds = new List<(int Face, Vector3 Axis)>();
                foreach (int g in strong)
                {
                    int best = groups[g][0]; float score = -1;
                    foreach (int f in groups[g]) { float t = Vector3.Dot(means[g], flat[f]) + area[f] / all; if (t > score) { score = t; best = f; } }
                    seeds.Add((best, means[g]));
                }
                Array.Fill(owner, -1);
                var queue = new PriorityQueue<(int Face, int Chart), (float, int, int)>();
                var mean = new List<Vector3>(); groups = new List<List<int>>();
                void Offer(int f, int g)
                {
                    float d = Vector3.Dot(mean[g], flat[f]);
                    if (d >= spread) queue.Enqueue((f, g), (1 - d, g, f));
                }
                foreach (var (f, axis) in seeds) { mean.Add(axis); groups.Add(new List<int>()); Offer(f, mean.Count - 1); }
                int next = 0;
                var order = Enumerable.Range(0, faces).OrderByDescending(f => area[f]).ThenBy(f => f).ToArray();
                while (true)
                {
                    if (!queue.TryDequeue(out var item, out _))
                    {
                        // Whatever no plane can see starts a chart of its own.
                        while (next < faces && owner[order[next]] >= 0) next++;
                        if (next == faces) break;
                        mean.Add(flat[order[next]]); groups.Add(new List<int>());
                        Offer(order[next], mean.Count - 1);
                        if (queue.Count == 0) { owner[order[next]] = mean.Count - 1; groups[^1].Add(order[next]); }
                        continue;
                    }
                    if (owner[item.Face] >= 0) continue;
                    owner[item.Face] = item.Chart; groups[item.Chart].Add(item.Face);
                    for (int k = 0; k < 3; k++)
                    {
                        int twin = across[3 * item.Face + k];
                        if (twin >= 0 && owner[twin / 3] < 0) Offer(twin / 3, item.Chart);
                    }
                }
                means = groups.Select(g => { var m = Vector3.Zero; foreach (int f in g) m += flat[f] * area[f]; return m.LengthSquared() > 1e-20f ? Vector3.Normalize(m) : flat[g[0]]; }).ToList();
            }
            Merge(s, flat, area, across, owner, groups, spread * .8f, float.MaxValue);
            // A last scrap may lean further than a whole chart would.
            Merge(s, flat, area, across, owner, groups, .12f, all * .002f);
            var charts = new List<Chart>();
            var work = new Queue<List<int>>(groups.Where(g => g.Count > 0));
            while (work.TryDequeue(out var group))
            {
                var chart = Lay(s, group, flat, area);
                var fold = Overlaps(chart);
                if (fold == null) { charts.Add(chart); continue; }
                // A surface that passes over itself is cut where it folds.
                var rest = group.Where(f => !fold.Contains(f)).ToList();
                foreach (var part in Connected(fold.OrderBy(f => f).ToList(), across)) work.Enqueue(part);
                foreach (var part in Connected(rest, across)) work.Enqueue(part);
            }
            return charts.OrderByDescending(c => MathF.Max(c.Size.X, c.Size.Y)).ThenByDescending(c => c.Size.X * c.Size.Y).ThenBy(c => c.Faces.Min()).ToList();
        }

        // Join a chart to the neighbour it shares the longest edge with,
        // smallest first, while every face still leans less than the limit.
        static void Merge(Shape s, Vector3[] flat, float[] area, int[] across, int[] owner, List<List<int>> groups, float least, float largest)
        {
            bool changed = true;
            for (int pass = 0; pass < 12 && changed; pass++)
            {
                changed = false;
                foreach (int id in Enumerable.Range(0, groups.Count).OrderBy(g => groups[g].Sum(f => area[f])).ThenBy(g => g))
                {
                    if (groups[id].Count == 0 || groups[id].Sum(f => area[f]) > largest) continue;
                    var touch = new Dictionary<int, float>();
                    foreach (int f in groups[id])
                        for (int k = 0; k < 3; k++)
                        {
                            int twin = across[3 * f + k];
                            if (twin < 0 || owner[twin / 3] == id) continue;
                            float length = Vector3.Distance(s.P[s.I[3 * f + k]], s.P[s.I[3 * f + (k + 1) % 3]]);
                            touch[owner[twin / 3]] = touch.GetValueOrDefault(owner[twin / 3]) + length;
                        }
                    foreach (var (to, _) in touch.OrderByDescending(t => t.Value).ThenBy(t => t.Key))
                    {
                        var mean = Vector3.Zero;
                        foreach (int f in groups[id].Concat(groups[to])) mean += flat[f] * area[f];
                        mean = Vector3.Normalize(mean);
                        var tested = largest == float.MaxValue ? groups[id].Concat(groups[to]) : groups[id];
                        if (tested.Any(f => Vector3.Dot(mean, flat[f]) < least)) continue;
                        foreach (int f in groups[id]) owner[f] = to;
                        groups[to].AddRange(groups[id]); groups[id].Clear();
                        changed = true;
                        break;
                    }
                }
            }
        }

        static IEnumerable<List<int>> Connected(List<int> faces, int[] across)
        {
            var left = new HashSet<int>(faces);
            foreach (int seed in faces)
            {
                if (!left.Remove(seed)) continue;
                var part = new List<int> { seed };
                for (int i = 0; i < part.Count; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        int twin = across[3 * part[i] + k];
                        if (twin >= 0 && left.Remove(twin / 3)) part.Add(twin / 3);
                    }
                yield return part;
            }
        }

        static Chart Lay(Shape s, List<int> faces, Vector3[] flat, float[] area)
        {
            var c = new Chart();
            c.Faces.AddRange(faces);
            var n = Vector3.Zero;
            foreach (int f in faces) n += flat[f] * area[f];
            c.N = n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : Vector3.UnitY;
            c.U = Vector3.Normalize(Vector3.Cross(MathF.Abs(c.N.Y) < .95f ? Vector3.UnitY : Vector3.UnitX, c.N));
            c.V = -Vector3.Cross(c.N, c.U);      // rows run down, so +v is down the surface
            var uv = new Vector2[faces.Count * 3];
            for (int i = 0; i < uv.Length; i++) { var p = s.P[s.I[3 * faces[i / 3] + i % 3]]; uv[i] = new Vector2(Vector3.Dot(p, c.U), Vector3.Dot(p, c.V)); }
            // Turn to the smallest box.
            float best = float.MaxValue, angle = 0;
            for (int step = 0; step < 45; step++)
            {
                float a = step * MathF.PI / 90;
                var (lo, hi) = Box(uv, a);
                float size = (hi.X - lo.X) * (hi.Y - lo.Y);
                if (size < best * .999f) { best = size; angle = a; }
            }
            var (low, high) = Box(uv, angle);
            for (int i = 0; i < uv.Length; i++) uv[i] = Turn(uv[i], angle) - low;
            c.Corner = uv; c.Size = high - low;
            return c;
        }

        static Vector2 Turn(Vector2 v, float a) { float c = MathF.Cos(a), s = MathF.Sin(a); return new Vector2(c * v.X - s * v.Y, s * v.X + c * v.Y); }
        static (Vector2, Vector2) Box(Vector2[] uv, float a)
        {
            Vector2 lo = new(float.MaxValue), hi = new(float.MinValue);
            foreach (var v in uv) { var t = Turn(v, a); lo = Vector2.Min(lo, t); hi = Vector2.Max(hi, t); }
            return (lo, hi);
        }

        // Faces lying over an earlier face of the same chart, or null.
        static HashSet<int> Overlaps(Chart c)
        {
            const int n = 256;
            float scale = (n - 2) / MathF.Max(1e-9f, MathF.Max(c.Size.X, c.Size.Y));
            var grid = new int[n * n]; Array.Fill(grid, -1);
            var hits = new Dictionary<int, int>();
            for (int f = 0; f < c.Faces.Count; f++)
            {
                int face = f;
                Raster.Fill(c.Corner[3 * f] * scale + Vector2.One, c.Corner[3 * f + 1] * scale + Vector2.One, c.Corner[3 * f + 2] * scale + Vector2.One, n, n,
                    (x, y, _, _) =>
                    {
                        ref int cell = ref grid[y * n + x];
                        if (cell < 0) cell = face;
                        else hits[face] = hits.GetValueOrDefault(face) + 1;
                    });
            }
            var fold = hits.Where(h => h.Value >= 3).Select(h => c.Faces[h.Key]).ToHashSet();
            return fold.Count == 0 || fold.Count == c.Faces.Count ? null : fold;
        }

        static (int, int, int)[] Pack(List<Chart> charts, float scale, int width, int height, int gutter)
        {
            // Work in pairs of texels. Finer places gain little and cost much.
            int step = Math.Min(width, height) >= 128 ? 2 : 1;
            width /= step; height /= step;
            int words = (width + 63) / 64;
            var used = new ulong[height, words + 1];
            var result = new (int, int, int)[charts.Count];
            for (int c = 0; c < charts.Count; c++)
            {
                (int X, int Y, int Turn)? best = null;
                int bottom = int.MaxValue;
                ulong[][] stamp = null;
                for (int turn = 0; turn < 4; turn++)
                {
                    var rows = Stamp(charts[c], scale, gutter, turn, step, out int w, out int h);
                    if (w > width || h > height) continue;
                    if (Place(used, rows, width, height, w, h, Math.Min(bottom, height + 1), out int x, out int y))
                    { best = (x, y, turn); bottom = y + h; stamp = rows; }
                }
                if (best == null) return null;
                result[c] = (best.Value.X * step, best.Value.Y * step, best.Value.Turn);
                for (int y = 0; y < stamp.Length; y++)
                    Or(used, best.Value.Y + y, best.Value.X, stamp[y]);
            }
            return result;
        }

        static void Or(ulong[,] used, int y, int x, ulong[] row)
        {
            int word = x >> 6, bit = x & 63;
            for (int i = 0; i < row.Length; i++)
            {
                if (row[i] == 0) continue;
                used[y, word + i] |= row[i] << bit;
                if (bit != 0 && row[i] >> (64 - bit) != 0) used[y, word + i + 1] |= row[i] >> (64 - bit);
            }
        }

        static bool Place(ulong[,] used, ulong[][] rows, int width, int height, int w, int h, int limit, out int px, out int py)
        {
            for (int y = 0; y + h <= height && y + h < limit; y++)
                for (int x = 0; x + w <= width; x++)
                {
                    int word = x >> 6, bit = x & 63;
                    bool free = true;
                    for (int r = 0; r < rows.Length && free; r++)
                    {
                        var row = rows[r];
                        for (int i = 0; i < row.Length; i++)
                        {
                            if ((used[y + r, word + i] & row[i] << bit) != 0 ||
                                bit != 0 && row[i] >> (64 - bit) != 0 && (used[y + r, word + i + 1] & row[i] >> (64 - bit)) != 0) { free = false; break; }
                        }
                    }
                    if (free) { px = x; py = y; return true; }
                }
            px = py = 0;
            return false;
        }

        // Texels a chart needs, including its gutter.
        static ulong[][] Stamp(Chart c, float scale, int gutter, int turn, int step, out int w, out int h)
        {
            var size = c.Size * scale;
            if ((turn & 1) == 1) size = new Vector2(size.Y, size.X);
            w = (int)MathF.Ceiling(size.X) + 2 * gutter; h = (int)MathF.Ceiling(size.Y) + 2 * gutter;
            var hit = new bool[w * h];
            int wide = w;
            for (int f = 0; f < c.Faces.Count; f++)
                Raster.Touch(At(c, c.Corner[3 * f], (0, 0, turn), scale, gutter), At(c, c.Corner[3 * f + 1], (0, 0, turn), scale, gutter),
                    At(c, c.Corner[3 * f + 2], (0, 0, turn), scale, gutter), w, h, (x, y) => hit[y * wide + x] = true);
            int tw = w, th = h;
            w = (tw + step - 1) / step; h = (th + step - 1) / step;
            var rows = new ulong[h][];
            for (int y = 0; y < h; y++) rows[y] = new ulong[(w + 63) / 64];
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    if (!hit[y * tw + x]) continue;
                    for (int dy = Math.Max(0, y - gutter) / step; dy <= Math.Min(th - 1, y + gutter) / step; dy++)
                        for (int dx = Math.Max(0, x - gutter) / step; dx <= Math.Min(tw - 1, x + gutter) / step; dx++)
                            rows[dy][dx >> 6] |= 1UL << (dx & 63);
                }
            return rows;
        }
    }

    static class Raster
    {
        // Visits each texel whose centre lies inside, once per shared edge pair.
        internal static void Fill(Vector2 a, Vector2 b, Vector2 c, int w, int h, Action<int, int, float, float> visit)
        {
            float area = Cross(b - a, c - a);
            if (MathF.Abs(area) < 1e-9f) return;
            bool flip = area < 0;
            if (flip) { (b, c) = (c, b); area = -area; }
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)))), x1 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), y1 = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    float u = Cross(b - a, p - a), v = Cross(c - b, p - b), t = Cross(a - c, p - c);
                    if (Inside(u, b - a) && Inside(v, c - b) && Inside(t, a - c))
                    {
                        float wb = t / area, wc = u / area;
                        if (flip) visit(x, y, wc, wb); else visit(x, y, wb, wc);
                    }
                }
        }

        static bool Inside(float e, Vector2 d) => e > 0 || e == 0 && (d.Y > 0 || d.Y == 0 && d.X < 0);
        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        // Every texel the triangle touches at all.
        internal static void Touch(Vector2 a, Vector2 b, Vector2 c, int w, int h, Action<int, int> visit)
        {
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)))), x1 = Math.Min(w - 1, (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), y1 = Math.Min(h - 1, (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
            if (Cross(b - a, c - a) < 0) (b, c) = (c, b);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    if (Near(a, b, p) && Near(b, c, p) && Near(c, a, p)) visit(x, y);
                }
        }

        static bool Near(Vector2 a, Vector2 b, Vector2 p)
        {
            var d = b - a;
            return Cross(d, p - a) >= -.5f * (MathF.Abs(d.X) + MathF.Abs(d.Y));
        }
    }
}
