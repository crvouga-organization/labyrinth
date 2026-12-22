using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace Labyrinth.Scanning
{
    // Leaves keep the published cards, thinned along each blade. The far level
    // photographs the whole plant onto a few crossed panels.
    static class Plants
    {
        internal static void Make(Part part, Model whole, Source source, float size)
        {
            var r = part.Recipe;
            Vector2 lo = new(float.MaxValue), hi = new(float.MinValue);
            foreach (var t in whole.T) { lo = Vector2.Min(lo, t); hi = Vector2.Max(hi, t); }
            var canvas = Copy(whole.Finishes[whole.Face[0]], lo, hi, r.Width, r.Height);
            var l = new Level { P = whole.P, N = whole.N, I = whole.I, C = new Vector4[whole.P.Length],
                T = whole.T.Select(t => (t - lo) / (hi - lo) * new Vector2(r.Width, r.Height)).ToArray() };
            Unwrap.Tangents(l);
            Sway(l, r.Wind);
            part.Canvases.Add(Build.Graded(canvas, r));
            var near = Reduce.To(l, r.Triangles[0]);
            part.Levels.Add(near); part.Paint.Add(0);
            if (r.Triangles.Length < 2) return;
            var far = Panels(source, whole, r.Triangles[1], r.Width / 4 * 2, r.Height / 4, r.Wind, out var photo);
            part.Canvases.Add(Build.Graded(photo, r));
            part.Levels.Add(far); part.Paint.Add(1);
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

        // Upright panels crossing at the root, each a photograph from the side
        // and a slightly domed one from above. Every panel is bent once so it
        // never vanishes edge on.
        internal static Level Panels(Source source, Model whole, int budget, int w, int h, float wind, out Canvas photo)
        {
            var (lo, hi) = whole.Box();
            float reach = MathF.Max(MathF.Max(-lo.X, hi.X), MathF.Max(-lo.Z, hi.Z));
            foreach (int i in whole.I) reach = MathF.Max(reach, new Vector2(whole.P[i].X, whole.P[i].Z).Length());
            const int sides = 3;
            int cell = w / 4;
            photo = new Canvas(w, h);
            var p = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector2>(); var c = new List<Vector4>(); var index = new List<int>();
            for (int s = 0; s < sides; s++)
            {
                float a = s * MathF.PI / sides + .35f;
                var right = new Vector3(MathF.Cos(a), 0, -MathF.Sin(a)); var front = Vector3.Cross(right, Vector3.UnitY);
                Shoot(source, photo, s * cell, 0, cell, h, new Vector3(0, hi.Y, 0) - right * reach, right * (2 * reach), new Vector3(0, lo.Y - hi.Y, 0), front, reach * 2);
                int across = 3, down = Math.Max(2, budget / 40);
                Sheet(p, n, t, c, index, across, down, s * cell, 0, cell, h, (u, v) =>
                {
                    float x = (u * 2 - 1) * reach, y = hi.Y + (lo.Y - hi.Y) * v;
                    return new Vector3(0, y, 0) + right * x;
                }, wind, hi.Y, reach);
            }
            {
                var right = Vector3.UnitX; var down = Vector3.UnitZ;
                Shoot(source, photo, sides * cell, 0, cell, h, new Vector3(-reach, 0, -reach), right * 2 * reach, down * 2 * reach, Vector3.UnitY, hi.Y - lo.Y + reach);
                Sheet(p, n, t, c, index, 3, 3, sides * cell, 0, cell, h, (u, v) =>
                {
                    float x = u * 2 - 1, z = v * 2 - 1, d = MathF.Min(1, x * x + z * z);
                    return new Vector3(x * reach, hi.Y * (.62f - .4f * d), z * reach);
                }, wind, hi.Y, reach);
            }
            photo.Bleed();
            var l = new Level { P = p.ToArray(), N = n.ToArray(), T = t.ToArray(), C = c.ToArray(), I = index.ToArray(), Error = reach * .1f };
            Unwrap.Tangents(l);
            return l;
        }

        static void Sheet(List<Vector3> p, List<Vector3> n, List<Vector2> t, List<Vector4> c, List<int> index, int across, int down,
                          int px, int py, int w, int h, Func<float, float, Vector3> at, float wind, float top, float reach)
        {
            int first = p.Count;
            for (int y = 0; y <= down; y++)
                for (int x = 0; x <= across; x++)
                {
                    float u = x / (float)across, v = y / (float)down;
                    var q = at(u, v);
                    p.Add(q);
                    // Light leaves as a mass, not as a flat board.
                    n.Add(Vector3.Normalize(new Vector3(q.X, MathF.Max(.4f * top, q.Y) + .3f * reach, q.Z)));
                    t.Add(new Vector2(px + .5f + u * (w - 1), py + .5f + v * (h - 1)));
                    float k = Math.Clamp(q.Length() / MathF.Sqrt(reach * reach + top * top), 0, 1);
                    c.Add(new Vector4(wind * k * k, .55f + .45f * k, u * .7f, .6f));
                }
            for (int y = 0; y < down; y++)
                for (int x = 0; x < across; x++)
                {
                    int i = first + y * (across + 1) + x, j = i + across + 1;
                    index.AddRange(new[] { i, j, i + 1, i + 1, j, j + 1 });
                }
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
