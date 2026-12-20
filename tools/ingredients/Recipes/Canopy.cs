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

            // Each tuft has a compact crown. The old blades bend outward,
            // leaving windows between the feet. A flowering culm keeps its
            // girth all the way to the rachis, even at the cutout threshold.
            layer = 1;
            for (int i = 0; i < 9; ++i)
            {
                ulong k = Rules.Stream(seed, (ulong)i + 2003);
                float x = 69 + 47 * i + 42 * (Rules.Unit(k, 1) - .5f);
                float vigour = 1 - .00127f * Abs(x - 241);
                float height = (399 + 91 * Rules.Unit(k, 2)) * vigour;
                float bias = (x - 256) * .0016f + .54f * (Rules.Unit(k, 3) - .5f);
                int blades = 10 + (int)(5 * Rules.Unit(k, 4));
                for (int j = 0; j < blades; ++j)
                {
                    ulong blade = Rules.Stream(k, (ulong)j + 10);
                    bool head = j == 0 && (i == 3 || i == 5 || Rules.Unit(k, 5) < .36f);
                    float age = head ? 0 : Rules.Unit(blade, 1);
                    float lean = bias + Rules.Unit(blade, 0) * 2 - 1;
                    float stalk = i == 3 ? 427 : 299 + 120 * Rules.Unit(blade, 7);
                    float heightAtTip = head ? stalk :
                        height * (.99f - .73f * age) * (1 - .13f * Abs(lean));
                    float spread = lean * (head ? 43 : 65 + 106 * age);
                    float limit = head ? 69 : 13 + 19 * Rules.Unit(blade, 6);
                    spread = Rules.Clamp(spread, limit - x, size - limit - x);
                    float width = head ? 4.06f : 2.37f + 1.75f * age + 1.74f * Rules.Unit(blade, 3);
                    float dye = 158 + 66 * Rules.Unit(blade, 4);
                    P root = new P(x + (13 + 22 * Rules.Unit(k, 6)) * (Rules.Unit(blade, 5) - .5f), 0);
                    P previous = root;
                    float girth = width;
                    for (int step = 1; step <= 11; ++step)
                    {
                        float t = step / 11f;
                        // Keep the ribs in the local frame as the lamina
                        // unfolds and curls away from the enclosing sheath.
                        P tip = new P(root.X + (x + spread - root.X) * t * (.32f + .68f * t),
                                      heightAtTip * t * (1 + (1 - t) * (head ? 0 : .38f + 2.12f * age)));
                        float radius = head ? width - .68f * t :
                            Max(1.35f, .22f + width * (1 - t) * (.85f + .66f * Sin(PI * t)));
                        // Preserve a sample of the stem at lower mip
                        // levels. The fringe alone falls below the clip
                        // threshold and cannot widen a blade up close.
                        if (head) Stroke(previous, tip, 23, 20, 79);
                        else Stroke(previous, tip, girth + 6.7f, radius + 6.4f, 78);
                        Stroke(previous, tip, girth, radius, dye + 21 * t);
                        Stroke(previous, tip, .27f * girth, .27f * radius, dye + 31);
                        girth = radius;
                        previous = tip;
                    }
                    if (!head) continue;
                    P stem = Ray(.57f * lean);
                    float length = 35 + 19 * Rules.Unit(blade, 8);
                    Stroke(previous, previous + stem * length, 10, 9, 71);
                    Stroke(previous, previous + stem * length, 2.83f, 1.47f, 222);
                    for (int n = 0; n < 11; ++n)
                    {
                        float t = n / 10f;
                        P joint = previous + stem * (t * length);
                        P spike = stem * (12 - 6 * t) + Perp(stem) * ((n % 2 == 0 ? 1 : -1) * (8 - 5 * t));
                        Stroke(joint, joint + spike * 1.36f, 6.5f, 3.8f, 72);
                        Leaf(joint, joint + spike, 2.49f, 215 + 36 * Rules.Unit(k, (ulong)n + 22));
                        Stroke(joint + spike * .72f, joint + spike * 1.55f, .93f, .82f, 236);
                    }
                }
            }

            // Short opposite pairs of leaves overlap at the foot, with
            // taller flowering stems rising from a few of the leaf axils.
            // Keep petals above the green part of the flower in the shader.
            layer = 2;
            for (int i = 0; i < 9; ++i)
            {
                ulong k = Rules.Stream(seed, (ulong)i + 3003);
                P stem = new P(117 + 34 * i + 18 * (Rules.Unit(k, 0) - .5f), 0);
                float x = 75 + 45 * i + 49 * (Rules.Unit(k, 1) - .5f);
                P bend = new P(x + 38 * (Rules.Unit(k, 2) - .5f), 131 + 94 * Rules.Unit(k, 3));
                Stroke(stem, bend, 26, 25, 74);
                Stroke(stem, bend, 4.8f, 4.1f, 183);
                for (int j = 0; j < 9; ++j)
                {
                    ulong leaf = Rules.Stream(k, (ulong)j + 12);
                    float t = .05f + .118f * j;
                    P root = P.Lerp(stem, bend, t);
                    float side = j % 2 == 0 ? 1 : -1;
                    P reach = new P(side * (38 + 43 * Rules.Unit(leaf, 1)) * (1.18f - .67f * t),
                                   (17 + 54 * Rules.Unit(leaf, 2)) * (.58f + t));
                    P tip = P.Clamp(root + reach, new P(15), new P(497, 275));
                    P arch = new P(side * 5, 29 * (1 - t));
                    float width = (6.8f + 5.6f * Rules.Unit(leaf, 3)) * (1 - .43f * t);
                    float dye = 165 + 57 * Rules.Unit(leaf, 4);
                    P previous = root;
                    float last = 1.52f;
                    for (int n = 1; n <= 7; ++n)
                    {
                        float v = n / 7f;
                        P mid = P.Lerp(root, tip, v) + arch * (v * (1 - v));
                        float radius = 1 + width * Sin(PI * v) * (1 - .31f * v);
                        Stroke(previous, mid, last, radius, dye + 22 * v);
                        Stroke(previous, mid, 1.31f, 1, dye + 37);
                        previous = mid;
                        last = radius;
                    }
                }
                if (i != 2 && i != 4 && i != 7 && Rules.Unit(k, 4) < .34f) continue;
                P bloom = new P(x, i == 4 ? 477 : 354 + 121 * Rules.Unit(k, 5));
                P elbow = P.Lerp(bend, bloom, .53f) + new P(57 * (Rules.Unit(k, 6) - .5f), 0);
                P basePoint = bend;
                for (int step = 1; step <= 8; ++step)
                {
                    float t = step / 8f;
                    P branch = P.Lerp(P.Lerp(bend, elbow, t), P.Lerp(elbow, bloom, t), t);
                    Stroke(basePoint, branch, 26, 25, 76);
                    Stroke(basePoint, branch, 4.17f - t, 4.06f - t, 189 + 23 * t);
                    basePoint = branch;
                    if (step < 4) continue;
                    int j = step - 4;
                    ulong flower = Rules.Stream(k, (ulong)j + 25);
                    P direction = Ray((j % 2 == 0 ? 1 : -1) * (.57f + .65f * Rules.Unit(flower, 1)));
                    P head = j == 4 ? bloom : branch + direction * (51 - j * 6);
                    head = P.Clamp(head, new P(23, 311), new P(489));
                    Stroke(branch, head, 13, 12, 72);
                    Stroke(branch, head, 2.99f, 2.17f, 204);
                    int petals = 5 + (int)(Rules.Stream(flower, 31) % 3);
                    float sizeAtNode = 11 + 9 * Rules.Unit(flower, 10);
                    for (int n = 0; n < petals; ++n)
                    {
                        P axis = Ray((n + Rules.Unit(flower, 11)) * Tau / petals);
                        P petal = head + axis * (sizeAtNode * (.76f + .24f * Rules.Unit(flower, (ulong)n + 2)));
                        Leaf(head, petal, sizeAtNode * .34f, 219 + 29 * axis.Y);
                    }
                    Stroke(head, head + direction * 1.4f, 3.4f, 3.1f, 255);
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
