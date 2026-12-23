using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace Labyrinth.Scanning
{
    // Leaves keep the published cards, thinned along each blade.
    static class Plants
    {
        static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, string, Vector2, Vector2, int, int, Vector3, float), Lazy<Canvas>> Shared = new();

        internal static void Make(Part part, Model whole)
        {
            var r = part.Recipe;
            Vector2 lo = new(float.MaxValue), hi = new(float.MinValue);
            foreach (var t in whole.T) { lo = Vector2.Min(lo, t); hi = Vector2.Max(hi, t); }
            // Variants of one plant were published on one picture and share it here.
            if (lo.X >= -.01f && lo.Y >= -.01f && hi.X <= 1.01f && hi.Y <= 1.01f) { lo = Vector2.Zero; hi = Vector2.One; }
            var finish = whole.Finishes[whole.Face[0]];
            if (whole.Face.Any(f => f != whole.Face[0])) throw new NotSupportedException(r.Name + " needs more than one painting");
            var canvas = Shared.GetOrAdd((r.Asset, finish.Name, lo, hi, r.Width, r.Height, r.Gain, r.Saturation), k =>
                new Lazy<Canvas>(() => Build.Graded(Copy(finish, k.Item3, k.Item4, r.Width, r.Height), r))).Value;
            var l = new Level { P = whole.P, N = whole.N, I = whole.I, C = new Vector4[whole.P.Length],
                T = whole.T.Select(t => (t - lo) / (hi - lo) * new Vector2(r.Width, r.Height)).ToArray() };
            Unwrap.Tangents(l);
            Sway(l, r.Wind);
            part.Canvases.Add(canvas);
            var near = Reduce.To(l, r.Triangles[0]);
            part.Levels.Add(near); part.Paint.Add(0);
            // A sprig of a few cards is its own far level.
            if (r.Triangles.Length < 2 || near.Triangles < r.Triangles[1] * 3 / 2) return;
            part.Levels.Add(Far(near, canvas, r.Triangles[1])); part.Paint.Add(0);
        }

        // Wind bends what stands far from the root. Phase separates the blades.
        internal static void Sway(Level l, float wind)
        {
            float reach = l.P.Max(p => p.Length());
            var weld = Model.Weld(l.P, out int count);
            var root = Enumerable.Range(0, count).ToArray();
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int f = 0; f < l.I.Length; f += 3)
                for (int k = 1; k < 3; k++) { int a = Find(weld[l.I[f]]), b = Find(weld[l.I[f + k]]); if (a != b) root[Math.Max(a, b)] = Math.Min(a, b); }
            for (int i = 0; i < l.P.Length; i++)
            {
                float t = Math.Clamp(l.P[i].Length() / reach, 0, 1);
                float open = .45f + .55f * Math.Clamp(t * 1.4f, 0, 1);
                l.C[i] = new Vector4(wind * t * t, open, Studio.Hash((uint)Find(weld[i]) * 2654435761u), .6f);
            }
        }

        internal static Canvas Copy(Finish f, Vector2 lo, Vector2 hi, int w, int h)
        {
            var c = new Canvas(w, h);
            Parallel.For(0, h, Paint.Threads, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int at = y * w + x; const int n = 3;
                    Vector3 colour = default, normal = default; float rough = 0, shade = 0, solid = 0;
                    for (int k = 0; k < n * n; k++)
                    {
                        var uv = lo + (hi - lo) * new Vector2((x + (k % n + .5f) / n) / w, (y + (k / n + .5f) / n) / h);
                        float a = f.Alpha?.At(uv.X, uv.Y).X ?? 1;
                        solid += a;
                        if (a < .3f) continue;
                        colour += f.Colour.At(uv.X, uv.Y) * a;
                        normal += (f.Normal.At(uv.X, uv.Y) * 2 - Vector3.One) * a;
                        var s = f.Surface.At(uv.X, uv.Y);
                        rough += s.Y * a; shade += (f.SurfaceHasShade ? s.X : 1) * a;
                    }
                    c.Alpha[at] = solid / (n * n);
                    if (solid < .5f) continue;
                    c.Colour[at] = colour / solid; c.Normal[at] = Vector3.Normalize(normal); c.Normal[at].Z = MathF.Max(c.Normal[at].Z, .1f);
                    c.Rough[at] = MathF.Min(1, rough / solid); c.Shade[at] = MathF.Min(1, shade / solid); c.Thin[at] = .6f; c.Full[at] = true;
                }
            });
            c.Bleed();
            return c;
        }

        // Far off only the largest leaves count, and those of another colour: a
        // meadow without its flowers would change as it comes near. They grow a
        // little to stand in for the ones left out, so the plant keeps its
        // weight and its outline.
        static Level Far(Level near, Canvas canvas, int budget)
        {
            var weld = Model.Weld(near.P, out int count);
            var root = Enumerable.Range(0, count).ToArray();
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int f = 0; f < near.I.Length; f += 3)
                for (int k = 1; k < 3; k++) { int a = Find(weld[near.I[f]]), b = Find(weld[near.I[f + k]]); if (a != b) root[Math.Max(a, b)] = Math.Min(a, b); }
            float Area(int f) => Vector3.Cross(near.P[near.I[3 * f + 1]] - near.P[near.I[3 * f]], near.P[near.I[3 * f + 2]] - near.P[near.I[3 * f]]).Length() / 2;
            Vector3 Tint(int f)
            {
                var t = (near.T[near.I[3 * f]] + near.T[near.I[3 * f + 1]] + near.T[near.I[3 * f + 2]]) / 3;
                var c = canvas.Colour[Math.Clamp((int)t.Y, 0, canvas.H - 1) * canvas.W + Math.Clamp((int)t.X, 0, canvas.W - 1)];
                return c / MathF.Max(1e-3f, c.X + c.Y + c.Z);
            }
            var common = Vector3.Zero; float whole = 0;
            for (int f = 0; f < near.Triangles; f++) { common += Tint(f) * Area(f); whole += Area(f); }
            common /= whole;
            float Odd(int[] faces) => (faces.Aggregate(Vector3.Zero, (sum, f) => sum + Tint(f)) / faces.Length - common).Length();
            var leaves = Enumerable.Range(0, near.Triangles).GroupBy(f => Find(weld[near.I[3 * f]])).Select(g => (Faces: g.ToArray(), Area: g.Sum(Area)))
                .OrderByDescending(g => g.Area * (1 + 30 * Odd(g.Faces))).ThenBy(g => g.Faces[0]).ToList();
            var kept = leaves.Take(Math.Max(3, budget / 5)).ToList();
            Hold(near, leaves, kept);
            float grow = Math.Clamp(MathF.Sqrt(leaves.Sum(l => l.Area) / kept.Sum(l => l.Area)), 1, 1.15f);
            var few = Reduce.Pick(near, kept.SelectMany(l => l.Faces).SelectMany(f => new[] { near.I[3 * f], near.I[3 * f + 1], near.I[3 * f + 2] }).ToArray(), near.Error);
            weld = Model.Weld(few.P, out _);
            var foot = new Dictionary<int, Vector3>(); int first = 0;
            foreach (var leaf in kept)
            {
                var own = few.I.Skip(3 * first).Take(3 * leaf.Faces.Length).Distinct().ToArray(); first += leaf.Faces.Length;
                var low = own.Select(i => few.P[i]).OrderBy(p => p.LengthSquared()).First();
                foreach (int i in own) foot[i] = low;
            }
            for (int i = 0; i < few.P.Length; i++) few.P[i] = foot[i] + (few.P[i] - foot[i]) * grow;
            // A flower is small, so the simplifier would spend it before any
            // leaf. It gets a quarter of the triangles for itself.
            var flower = kept.SelectMany(l => { bool odd = Odd(l.Faces) > .2f; return l.Faces.Select(_ => odd); }).ToArray();
            int petals = flower.Count(f => f);
            if (petals == 0 || petals == flower.Length) return Reduce.To(few, budget);
            Level Half(bool odd) => Reduce.Pick(few, Enumerable.Range(0, few.I.Length).Where(i => flower[i / 3] == odd).Select(i => few.I[i]).ToArray(), near.Error);
            var bright = Reduce.To(Half(true), Math.Min(petals, budget / 4));
            var green = Reduce.To(Half(false), budget - bright.Triangles);
            var both = Crown.Join(new List<Level> { green, bright });
            both.Error = MathF.Max(green.Error, bright.Error);
            return both;
        }

        // Nothing kept may hang in the air. Whatever joins a leaf to the ground
        // stays with it, by the fewest steps, and a leaf nothing joins goes. A
        // leaf may hang from its top, so where it is lowest says nothing.
        static void Hold(Level l, List<(int[] Faces, float Area)> leaves, List<(int[] Faces, float Area)> kept)
        {
            float tall = l.P.Max(p => p.Y), near = .04f * tall;
            int n = leaves.Count;
            var points = leaves.Select(o => o.Faces.SelectMany(f => new[] { l.P[l.I[3 * f]], l.P[l.I[3 * f + 1]], l.P[l.I[3 * f + 2]] }).Distinct().ToArray()).ToArray();
            var low = points.Select(p => p.Aggregate(Vector3.Min)).ToArray(); var high = points.Select(p => p.Aggregate(Vector3.Max)).ToArray();
            float Away(int from, int to)
            {
                float best = float.MaxValue;
                foreach (int f in leaves[to].Faces)
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 a = l.P[l.I[3 * f + k]], b = l.P[l.I[3 * f + (k + 1) % 3]] - a;
                        foreach (var p in points[from])
                        {
                            float along = Math.Clamp(Vector3.Dot(p - a, b) / MathF.Max(1e-12f, b.LengthSquared()), 0, 1);
                            best = MathF.Min(best, (a + b * along - p).LengthSquared());
                        }
                    }
                return MathF.Sqrt(best);
            }
            bool Joined(int a, int b)
            {
                Vector3 gap = Vector3.Max(low[a] - high[b], low[b] - high[a]);
                return MathF.Max(gap.X, MathF.Max(gap.Y, gap.Z)) < near && MathF.Min(Away(a, b), Away(b, a)) < near;
            }
            // Outward from what stands on the ground.
            var carrier = new int[n]; Array.Fill(carrier, -2);
            var front = new Queue<int>();
            for (int i = 0; i < n; i++) if (low[i].Y < 2 * near) { carrier[i] = -1; front.Enqueue(i); }
            while (front.TryDequeue(out int at))
                for (int i = 0; i < n; i++)
                    if (carrier[i] == -2 && Joined(i, at)) { carrier[i] = at; front.Enqueue(i); }
            var held = new HashSet<int>();
            foreach (var leaf in kept)
            {
                int i = leaves.FindIndex(o => o.Faces[0] == leaf.Faces[0]);
                if (carrier[i] == -2) continue;
                for (; i >= 0 && held.Add(i); i = carrier[i]) { }
            }
            kept.Clear();
            foreach (int i in held.OrderBy(i => i)) kept.Add(leaves[i]);
        }

        // An orthographic photograph with coverage in alpha.
        internal static void Shoot(Source s, Canvas photo, int px, int py, int w, int h, Vector3 corner, Vector3 right, Vector3 down, Vector3 front, float depth)
        {
            var r = Vector3.Normalize(right); var up = -Vector3.Normalize(down);
            Parallel.For(0, h, Paint.Threads, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int at = (py + y) * photo.W + px + x; const int n = 4;
                    Vector3 colour = default, normal = default; float rough = 0, shade = 0; int hits = 0;
                    for (int k = 0; k < n * n; k++)
                    {
                        var from = corner + right * ((x + (k % n + .5f) / n) / w) + down * ((y + (k / n + .5f) / n) / h) + front * depth;
                        if (!s.Tree.Cast(from, -front, depth * 2, out var hit, s.Solid)) continue;
                        var seen = s.At(hit.Triangle, hit.U, hit.V);
                        var m = seen.Normal; if (Vector3.Dot(m, front) < 0) m = -m;
                        colour += seen.Colour; normal += new Vector3(Vector3.Dot(m, r), Vector3.Dot(m, up), MathF.Max(.1f, Vector3.Dot(m, front)));
                        rough += seen.Roughness; shade += seen.Shade; hits++;
                    }
                    photo.Alpha[at] = hits / (float)(n * n);
                    if (hits < 3) continue;
                    photo.Colour[at] = colour / hits; photo.Normal[at] = Vector3.Normalize(normal);
                    photo.Rough[at] = Paint.Rougher(rough / hits, normal.Length() / hits); photo.Shade[at] = shade / hits; photo.Thin[at] = .6f; photo.Full[at] = true;
                }
            });
        }
    }
}
