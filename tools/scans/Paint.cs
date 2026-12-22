using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace Labyrinth.Scanning
{
    // Painted texels of one rectangle, rows down.
    sealed class Canvas
    {
        internal readonly int W, H;
        internal readonly Vector3[] Colour, Normal;      // linear, tangent space
        internal readonly float[] Alpha, Rough, Shade, Thin;
        internal readonly bool[] Full;

        internal Canvas(int w, int h)
        {
            W = w; H = h;
            Colour = new Vector3[w * h]; Normal = new Vector3[w * h];
            Alpha = new float[w * h]; Rough = new float[w * h]; Shade = new float[w * h]; Thin = new float[w * h];
            Full = new bool[w * h];
        }

        // Carry the nearest painted texels outward so filtering never reaches
        // an unpainted one.
        internal void Bleed()
        {
            var level = Full;
            int left = level.Count(f => !f);
            if (left == level.Length) throw new InvalidOperationException("Nothing painted");
            var next = (bool[])level.Clone();
            for (int ring = 0; left > 0; ring++)
            {
                var now = (bool[])next.Clone();
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * W + x;
                        if (now[i]) continue;
                        Vector3 c = default, n = default; float r = 0, s = 0, t = 0; int k = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int px = x + dx, py = y + dy;
                                if (px < 0 || py < 0 || px >= W || py >= H || !now[py * W + px]) continue;
                                int j = py * W + px;
                                c += Colour[j]; n += Normal[j]; r += Rough[j]; s += Shade[j]; t += Thin[j]; k++;
                            }
                        if (k == 0) continue;
                        Colour[i] = c / k; Normal[i] = n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : Vector3.UnitZ;
                        Rough[i] = r / k; Shade[i] = s / k; Thin[i] = t / k; next[i] = true; left--;
                    }
            }
        }
    }

    static class Paint
    {
        internal static readonly ParallelOptions Threads = new() { MaxDegreeOfParallelism = 6 };

        // Project the source onto a simplified level along its smooth normals.
        internal static Canvas Project(Source source, Level l, int w, int h, float reach, float shade, float rim = 0)
        {
            var canvas = new Canvas(w, h);
            var face = new int[w * h]; Array.Fill(face, -1);
            for (int f = 0; f < l.Triangles; f++)
            {
                int own = f;
                Raster.Fill(l.T[l.I[3 * f]], l.T[l.I[3 * f + 1]], l.T[l.I[3 * f + 2]], w, h, (x, y, _, _) => face[y * w + x] = own);
            }
            // Texels cut by a chart's edge still count, or seams would show.
            for (int f = 0; f < l.Triangles; f++)
            {
                int own = f;
                Raster.Touch(l.T[l.I[3 * f]], l.T[l.I[3 * f + 1]], l.T[l.I[3 * f + 2]], w, h, (x, y) => { if (face[y * w + x] < 0) face[y * w + x] = own; });
            }
            Parallel.For(0, h, Threads, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int at = y * w + x, f = face[at];
                    if (f < 0) continue;
                    int a = l.I[3 * f], b = l.I[3 * f + 1], c = l.I[3 * f + 2];
                    Vector2 s = l.T[b] - l.T[a], q = l.T[c] - l.T[a];
                    float det = s.X * q.Y - s.Y * q.X;
                    if (MathF.Abs(det) < 1e-12f) continue;
                    Vector3 colour = default, normal = default, first = default, facing = default;
                    float rough = 0, dark = 0; int hits = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        var d = new Vector2(x + (k & 1) * .5f + .25f, y + (k >> 1) * .5f + .25f) - l.T[a];
                        float u = Math.Clamp((d.X * q.Y - d.Y * q.X) / det, -.2f, 1.2f), v = Math.Clamp((s.X * d.Y - s.Y * d.X) / det, -.2f, 1.2f);
                        var p = l.P[a] * (1 - u - v) + l.P[b] * u + l.P[c] * v;
                        var n = Vector3.Normalize(l.N[a] * (1 - u - v) + l.N[b] * u + l.N[c] * v);
                        if (!Find(source, p, n, reach, rim, out var hit)) continue;
                        var seen = source.At(hit.Triangle, hit.U, hit.V);
                        var t = l.G[a] * (1 - u - v) + l.G[b] * u + l.G[c] * v;
                        t = Vector3.Normalize(t - n * Vector3.Dot(t, n));
                        var up = Vector3.Cross(n, t);
                        // The game has no metal. Bright iron would read as white paint,
                        // so it goes in as the dull dark thing it is on a quay.
                        colour += seen.Colour * (1 - .65f * seen.Metal);
                        normal += new Vector3(Vector3.Dot(seen.Normal, t), Vector3.Dot(seen.Normal, up), MathF.Max(.02f, Vector3.Dot(seen.Normal, n)));
                        rough += seen.Roughness; dark += seen.Shade;
                        if (hits++ > 0) continue;
                        // Some sources turn a few faces inside out. The painted side is out.
                        first = source.Point(hit); facing = source.Flat(hit.Triangle);
                        if (Vector3.Dot(facing, n) < 0) facing = -facing;
                    }
                    if (hits == 0) continue;
                    canvas.Colour[at] = colour / hits;
                    float length = normal.Length() / hits;
                    canvas.Normal[at] = Vector3.Normalize(normal);
                    canvas.Rough[at] = Rougher(rough / hits, length);
                    float open = shade > 0 ? Open(source, first, facing, shade, 20, (uint)(at * 40503)) : 1;
                    canvas.Shade[at] = MathF.Min(dark / hits, open);
                    canvas.Alpha[at] = 1; canvas.Full[at] = true;
                }
            });
            canvas.Bleed();
            Array.Fill(canvas.Alpha, 1);
            return canvas;
        }

        // Normals that disagree within a texel scatter light like a rougher
        // surface (Toksvig, "Mipmapping Normal Maps", 2005).
        internal static float Rougher(float rough, float length)
        {
            length = Math.Clamp(length, .2f, 1);
            float spread = (1 - length) / length, a = rough * rough;
            return MathF.Sqrt(MathF.Sqrt(MathF.Min(1, a * a + spread)));
        }

        static bool Find(Source s, Vector3 p, Vector3 n, float reach, float rim, out Tree.Hit best)
        {
            bool Facing(int t, float u, float v) => Vector3.Dot(s.Facing[t], n) > .05f && (!s.Cutout || s.Solid(t, u, v));
            // From outside in, so a hoop hides the stave under it.
            if (rim > 0 && s.Tree.Cast(p + n * rim, -n, rim + reach, out best, Facing)) return true;
            bool a = s.Tree.Cast(p, n, reach, out var above, Facing), b = s.Tree.Cast(p, -n, reach, out var below, Facing);
            if (a || b) { best = !b || a && above.Distance < below.Distance ? above : below; return true; }
            return s.Tree.Nearest(p, reach * 3, t => Vector3.Dot(s.Facing[t], n) > 0, out best) || s.Tree.Nearest(p, 1e9f, null, out best);
        }

        // Fraction of the sky dome open to a point, out to a distance.
        internal static float Open(Source s, Vector3 p, Vector3 n, float reach, int rays, uint seed)
        {
            float turn = Studio.Hash(seed), clear = 0;
            var from = p + n * reach * 2e-3f;
            for (int i = 0; i < rays; i++)
            {
                float a = (i + .5f) / rays, b = turn + i * .618033989f;
                var d = Studio.Dome(n, a, b - MathF.Floor(b));
                clear += s.Tree.Cast(from, d, reach, out var hit, s.Solid) ? MathF.Min(1, hit.Distance / reach) * .6f : 1;
            }
            return clear / rays;
        }
    }
}
