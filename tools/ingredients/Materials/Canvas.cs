using System;
using System.Collections.Generic;
using System.Numerics;

namespace Labyrinth.Materials
{
    // How one piece is laid down. Lengths in canvas texels, angles in radians
    // from straight up, turning to the right.
    internal struct Lay
    {
        public Vector2 Root;
        public float Angle, Length;
        // Curvature over the whole length, in radians.
        public float Bend;
        // Share of the width that is seen when the piece turns away.
        public float Narrow;
        // How much of that width is gone at the tip.
        public float Taper;
        public bool Mirror;
        // Hold the piece by its middle instead of its stem.
        public bool Middle;
        public Vector3 Tint;
        public Vector2 Tilt;
        // Light let through, open sky above, and how much it shades the parts below.
        public float Through, Open, Shade;

        public Lay(Vector2 root, float angle, float length)
        {
            Root = root; Angle = angle; Length = length; Bend = Taper = 0; Narrow = 1; Mirror = Middle = false;
            Tint = Vector3.One; Tilt = Vector2.Zero; Through = 1; Open = 1; Shade = .35f;
        }
    }

    // Scanned pieces laid over each other from the back to the front, drawn at
    // twice the shipped size.
    internal sealed class Canvas
    {
        public readonly int Size;
        readonly bool wrap;
        readonly Vector3[] colour;
        readonly Vector2[] slope;
        readonly float[] alpha, through, open, height;
        // Pieces never leave the cell they belong to.
        int left, bottom, right, top;
        float layer;

        public Canvas(int size, bool wrap)
        {
            Size = size; this.wrap = wrap;
            int n = size * size;
            colour = new Vector3[n]; slope = new Vector2[n];
            alpha = new float[n]; through = new float[n]; open = new float[n]; height = new float[n];
            Cell(0, 0, size, size);
        }

        public void Cell(int x, int y, int wide, int high)
        {
            const int gutter = 6;
            left = x + (wrap ? 0 : gutter); bottom = y + (wrap ? 0 : gutter);
            right = x + wide - (wrap ? 0 : gutter); top = y + high - (wrap ? 0 : gutter);
            layer = 0;
        }

        // Box filtered copies of a piece, light and slope weighted by coverage.
        sealed class Mips
        {
            public readonly List<(int wide, int high, Vector4[] light, Vector2[] slope)> Levels =
                new List<(int, int, Vector4[], Vector2[])>();
            public Mips(Sprite piece)
            {
                var light = new Vector4[piece.Alpha.Length]; var slope = new Vector2[piece.Alpha.Length];
                for (int i = 0; i < light.Length; i++)
                {
                    light[i] = new Vector4(piece.Colour[i] * piece.Alpha[i], piece.Alpha[i]);
                    slope[i] = piece.Slope[i] * piece.Alpha[i];
                }
                Levels.Add((piece.Wide, piece.High, light, slope));
                while (Math.Max(Levels[^1].wide, Levels[^1].high) > 2 && Levels.Count < 9)
                {
                    var (wide, high, from, bumps) = Levels[^1];
                    int w = (wide + 1) / 2, h = (high + 1) / 2;
                    var to = new Vector4[w * h]; var bump = new Vector2[w * h];
                    for (int y = 0; y < high; y++)
                        for (int x = 0; x < wide; x++)
                        {
                            to[y / 2 * w + x / 2] += from[y * wide + x] / 4;
                            bump[y / 2 * w + x / 2] += bumps[y * wide + x] / 4;
                        }
                    Levels.Add((w, h, to, bump));
                }
            }

            public Vector4 At(float x, float y, int level, out Vector2 bump)
            {
                var (wide, high, light, bumps) = Levels[Math.Min(level, Levels.Count - 1)];
                float s = 1f / (1 << Math.Min(level, Levels.Count - 1));
                x = (x + .5f) * s - .5f; y = (y + .5f) * s - .5f;
                int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
                float u = x - x0, v = y - y0;
                var sum = Vector4.Zero; bump = Vector2.Zero;
                for (int k = 0; k < 4; k++)
                {
                    int px = x0 + (k & 1), py = y0 + (k >> 1);
                    if (px < 0 || py < 0 || px >= wide || py >= high) continue;
                    float w = ((k & 1) != 0 ? u : 1 - u) * (k > 1 ? v : 1 - v);
                    sum += light[py * wide + px] * w; bump += bumps[py * wide + px] * w;
                }
                return sum;
            }
        }

