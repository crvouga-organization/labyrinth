using System;
using Labyrinth.Contracts;
using V2 = System.Numerics.Vector2;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Square slices of leaves. Light side: colour and cover. Lie side: tilt of
    // the leaf along u and v, how much light it lets through, open sky.
    internal sealed class LeafSheet
    {
        public const int Size = 512, Levels = 8;
        public readonly byte[][] Light = new byte[TreeLeaf.Count][], Lie = new byte[TreeLeaf.Count][];

        // One slice while it is being painted.
        sealed class Canvas
        {
            public const int N = Size, Over = 2, M = N * Over;
            public readonly V[] Color = new V[M * M];
            public readonly float[] Cover = new float[M * M], Thin = new float[M * M], Sky = new float[M * M];
            public readonly V2[] Tilt = new V2[M * M];
            public Canvas() => Array.Fill(Sky, 1f);

            // Half widths of a blade by share of its length, looked up.
            Func<float, float> traced;
            readonly float[] width = new float[65];
            float widest;

            // A blade from a point along a way. Its half width is a share of its length.
            public void Leaf(V2 foot, V2 way, float length, Func<float, float> half, V color, V vein, float ribs, float curl, V2 lean, float thin, ref TreeDice dice)
            {
                if (traced != half)
                {
                    traced = half; widest = 0;
                    for (int k = 0; k <= 64; k++) widest = MathF.Max(widest, width[k] = half(MathF.Min(.9999f, k / 64f)));
                }
                V2 side = new V2(-way.Y, way.X), tip = foot + way * length;
                float bow = curl * dice.Even() * .35f, tone = .84f + .32f * dice.Next();
                float wide = length * (widest + MathF.Abs(bow) + (ribs > 0 ? .08f : .01f)), rows = way.Y * way.Y, across = way.X * way.X;
                float ex = wide * MathF.Sqrt(rows), ey = wide * MathF.Sqrt(across);
                int x0 = Math.Max(0, (int)((MathF.Min(foot.X, tip.X) - ex) * M)), x1 = Math.Min(M - 1, (int)((MathF.Max(foot.X, tip.X) + ex) * M) + 1);
                int y0 = Math.Max(0, (int)((MathF.Min(foot.Y, tip.Y) - ey) * M)), y1 = Math.Min(M - 1, (int)((MathF.Max(foot.Y, tip.Y) + ey) * M) + 1);
                float over = 1 / length, step = over / M;
                for (int y = y0; y <= y1; y++)
                {
                    V2 d = new V2((x0 + .5f) / M, (y + .5f) / M) - foot;
                    float t = V2.Dot(d, way) * over - way.X * step, q = V2.Dot(d, side) * over - side.X * step;
                    for (int x = x0; x <= x1; x++)
                    {
                        t += way.X * step; q += side.X * step;
                        if (t < 0 || t >= 1) continue;
                        float s = q - bow * t * t, a = MathF.Abs(s);
                        if (a > widest + .10f) continue;
                        float k = t * 64; int j = (int)k;
                        float w = width[j] + (width[j + 1] - width[j]) * (k - j);
                        int i = y * M + x;
                        if (a > w)
                        {
                            // What lies under a leaf sees less of the sky.
                            if (ribs > 0 && a < w + .10f && Cover[i] > 0) Sky[i] *= .80f + 2 * (a - w);
                            continue;
                        }
                        float rib = 0;
                        if (ribs > 0)
                        {
                            float r = (t - a * .75f) * ribs; r -= MathF.Floor(r);
                            rib = MathF.Max(0, 1 - 9 * MathF.Min(r, 1 - r)) * (1 - a / MathF.Max(.01f, w)) * .7f;
                        }
                        float mid = MathF.Max(0, 1 - a * a / .0004f) * (1 - .6f * t);
                        float edge = a / MathF.Max(1e-3f, w);
                        Color[i] = V.Lerp(color * (tone * (1.05f - .16f * edge)), vein, MathF.Min(1, mid * .55f + rib * .28f));
                        Cover[i] = 1;
                        Thin[i] = thin * (1 - .55f * mid);
                        Sky[i] = .80f + .20f * edge;
                        // Each half of the blade lies like a roof, bent along the rib.
                        Tilt[i] = lean + side * (MathF.Sign(s) * curl * (.35f + .5f * edge)) + way * (curl * (t - .45f) * 1.1f);
                    }
                }
            }

            public void Twig(V2 a, V2 b, float ra, float rb, V color)
            {
                V2 d = b - a;
                float run = MathF.Max(1e-6f, d.LengthSquared()), r = MathF.Max(ra, rb) + 1f / M;
                V2 side = V2.Normalize(new V2(-d.Y, d.X));
                int x0 = Math.Max(0, (int)((MathF.Min(a.X, b.X) - r) * M)), x1 = Math.Min(M - 1, (int)((MathF.Max(a.X, b.X) + r) * M) + 1);
                int y0 = Math.Max(0, (int)((MathF.Min(a.Y, b.Y) - r) * M)), y1 = Math.Min(M - 1, (int)((MathF.Max(a.Y, b.Y) + r) * M) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        V2 p = new V2((x + .5f) / M, (y + .5f) / M);
                        float t = Rules.Clamp(V2.Dot(p - a, d) / run, 0, 1), s = V2.Dot(p - a, side);
                        float w = ra + (rb - ra) * t;
                        if ((p - a - d * t).LengthSquared() > w * w) continue;
                        int i = y * M + x;
                        Color[i] = color * (.8f + .3f * (s / w));
                        Cover[i] = 1; Thin[i] = 0; Sky[i] = .9f; Tilt[i] = side * (s / w * .8f);
                    }
            }

            public (byte[], byte[]) Done()
            {
                var light = new byte[N * N * 4]; var lie = new byte[N * N * 4];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        V c = default; V2 t = default; float a = 0, thin = 0, sky = 0;
                        for (int k = 0; k < Over * Over; k++)
                        {
                            int i = (y * Over + k / Over) * M + x * Over + k % Over;
                            float w = Cover[i];
                            c += Color[i] * w; t += Tilt[i] * w; thin += Thin[i] * w; sky += Sky[i] * w; a += w;
                        }
                        Store(light, lie, y * N + x, a > 0 ? c / a : default, a / (Over * Over), a > 0 ? t / a : default, a > 0 ? thin / a : 0, a > 0 ? sky / a : 1);
                    }
                Bleed(light, lie, N);
                return (light, lie);
            }
        }

        static byte Byte(float v) => (byte)(Rules.Clamp(v, 0, 1) * 255 + .5f);
        internal static void Store(byte[] light, byte[] lie, int i, V color, float cover, V2 tilt, float thin, float sky)
        {
            light[4 * i] = Byte(color.X); light[4 * i + 1] = Byte(color.Y); light[4 * i + 2] = Byte(color.Z); light[4 * i + 3] = Byte(cover);
            lie[4 * i] = Byte(.5f + .5f * tilt.X); lie[4 * i + 1] = Byte(.5f + .5f * tilt.Y); lie[4 * i + 2] = Byte(thin); lie[4 * i + 3] = Byte(sky);
        }

        // Empty texels take the colour of the leaves near them, so that the
        // smaller copies never fade to black at the edges.
        internal static void Bleed(byte[] light, byte[] lie, int n)
        {
            var from = new int[n * n];
            var queue = new int[n * n];
            int tail = 0;
            Array.Fill(from, -1);
            for (int i = 0; i < n * n; i++) if (light[4 * i + 3] > 40) { from[i] = i; queue[tail++] = i; }
            if (tail == 0) return;
            for (int head = 0; head < tail; head++)
            {
                int i = queue[head], x = i % n, y = i / n;
                for (int k = 0; k < 4; k++)
                {
                    int u = x + (k == 0 ? 1 : k == 1 ? -1 : 0), v = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (u < 0 || v < 0 || u >= n || v >= n) continue;
                    int j = v * n + u;
                    if (from[j] >= 0) continue;
                    from[j] = from[i]; queue[tail++] = j;
                }
            }
            for (int i = 0; i < n * n; i++)
            {
                int j = from[i];
                if (j == i) continue;
                for (int c = 0; c < 3; c++) light[4 * i + c] = light[4 * j + c];
                for (int c = 0; c < 4; c++) lie[4 * i + c] = lie[4 * j + c];
            }
        }

        // Smaller copies that keep as much leaf as the first has.
        public static byte[] Shrink(byte[] from, int n, bool cover, float keep, int cell = 0)
        {
            int m = n / 2;
            var to = new byte[m * m * 4];
            for (int y = 0; y < m; y++)
                for (int x = 0; x < m; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int sum = 0, weight = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            int i = ((2 * y + k / 2) * n + 2 * x + k % 2) * 4, w = cover && c < 3 ? from[i + 3] + 1 : 1;
                            sum += from[i + c] * w; weight += w;
                        }
                        to[(y * m + x) * 4 + c] = (byte)((sum + weight / 2) / weight);
                    }
            if (!cover) return to;
            // Castano, "Computing Alpha Mipmaps", by cell for a sheet of many.
            if (cell == 0) cell = m;
            var most = new int[256];
            for (int cy = 0; cy < m; cy += cell)
                for (int cx = 0; cx < m; cx += cell)
                {
                    int want = 0;
                    for (int y = 0; y < 2 * cell; y++) for (int x = 0; x < 2 * cell; x++) if (from[((2 * cy + y) * n + 2 * cx + x) * 4 + 3] >= 128) want++;
                    want = (want + 2) / 4;
                    if (want == 0) continue;
                    Array.Clear(most, 0, 256);
                    for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++) most[to[((cy + y) * m + cx + x) * 4 + 3]]++;
                    // The cover that as many texels reach as did before.
                    int level = 255, have = 0;
                    for (; level > 43 && (have += most[level]) < want; level--) { }
                    float scale = 1 + (128f / level - 1) * keep;
                    for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++) { int i = ((cy + y) * m + cx + x) * 4 + 3; to[i] = (byte)MathF.Min(255, to[i] * scale); }
                }
            return to;
        }

        public void Paint(int slice)
        {
            var c = new Canvas();
            var dice = new TreeDice(Rules.Stream(0x4c454156, (ulong)slice));
            switch (slice)
            {
                case TreeLeaf.Oak: Broad(c, ref dice, new V(.270f, .355f, .135f), new V(.47f, .50f, .24f), .150f, OakLeaf, 5, .30f, 4, 9, false); break;
                case TreeLeaf.Beech: Broad(c, ref dice, new V(.260f, .365f, .140f), new V(.42f, .48f, .22f), .112f, Oval, 8, .20f, 5, 13, true); break;
                case TreeLeaf.Alder: Broad(c, ref dice, new V(.235f, .345f, .150f), new V(.40f, .47f, .24f), .125f, Round, 6, .26f, 4, 9, false); break;
                case TreeLeaf.Holm: Broad(c, ref dice, new V(.255f, .305f, .155f), new V(.36f, .39f, .23f), .092f, Lance, 0, .26f, 6, 12, false); break;
                case TreeLeaf.Pine: Needles(c, ref dice); break;
                case TreeLeaf.Fir: Comb(c, ref dice); break;
                case TreeLeaf.Palm: Frond(c, ref dice); break;
                default: Bare(c, ref dice); break;
            }
            (Light[slice], Lie[slice]) = c.Done();
        }

        static float OakLeaf(float t) => MathF.Sin(MathF.Pow(t, 1.35f) * 3.1416f) * (.27f + .062f * MathF.Cos(t * 27)) + (t < .12f ? .012f : 0);
        static float Oval(float t) => t < .06f ? .010f : .27f * MathF.Pow(MathF.Sin(MathF.Pow((t - .06f) / .94f, .92f) * 3.1416f), .85f);
        static float Round(float t) => t < .12f ? .012f : .40f * MathF.Pow(MathF.Sin(MathF.Pow((t - .12f) / .88f, 1.05f) * 3.1416f), .62f) * (1 + .03f * MathF.Cos(t * 60));
        static float Lance(float t) => t < .05f ? .010f : .20f * MathF.Pow(MathF.Sin((t - .05f) / .95f * 3.1416f), .8f);
        static float Scale(float t) => .075f * (1 - .5f * t);
        static float Straw(float t) => .030f * MathF.Pow(1 - t, .55f);
        static float Needle(float t) => .012f * (1 - .5f * t);
        static readonly V Wood = new V(.36f, .29f, .21f);

        static V2 Turned(V2 v, float a) => new V2(v.X * MathF.Cos(a) - v.Y * MathF.Sin(a), v.X * MathF.Sin(a) + v.Y * MathF.Cos(a));

        // A twig with side twigs, leaves left and right, a rosette at each tip.
        static void Broad(Canvas c, ref TreeDice dice, V color, V vein, float size, Func<float, float> half, float ribs, float curl, int sides, int leaves, bool flat)
        {
            for (int layer = 0; layer < 2; layer++)
            {
                // Leaves behind come first and lie in shade.
                float shade = layer == 0 ? .74f : 1;
                V2 at = new V2(.5f, 0), way = Turned(new V2(0, 1), .1f * dice.Even());
                for (int k = 0; k <= sides; k++)
                {
                    V2 next = at + way * (.62f / (sides + 1)) * dice.Span(.85f, 1.15f);
                    c.Twig(at, next, .0050f, .0038f, Wood * shade);
                    at = next;
                    way = Turned(way, .16f * dice.Even());
                    bool last = k == sides;
                    float hand = (k + layer) % 2 == 0 ? 1 : -1, open = last ? .1f * dice.Even() : hand * dice.Span(.72f, 1.05f);
                    float run = (last ? .27f : .40f - .035f * k) * dice.Span(.85f, 1.1f);
                    V2 a = at, w = Turned(way, open);
                    for (int j = 0; j < leaves; j++)
                    {
                        V2 b = a + w * (run / leaves);
                        w = Turned(w, .13f * dice.Even() - hand * .02f);
                        if (j < leaves - 1) c.Twig(a, b, .0030f, .0022f, Wood * shade * 1.05f);
                        a = b;
                        if (j == 0) continue;
                        float side = j % 2 == 0 ? 1 : -1, tip = j == leaves - 1 ? .15f : 1;
                        int extra = j == leaves - 1 && !flat ? 3 : 1;
                        for (int e = 0; e < extra; e++)
                        {
                            float turn = extra > 1 ? (e - 1) * .85f + .2f * dice.Even() : side * tip * (flat ? dice.Span(.7f, .95f) : dice.Span(.55f, 1.25f));
                            V tint = color * (shade * dice.Span(.82f, 1.18f)) + new V(.045f, .018f, -.010f) * dice.Even();
                            V2 lean = new V2(dice.Even(), dice.Even()) * (flat ? .22f : .42f);
                            c.Leaf(a, Turned(w, turn), size * dice.Span(.72f, 1.16f), half, tint, vein * shade, ribs, curl, lean, .72f, ref dice);
                        }
                    }
                }
            }
        }

        static void Needles(Canvas c, ref TreeDice dice)
        {
            V green = new V(.225f, .310f, .165f), bark = new V(.37f, .27f, .18f);
            for (int shoot = 0; shoot < 9; shoot++)
            {
                V2 a = new V2(.5f, .02f + .035f * shoot), w = Turned(new V2(0, 1), shoot == 8 ? 0 : ((shoot & 1) == 0 ? 1 : -1) * dice.Span(.35f, 1.15f));
                float run = dice.Span(.34f, .52f) * (shoot == 8 ? 1.15f : 1);
                float shade = .72f + .035f * shoot;
                for (int j = 0; j < 26; j++)
                {
                    V2 b = a + w * (run / 26);
                    w = Turned(w, .05f * dice.Even());
                    c.Twig(a, b, .0045f, .0040f, bark * shade);
                    a = b;
                    if (j < 7) continue;
                    for (int e = 0; e < 7; e++)
                    {
                        float turn = dice.Even() * 1.15f;
                        V2 lean = new V2(dice.Even(), dice.Even()) * .8f;
                        c.Leaf(a, Turned(w, turn), dice.Span(.11f, .165f), Needle, green * (shade * dice.Span(.7f, 1.3f)), green * 1.3f, 0, 0, lean, .30f, ref dice);
                    }
                }
            }
        }

        static void Comb(Canvas c, ref TreeDice dice)
        {
            V green = new V(.180f, .275f, .170f), young = new V(.29f, .38f, .19f), bark = new V(.35f, .27f, .19f);
            for (int layer = 0; layer < 2; layer++)
            {
                float shade = layer == 0 ? .66f : 1;
                V2 at = new V2(.5f, 0), way = new V2(0, 1);
                for (int k = 0; k < 13; k++)
                {
                    V2 next = at + way * .072f;
                    c.Twig(at, next, .0055f, .0050f, bark * shade);
                    way = Turned(way, .05f * dice.Even());
                    for (int hand = -1; hand <= 1; hand += 2)
                    {
                        float run = .46f * (1 - k / 13.5f) * MathF.Min(1, .45f + k * .22f) * dice.Span(.75f, 1.08f);
                        V2 a = at + way * (.03f * dice.Next()), w = Turned(way, hand * dice.Span(.82f, 1.05f));
                        int n = Math.Max(4, (int)(run / .011f));
                        for (int j = 0; j < n; j++)
                        {
                            V2 b = a + w * (run / n);
                            w = Turned(w, .03f * dice.Even() - hand * .008f);
                            c.Twig(a, b, .0030f, .0026f, bark * shade);
                            a = b;
                            V tone = V.Lerp(green, young, MathF.Pow(j / (float)n, 5) * .8f) * shade;
                            for (int s = -1; s <= 1; s += 2)
                                c.Leaf(a, Turned(w, s * dice.Span(.75f, 1.15f)), dice.Span(.026f, .040f), Scale, tone * dice.Span(.75f, 1.25f), tone * 1.3f, 0, 0, new V2(dice.Even(), dice.Even()) * .5f, .24f, ref dice);
                        }
                    }
                    at = next;
                }
            }
        }

        static void Frond(Canvas c, ref TreeDice dice)
        {
            V green = new V(.245f, .315f, .150f);
            for (int k = 0; k < 74; k++)
            {
                float t = .14f + .85f * k / 74;
                V2 at = new V2(.5f, t);
                for (int hand = -1; hand <= 1; hand += 2)
                    c.Leaf(at, Turned(new V2(0, 1), -hand * (1.05f - .62f * t + .10f * dice.Even())), .52f * MathF.Pow(MathF.Sin(MathF.Min(1, t * .86f + .13f) * 3.1f), .55f) * dice.Span(.82f, 1.05f),
                        Straw, green * dice.Span(.78f, 1.2f), green * 1.5f, 0, .5f, new V2(hand * .3f * dice.Next(), .3f * dice.Even()), .55f, ref dice);
            }
            c.Twig(new V2(.5f, 0), new V2(.5f, .55f), .012f, .007f, new V(.42f, .43f, .22f));
            c.Twig(new V2(.5f, .55f), new V2(.5f, 1), .007f, .002f, new V(.38f, .42f, .20f));
        }

        static void Bare(Canvas c, ref TreeDice dice)
        {
            V grey = new V(.40f, .37f, .33f);
            for (int k = 0; k < 9; k++)
            {
                V2 a = new V2(.5f, .06f * k), w = Turned(new V2(0, 1), dice.Even() * .9f);
                for (int j = 0; j < 12; j++)
                {
                    V2 b = a + w * .045f; w = Turned(w, .22f * dice.Even());
                    c.Twig(a, b, .0055f * (1 - j / 14f), .0055f * (1 - (j + 1) / 14f), grey * dice.Span(.85f, 1.1f));
                    a = b;
                }
            }
        }

        // The small copies of every slice, one level after another.
        public (byte[], byte[]) Levelled()
        {
            int bytes = 0;
            for (int m = 0; m < Levels; m++) bytes += (Size >> m) * (Size >> m) * 4 * TreeLeaf.Count;
            var light = new byte[bytes]; var lie = new byte[bytes];
            var a = (byte[][])Light.Clone(); var b = (byte[][])Lie.Clone();
            int at = 0;
            for (int m = 0, n = Size; m < Levels; m++, n /= 2)
                for (int s = 0; s < TreeLeaf.Count; s++)
                {
                    int run = n * n * 4;
                    if (a[s] != null)
                    {
                        Array.Copy(a[s], 0, light, at, run); Array.Copy(b[s], 0, lie, at, run);
                        if (m + 1 < Levels) { a[s] = Shrink(a[s], n, true, .85f); b[s] = Shrink(b[s], n, false, 0); }
                    }
                    at += run;
                }
            return (light, lie);
        }
    }
}
