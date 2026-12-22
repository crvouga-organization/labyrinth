using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;

namespace Labyrinth.Scanning
{
    // What a ray sees where it meets a surface. Linear colour, unit normal in the world.
    struct Sample
    {
        internal Vector3 Colour, Normal;
        internal float Roughness, Metal, Shade, Alpha;
    }

    interface ISurface
    {
        Tree Tree { get; }
        bool Solid(int triangle, float u, float v);
        Sample At(int triangle, float u, float v);
        Vector3 Flat(int triangle);
        bool Leaves { get; }
    }

    // The published model as a surface to bake from or to look at.
    sealed class Source : ISurface
    {
        readonly Model m;
        public Tree Tree { get; }
        internal readonly bool Cutout;
        public bool Leaves => Cutout;
        internal readonly Vector3[] Facing;

        internal Source(Model model)
        {
            m = model;
            Tree = new Tree(m.P, m.I);
            Facing = new Vector3[m.Triangles];
            for (int t = 0; t < Facing.Length; t++) Facing[t] = Flat(t);
            foreach (var f in m.Finishes) Cutout |= f.Alpha != null;
        }

        Vector2 Uv(int t, float u, float v) =>
            m.T[m.I[3 * t]] * (1 - u - v) + m.T[m.I[3 * t + 1]] * u + m.T[m.I[3 * t + 2]] * v;

        public Vector3 Flat(int t)
        {
            var a = m.P[m.I[3 * t]];
            return Vector3.Normalize(Vector3.Cross(m.P[m.I[3 * t + 1]] - a, m.P[m.I[3 * t + 2]] - a));
        }

        internal Vector3 Point(in Tree.Hit h) =>
            m.P[m.I[3 * h.Triangle]] * (1 - h.U - h.V) + m.P[m.I[3 * h.Triangle + 1]] * h.U + m.P[m.I[3 * h.Triangle + 2]] * h.V;

        internal float Alpha(int t, float u, float v)
        {
            var look = m.Finishes[m.Face[t]];
            if (look.Alpha == null) return 1;
            var uv = Uv(t, u, v);
            return look.Alpha.At(uv.X, uv.Y).X;
        }

        public bool Solid(int t, float u, float v) => Alpha(t, u, v) >= .5f;

        public Sample At(int t, float u, float v)
        {
            int a = m.I[3 * t], b = m.I[3 * t + 1], c = m.I[3 * t + 2];
            var look = m.Finishes[m.Face[t]];
            var uv = Uv(t, u, v);
            var n = m.N[a] * (1 - u - v) + m.N[b] * u + m.N[c] * v;
            n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Flat(t);
            if (look.Normal != null)
            {
                Vector3 e = m.P[b] - m.P[a], f = m.P[c] - m.P[a];
                Vector2 s = m.T[b] - m.T[a], q = m.T[c] - m.T[a];
                float det = s.X * q.Y - s.Y * q.X;
                if (MathF.Abs(det) > 1e-14f)
                {
                    // Image rows run down, so +green points against v.
                    var tangent = (e * q.Y - f * s.Y) / det;
                    var up = -(f * s.X - e * q.X) / det;
                    tangent -= n * Vector3.Dot(n, tangent); up -= n * Vector3.Dot(n, up);
                    if (tangent.LengthSquared() > 1e-20f && up.LengthSquared() > 1e-20f)
                    {
                        var d = look.Normal.At(uv.X, uv.Y) * 2 - Vector3.One;
                        n = Vector3.Normalize(Vector3.Normalize(tangent) * d.X + Vector3.Normalize(up) * d.Y + n * MathF.Max(d.Z, .05f));
                    }
                }
            }
            var surface = look.Surface?.At(uv.X, uv.Y) ?? new Vector3(1, .8f, 0);
            return new Sample {
                Colour = look.Colour?.At(uv.X, uv.Y) ?? new Vector3(.5f), Normal = n,
                Roughness = surface.Y, Metal = look.SurfaceHasShade ? surface.Z : 0,
                Shade = look.SurfaceHasShade ? surface.X : 1, Alpha = Alpha(t, u, v)
            };
        }
    }

