using System;
using System.Collections.Generic;
using System.Numerics;

namespace Labyrinth.Materials
{
    // One tile in physical units. Light is linear, normals are unit length with
    // +Y towards the top of the picture, roughness is perceptual (alpha = r * r).
    internal sealed class Surface
    {
        public readonly int Size;
        public readonly Vector3[] Colour, Normal;
        public readonly float[] Height, Rough, Open;

        public Surface(int size)
        {
            Size = size;
            int n = size * size;
            Colour = new Vector3[n]; Normal = new Vector3[n];
            Height = new float[n]; Rough = new float[n]; Open = new float[n];
        }

        internal static float Linear(float v) => v <= .04045f ? v / 12.92f : MathF.Pow((v + .055f) / 1.055f, 2.4f);
        internal static float Encoded(float v) =>
            v <= .0031308f ? 12.92f * MathF.Max(0, v) : 1.055f * MathF.Pow(MathF.Min(1, v), 1 / 2.4f) - .055f;

        static readonly float[] Ramp = MakeRamp();
        static float[] MakeRamp()
        {
            var ramp = new float[256];
            for (int i = 0; i < 256; i++) ramp[i] = Linear(i / 255f);
            return ramp;
        }

        static float Light(Vector3 c) => .2126f * c.X + .7152f * c.Y + .0722f * c.Z;

