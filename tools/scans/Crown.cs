using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace Labyrinth.Scanning
{
    // Trees and dense shrubs. A scanned trunk is simplified and painted like a
    // rock. Limbs are rebuilt as thin tubes along their own centre lines.
    // Leaves are gathered into clusters, and every cluster shows a photograph
    // of one of a few typical clusters on small crossing cards.
    static class Crown
    {
        // Canvas: scanned trunk (7/8 of the height wide, if there is one), one
        // strip of limb bark, then a square of photographs: three quarters for
        // the near level, an eighth each for the middle and the far one.
        sealed class Sheet
        {
            internal Canvas Canvas; internal int Trunk, Strip, Cards, H;
            internal Sheet(int h, bool trunk)
            {
                H = h; Trunk = trunk ? h * 7 / 8 : 0; Strip = h / 8; Cards = Trunk + Strip;
                Canvas = new Canvas(Cards + h, h);
            }
        }

        sealed class Limb { internal List<int> Faces; internal Vector3[] Line; internal float[] Reach; internal float Length, Bulk; internal byte Finish; }
        sealed class Cluster { internal readonly List<int> Items = new(); internal Vector3 Centre, A, B, N, Half; internal float Area; }

        internal static void Make(Part part, Model whole, Source source)
        {
            var r = part.Recipe;
            var (lo, hi) = whole.Box();
            float tall = hi.Y, size = (hi - lo).Length();
            var pieces = whole.Pieces(1e-5f);
            var limbs = new List<Limb>(); var loose = new List<List<int>>(); var trunk = new List<int>();
            foreach (var piece in pieces)
            {
                bool leaf = whole.Finishes[whole.Face[piece[0]]].Alpha != null || r.Foliage != null && whole.Finishes[whole.Face[piece[0]]].Name.EndsWith(r.Foliage, StringComparison.Ordinal);
                if (!leaf && piece.Count > 5000) { trunk.AddRange(piece); continue; }
                var limb = leaf ? null : Trace(whole, piece);
                if (limb != null && limb.Length > size * .03f) limbs.Add(limb); else loose.Add(piece);
            }
            limbs = limbs.OrderByDescending(l => l.Bulk).ThenBy(l => l.Faces[0]).ToList();

            var sheet = new Sheet(r.Height, trunk.Count > 0);
            var levels = new[] { new List<Level>(), new List<Level>(), new List<Level>() };
            if (trunk.Count > 0)
            {
                var bare = whole.Take(trunk, Matrix4x4.Identity);
                var own = new Source(bare);
                var low = Simplify.To(Shape.Of(bare), r.Triangles[0] / 4, out float error);
                var first = Unwrap.Fit(low, sheet.Trunk, sheet.H, 2, r.Spread, out float density, out int charts);
                first.Error = error;
                var box = bare.Box(); float span = (box.Max - box.Min).Length();
                Paste(sheet.Canvas, Paint.Project(own, first, sheet.Trunk, sheet.H, MathF.Max(span * .02f, error * 6), .1f * span), 0, 0);
                levels[0].Add(first); levels[1].Add(Reduce.To(first, r.Triangles[1] / 5));
                levels[2].Add(Wrap(Simplify.To(low, r.Triangles[2] / 6, out _), sheet, tall));
                part.Log += $", trunk {trunk.Count} at {density:0} texels/m in {charts} charts";
            }
            int kept = 0;
            if (limbs.Count > 0) Bark(sheet, whole.Finishes[limbs[0].Finish]);
            for (int i = 0; i < 3; i++)
            {
                var plan = Limbs(limbs, i == 2 && trunk.Count > 0 ? 0 : r.Triangles[i] / 5, trunk.Count > 0 ? 5 : 8, i + 1);
                if (plan.Count > 0) levels[i].Add(Skin(limbs.Take(plan.Count), plan, sheet));
                // What no tube carries still shows in the photographs.
                if (i == 0) { kept = plan.Count; foreach (var l in limbs.Skip(kept)) loose.Add(l.Faces); }
                foreach (var l in levels[i]) Dress(l, source, r.Wind, tall, size);
            }

            var spots = loose.Select(p => Spot(whole, p)).ToArray();
            var anchors = levels[0].SelectMany(l => l.P).ToArray();
            int cell = sheet.H / 4;
            Vector3 heart = default; float girth = 0;
            for (int i = 0; i < 3; i++)
            {
                int left = r.Triangles[i] - levels[i].Sum(l => l.Triangles);
                var clusters = Gather(whole, loose, spots, left / (i == 0 ? 6 : 4), anchors);
                if (i == 0) (heart, girth) = Heart(clusters);
                levels[i].Add(Cards(whole, loose, clusters, sheet, i == 0 ? 6 : 4, i == 0 ? cell : cell / 2, i == 0 ? 0 : cell * 3 + (i - 1) * cell / 2, i == 0, source, r, heart, girth, tall));
                part.Log += $", {clusters.Count}";
            }
            part.Log += $" clusters of {loose.Count} loose pieces, {kept} of {limbs.Count} limbs";
            sheet.Canvas.Bleed();
            part.Canvases.Add(Build.Graded(sheet.Canvas, r));
            for (int i = 0; i < 3; i++) { part.Levels.Add(Join(levels[i])); part.Paint.Add(0); part.Levels[i].Error = size * new[] { .003f, .01f, .03f }[i]; }
        }

        // The far trunk only needs the colour of its bark.
        static Level Wrap(Shape s, Sheet sheet, float tall)
        {
            var l = new Level { P = s.P, N = s.Normals(), I = s.I, C = new Vector4[s.P.Length] };
            l.T = s.P.Select((p, i) => new Vector2(sheet.Trunk + 2 + (sheet.Strip - 4) * MathF.Abs(MathF.Atan2(l.N[i].Z, l.N[i].X)) / MathF.PI, 1 + (sheet.H - 2) * Math.Clamp(p.Y / tall, 0, 1))).ToArray();
            Unwrap.Tangents(l);
            return l;
        }

        static void Paste(Canvas to, Canvas from, int px, int py)
        {
            for (int y = 0; y < from.H; y++)
                for (int x = 0; x < from.W; x++)
                {
                    int i = y * from.W + x, j = (py + y) * to.W + px + x;
                    to.Colour[j] = from.Colour[i]; to.Normal[j] = from.Normal[i]; to.Alpha[j] = from.Alpha[i];
                    to.Rough[j] = from.Rough[i]; to.Shade[j] = from.Shade[i]; to.Thin[j] = from.Thin[i]; to.Full[j] = true;
                }
        }

        // The centre line of a limb: means of its vertices in slices along the
        // axis of greatest extent.
        static Limb Trace(Model m, List<int> faces)
        {
            var at = faces.SelectMany(f => new[] { m.I[3 * f], m.I[3 * f + 1], m.I[3 * f + 2] }).Distinct().Select(i => m.P[i]).ToArray();
            var (centre, axis, _, _) = Axes(at.Select(p => (p, 1f)));
            float a = at.Min(p => Vector3.Dot(p - centre, axis)), b = at.Max(p => Vector3.Dot(p - centre, axis));
            if (b - a < 1e-4f) return null;
            const int most = 12;
            var sum = new Vector3[most + 1]; var count = new int[most + 1];
            int Slice(Vector3 p) => (int)MathF.Round((Vector3.Dot(p - centre, axis) - a) / (b - a) * most);
            foreach (var p in at) { sum[Slice(p)] += p; count[Slice(p)]++; }
            var line = new List<Vector3>(); var reach = new List<float>();
            for (int i = 0; i <= most; i++)
            {
                if (count[i] < 3) continue;
                var mid = sum[i] / count[i];
                float wide = at.Where(p => Slice(p) == i).Select(p => { var d = p - mid; return (d - axis * Vector3.Dot(d, axis)).Length(); }).Average();
                line.Add(mid); reach.Add(MathF.Max(wide, 5e-4f));
            }
            if (line.Count < 2) return null;
            float length = 0; for (int i = 1; i < line.Count; i++) length += Vector3.Distance(line[i], line[i - 1]);
            return new Limb { Faces = faces, Line = line.ToArray(), Reach = reach.ToArray(), Length = length, Bulk = length * reach.Average(), Finish = m.Face[faces[0]] };
        }

        // Spend a budget on the bulkiest limbs: more sides and rings for thick ones.
        static List<(int Sides, int Rings)> Limbs(List<Limb> limbs, int budget, int most, int coarse)
        {
            var plan = new List<(int, int)>();
            foreach (var l in limbs)
            {
                float share = MathF.Sqrt(l.Bulk / limbs[0].Bulk);
                int sides = Math.Clamp((int)MathF.Round(most * share / coarse), 3, most), rings = Math.Clamp((int)MathF.Round(most * share / coarse), 1, l.Line.Length - 1);
                if (coarse == 1 && rings == 1 && l.Line.Length > 2) rings = 2;
                if (sides * rings * 2 > budget) break;
                budget -= sides * rings * 2; plan.Add((sides, rings));
            }
            return plan;
        }

        static Level Skin(IEnumerable<Limb> limbs, List<(int Sides, int Rings)> plan, Sheet sheet)
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector2>(); var index = new List<int>();
            int which = 0;
            foreach (var limb in limbs)
            {
                var (sides, rings) = plan[which];
                int first = p.Count; float along = 0; var last = limb.Line[0];
                var side = Vector3.Normalize(Vector3.Cross(limb.Line[^1] - limb.Line[0], MathF.Abs(Vector3.Normalize(limb.Line[^1] - limb.Line[0]).Y) < .9f ? Vector3.UnitY : Vector3.UnitX));
                for (int k = 0; k <= rings; k++)
                {
                    float s = k / (float)rings * (limb.Line.Length - 1); int i = Math.Min((int)s, limb.Line.Length - 2); float f = s - i;
                    var at = Vector3.Lerp(limb.Line[i], limb.Line[i + 1], f); float reach = limb.Reach[i] + (limb.Reach[i + 1] - limb.Reach[i]) * f;
                    var ahead = Vector3.Normalize(limb.Line[Math.Min(i + 1 + (f > .5f ? 1 : 0), limb.Line.Length - 1)] - limb.Line[Math.Max(0, i - (f <= .5f && i > 0 ? 1 : 0))]);
                    side = Vector3.Normalize(side - ahead * Vector3.Dot(side, ahead));
                    var up = Vector3.Cross(ahead, side);
                    along += Vector3.Distance(at, last); last = at;
                    // A polygon needs a little more reach to cover its circle.
                    float out1 = reach * (1 + 1.2f / (sides * sides));
                    for (int j = 0; j <= sides; j++)
                    {
                        float a = j * 2 * MathF.PI / sides;
                        var d = side * MathF.Cos(a) + up * MathF.Sin(a);
                        p.Add(at + d * out1); n.Add(d);
                        t.Add(new Vector2(sheet.Trunk + 1 + (sheet.Strip - 2) * j / (float)sides, 1 + (sheet.H - 2) * Math.Clamp(along / MathF.Max(limb.Length, 2.2f), 0, 1)));
                    }
                }
                for (int k = 0; k < rings; k++)
                    for (int j = 0; j < sides; j++)
                    {
                        int a = first + k * (sides + 1) + j, b = a + sides + 1;
                        index.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                    }
                which++;
            }
            var l = new Level { P = p.ToArray(), N = n.ToArray(), T = t.ToArray(), C = new Vector4[p.Count], I = index.ToArray() };
            // Wind the tubes outward whatever way the limb was traced.
            for (int f = 0; f < l.I.Length; f += 3)
            {
                Vector3 a = l.P[l.I[f]], b = l.P[l.I[f + 1]], c = l.P[l.I[f + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), l.N[l.I[f]] + l.N[l.I[f + 1]] + l.N[l.I[f + 2]]) < 0) (l.I[f + 1], l.I[f + 2]) = (l.I[f + 2], l.I[f + 1]);
            }
            Unwrap.Tangents(l);
            return l;
        }

        // One full turn of the published bark, which repeats around the limb.
        static void Bark(Sheet sheet, Finish f)
        {
            var c = Plants.Copy(f, Vector2.Zero, new Vector2(1, 1), sheet.Strip, sheet.H);
            Array.Fill(c.Alpha, 1); Array.Fill(c.Thin, 0);
            Paste(sheet.Canvas, c, sheet.Trunk, 0);
        }

        static (Vector3 At, float Area) Spot(Model m, List<int> faces)
        {
            Vector3 sum = default; float area = 0;
            foreach (int f in faces)
            {
                Vector3 a = m.P[m.I[3 * f]], b = m.P[m.I[3 * f + 1]], c = m.P[m.I[3 * f + 2]];
                float w = Vector3.Cross(b - a, c - a).Length() / 2 + 1e-12f;
                sum += (a + b + c) / 3 * w; area += w;
            }
            return (sum / area, area);
        }

        // Lloyd's iteration from evenly spread starts along a space filling order.
        static List<Cluster> Gather(Model m, List<List<int>> loose, (Vector3 At, float Area)[] spots, int wanted, Vector3[] anchors)
        {
            wanted = Math.Clamp(wanted, 1, spots.Length);
            Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            foreach (var s in spots) { lo = Vector3.Min(lo, s.At); hi = Vector3.Max(hi, s.At); }
            var span = Vector3.Max(hi - lo, new Vector3(1e-6f)); float most = MathF.Max(span.X, MathF.Max(span.Y, span.Z));
            uint Morton(Vector3 v)
            {
                uint x = (uint)((v.X - lo.X) / most * 1023), y = (uint)((v.Y - lo.Y) / most * 1023), z = (uint)((v.Z - lo.Z) / most * 1023), key = 0;
                for (int b = 9; b >= 0; b--) key = key << 3 | (x >> b & 1) << 2 | (y >> b & 1) << 1 | z >> b & 1;
                return key;
            }
            var order = Enumerable.Range(0, spots.Length).OrderBy(i => Morton(spots[i].At)).ThenBy(i => i).ToArray();
            var centre = Enumerable.Range(0, wanted).Select(k => spots[order[(int)((k + .5) * spots.Length / wanted)]].At).ToArray();
            var owner = new int[spots.Length];
            for (int round = 0; round < 10; round++)
            {
                Parallel.For(0, spots.Length, Paint.Threads, i =>
                {
                    int best = 0; float least = float.MaxValue;
                    for (int k = 0; k < centre.Length; k++) { float d = Vector3.DistanceSquared(spots[i].At, centre[k]); if (d < least) { least = d; best = k; } }
                    owner[i] = best;
                });
                var sum = new Vector3[wanted]; var weight = new float[wanted];
                for (int i = 0; i < spots.Length; i++) { sum[owner[i]] += spots[i].At * spots[i].Area; weight[owner[i]] += spots[i].Area; }
                for (int k = 0; k < wanted; k++) if (weight[k] > 0) centre[k] = sum[k] / weight[k];
            }
            var all = Enumerable.Range(0, wanted).Select(_ => new Cluster()).ToArray();
            for (int i = 0; i < spots.Length; i++) { all[owner[i]].Items.Add(i); all[owner[i]].Area += spots[i].Area; }
            var clusters = all.Where(c => c.Items.Count > 0).ToList();
            var (heart, _) = Heart(clusters.Select(c => { c.Centre = spots[c.Items[0]].At; return c; }).ToList());
            Parallel.ForEach(clusters, Paint.Threads, c =>
            {
                var points = c.Items.SelectMany(i => loose[i]).Select(f => Spot(m, new List<int> { f })).ToArray();
                Vector3 b;
                (c.Centre, c.A, b, c.N) = Axes(points);
                // The long axis points away from the wood, the face up and out.
                var root = heart; float least = float.MaxValue;
                foreach (var a in anchors) { float d = Vector3.DistanceSquared(a, c.Centre); if (d < least) { least = d; root = a; } }
                if (Vector3.Dot(c.A, c.Centre - root) < 0) c.A = -c.A;
                var away = c.Centre - heart; away = away.LengthSquared() > 1e-8f ? Vector3.Normalize(away) : Vector3.UnitY;
                if (Vector3.Dot(c.N, away + Vector3.UnitY * .7f) < 0) c.N = -c.N;
                c.B = Vector3.Cross(c.N, c.A);
                Vector3 min = new(float.MaxValue), max = new(float.MinValue);
                foreach (int f in c.Items.SelectMany(i => loose[i]))
                    for (int k = 0; k < 3; k++)
                    {
                        var d = m.P[m.I[3 * f + k]] - c.Centre; var q = new Vector3(Vector3.Dot(d, c.A), Vector3.Dot(d, c.B), Vector3.Dot(d, c.N));
                        min = Vector3.Min(min, q); max = Vector3.Max(max, q);
                    }
                var mid = (min + max) / 2;
                c.Centre += c.A * mid.X + c.B * mid.Y + c.N * mid.Z;
                c.Half = Vector3.Max((max - min) / 2, new Vector3(1e-4f));
            });
            return clusters;
        }

        static (Vector3, float) Heart(List<Cluster> all)
        {
            var mid = all.Aggregate(Vector3.Zero, (s, c) => s + c.Centre) / all.Count;
            return (mid, MathF.Sqrt(all.Average(c => Vector3.DistanceSquared(c.Centre, mid))));
        }

        // Principal axes by Jacobi rotation, longest first.
        static (Vector3 Centre, Vector3 A, Vector3 B, Vector3 C) Axes(IEnumerable<(Vector3 At, float Weight)> points)
        {
            var list = points as (Vector3 At, float Weight)[] ?? points.ToArray();
            Vector3 mid = default; float total = 0;
            foreach (var (at, w) in list) { mid += at * w; total += w; }
            mid /= total;
            var s = new double[3, 3]; var v = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            foreach (var (at, w) in list) { var d = at - mid; for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) s[i, j] += (double)w * d[i] * d[j]; }
            for (int sweep = 0; sweep < 12; sweep++)
                for (int a = 0; a < 2; a++)
                    for (int b = a + 1; b < 3; b++)
                    {
                        if (Math.Abs(s[a, b]) < 1e-18) continue;
                        double theta = (s[b, b] - s[a, a]) / (2 * s[a, b]), t = (theta >= 0 ? 1 : -1) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1)), c = 1 / Math.Sqrt(t * t + 1), n = t * c;
                        for (int k = 0; k < 3; k++) { double x = s[k, a], y = s[k, b]; s[k, a] = c * x - n * y; s[k, b] = n * x + c * y; }
                        for (int k = 0; k < 3; k++) { double x = s[a, k], y = s[b, k]; s[a, k] = c * x - n * y; s[b, k] = n * x + c * y; }
                        for (int k = 0; k < 3; k++) { double x = v[k, a], y = v[k, b]; v[k, a] = c * x - n * y; v[k, b] = n * x + c * y; }
                    }
            var order = new[] { 0, 1, 2 }.OrderByDescending(i => s[i, i]).ThenBy(i => i).ToArray();
            Vector3 Axis(int i) => Vector3.Normalize(new Vector3((float)v[0, i], (float)v[1, i], (float)v[2, i]));
            return (mid, Axis(order[0]), Axis(order[1]), Axis(order[2]));
        }

        static Level Cards(Model whole, List<List<int>> loose, List<Cluster> clusters, Sheet sheet, int kinds, int cell, int top, bool folded,
                           Source source, Recipe r, Vector3 heart, float girth, float tall)
        {
            // Typical clusters, spread through the crown, sit for the photographs.
            float Middle(Func<Cluster, float> of) { var v = clusters.Select(of).OrderBy(x => x).ToArray(); return MathF.Max(1e-9f, v[v.Length / 2]); }
            float ma = Middle(c => c.Half.X), mb = Middle(c => c.Half.Y), mc = Middle(c => c.Half.Z), dense = Middle(c => c.Area);
            float Odd(Cluster c) => MathF.Abs(MathF.Log(c.Half.X / ma)) + MathF.Abs(MathF.Log(c.Half.Y / mb)) + .5f * MathF.Abs(MathF.Log(c.Half.Z / mc)) + MathF.Abs(MathF.Log(c.Area / dense));
            var pool = clusters.OrderBy(Odd).Take(Math.Max(kinds, clusters.Count * 2 / 5)).ToList();
            var chosen = new List<Cluster> { pool[0] };
            while (chosen.Count < Math.Min(kinds, pool.Count))
                chosen.Add(pool.Where(c => !chosen.Contains(c)).OrderByDescending(c => chosen.Min(o => Vector3.DistanceSquared(o.Centre, c.Centre))).First());
            int columns = sheet.H / cell;
            (int X, int Y) Cell(int kind, int view) { int k = kind * 2 + view; return (sheet.Cards + k % columns * cell, top + k / columns * cell); }
            const float air = 1.04f;
            for (int k = 0; k < chosen.Count; k++)
            {
                var c = chosen[k];
                var alone = new Source(whole.Take(c.Items.SelectMany(i => loose[i]), Matrix4x4.Identity));
                Vector3 a = c.A * c.Half.X * air, b = c.B * c.Half.Y * air, n = c.N * c.Half.Z * air;
                var (x, y) = Cell(k, 0);
                Plants.Shoot(alone, sheet.Canvas, x, y, cell, cell, c.Centre - a + b, a * 2, b * -2, c.N, c.Half.Z * 2);
                (x, y) = Cell(k, 1);
                Plants.Shoot(alone, sheet.Canvas, x, y, cell, cell, c.Centre - a + n, a * 2, n * -2, -c.B, c.Half.Y * 2);
            }
            var p = new List<Vector3>(); var normal = new List<Vector3>(); var t = new List<Vector2>(); var colour = new List<Vector4>(); var index = new List<int>();
            var open = new float[clusters.Count];
            Parallel.For(0, clusters.Count, Paint.Threads, i =>
            {
                var c = clusters[i]; var away = c.Centre - heart;
                away = Vector3.Normalize((away.LengthSquared() > 1e-8f ? Vector3.Normalize(away) : Vector3.UnitY) + Vector3.UnitY * .5f);
                open[i] = Paint.Open(source, c.Centre + away * c.Half.Z, away, girth * 1.2f, 40, (uint)i * 7919);
            });
            float least = open.Min(), greatest = open.Max();
            for (int i = 0; i < clusters.Count; i++)
            {
                var c = clusters[i];
                int kind = 0; float match = float.MaxValue;
                for (int k = 0; k < chosen.Count; k++)
                {
                    float d = c == chosen[k] ? -1 : MathF.Abs(MathF.Log(c.Half.X * chosen[k].Half.Y / (c.Half.Y * chosen[k].Half.X))) + .7f * Studio.Hash((uint)(i * 31 + k) * 2654435761u);
                    if (d < match) { match = d; kind = k; }
                }
                float light = .3f + .7f * (open[i] - least) / MathF.Max(1e-3f, greatest - least);
                float phase = Studio.Hash((uint)i * 2654435761u + 77);
                void Card(Vector3 a, Vector3 b, Vector3 n, int view, bool bent, float sag)
                {
                    var (x, y) = Cell(kind, view); int first = p.Count, rows = bent ? 2 : 1;
                    for (int v = 0; v <= rows; v++)
                        for (int u = 0; u <= 1; u++)
                        {
                            float up = 1 - 2f * v / rows;
                            var at = c.Centre + a * (u * 2 - 1) + b * up - n * (bent && v != 1 ? sag : 0);
                            var outward = at - heart; outward = outward.LengthSquared() > 1e-8f ? Vector3.Normalize(outward + Vector3.UnitY * girth * .25f) : Vector3.UnitY;
                            p.Add(at); normal.Add(Vector3.Normalize(outward + Vector3.Normalize(n) * .35f));
                            t.Add(new Vector2(x + .5f + u * (cell - 1), y + .5f + v / (float)rows * (cell - 1)));
                            colour.Add(new Vector4(Bend(at, r.Wind, tall) * (.85f + .15f * u), light, phase, .6f));
                        }
                    for (int v = 0; v < rows; v++) { int q = first + 2 * v; index.AddRange(new[] { q, q + 2, q + 1, q + 1, q + 2, q + 3 }); }
                }
                Vector3 A = c.A * c.Half.X * air, B = c.B * c.Half.Y * air, N = c.N * c.Half.Z * air;
                Card(A, B, N, 0, folded, .45f);
                Card(A, N, -B, 1, false, 0);
            }
            var l = new Level { P = p.ToArray(), N = normal.ToArray(), T = t.ToArray(), C = colour.ToArray(), I = index.ToArray() };
            Unwrap.Tangents(l);
            return l;
        }

        // Limbs and the leaves they carry bend alike.
        static float Bend(Vector3 at, float wind, float tall)
        {
            float up = Math.Clamp(at.Y / tall, 0, 1), wide = MathF.Min(1, new Vector2(at.X, at.Z).Length() / (tall * .5f));
            return wind * Math.Clamp(up * up * (.55f + .45f * wide), 0, 1);
        }

        static void Dress(Level l, Source source, float wind, float tall, float size)
        {
            Parallel.For(0, l.P.Length, Paint.Threads, i =>
                l.C[i] = new Vector4(Bend(l.P[i], wind, tall), .25f + .75f * Paint.Open(source, l.P[i] + l.N[i] * size * .004f, l.N[i], size * .25f, 24, (uint)i * 7919), 0, 0));
        }

        internal static Level Join(List<Level> all)
        {
            var l = new Level { P = all.SelectMany(a => a.P).ToArray(), N = all.SelectMany(a => a.N).ToArray(), G = all.SelectMany(a => a.G).ToArray(),
                T = all.SelectMany(a => a.T).ToArray(), C = all.SelectMany(a => a.C).ToArray() };
            int first = 0; var index = new List<int>();
            foreach (var a in all) { index.AddRange(a.I.Select(i => i + first)); first += a.P.Length; }
            l.I = index.ToArray();
            return l;
        }
    }
}