        static readonly Dictionary<Sprite, Mips> Known = new Dictionary<Sprite, Mips>();
        static Mips Of(Sprite piece)
        {
            lock (Known)
            {
                if (!Known.TryGetValue(piece, out var mips)) Known[piece] = mips = new Mips(piece);
                return mips;
            }
        }

        public void Put(Sprite piece, Lay lay)
        {
            layer += 1;
            float scale = piece.Length / lay.Length;
            if (lay.Shade > 0) Sweep(piece, lay, scale, true);
            Sweep(piece, lay, scale, false);
        }

        void Sweep(Sprite piece, Lay lay, float scale, bool shade)
        {
            var mips = Of(piece);
            int level = 0;
            while (2 << level <= scale * 1.2f) level++;
            // The shadow is the same outline, blurred and pushed down a little.
            float blur = shade ? MathF.Max(3, lay.Length * .06f) : 0;
            if (shade) while (1 << level < blur * scale) level++;
            var along = new Vector2(MathF.Sin(lay.Angle), MathF.Cos(lay.Angle));
            var across = new Vector2(along.Y, -along.X);
            var sheetAcross = new Vector2(piece.Along.Y, -piece.Along.X);
            float wide = Math.Max(piece.Wide, piece.High) / scale, reach = MathF.Max(lay.Length, wide) * 1.15f + 2 * blur;
            var root = lay.Root - (shade ? new Vector2(0, blur * .8f) : Vector2.Zero);
            int x0 = (int)(root.X - reach), x1 = (int)(root.X + reach) + 1, y0 = (int)(root.Y - reach), y1 = (int)(root.Y + reach) + 1;
            if (!wrap) { x0 = Math.Max(left, x0); x1 = Math.Min(right - 1, x1); y0 = Math.Max(bottom, y0); y1 = Math.Min(top - 1, y1); }
            float curve = lay.Bend / lay.Length;
            // Turn a slope on the sheet into one on the canvas.
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x, y) - root;
                    float t = Vector2.Dot(p, along), s = Vector2.Dot(p, across), turn = 0;
                    if (MathF.Abs(curve) > 1e-6f)
                    {
                        // The middle line is an arc round a point beside the root.
                        float radius = 1 / curve, a = radius - s, side = MathF.Sign(radius);
                        turn = MathF.Atan2(t * side, a * side);
                        s = radius - side * MathF.Sqrt(a * a + t * t);
                        t = turn * radius;
                    }
                    s /= lay.Narrow * (1 - lay.Taper * Math.Clamp(t / lay.Length, 0, 1));
                    var from = (lay.Middle ? piece.Middle : piece.Root) + piece.Along * (t * scale) + sheetAcross * (s * scale * (lay.Mirror ? -1 : 1));
                    var texel = mips.At(from.X, from.Y, level, out var bump);
                    if (texel.W < .004f) continue;
                    int at = wrap ? (y & (Size - 1)) * Size + (x & (Size - 1)) : y * Size + x;
                    float cover = MathF.Min(1, texel.W);
                    if (shade) { open[at] *= 1 - lay.Shade * cover; continue; }
                    // Harden the edge that the reduction made soft.
                    cover = Math.Clamp((cover - .5f) * 1.6f + .5f, 0, 1);
                    if (cover <= 0) continue;
                    var c = new Vector3(texel.X, texel.Y, texel.Z) / texel.W * lay.Tint;
                    bump /= texel.W;
                    float ds = Vector2.Dot(bump, sheetAcross) * (lay.Mirror ? -1 : 1), dt = Vector2.Dot(bump, piece.Along);
                    float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
                    var forward = along * cos + across * sin; var beside = across * cos - along * sin;
                    var n = beside * ds + forward * dt + lay.Tilt;
                    Lay(at, cover, c, n, lay.Through * (1 - .55f * alpha[at]), lay.Open);
                }
        }

        void Lay(int at, float cover, Vector3 c, Vector2 n, float light, float sky)
        {
            float under = alpha[at] * (1 - cover), sum = cover + under;
            float w = cover / sum;
            colour[at] = Vector3.Lerp(colour[at], c, w);
            slope[at] = Vector2.Lerp(slope[at], n, w);
            through[at] += (light - through[at]) * w;
            open[at] += (sky - open[at]) * w;
            height[at] += (layer - height[at]) * w;
            alpha[at] = sum;
        }

        // A round twig through the points, thinning from the first to the last.
        public void Limb(Vector2[] points, float from, float to, Vector3 bark, float sky, Random draw)
        {
            layer += .5f;
            for (int k = 0; k + 1 < points.Length; k++)
            {
                Vector2 a = points[k], b = points[k + 1], d = b - a;
                float length = MathF.Max(1e-3f, d.Length()), r0 = from + (to - from) * k / (points.Length - 1),
                      r1 = from + (to - from) * (k + 1) / (points.Length - 1), reach = MathF.Max(r0, r1) + 2;
                var side = new Vector2(d.Y, -d.X) / length;
                float shade = .8f + .4f * (float)draw.NextDouble();
                int x0 = (int)(MathF.Min(a.X, b.X) - reach), x1 = (int)(MathF.Max(a.X, b.X) + reach) + 1;
                int y0 = (int)(MathF.Min(a.Y, b.Y) - reach), y1 = (int)(MathF.Max(a.Y, b.Y) + reach) + 1;
                if (!wrap) { x0 = Math.Max(left, x0); x1 = Math.Min(right - 1, x1); y0 = Math.Max(bottom, y0); y1 = Math.Min(top - 1, y1); }
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x, y) - a;
                        float t = Math.Clamp(Vector2.Dot(p, d) / (length * length), 0, 1), r = r0 + (r1 - r0) * t;
                        var off = p - d * t;
                        float far = off.Length(), cover = Math.Clamp(r - far + .5f, 0, 1);
                        if (cover <= 0) continue;
                        float across = Math.Clamp(Vector2.Dot(off, side) / MathF.Max(.5f, r), -.9f, .9f);
                        int at = wrap ? (y & (Size - 1)) * Size + (x & (Size - 1)) : y * Size + x;
                        float light = (.75f + .5f * MathF.Abs(MathF.Sin(x * 12.9898f + y * 78.233f + k) * 43758.5453f % 1)) * shade;
                        Lay(at, cover, bark * light, side * across / MathF.Sqrt(1 - across * across), 0, sky);
                    }
            }
        }

        public void Ball(Vector2 at, float radius, Vector3 colour, float sky)
        {
            layer += .5f;
            for (int y = (int)(at.Y - radius - 1); y <= at.Y + radius + 1; y++)
                for (int x = (int)(at.X - radius - 1); x <= at.X + radius + 1; x++)
                {
                    if (x < left || x >= right || y < bottom || y >= top) continue;
                    var p = (new Vector2(x, y) - at) / radius;
                    float cover = Math.Clamp((1 - p.Length()) * radius + .5f, 0, 1);
                    if (cover > 0) Lay(y * Size + x, cover, colour, p / MathF.Sqrt(MathF.Max(.1f, 1 - p.LengthSquared())), .1f, sky);
                }
        }

        // Darken towards the ground a cell stands on.
        public void Fade(float ground, float reach, float least)
        {
            for (int y = bottom; y < top; y++)
                for (int x = left; x < right; x++)
                {
                    float t = Math.Clamp((y - ground) / reach, 0, 1);
                    open[y * Size + x] *= least + (1 - least) * t;
                }
        }

        // Down to the shipped size. For cutouts the height slot holds the
        // coverage and Rough holds the light let through.
        public Surface Resolve(bool cutout, float rough)
        {
            int size = Size / 2;
            var result = new Surface(size);
            float highest = 1e-3f;
            foreach (float h in height) highest = MathF.Max(highest, h);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cover = 0, light = 0, sky = 0, high = 0;
                    var c = Vector3.Zero; var n = Vector2.Zero;
                    for (int k = 0; k < 4; k++)
                    {
                        int from = (2 * y + (k >> 1)) * Size + 2 * x + (k & 1);
                        float w = alpha[from];
                        cover += w; c += colour[from] * w; n += slope[from] * w;
                        light += through[from] * w; sky += open[from] * w; high += height[from] * w;
                    }
                    int to = y * size + x;
                    if (cover > 1e-4f) { c /= cover; n /= cover; light /= cover; sky /= cover; high /= cover; }
                    result.Colour[to] = c;
                    result.Normal[to] = Vector3.Normalize(new Vector3(n.X, n.Y, 1));
                    result.Open[to] = sky;
                    result.Height[to] = cutout ? cover / 4 : high / highest;
                    result.Rough[to] = cutout ? light : rough;
                }
            return result;
        }
    }
}