    // A small path of light for judging shapes: one sun with a soft edge, an
    // overcast dome and neutral ground. It never decides anything in the game.
    static class Studio
    {
        internal static readonly Vector3 Sun = Vector3.Normalize(new Vector3(.55f, .75f, .45f));

        internal static byte[] Shoot(ISurface s, Vector3 centre, float radius, float ground, int w, int h,
                                     float turn = .6f, float lift = .32f, bool grey = false, float zoom = 1)
        {
            var rgb = new byte[w * h * 3];
            var back = new Vector3(MathF.Sin(turn) * MathF.Cos(lift), MathF.Sin(lift), MathF.Cos(turn) * MathF.Cos(lift));
            float field = .42f, away = radius / MathF.Tan(field / 2) * 1.05f / zoom;
            var eye = centre + back * away;
            var right = -Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));      // left-handed
            var up = Vector3.Cross(right, back);
            float k = MathF.Tan(field / 2);
            Parallel.For(0, h, new ParallelOptions { MaxDegreeOfParallelism = 6 }, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    var sum = Vector3.Zero;
                    const int n = 4;
                    for (int i = 0; i < n; i++)
                    {
                        float jx = Frac((i + .5f) * .754877666f), jy = Frac((i + .5f) * .569840296f);
                        float sx = ((x + jx) / w * 2 - 1) * k * w / h, sy = (1 - (y + jy) / h * 2) * k;
                        var c = Trace(s, eye, Vector3.Normalize(right * sx + up * sy - back), ground, (uint)(x * 7919 + y * 104729 + i * 31), grey);
                        sum += Vector3.Min(c, new Vector3(4));
                    }
                    sum = Film(sum / n);
                    int o = 3 * (y * w + x);
                    rgb[o] = Image.ToGamma(sum.X); rgb[o + 1] = Image.ToGamma(sum.Y); rgb[o + 2] = Image.ToGamma(sum.Z);
                }
            });
            return rgb;
        }

        static float Frac(float x) => x - MathF.Floor(x);
        static Vector3 Film(Vector3 c)
        {
            c *= .72f;
            return Vector3.Clamp((c * (2.51f * c + new Vector3(.03f))) / (c * (2.43f * c + new Vector3(.59f)) + new Vector3(.14f)), Vector3.Zero, Vector3.One);
        }
        static Vector3 Sky(Vector3 d) => Vector3.Lerp(new Vector3(.78f, .82f, .86f), new Vector3(.42f, .58f, .86f), MathF.Max(0, d.Y)) * .95f;

        internal static Vector3 Dome(Vector3 n, float a, float b)
        {
            float r = MathF.Sqrt(a), phi = 6.2831853f * b;
            var t = Vector3.Normalize(MathF.Abs(n.Y) < .9f ? Vector3.Cross(Vector3.UnitY, n) : Vector3.Cross(Vector3.UnitX, n));
            var u = Vector3.Cross(n, t);
            return Vector3.Normalize(t * (r * MathF.Cos(phi)) + u * (r * MathF.Sin(phi)) + n * MathF.Sqrt(MathF.Max(0, 1 - a)));
        }

        internal static float Hash(uint n)
        {
            n = (n ^ 61) ^ (n >> 16); n *= 9; n ^= n >> 4; n *= 0x27d4eb2d; n ^= n >> 15;
            return (n & 0xffffff) / 16777216f;
        }

        static Vector3 Trace(ISurface s, Vector3 o, Vector3 d, float ground, uint seed, bool grey)
        {
            bool found = s.Tree.Cast(o, d, 1e6f, out var hit, s.Solid);
            float floor = d.Y < -1e-5f ? (ground - o.Y) / d.Y : float.MaxValue;
            if (floor < 0) floor = float.MaxValue;
            Sample at;
            Vector3 p, flat;
            if (found && hit.Distance < floor)
            {
                at = s.At(hit.Triangle, hit.U, hit.V);
                p = o + d * hit.Distance;
                flat = s.Flat(hit.Triangle);
                if (Vector3.Dot(flat, d) > 0) { flat = -flat; if (!s.Leaves && Vector3.Dot(at.Normal, flat) < 0) at.Normal = -at.Normal; }
                if (s.Leaves && Vector3.Dot(at.Normal, Sun) < 0) { at.Normal = Vector3.Normalize(at.Normal - 2 * Vector3.Dot(at.Normal, Sun) * Sun); at.Colour *= new Vector3(.7f, .75f, .35f); }
                if (grey) { at.Colour = new Vector3(.42f); at.Metal = 0; at.Roughness = .7f; }
            }
            else if (floor < 1e5f)
            {
                p = o + d * floor;
                at = new Sample { Colour = new Vector3(.32f, .31f, .29f), Normal = Vector3.UnitY, Roughness = 1, Shade = 1 };
                flat = Vector3.UnitY;
                float fade = MathF.Min(1, floor * floor / 1e8f);
                if (fade >= 1) return Sky(d);
            }
            else return Sky(d);
            var start = p + flat * 1e-3f;
            if (s.Leaves) start += (Vector3.Dot(flat, Sun) < 0 ? -2e-3f : 0) * flat;
            var sun = Vector3.Normalize(Sun + new Vector3(Hash(seed) - .5f, Hash(seed + 7) - .5f, Hash(seed + 13) - .5f) * .03f);
            float lit = Vector3.Dot(at.Normal, sun);
            var colour = Vector3.Zero;
            if (lit > 0 && !s.Tree.Cast(start, sun, 1e6f, out _, s.Solid, true))
            {
                var half = Vector3.Normalize(sun - d);
                float nh = MathF.Max(0, Vector3.Dot(at.Normal, half)), a = at.Roughness * at.Roughness; a = MathF.Max(a, .02f);
                float q = nh * nh * (a * a - 1) + 1, nv = MathF.Max(.05f, -Vector3.Dot(at.Normal, d));
                float gloss = a * a / (MathF.PI * q * q) / (4 * MathF.Max(.05f, nv * .5f + lit * .5f));
                var f0 = Vector3.Lerp(new Vector3(.04f), at.Colour, at.Metal);
                colour += (at.Colour * (1 - at.Metal) / MathF.PI + f0 * MathF.Min(gloss, 8)) * lit * new Vector3(4.1f, 3.8f, 3.3f);
            }
            const int rays = 3;
            var sky = Vector3.Zero;
            for (int i = 0; i < rays; i++)
            {
                var w = Dome(at.Normal, Hash(seed + 101 * (uint)i + 3), Hash(seed + 211 * (uint)i + 5));
                if (Vector3.Dot(w, flat) <= 0) continue;
                if (s.Tree.Cast(start, w, 1e6f, out _, s.Solid, true)) { sky += new Vector3(.08f, .075f, .07f); continue; }
                sky += w.Y > 0 ? Sky(w) : new Vector3(.17f, .165f, .155f);
            }
            colour += at.Colour * (1 - .5f * at.Metal) * sky / rays * at.Shade;
            return colour;
        }

        internal static void Save(string file, int w, int h, byte[] rgb)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            Sources.Run("ffmpeg", $"-v error -y -f rawvideo -pix_fmt rgb24 -s {w}x{h} -i - -frames:v 1 \"{file}\"", rgb);
        }

        // One picture from equal cells, left to right and down.
        internal static byte[] Sheet(System.Collections.Generic.IReadOnlyList<byte[]> cells, int columns, int w, int h, out int width, out int height)
        {
            int rows = (cells.Count + columns - 1) / columns;
            width = columns * w; height = rows * h;
            var all = new byte[width * height * 3];
            for (int c = 0; c < cells.Count; c++)
                for (int y = 0; y < h; y++)
                    Buffer.BlockCopy(cells[c], y * w * 3, all, ((c / columns * h + y) * width + c % columns * w) * 3, w * 3);
            return all;
        }
    }
}
