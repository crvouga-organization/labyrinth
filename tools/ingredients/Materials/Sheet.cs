using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Materials
{
    // A page for people. Every material on a ball 1.2 m across and on the
    // ground around it at its real size, dry and wet, under one sun, then the
    // leaf pages against the sky. It reads the coded files, so it shows what
    // ships.
    internal sealed class Sheet
    {
        const int Wide = 480, High = 360;
        static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-.62f, .62f, -.48f)),
            SunLight = new Vector3(3.1f, 2.85f, 2.45f), SkyLight = new Vector3(.5f, .62f, .8f);

        readonly List<byte[]> colour = new List<byte[]>(), relief = new List<byte[]>();
        readonly float metres;
        static readonly float[] Ramp = Enumerable.Range(0, 256).Select(i => Surface.Linear(i / 255f)).ToArray();

        Sheet(string file)
        {
            var (size, _, a, b) = Coded.Load(file);
            metres = size;
            foreach (var (stream, levels) in new[] { (a, colour), (b, relief) })
            {
                var reader = new SurfaceStream(stream, 0);
                foreach (bool ready in reader.Decode())
                    if (ready) levels.Insert(0, reader.Texels.AsSpan(0, 4 << 2 * (10 - reader.Level)).ToArray());
            }
        }

        // Trilinear, wrapped. Colour comes back linear.
        Vector4 Read(List<byte[]> levels, Vector2 uv, float level, bool light)
        {
            level = Math.Clamp(level, 0, levels.Count - 1);
            int low = (int)level;
            var near = Bilinear(levels, uv, low, light);
            return low + 1 == levels.Count ? near : Vector4.Lerp(near, Bilinear(levels, uv, low + 1, light), level - low);
        }

        static Vector4 Bilinear(List<byte[]> levels, Vector2 uv, int level, bool light)
        {
            int size = 1024 >> level, m = size - 1;
            float x = uv.X * size - .5f, y = uv.Y * size - .5f;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            var sum = Vector4.Zero;
            for (int k = 0; k < 4; k++)
            {
                int at = 4 * ((y0 + (k >> 1) & m) * size + (x0 + (k & 1) & m));
                float w = ((k & 1) != 0 ? x - x0 : 1 - x + x0) * (k > 1 ? y - y0 : 1 - y + y0);
                var t = levels[level];
                sum += w * (light ? new Vector4(Ramp[t[at]], Ramp[t[at + 1]], Ramp[t[at + 2]], t[at + 3] / 255f)
                                  : new Vector4(t[at], t[at + 1], t[at + 2], t[at + 3]) / 255f);
            }
            return sum;
        }

        Vector3 Shade(Vector2 at, float level, Vector3 n, Vector3 u, Vector3 v, Vector3 eye, float open, float shadow, bool wet)
        {
            var a = Read(colour, at / metres, level, true);
            var b = Read(relief, at / metres, level, false);
            var albedo = new Vector3(a.X, a.Y, a.Z);
            float sx = b.X * 2 - 1, sy = b.Y * 2 - 1, rough = b.Z;
            if (wet) { albedo *= new Vector3(.45f) + .25f * albedo; rough = MathF.Min(rough, .28f + .25f * rough); sx *= .7f; sy *= .7f; }
            var normal = Vector3.Normalize(u * sx + v * sy + n * MathF.Sqrt(MathF.Max(.02f, 1 - sx * sx - sy * sy)));
            var half = Vector3.Normalize(Sun + eye);
            float nl = Math.Clamp(Vector3.Dot(normal, Sun), 0, 1), nv = Math.Clamp(Vector3.Dot(normal, eye), .05f, 1), nh = Math.Clamp(Vector3.Dot(normal, half), 0, 1);
            float alpha = MathF.Max(rough * rough, .02f), q = nh * nh * (alpha * alpha - 1) + 1, k = (rough + 1) * (rough + 1) / 8;
            float shine = alpha * alpha / (MathF.PI * q * q) / ((nl * (1 - k) + k) * (nv * (1 - k) + k) * 4) * (.04f + .96f * MathF.Pow(1 - Vector3.Dot(half, eye), 5));
            float up = Vector3.Reflect(-eye, normal).Y;
            float mirror = (.04f + .6f * (1 - rough) * MathF.Pow(1 - nv, 5)) * Math.Clamp(up + .2f, 0, 1) * b.W * (1 - .6f * rough);
            return albedo * (SunLight * (nl * shadow / MathF.PI) + SkyLight * ((.5f + .5f * normal.Y) * b.W * open)) +
                   SunLight * (nl * shine * shadow) + SkyLight * (mirror * open * 1.6f);
        }

        byte[] Ball(bool wet)
        {
            var picture = new byte[4 * Wide * High];
            var from = new Vector3(0, 1.25f, -2.5f); var to = Vector3.Normalize(new Vector3(0, .42f, 0) - from);
            var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, to)); var top = Vector3.Cross(to, right);
            const float radius = .6f, field = .42f;
            var middle = new Vector3(0, radius, 0);
            for (int y = 0; y < High; y++)
                for (int x = 0; x < Wide; x++)
                {
                    var sum = Vector3.Zero;
                    for (int s = 0; s < 4; s++)
                    {
                        float px = (x + .25f + .5f * (s & 1) - Wide / 2f) / (High / 2f) * field, py = (y + .25f + .5f * (s >> 1) - High / 2f) / (High / 2f) * field;
                        var ray = Vector3.Normalize(to + right * px + top * py);
                        float bq = Vector3.Dot(from - middle, ray), c = (from - middle).LengthSquared() - radius * radius, root = bq * bq - c;
                        Vector3 light;
                        if (root > 0)
                        {
                            float far = -bq - MathF.Sqrt(root);
                            var hit = from + ray * far; var n = (hit - middle) / radius;
                            float turn = MathF.Atan2(n.X, -n.Z), rise = MathF.Asin(Math.Clamp(n.Y, -1, 1));
                            var u = Vector3.Normalize(new Vector3(-n.Z, 0, n.X)); var v = Vector3.Cross(n, u);
                            if (v.Y < 0) v = -v;
                            float texel = far * field / High / MathF.Max(.2f, Vector3.Dot(n, -ray)) * 1024 / metres;
                            light = Shade(new Vector2(turn * MathF.Max(.35f, MathF.Cos(rise)), rise) * radius, MathF.Log2(MathF.Max(1, texel)), n, u, v, -ray, .55f + .45f * MathF.Min(1, hit.Y / radius), 1, wet);
                        }
                        else if (ray.Y < -.02f)
                        {
                            float far = -from.Y / ray.Y;
                            var hit = from + ray * far;
                            // The ball shades the ground from the sun and from part of the sky.
                            var off = hit - middle; float along = -Vector3.Dot(off, Sun);
                            float miss = (off + Sun * along).Length(), shadow = along > 0 ? Math.Clamp((miss - radius) / .05f + .5f, 0, 1) : 1;
                            float open = 1 - .7f * MathF.Exp(-3.2f * new Vector2(hit.X, hit.Z).Length());
                            float texel = far * field / High / MathF.Sqrt(MathF.Max(.05f, -ray.Y)) * 1024 / metres;
                            light = Shade(new Vector2(hit.X, hit.Z), MathF.Log2(MathF.Max(1, texel)), Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, -ray, open, shadow, wet);
                            light = Vector3.Lerp(SkyLight, light, MathF.Exp(-.02f * far));
                        }
                        else light = SkyLight;
                        sum += light / 4;
                    }
                    Put(picture, y * Wide + x, sum);
                }
            return picture;
        }

        static void Put(byte[] picture, int at, Vector3 light)
        {
            for (int c = 0; c < 3; c++)
                picture[4 * at + c] = (byte)(255 * Surface.Encoded(1 - MathF.Exp(-1.15f * (c == 0 ? light.X : c == 1 ? light.Y : light.Z))) + .5f);
            picture[4 * at + 3] = 255;
        }

        // A leaf page as it stands, sun from the upper left and some through it.
        byte[] Leaves()
        {
            var picture = new byte[4 << 20];
            var sun = Vector3.Normalize(new Vector3(-.5f, .62f, .6f));
            for (int i = 0; i < 1 << 20; i++)
            {
                byte[] a = colour[0], b = relief[0];
                float x = b[4 * i] / 127.5f - 1, y = b[4 * i + 1] / 127.5f - 1, through = b[4 * i + 2] / 255f, open = b[4 * i + 3] / 255f;
                var n = new Vector3(x, y, MathF.Sqrt(MathF.Max(0, 1 - x * x - y * y)));
                var c = new Vector3(Ramp[a[4 * i]], Ramp[a[4 * i + 1]], Ramp[a[4 * i + 2]]);
                var lit = c * (SunLight * (MathF.Max(0, Vector3.Dot(n, sun)) * (.35f + .65f * open)) + SkyLight * (open * (.7f + .4f * y)) +
                               new Vector3(.8f, 1, .3f) * (through * .7f * (.4f + .6f * open)));
                var sky = Vector3.Lerp(new Vector3(.55f, .6f, .6f), new Vector3(.3f, .43f, .6f), i / 1048576f) * .8f;
                Put(picture, i, Vector3.Lerp(sky, lit, Math.Clamp((a[4 * i + 3] / 255f - .5f) * 3 + .5f, 0, 1)));
            }
            return picture;
        }

        internal static object Draw(string materials, string foliage, string output, ParallelOptions hands)
        {
            Directory.CreateDirectory(output);
            Parallel.For(0, Surfaces.Count + Contracts.Leaves.Pages.Length, hands, i =>
            {
                if (i >= Surfaces.Count)
                {
                    string page = Contracts.Leaves.Pages[i - Surfaces.Count];
                    Preview.Png(Path.Combine(output, "leaf-" + page + ".png"), new Sheet(Path.Combine(foliage, page + ".surface")).Leaves(), 1024);
                    return;
                }
                string name = Surfaces.Name((Ground)i);
                var sheet = new Sheet(Path.Combine(materials, name + ".surface"));
                foreach (bool wet in new[] { false, true })
                    Preview.Png(Path.Combine(output, name + (wet ? "-wet.png" : "-dry.png")), sheet.Ball(wet), Wide, High);
            });
            var page = new StringBuilder("<!doctype html><html lang=en><meta charset=utf-8><title>Labyrinth materials</title><style>" +
                "body{margin:16px;background:#14181a;color:#dde;font:14px system-ui}main{display:grid;gap:12px;grid-template-columns:repeat(auto-fill,minmax(460px,1fr))}" +
                "figure{margin:0}img{width:50%;display:inline-block}.leaf img{width:100%}</style><h1>Materials, dry and wet</h1><main>");
            for (int i = 0; i < Surfaces.Count; i++)
            {
                string name = Surfaces.Name((Ground)i);
                page.Append($"<figure><img src={name}-dry.png alt=\"{name}, dry\"><img src={name}-wet.png alt=\"{name}, wet\"><figcaption>{i} {name}, {Surfaces.Metres((Ground)i):0.##} m a repeat</figcaption></figure>\n");
            }
            page.Append("</main><h1>Leaf pages</h1><main>");
            for (int i = 0; i < Contracts.Leaves.Pages.Length; i++)
            {
                string name = Contracts.Leaves.Pages[i];
                string cells = string.Join(", ", Contracts.Leaves.All.Where(c => c.Slice == i).Select(c => $"{c.Name} {c.Width:0.00} × {c.Height:0.00} m"));
                page.Append($"<figure class=leaf><img src=leaf-{name}.png alt=\"{name}\"><figcaption>{i} {name}: {cells}</figcaption></figure>\n");
            }
            File.WriteAllText(Path.Combine(output, "index.html"), page.Append("</main></html>\n").ToString());
            return new { output, materials = Surfaces.Count, pages = Contracts.Leaves.Pages.Length };
        }
    }
}
