using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    internal static partial class AnimalForms
    {
        // ------------------------------------------------------------ small things

        // Shell, two claws and eight legs, each leg on one joint. It goes sideways.
        static void Crab(Sculptor s, int level)
        {
            const uint shell = 0x8a4a2e, pale = 0xc7a27c, claw = 0xa85a34;
            int body = s.Joint(0, 0, .034f, 0);
            foreach (int side in Sides) { int arm = s.Joint(body, side * .036f, .032f, .026f); s.Joint(arm, side * .05f, .03f, .062f); }
            for (int i = 0; i < 8; i++) { int side = i < 4 ? -1 : 1; s.Joint(body, side * .036f, .032f, .012f - .014f * (i & 3)); }
            s.Wear(Coat.Shell, 8); s.Dye = shell; s.Belly = pale; s.Mottle = .5f; s.Grain = 60; s.Loose = .004f;
            s.Lump(body, V(0, .036f, 0), V(.05f, .017f, .035f));
            s.Lump(body, V(0, .04f, .01f), V(.036f, .016f, .026f));
            s.Grow(level == 0 ? .0145f : .026f, .006f, level == 0 ? .7f : .6f);
            if (level == 0) foreach (int side in Sides)
            {
                s.Wear(Coat.Shell, 8);
                s.Horn(body, V(side * .014f, .046f, .03f), V(side * .017f, .059f, .035f), .0028f, .0026f, shell, 0, 4);
                s.Wear(Coat.Eye); s.Ball(body, V(side * .017f, .061f, .0355f), .0042f, 0x0c0a0a, 5, 4);
            }
            s.Wear(Coat.Shell, 8);
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? -1 : 1, arm = 1 + 2 * k, hand = arm + 1;
                float big = side > 0 ? 1.15f : .95f;
                s.Horn(arm, new[] { s[arm], V(side * .066f, .036f, .042f), s[hand] }, .008f, .0075f, shell, claw, level == 0 ? 5 : 3);
                s.Ball(hand, V(side * .046f, .031f, .078f), .0165f * big, claw, level == 0 ? 6 : 4, level == 0 ? 4 : 3, V(.75f, .75f, 1.1f));
                if (level > 0) continue;
                s.Horn(hand, new[] { V(side * .05f, .033f, .088f), V(side * .046f, .035f, .104f), V(side * .032f, .033f, .114f) }, .0075f * big, .0016f, claw, 0x241a16, 4);
                s.Horn(hand, new[] { V(side * .038f, .027f, .086f), V(side * .033f, .026f, .098f), V(side * .028f, .029f, .11f) }, .006f * big, .0014f, claw, 0x241a16, 4);
            }
            for (int i = 0; i < 8; i++)
            {
                int side = i < 4 ? -1 : 1, joint = 5 + i;
                float back = 1.15f - .72f * (i & 3), far = 1 - .1f * Abs((i & 3) - 1.3f);
                Vector3 root = s[joint], knee = root + V(side * .036f * far, .02f, .017f * back), foot = root + V(side * .068f * far, -.032f, .034f * back);
                s.Horn(joint, level == 2 ? new[] { root, foot } : new[] { root, knee, Vector3.Lerp(knee, foot, .45f) + V(side * .007f, 0, 0), foot }, .0052f, .0012f, shell, pale, level == 0 ? 4 : 3);
            }
        }

        // Three joints down the back. Dark above and pale beneath, like every
        // fish that is looked at from the air.
        static void Fish(Sculptor s, int level)
        {
            const uint back = 0x4c5a55, flank = 0x9aa6a2, belly = 0xd2d4cc;
            int head = s.Joint(0, 0, 0, .05f), mid = s.Joint(head, 0, 0, -.02f), tail = s.Joint(mid, 0, 0, -.1f);
            int rings = level == 0 ? 9 : level == 1 ? 5 : 3, sides = level == 0 ? 8 : level == 1 ? 5 : 4;
            s.Wear(Coat.Scale, 8);
            s.Tube(t => V(0, 0, .145f - .27f * t), t =>
            {
                float z = .145f - .27f * t;
                return z > -.02f ? Pair(mid, head, Step(-.05f, .05f, z)) : Pair(tail, mid, Step(-.13f, -.05f, z));
            }, t => .002f + .031f * Pow(Sin(PI * Pow(Min(.985f, t + .015f), .62f)), .8f), rings, sides, (t, a) => { float up = Sin(a); return up > .25f ? Blend(flank, back, up * 1.3f) : Blend(flank, belly, -up); }, .62f);
            s.Wear(Coat.Membrane);
            s.Blade((u, v) => V(0, (u - .5f) * (.03f + .075f * v), -.115f - .05f * v + .022f * v * (1 - 4 * (u - .5f) * (u - .5f))), (u, v) => (tail, tail, 0), level == 0 ? 4 : 2, 1, (u, v) => back, (u, v) => back, null, .001f);
            s.Blade((u, v) => V(0, .03f + .022f * v * (1 - u * .6f), .04f - .075f * u - .012f * v), (u, v) => (mid, mid, 0), 2, 1, (u, v) => back, (u, v) => back, null, .001f);
            if (level < 2) foreach (int side in Sides)
                s.Blade((u, v) => V(side * (.015f + .036f * v), -.008f - .012f * v, .075f - .02f * u * (1 + v) - .018f * v), (u, v) => (head, head, 0), 1, 1, (u, v) => flank, (u, v) => flank, null, .001f);
            Eyes(s, head, V(.0135f, .008f, .108f), .0052f, 0xb9a860, level);
        }

        static (int, int, float) Pair(int one, int two, float share) => (one, two, share);

        // A body and two pairs of wings that are one leaf each side.
        static void Flutterer(Sculptor s, int level, bool day)
        {
            int body = s.Joint(0, 0, 0, 0), left = s.Joint(body, -.0015f, .001f, 0), right = s.Joint(body, .0015f, .001f, 0);
            float size = day ? .036f : .027f;
            uint dark = day ? 0x2c2019u : 0x54473au, ground = day ? 0xd88a2cu : 0x9a8a72u, under = day ? 0xc9a36au : 0x7d6e5au;
            s.Wear(Coat.Fur, 8);
            if (level == 0) s.Horn(body, new[] { V(0, 0, size * .42f), V(0, .0008f, size * .15f), V(0, 0, -size * .55f) }, size * .06f, size * .03f, dark, dark, 4);
            s.Wear(Coat.Membrane);
            foreach (int side in Sides)
            {
                int joint = side < 0 ? left : right;
                // Down V from the front edge of the fore wing to the lobe of the hind one.
                s.Blade((u, v) =>
                {
                    float a = day ? .95f - 2.45f * v : .5f - 1.9f * v, r = size * (day ? 1 - .32f * Exp(-Pow((v - .52f) * 9, 2)) - .25f * v : 1 - .42f * v) * (1 - .12f * Pow(2 * v - 1, 6));
                    return V(side * (.0015f + Cos(a) * r * u), .001f, Sin(a) * r * u);
                }, (u, v) => (joint, joint, 0), level == 0 ? 3 : 1, level == 0 ? 7 : level == 1 ? 4 : 2, (u, v) => Blend(ground, dark, Max(Step(.72f, .9f, u), Max(1 - Step(0, .1f, v), Abs(Sin(v * 11)) > .985f ? .7f : 0))), (u, v) => Blend(under, dark, .5f * Step(.8f, .95f, u)), (u, v) => new Vector2(v * size * 2, u * size), .0004f);
            }
        }

        static void Bat(Sculptor s, int level)
        {
            const uint fur = 0x4a3526, skin = 0x2c211c;
            int body = s.Joint(0, 0, 0, 0);
            foreach (int side in Sides) { int arm = s.Joint(body, side * .008f, .004f, .012f); s.Joint(arm, side * .052f, .004f, .022f); }
            s.Wear(Coat.Fur, 8); s.Dye = fur; s.Belly = 0x6b5340; s.Grain = 90; s.Loose = .004f;
            s.Lump(body, V(0, 0, 0), V(.0125f, .012f, .024f)); s.Lump(body, V(0, .003f, .026f), V(.0092f, .009f, .0105f));
            s.Grow(level == 0 ? .0072f : .013f, .003f, .6f);
            s.Wear(Coat.Membrane);
            if (level == 0) foreach (int side in Sides) s.Horn(body, V(side * .005f, .01f, .026f), V(side * .0085f, .021f, .0255f), .0034f, .0008f, skin, skin, 3);
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? -1 : 1, arm = 1 + 2 * k, hand = arm + 1;
                s.Blade((u, v) =>
                {
                    float lead = .012f + .012f * Sin(PI * Min(1, u * 1.4f)) - .03f * u * u, deep = (.052f - .034f * u * u) * (1 - .16f * Abs(Sin(u * 3 * PI)));
                    return V(side * (.006f + .118f * u), .004f - .006f * Sin(PI * v), lead - deep * v);
                }, (u, v) => u < .3f ? (arm, body, .4f * (1 - u / .3f)) : u < .5f ? (arm, hand, (u - .3f) * 2.5f) : (hand, arm, Max(0, .5f - (u - .5f) * 4)), level == 0 ? 7 : level == 1 ? 4 : 2, level == 0 ? 2 : 1, (u, v) => skin, (u, v) => Shade(skin, 1.3f), (u, v) => new Vector2(u * .12f, v * .05f), .0006f);
            }
        }

        static void Frog(Sculptor s, int level)
        {
            const uint green = 0x5c6b2e, stripe = 0x8d9a4a, belly = 0xc9c49a;
            int body = s.Joint(0, 0, .026f, -.012f), head = s.Joint(body, 0, .036f, .012f);
            foreach (int side in Sides) s.Joint(body, side * .017f, .024f, .008f);
            foreach (int side in Sides) { int hip = s.Joint(body, side * .013f, .02f, -.03f), knee = s.Joint(hip, side * .03f, .021f, -.004f); s.Joint(knee, side * .025f, .006f, -.034f); }
            s.Wear(Coat.Shell, 0); s.Dye = green; s.Belly = belly; s.Mottle = .5f; s.Grain = 70; s.Loose = .008f;
            s.Limb(body, V(0, .019f, -.034f), V(0, .031f, .004f), .012f, .019f);
            s.Lump(head, V(0, .036f, .018f), V(.018f, .0115f, .02f));
            s.Limb(body, V(0, .032f, -.032f), V(0, .046f, .004f), .005f, .005f, stripe);
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? -1 : 1, front = 2 + k, hip = 4 + 3 * k;
                s.Lump(head, V(side * .0115f, .046f, .02f), .0065f);
                s.Limb(front, V(side * .017f, .026f, .008f), V(side * .025f, .005f, .015f), .0062f, .0036f);
                s.Limb(hip, V(side * .013f, .02f, -.03f), V(side * .03f, .022f, -.004f), .0098f, .0068f);
                s.Limb(hip + 1, V(side * .03f, .02f, -.005f), V(side * .025f, .007f, -.033f), .0065f, .004f);
                s.Limb(hip + 2, V(side * .025f, .004f, -.034f), V(side * .033f, .003f, -.003f), .0042f, .0034f);
            }
            s.Grow(level == 0 ? .0066f : level == 1 ? .012f : .02f, .003f, level == 0 ? .5f : .55f);
            Eyes(s, head, V(.0165f, .0475f, .0225f), .0046f, 0xb08a30, level);
        }
    }
}