        public static Surface From(Source source, Dictionary<string, byte[]> maps, int size)
        {
            var result = new Surface(size);
            int wide = size * 2;
            byte[] colour = maps["colour"], normal = maps["normal"], rough = maps["rough"];
            maps.TryGetValue("ao", out var ao);
            maps.TryGetValue("height", out var height);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int to = y * size + x;
                    var c = Vector3.Zero; var n = Vector3.Zero;
                    float alpha2 = 0, open = 0, high = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int at = 3 * ((2 * y + (k >> 1)) * wide + 2 * x + (k & 1));
                        c += new Vector3(Ramp[colour[at]], Ramp[colour[at + 1]], Ramp[colour[at + 2]]);
                        var bump = new Vector3((normal[at] / 127.5f - 1) * source.Relief, (normal[at + 1] / 127.5f - 1) * source.Relief,
                                               MathF.Max(.05f, normal[at + 2] / 127.5f - 1));
                        n += Vector3.Normalize(bump);
                        float r = rough[at] / 255f;
                        alpha2 += r * r * r * r;
                        open += ao != null ? ao[at] / 255f : 1;
                        high += height != null ? height[at] / 255f : .5f;
                    }
                    result.Colour[to] = c / 4;
                    result.Settle(to, n / 4, alpha2 / 4);
                    result.Open[to] = open / 4;
                    result.Height[to] = high / 4;
                }
            result.Grade(source);
            return result;
        }

        // Unit normal for shading. What averaging lost goes into roughness.
        // Kappa of a von Mises-Fisher lobe, as in Neubelt and Pettineo,
        // "Crafting a Next-Gen Material Pipeline for The Order: 1886" (2013).
        void Settle(int to, Vector3 mean, float alpha2)
        {
            float length = MathF.Min(1, mean.Length());
            Normal[to] = mean / MathF.Max(1e-4f, length);
            float spread = length > .9999f ? 0 : (1 - length * length) / (length * (3 - length * length));
            Rough[to] = MathF.Pow(MathF.Min(1, alpha2 + spread), .25f);
        }

        // Match light, saturation and contrast between photographs, and take
        // out broad stains that would show the repeat from a distance.
        void Grade(Source source)
        {
            int n = Colour.Length;
            var light = new float[n];
            for (int i = 0; i < n; i++) light[i] = Light(Colour[i]);
            var broad = Blur(light, Size, Size / 9);
            float mean = 0, low = float.MaxValue, high = float.MinValue;
            foreach (float v in light) mean += v / n;
            for (int i = 0; i < n; i++)
            {
                float was = MathF.Max(1e-4f, light[i]);
                float even = was * MathF.Pow(mean / MathF.Max(1e-4f, broad[i]), source.Flatten);
                even = mean * MathF.Pow(even / mean, source.Contrast);
                var c = Colour[i] * (even / was);
                Colour[i] = Vector3.Max(Vector3.Zero, new Vector3(even) + (c - new Vector3(even)) * source.Saturation) *
                            new Vector3(source.Tint[0], source.Tint[1], source.Tint[2]);
            }
            float now = 0;
            foreach (var c in Colour) now += Light(c) / n;
            float gain = source.Mean > 0 ? source.Mean / now : 1;
            for (int i = 0; i < n; i++)
            {
                // Roll highlights off below white instead of clipping them.
                var c = Colour[i] * gain;
                float peak = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
                if (peak > .8f) c *= (.8f + .2f * (1 - MathF.Exp(-(peak - .8f) / .2f))) / peak;
                Colour[i] = c;
            }
            // Height uses the whole byte. The broad slope has no use in a blend.
            var hill = Blur(Height, Size, Size / 5);
            for (int i = 0; i < n; i++) Height[i] -= .6f * hill[i];
            var sorted = (float[])Height.Clone();
            Array.Sort(sorted);
            low = sorted[n / 500]; high = sorted[n - 1 - n / 500];
            float scale = high - low > 1e-4f ? 1 / (high - low) : 0;
            for (int i = 0; i < n; i++) Height[i] = scale == 0 ? .5f : Math.Clamp((Height[i] - low) * scale, 0, 1);
        }

        // Three wrapped box passes, close to a Gaussian.
        internal static float[] Blur(float[] values, int size, int radius)
        {
            var from = (float[])values.Clone();
            var to = new float[from.Length];
            float share = 1f / (2 * radius + 1);
            for (int pass = 0; pass < 6; pass++)
            {
                int along = pass % 2 == 0 ? 1 : size, across = pass % 2 == 0 ? size : 1;
                for (int line = 0; line < size; line++)
                {
                    int start = line * across;
                    double sum = 0;
                    for (int k = -radius; k <= radius; k++) sum += from[start + (k & (size - 1)) * along];
                    for (int i = 0; i < size; i++)
                    {
                        to[start + i * along] = (float)sum * share;
                        sum += from[start + ((i + radius + 1) & (size - 1)) * along] - from[start + ((i - radius) & (size - 1)) * along];
                    }
                }
                (from, to) = (to, from);
            }
            return from;
        }

        // The next coarser level, always from the finest one's means.
        public Surface[] Levels()
        {
            var levels = new List<Surface> { this };
            int n = Colour.Length;
            var normal = (Vector3[])Normal.Clone();
            var alpha2 = new float[n];
            for (int i = 0; i < n; i++) alpha2[i] = Rough[i] * Rough[i] * Rough[i] * Rough[i];
            for (var last = this; last.Size > 1;)
            {
                int size = last.Size / 2;
                var next = new Surface(size);
                var means = new Vector3[size * size];
                var alphas = new float[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int to = y * size + x;
                        for (int k = 0; k < 4; k++)
                        {
                            int at = (2 * y + (k >> 1)) * last.Size + 2 * x + (k & 1);
                            next.Colour[to] += last.Colour[at] / 4;
                            next.Height[to] += last.Height[at] / 4;
                            next.Open[to] += last.Open[at] / 4;
                            means[to] += normal[at] / 4;
                            alphas[to] += alpha2[at] / 4;
                        }
                        next.Settle(to, means[to], alphas[to]);
                    }
                normal = means; alpha2 = alphas;
                levels.Add(next);
                last = next;
            }
            return levels.ToArray();
        }

        // The levels of a cutout page, which keeps its coverage in Height and
        // the light let through in Rough. Bare paper has no colour of its own,
        // so leaves weigh by what they cover and spread under their edges, and
        // every level hides as much of the background as the finest does.
        public Surface[] Cutouts()
        {
            var levels = new List<Surface>();
            var first = new Surface(Size);
            for (int i = 0; i < Colour.Length; i++)
            {
                float w = Height[i];
                first.Colour[i] = Colour[i] * w; first.Normal[i] = Normal[i] * w; first.Rough[i] = Rough[i] * w;
                first.Open[i] = Open[i] * w; first.Height[i] = w;
            }
            levels.Add(first);
            for (var last = first; last.Size > 1; last = levels[^1])
            {
                var next = new Surface(last.Size / 2);
                for (int i = 0; i < last.Colour.Length; i++)
                {
                    int to = i / last.Size / 2 * next.Size + i % last.Size / 2;
                    next.Colour[to] += last.Colour[i] / 4; next.Normal[to] += last.Normal[i] / 4; next.Rough[to] += last.Rough[i] / 4;
                    next.Open[to] += last.Open[i] / 4; next.Height[to] += last.Height[i] / 4;
                }
                levels.Add(next);
            }
            for (int k = levels.Count - 1; k >= 0; k--)
            {
                var level = levels[k];
                var under = k + 1 < levels.Count ? levels[k + 1] : null;
                for (int i = 0; i < level.Colour.Length; i++)
                {
                    float w = level.Height[i], own = under == null ? 1 : MathF.Min(1, w * 6), share = own / MathF.Max(1e-6f, w);
                    var c = level.Colour[i] * share; var n = level.Normal[i] * share;
                    float light = level.Rough[i] * share, sky = level.Open[i] * share;
                    if (own < 1)
                        for (int j = 0; j < 4; j++)
                        {
                            // The four nearest texels of the level above.
                            int x = i % level.Size, y = i / level.Size, m = under.Size - 1;
                            int px = Math.Clamp((x >> 1) + ((j & 1) == 0 ? 0 : (x & 1) * 2 - 1), 0, m);
                            int py = Math.Clamp((y >> 1) + (j < 2 ? 0 : (y & 1) * 2 - 1), 0, m), from = py * under.Size + px;
                            float part = (1 - own) * ((j & 1) == 0 ? .75f : .25f) * (j < 2 ? .75f : .25f);
                            c += under.Colour[from] * part; n += under.Normal[from] * part;
                            light += under.Rough[from] * part; sky += under.Open[from] * part;
                        }
                    level.Colour[i] = c; level.Normal[i] = Vector3.Normalize(n + new Vector3(0, 0, 1e-4f));
                    level.Rough[i] = light; level.Open[i] = sky;
                }
            }
            float wanted = first.Hidden(1);
            for (int k = 1; k < levels.Count; k++)
            {
                float low = 1, high = 12;
                for (int step = 0; step < 14; step++)
                {
                    float middle = (low + high) / 2;
                    if (levels[k].Hidden(middle) < wanted) low = middle; else high = middle;
                }
                for (int i = 0; i < levels[k].Height.Length; i++) levels[k].Height[i] = MathF.Min(1, levels[k].Height[i] * high);
            }
            return levels.ToArray();
        }

        // Share of the page that passes the cut at one half.
        float Hidden(float gain)
        {
            int count = 0;
            foreach (float h in Height) if (h * gain >= .5f) count++;
            return count / (float)Height.Length;
        }

        static byte Byte(float v) => (byte)Math.Clamp((int)(v * 255 + .5f), 0, 255);

        // A: sRGB colour and height. B: normal XY, roughness, open sky.
        public (byte[] a, byte[] b) Bytes()
        {
            byte[] a = new byte[4 * Colour.Length], b = new byte[4 * Colour.Length];
            for (int i = 0; i < Colour.Length; i++)
            {
                a[4 * i] = Byte(Encoded(Colour[i].X)); a[4 * i + 1] = Byte(Encoded(Colour[i].Y));
                a[4 * i + 2] = Byte(Encoded(Colour[i].Z)); a[4 * i + 3] = Byte(Height[i]);
                b[4 * i] = Byte(Normal[i].X * .5f + .5f); b[4 * i + 1] = Byte(Normal[i].Y * .5f + .5f);
                b[4 * i + 2] = Byte(Rough[i]); b[4 * i + 3] = Byte(Open[i]);
            }
            return (a, b);
        }
    }
}
