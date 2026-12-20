using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Uneven rims and cavity walls can fold out of plane. Keep each
        // triangle's own normal and reject slivers at survey precision.
        void Lining(V a, V b, V c, V d, V outward, int colour, int material, int tip)
        {
            Tri(a, b, c, outward, colour, material, tip);
            Tri(c, d, a, outward, tip, material, colour);
        }

        void Opening(V at, V up, V front, V right, float mouth, float span, int colour, bool branch)
        {
            int material = branch ? Wood : Earth;
            float bank = Min(span, mouth * 2);
            int n = mouth > .09f ? 9 : 6;
            V rear = at - front * (.83f * bank) - up * (.23f * mouth);
            V dark = at - front * (.28f * mouth) - up * (.12f * mouth);
            V inner = default, outer = default, shoulder = default;
            for (int i = 0; i <= n; ++i)
            {
                float angle = PI * i / n;
                float u = Cos(angle), v = Sin(angle);
                V radial = right * u + up * (v * .91f);
                float grain = .95f + .072f * Sin(21 * angle + span);
                V lip = at + radial * (mouth * grain) + front * (mouth * .17f);
                V crest = at + radial * (mouth * 1.29f * grain) - front * (.12f * bank);
                V baseEdge = at + right * (bank * u) - front * (v * bank * .38f) - up * (.18f * mouth);
                if (i != 0)
                {
                    int c = Tint(colour, grain);
                    Tri(inner, lip, dark, front, 0x261b15, Matte, 0x0c0a09);
                    Lining(inner, lip, crest, outer, front, Tint(c, .45f), material, c);
                    Lining(outer, crest, baseEdge, shoulder, radial - front * .3f, c, material, Tint(c, .74f));
                    Tri(shoulder, baseEdge, rear, up, c, material);
                }
                inner = lip; outer = crest; shoulder = baseEdge;
            }
            if (!branch && mouth > .05f)
            {
                // Pushed-out clods straddle the route out of the burrow.
                for (int k = 0; k < 5; ++k)
                {
                    float side = (k & 1) == 0 ? 1 : -1;
                    V p = at + front * (mouth * (.27f + .32f * k)) + right * (side * mouth * (1.07f + .06f * k));
                    V tip = p + up * (mouth * (.12f + .037f * (k % 3)));
                    V a = p - right * (.13f * mouth), b = p + right * (.17f * mouth);
                    V c = p + front * (.23f * mouth);
                    Tri(a, b, tip, -front, colour, Earth);
                    Tri(b, c, tip, right, Tint(colour, .79f), Earth);
                    Tri(c, a, tip, -right, Tint(colour, 1.1f), Earth);
                }
            }
        }

        void Comb(V p, V up, V front, V right, float radius)
        {
            V edge = front * radius;
            V bottom = p - up * (2.51f * radius);
            const int sides = 9;
            for (int i = 1; i <= sides; ++i)
            {
                float a = Tau * i / sides;
                V next = i == sides ? front * radius :
                    (front * Cos(a) + right * Sin(a)) * (radius * (.96f + .088f * Sin(3 * a)));
                int gold = i % 3 == 1 ? 0x956331 : 0xab773b;
                V across = edge + next;
                V previous = p, other = p;
                for (int j = 1; j <= 6; ++j)
                {
                    float v = j / 7f;
                    float width = Sqrt(Sin(v * PI)) * (1.24f - .54f * v);
                    V center = p + (bottom - p) * v + right * (.17f * radius * v);
                    V u = center + edge * width, w = center + next * width;
                    int wax = Tint(gold, j % 2 == 0 ? .89f : 1.05f);
                    if (j == 1) Tri(p, u, w, up, wax, Matte);
                    else Lining(previous, other, w, u, across, wax, Matte, Tint(gold, .68f));
                    previous = u; other = w;
                }
                Tri(previous, other, bottom, -up, 0x75431f, Matte);
                edge = next;
            }
        }

        void NestCup(V at, V up, V front, V right, float r, bool branch, float phase)
        {
            r *= .88f;
            V heart = at + up * (.105f * r);
            V bottom = at - up * ((branch ? .025f : .16f) * r);
            V last = default, lip = default;
            const int n = 12;
            for (int i = 0; i <= n; ++i)
            {
                float a = Tau * (i % n) / n;
                V u = front * Cos(a) + right * Sin(a);
                V side = right * Cos(a) - front * Sin(a);
                V rim = at + u * (r * (.91f + .093f * Sin(5 * a + phase))) +
                        up * (r * (.43f + .072f * Cos(3 * a + phase)));
                V inner = rim - u * (.18f * r);
                if (i > 0)
                {
                    int twig = i % 3 == 0 ? 0x846644 : 0x59432b;
                    Tri(last, rim, bottom, u - up, twig, Wood, 0x392a1b);
                    Lining(last, rim, inner, lip, up, twig, Wood, 0x927455);
                    Tri(lip, inner, heart, up, 0x625036, Wood, 0x312218);
                    V c = (rim + last) * .5f;
                    V strand = (rim - last) * .84f + side * (.12f * r);
                    float crook = Sin(i * 2.23f + phase);
                    c += up * (r * .028f * crook);
                    Spar(c - strand + up * ((.04f + .142f * crook) * r), c + strand, .043f * r, .016f * r,
                         i % 2 == 0 ? 0xb18c59 : 0x735841, Wood, 3, false);
                }
                last = rim; lip = inner;
            }
        }

        void Bedding(V p, V up, V front, V right, float span, float phase, bool pool, bool reeds)
        {
            int n = pool ? 7 : 12;
            V previous = p + front * (span * (.92f + .16f * Sin(phase)));
            for (int i = 1; i <= n; i++)
            {
                float a = Tau * i / n;
                V radial = front * Cos(a) + right * Sin(a);
                V next = p + radial * (span * (.92f + .16f * Sin(phase + 5 * a)));
                var high = p + up * .006f;
                int baseColour = pool ? 0x6d6750 : 0x857241;
                Tri(previous - up * .009f, next - up * .009f, high, up, baseColour, Earth,
                    Tint(baseColour, .46f));
                previous = next;
                V tangent = V.Cross(up, radial);
                V at = next - up * (.08f * span);
                int straw = i % 3 == 0 ? 0x6f6b3b : 0xa48749;
                if (pool)
                {
                    V top = next + up * (.26f * span);
                    Tri(at - radial * (.21f * span), at + tangent * (.19f * span), top, up + radial, 0x625943, Earth);
                    Tri(at - radial * (.21f * span), at - tangent * (.18f * span), top, up - radial, 0x85775a, Earth);
                }
                else if (reeds)
                {
                    float rise = .24f + .165f * Cos(phase + 7 * a);
                    V tip = at + up * rise + radial * (.27f * rise);
                    V edge = tangent * .013f;
                    Tri(at - edge, at + edge, tip, radial, 0x505e2c, Matte, straw);
                    Tri(at - edge, at + edge, tip, -radial, 0x6b732c, Matte, straw);
                }
                else
                {
                    V tip = next + tangent * (.61f * span) + up * (.075f * span);
                    V end = next - tangent * (.5f * span) - up * (.028f * span);
                    Tri(end, end + radial * (.11f * span), tip, up, straw, Matte);
                }
            }
        }
    }
}
