using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using P = System.Numerics.Vector2;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal IngredientFamily Canopy(ulong seed, int variants)
        {
            var pieces = new List<IngredientModel>();
            for (int i = 0; i < variants; i++)
            {
                ulong key = Rules.Stream(seed, 0xb011UL + (ulong)i);
                float moisture = (i + .5f) / variants;
                int leaf = Mix(0x9c9d53, 0x30684b, .74f * moisture + .26f * Rules.Unit(key, 2));
                // Use the same terminal shoot and radius for both distances.
                // The host branch supplies the position, lean, spread and rise.
                Crown(V.Zero, 1, leaf, key, true);
                pieces.Add(new IngredientModel("near-" + i, key, Take()));
                Crown(V.Zero, 1, leaf, key, false);
                pieces.Add(new IngredientModel("far-" + i, key, Take()));
            }
            return new IngredientFamily(pieces.ToArray());
        }

        // Four original botanical silhouettes in a single linear RGBA tile.
        // Build stems first, then grow the blades from actual points on them.
        // Coverage between .68 and 1 also describes leaf translucency.
        static IngredientTile Cutouts(ulong seed)
        {
            const int size = 512;
            var pixels = new byte[size * size * 4];
            int layer = 0;
            static P Perp(P d) => new P(-d.Y, d.X);
            static P Ray(float a) => new P(Sin(a), Cos(a));

            // Distance to a tapering stroke in texels, with half a texel
            // of coverage on each side. A blade has an arched margin and rib.
            void Stroke(P a, P b, float r, float end, float dye, bool blade = false)
            {
                float pad = Max(r, end) + 1;
                int left = (int)Max(0, Min(a.X, b.X) - pad), right = (int)Min(size - 1, Max(a.X, b.X) + pad);
                int low = (int)Max(0, Min(a.Y, b.Y) - pad), high = (int)Min(size - 1, Max(a.Y, b.Y) + pad);
                P delta = b - a;
                float inv = 1 / Max(.00001f, delta.LengthSquared());
                for (int y = low; y <= high; y++)
                for (int x = left; x <= right; x++)
                {
                    P q = new P(x + .5f, y + .5f) - a;
                    float t = Rules.Clamp(P.Dot(q, delta) * inv, 0, 1);
                    float width = blade ? r * Sqrt(4 * t * (1 - t)) * (1 - .46f * t) : r + (end - r) * t;
                    float d = (q - delta * t).Length();
                    float alpha = Rules.Clamp(width + .5f - d, 0, 1);
                    if (blade) alpha *= .87f + .13f * t + .13f * Max(0, 1 - d);
                    int at = (size * y + x) * 4 + layer;
                    pixels[at] = (byte)Max(pixels[at], Byte(alpha * dye));
                }
            }

            void Leaf(P a, P b, float width, float shade)
            {
                // Keep blades off the border. At the joint only the cut
                // end of the main shoot is allowed to reach the tile edge.
                var lo = new P(width + 2);
                var hi = new P(size) - lo;
                b = P.Clamp(b, lo, hi);
                Stroke(a, b, width, 0, shade, true);
            }

            // Spreading crown. The narrowest twigs terminate in a fan of
            // alternate leaves that break up the outline at walking height.
            var origin = new P(256, 0);
            var hub = new P(255, 90);
            Stroke(origin, hub, 6.8f, 5, 190);
            for (int i = 0; i < 11; i++)
            {
                ulong k = Rules.Stream(seed, (ulong)i + 1003);
                float a = (i - 5) * .282f + .29f * (Rules.Unit(k, 0) - .5f);
                P dir = Ray(a), side = Perp(dir);
                float length = 152 + 191 * dir.Y * dir.Y + 61 * Rules.Unit(k, 1);
                P end = hub + dir * length;
                P elbow = P.Lerp(hub, end, .49f) + side * (54 * Rules.Unit(k, 2) - 27);
                Stroke(hub, elbow, 4.5f, 2.9f, 187);
                Stroke(elbow, end, 2.9f, .8f, 200);
                for (int j = 0; j < 10; j++)
                {
                    ulong twig = Rules.Stream(k, (ulong)j + 10);
                    float t = (j + 1) * .099f;
                    P stem = t < .5f ? P.Lerp(hub, elbow, 2 * t) : P.Lerp(elbow, end, 2 * t - 1);
                    float outwards = (j % 2 == 0 ? -1 : 1) * (.46f + Rules.Unit(twig, 0));
                    P tip = stem + Ray(a + outwards) * (44 + 62 * Rules.Unit(twig, 1));
                    tip = P.Clamp(tip, new P(23,41), new P(489));
                    Stroke(stem, tip, 1.8f, .72f, 206);
                    for (int n = 0; n < 8; n++)
                    {
                        ulong bud = Rules.Stream(twig, (ulong)n + 5);
                        P root = P.Lerp(stem, tip, .13f + .124f * n);
                        P vane = Ray(a + outwards + (n % 2 == 0 ? 1 : -1) * (1.48f * Rules.Unit(bud, 1)));
                        Leaf(root, root + vane * (16 + 23 * Rules.Unit(bud, 2)),
                            3.3f + 5.3f * Rules.Unit(bud, 3), 177 + 77 * Rules.Unit(bud, 4));
                    }
                }
            }

            // Grasses emerge in small tussocks. The outer blades bow under
            // the weight of their seed heads. Short blades close the base.
            layer = 1;
            for (int i = 0; i < 14; i++)
            {
                ulong k = Rules.Stream(seed, (ulong)i + 2003);
                float x = 49 + 29 * i + 34 * Rules.Unit(k, 1);
                float height = (385 + 105 * Rules.Unit(k, 2)) * (1 - .00103f * Abs(x - 246));
                float tipBias = .56f * (Rules.Unit(k, 3) - .5f);
                int blades = 8 + (int)(8 * Rules.Unit(k, 4));
                for (int j = 0; j < blades; j++)
                {
                    ulong blade = Rules.Stream(k, (ulong)j + 10);
                    // A few leaders set seed. Older, wider blades bend
                    // outwards until their weight pulls the end down.
                    bool head = j == 0 && Rules.Unit(k, 5) < .62f;
                    float age = head ? 0 : Rules.Unit(blade, 1);
                    float lean = Rules.Unit(blade, 0) * 2 - 1 + tipBias;
                    float rise = height * (1 - .69f * age) * (1 - .14f * Abs(lean));
                    float spread = Rules.Clamp(lean * (62 + 153 * age), 10 - x, 500 - x);
                    float width = 2.32f + 2.13f * age + 2.58f * Rules.Unit(blade, 3);
                    float dye = 162 + 87 * Rules.Unit(blade, 4);
                    P prev = new P(x + 23 * (Rules.Unit(blade, 5) - .5f), 0);
                    for (int step = 1; step <= 5; step++)
                    {
                        float t = step / 5f;
                        P tip = new P(x + spread * t * (.38f + .62f * t),
                                      rise * t * (1 + (1 - t) * (.44f * Abs(lean) + 1.63f * age)));
                        float girth = .73f + .39f * Sin(PI * t);
                        Stroke(prev, tip, girth * width * (1.23f - t), girth * width * (1.03f - t), dye);
                        prev = tip;
                    }
                    if (!head) continue;
                    P stem = Ray(lean * .43f);
                    for (int n = 0; n < 9; n++)
                    {
                        P seat = prev + stem * (n * 2.8f);
                        Leaf(seat, seat + stem * 13 + Perp(stem) * (n % 2 == 0 ? 5 : -5), 2.5f, 245);
                    }
                }
            }

            // Branching flower sprays. A narrow, open crown leaves windows
            // through to the sod and the taller grass behind.
            layer = 2;
            for (int i = 0; i < 10; i++)
            {
                ulong k = Rules.Stream(seed, (ulong)i + 3003);
                P stem = new P(85 + i * 37, 0);
                P bloom = new P(45 + i * 46 + 10 * Rules.Unit(k, 0), 345 + 127 * Rules.Unit(k, 1));
                P bend = P.Lerp(stem, bloom, .47f) + new P(92 * Rules.Unit(k, 2) - 46, 0);
                Stroke(stem, bend, 3.2f, 2.2f, 184);
                Stroke(bend, bloom, 2.2f, 1.3f, 202);
                for (int j = 0; j < 11; j++)
                {
                    ulong leaf = Rules.Stream(k, (ulong)j + 12);
                    P root = P.Lerp(stem, bend, .07f + .09f * j);
                    P tip = root + new P((j % 2 == 0 ? 1 : -1) * (23 + 45 * Rules.Unit(leaf, 1)), 22 + 55 * Rules.Unit(leaf, 2));
                    Leaf(root, tip, 4.2f + 5.7f * Rules.Unit(leaf, 3), 176 + 66 * Rules.Unit(leaf, 4));
                }
                for (int j = 0; j < 5; j++)
                {
                    ulong flower = Rules.Stream(k, (ulong)j + 25);
                    P branch = P.Lerp(bend, bloom, .37f + .1575f * j);
                    P head = j == 4 ? bloom : branch + Ray((j % 2 == 0 ? 1 : -1) *
                        (.64f + .39f * Rules.Unit(flower, 1))) * 45;
                    // Below .55 of the tile height, the shader keeps
                    // everything green, right down to the coarsest mip.
                    head = P.Clamp(head, new P(19, 302), new P(493));
                    Stroke(branch, head, 1.7f, 1, 208);
                    int petals = 5 + (int)(Rules.Stream(flower, 31) % 3);
                    for (int n = 0; n < petals; n++)
                    {
                        P petal = head + Ray((n + .3f * i) * Tau / petals) * (8 + 9 * Rules.Unit(flower, (ulong)n + 2));
                        Leaf(head, petal, 4.3f, 255);
                    }
                }
            }

            // Pinnate understory. Pairs shorten towards the end of each
            // arched rachis, with drooping outer fronds in lower light.
            layer = 3;
            for (int i = 0; i < 7; i++)
            {
                ulong k = Rules.Stream(seed, (ulong)i + 4003);
                float a = .373f * (i - 3) + .19f * (Rules.Unit(k, 0) - .5f);
                float length = 170 + 288 * Cos(a) * Cos(a);
                P tip = origin + Ray(a) * length;
                P prev = origin;
                for (int j = 1; j <= 20; j++)
                {
                    float t = j / 20f;
                    P stem = P.Lerp(origin, tip, t) + new P(0, 290 * Abs(a) * t * (1 - t));
                    P dir = P.Normalize(stem - prev);
                    Stroke(prev, stem, 4.1f - 3.5f * t, 3.9f - 3.5f * t, 213);
                    prev = stem;
                    if (j < 4) continue;
                    foreach (int side in Sides)
                    {
                        float spread = 29 + 46 * Sin(PI * t);
                        P end = stem + (dir * (.51f + .38f * t) + Perp(dir) * (side * (1.08f - .54f * t))) * spread;
                        Leaf(stem, end, 4.3f + 4 * (1 - t), 173 + 81 * Rules.Unit(k, (ulong)(j * 2 + side + 2)));
                    }
                }
            }
            return new IngredientTile("cutouts", size, size, true, pixels);
        }

        internal IngredientFamily Leafage(ulong seed, int variants)
        {
            var pieces = new List<IngredientModel>();
            for (int i = 0; i < variants; i++)
            {
                ulong key = Rules.Stream(seed, 0x1eafUL + (ulong)i);
                float moisture = (i + .5f) / variants;
                float length = .23f + .22f * moisture, spread = .11f + .14f * moisture;
                int green = Mix(0xa6b455, 0x328361, moisture);
                int pairs = 4 + (int)(Rules.Stream(key, 3) % 4);
                V Stem(float t) => Z * (length * t) + Y * (.105f * Sin(2.2f * t) - .06f * t * t);
                for (int j = 0; j <= pairs; j++)
                {
                    float t = j / (pairs + 1f), u = (j + 1) / (pairs + 1f);
                    Spar(Stem(t), Stem(u), .004f - .002f * t, .004f - .002f * u, 0x6e783e, Leaf, 5, false);
                    foreach (int side in Sides)
                    {
                        ulong k = Rules.Stream(key, (ulong)(j * 2 + (side > 0 ? 1 : 0)));
                        V start = Stem(u - .035f * Rules.Unit(k, 8));
                        V reach = X * (side * spread * (.96f - .68f * t * t)) +
                                  Z * (.072f + .053f * t) - Y * (.02f + .047f * Rules.Unit(k, 4));
                        V across = V.Normalize(V.Cross(Y, reach)) * (.019f + moisture * .012f);
                        V ridge = start + reach * .44f + Y * .034f;
                        V end = start + reach;
                        int color = Tint(green, .85f + .23f * t + .14f * Rules.Unit(k, 10));
                        foreach (int half in Sides)
                        {
                            V edge = ridge + across * half - Y * .011f;
                            foreach (int face in Sides)
                            {
                                int faceColor = Tint(color, (face > 0 ? 1 : .72f) + half * .042f);
                                Tri(start, edge, ridge, Y * face, faceColor, Leaf);
                                Tri(ridge, edge, end, Y * face, faceColor, Leaf, Tint(faceColor, 1.17f));
                            }
                        }
                    }
                }
                pieces.Add(new IngredientModel("frond-" + i, key, Take()));
            }
            return new IngredientFamily(pieces.ToArray(), new[] { Cutouts(seed) });
        }
    }
}
