using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    internal static partial class FoesForms
    {
        const uint Iron = 0x4a4744, Rust = 0x6b4530;

        // Whoever was once a person: the body under whatever is worn over it.
        // Joints first, with Stand. A girth of 1 is starved.
        static void Frame(Sculptor s, float girth, uint dark, uint pale, float hand, float reach, int fingers = 4, bool legs = true, bool ribs = true, float foot = .2f, float fist = .16f)
        {
            Vector3 hip = s[Man.Pelvis], chest = s[Man.Chest], head = s[Man.Head], arm = s[Man.ArmR];
            float up = arm.Y, w = arm.X, k = (up - hip.Y) / .56f, g = girth * k, deep = up - chest.Y;
            s.Lump(Man.Pelvis, hip + V(0, .01f * k, -.01f * k), V(.125f, .1f, .095f) * g);
            s.Limb(Man.Pelvis, hip + Y * .05f * k, chest + Y * .03f * k, .078f * g, .076f * g);
            s.Lump(Man.Chest, V(0, chest.Y + deep * .55f, -.02f * k), V(w * .86f, deep * 1.02f, .13f * g));
            s.Lump(Man.Chest, V(0, up + .03f * k, -.03f * k), V(w * 1.05f, .08f * k, .1f * g));
            s.Limb(Man.Chest, V(0, up + .06f * k, .01f), head + V(0, .02f * k, -.015f * k), .058f * g, .05f * g);
            if (ribs)
            {
                foreach (int side in Sides) for (int i = 0; i < 4; i++)
                {
                    float y = chest.Y + deep * (.02f + .24f * i), wide = w * (.66f + .08f * i);
                    s.Limb(Man.Chest, V(side * .02f, y - .02f, .115f * g), V(side * wide, y + .02f, .035f), .012f * k, .013f * k, pale);
                    s.Limb(Man.Chest, V(side * wide, y + .02f, .035f), V(side * wide * .8f, y + .04f, -.095f * g), .013f * k, .012f * k);
                }
                for (int i = 0; i < 7; i++) s.Lump(i < 3 ? Man.Pelvis : Man.Chest, V(0, hip.Y + .04f + (up - hip.Y) * i / 6.4f, -.1f * g - .02f * Sin(i * .5f)), V(.018f, .024f, .024f) * k, null, dark);
            }
            foreach (int side in Sides)
            {
                int a = L(Man.ArmL, side), t = L(Man.ThighL, side);
                s.Limb(Man.Chest, V(side * .05f, up + .08f * k, .04f * k), s[a], .022f * g, .034f * g);
                s.Lump(a, s[a], .064f * g);
                Meat(s, a, s[a], s[a + 1], .056f * g, .05f * g, .034f * g, .4f, V(0, 0, .008f));
                s.Lump(a + 1, s[a + 1] + V(0, 0, -.01f), .037f * g);
                Meat(s, a + 1, s[a + 1], s[a + 2], .037f * g, .045f * g, .026f * g, .24f);
                Hand(s, a + 2, side, hand, reach, dark, Claw, fingers, fist);
                if (!legs) continue;
                Meat(s, t, s[t], s[t + 1], .082f * g, .08f * g, .045f * g, .3f, V(0, 0, .015f));
                s.Lump(t + 1, s[t + 1] + V(0, .01f, .016f), V(.044f, .05f, .042f) * g, null, pale);
                Meat(s, t + 1, s[t + 1], s[t + 2], .043f * g, .053f * g, .028f * g, .28f, V(0, 0, -.022f));
                Foot(s, t + 2, side, foot, .034f * g, dark);
            }
        }

        static void Foot(Sculptor s, int joint, int side, float length, float r, uint dye)
        {
            Vector3 a = s[joint];
            s.Limb(joint, a, V(a.X, r * .8f, -length * .28f), r, r * .9f, dye);
            s.Limb(joint, a + V(0, -.01f, 0), V(a.X + side * .012f, r * .75f, length * .5f), r * 1.05f, r * .95f, dye);
            for (int k = -1; k < 2; k++) s.Limb(joint, V(a.X + side * .012f + k * r * .75f, r * .7f, length * .48f), V(a.X + side * .016f + k * r, r * .45f, length * .74f), r * .6f, r * .42f, dye);
        }

        // A face over the front of a head: brow, sockets, cheeks and a nose.
        static void Face(Sculptor s, Vector3 head, float k, uint pale, uint shade, float gaunt = 1, float nose = 1)
        {
            s.Lump(Man.Head, head + V(0, .1f, -.005f) * k, V(.082f, .098f, .102f) * k);
            s.Lump(Man.Head, head + V(0, .04f, .05f) * k, V(.056f, .066f, .056f) * k);
            foreach (int side in Sides)
            {
                s.Limb(Man.Head, head + V(side * .012f, .1f, .094f) * k, head + V(side * .062f, .104f, .062f) * k, .015f * k, .014f * k);
                s.Lump(Man.Head, head + V(side * .052f, .048f, .055f) * k, V(.026f, .02f, .03f) * k, Q(0, 0, side * .3f), pale);
                s.Hollow(Man.Head, head + V(side * .034f, .074f, .1f) * k, V(.021f, .017f, .024f) * k * (.8f + .2f * gaunt), shade);
                s.Hollow(Man.Head, head + V(side * .064f, .012f, .062f) * k, V(.02f, .034f, .03f) * k * gaunt, shade);
            }
            if (nose > 0) s.Limb(Man.Head, head + V(0, .09f, .096f) * k, head + V(0, .043f, .117f * (.9f + .1f * nose)) * k, .009f * k, .014f * k * nose, pale);
        }

        static void Jawbone(Sculptor s, float k, uint pale)
        {
            Vector3 jaw = s[Man.Jaw];
            foreach (int side in Sides) s.Limb(Man.Jaw, jaw + V(side * .05f, .022f, -.01f) * k, jaw + V(side * .018f, -.02f, .062f) * k, .015f * k, .016f * k);
            s.Lump(Man.Jaw, jaw + V(0, -.022f, .064f) * k, V(.026f, .018f, .02f) * k, null, pale);
        }

        // Cloth all the way round, from a waist or a pair of shoulders to the
        // floor. Folds are cut into it, and the legs carry the hem along.
        static void Gown(Sculptor s, int joint, Vector3 top, float r, float wide, float hem, uint dye, int folds, float deep, float ragged, float back = 0, int around = 22, int down = 7, Hide hide = Hide.Cloth, float flat = .8f, float waist = 0, float stiff = 1)
        {
            var was = s.Hide;
            s.Hide = hide;
            s.Sheet((u, v) =>
            {
                float a = u * 2 * PI, fold = Cos(a * folds + 1.3f * Sin(v * 2.4f + a)) * deep * Min(1, v * 2.5f);
                float w = (r + (wide - r) * (v * (1.5f - .5f * v)) - waist * Sin(PI * Min(1, v * 2.2f))) * (1 + fold);
                float tail = Max(0, -Cos(a)), low = top.Y + (hem - top.Y) * v * (1 - ragged * (Sculptor.Noise(V(Sin(a) * 4, Cos(a) * 4, top.Y * 9)) * .5f + .5f));
                return V(top.X + Sin(a) * w, low, top.Z + Cos(a) * w * flat - back * tail * v * v);
            }, (u, v) =>
            {
                float a = u * 2 * PI, share = Min(.5f, v * .75f * stiff) * Abs(Sin(a));
                return (joint, Sin(a) < 0 ? Man.ThighL : Man.ThighR, v < .12f ? 0 : share);
            }, around, down, (u, v) => Shade(dye, 1.04f - .3f * v + .22f * Cos(u * 2 * PI * folds + 1.3f * Sin(v * 2.4f + u * 2 * PI))), .006f);
            s.Hide = was;
        }

        // ------------------------------------------------------------ old friends of the maze

        // Two of them on one chain, with sacks over their heads, tied shut by
        // whoever put them here. What swings from the wrist was meant to hold them.
        static void Tethered(Sculptor s)
        {
            const uint skin = 0x93897b, dark = 0x55483f, pale = 0xb1a591, sack = 0x7a6a4c;
            Stand(s, .93f, .095f, .31f, .22f, .185f, .27f, .07f, .31f, .3f, .08f, V(0, -.02f, .05f));
            int chain = s.Joint(Man.HandR, s[Man.HandR] + V(.02f, -.36f, 0)), ball = s.Joint(chain, s[Man.HandR] + V(.03f, -.68f, 0)), leash = s.Joint(Man.Chest, 0, s[Man.ArmR].Y + .06f, -.12f);
            s.Hide = Hide.Skin; s.Dye = skin; s.Belly = pale; s.Mottle = .24f; s.Grain = 15; s.Loose = .05f;
            Frame(s, 1.03f, dark, pale, .115f, 1.05f);
            s.Grow(.0255f, .015f, .3f);
            Vector3 head = s[Man.Head];
            s.Hide = Hide.Cloth; s.Dye = sack; s.Belly = 0; s.Mottle = .26f; s.Grain = 19; s.Rough = .006f; s.RoughGrain = 26; s.Loose = .03f;
            s.Lump(Man.Head, head + V(0, .11f, .005f), V(.118f, .135f, .13f), Q(.12f));
            s.Lump(Man.Head, head + V(.015f, .2f, -.03f), V(.075f, .06f, .075f));
            s.Limb(Man.Head, head + V(.02f, .22f, -.04f), head + V(.055f, .275f, -.075f), .034f, .012f, 0x66573c); // the corner it was sewn from
            s.Lump(Man.Head, head + V(0, .02f, .02f), V(.098f, .06f, .108f));
            foreach (int side in Sides)
            {
                s.Hollow(Man.Head, head + V(side * .044f, .118f, .128f), V(.03f, .025f, .028f), 0x30261c);
                s.Limb(Man.Head, head + V(side * .09f, .17f, .06f), head + V(side * .05f, .06f, .125f), .014f, .014f);
            }
            s.Hollow(Man.Head, head + V(0, .035f, .13f), V(.046f, .014f, .03f), 0x241712);
            s.Grow(.0145f, .011f, .36f);
            s.Rough = 0;
            s.Hide = Hide.Leather;
            for (int i = -3; i < 4; i++) s.Horn(Man.Head, head + V(i * .0125f, .054f, .126f - .003f * i * i * .3f), head + V(i * .0125f + .004f, .014f, .124f - .003f * i * i * .3f), .003f, .003f, 0x2c2118, 0, 3); // stitches
            s.Ring(Man.Head, head + V(0, -.02f, .0f), .083f, .011f, Q(.15f), 0x4a3b26, 12, 4);
            // Iron.
            s.Hide = Hide.Metal;
            Vector3 neck = s[leash] + V(0, .035f, .13f);
            s.Ring(Man.Chest, neck, .092f, .019f, Q(.2f), Iron, 13, 5);
            s.Ring(Man.Chest, neck + V(0, -.02f, -.1f), .028f, .008f, Q(0, 0, PI / 2), Rust, 8, 3);
            foreach (int side in Sides)
            {
                int hand = L(Man.HandL, side);
                s.Ring(hand - 1, Vector3.Lerp(s[hand - 1], s[hand], .86f), .043f, .014f, Hang(side), Iron, 9, 4);
                s.Ring(L(Man.FootL, side) - 1, s[L(Man.FootL, side)] + V(0, .06f, -.01f), .05f, .013f, Quaternion.Identity, Rust, 9, 4);
            }
            Vector3 grip = s[Man.HandR] + V(.03f, -.09f, 0);
            s.Links(Man.HandR, grip + V(0, .02f, .03f), grip - V(0, .24f, 0), 4, .021f, Iron);
            s.Links(chain, s[chain] + V(0, .04f, 0), s[ball] + V(0, .05f, 0), 5, .021f, Iron);
            s.Hide = Hide.Rock;
            s.Ball(ball, s[ball] - V(0, .05f, 0), .085f, 0x504b45, 9, 6);
            s.Ring(ball, s[ball] - V(0, .05f, 0), .086f, .012f, Q(.2f), Rust, 12, 4);
            Gown(s, Man.Pelvis, V(0, 1.06f, 0), .118f, .235f, .43f, 0x4b4335, 5, .1f, .42f, 0, 16, 4, flat: .92f);
            // A shirt that has only one shoulder left.
            s.Hide = Hide.Cloth;
            s.Sheet((u, v) =>
            {
                float a = -.5f + u * 5.1f, w = .175f - .04f * v + .012f * Cos(a * 7), tear = 1 - .45f * (Sculptor.Noise(V(a * 5, 2, 7)) * .5f + .5f);
                return V(Sin(a) * w * 1.03f, 1.475f - .035f * Abs(Sin(a)) - .16f * Max(0, Sin(a)) * (1 - v) - .4f * v * tear, Cos(a) * w * .83f - .012f);
            }, (u, v) => (Man.Chest, Man.Pelvis, v < .5f ? 0 : v - .5f), 15, 4, (u, v) => Shade(0x574c3a, 1.05f - .25f * v + .14f * Cos((-.5f + u * 5.1f) * 7)), .005f);
        }

        // It has screamed so often that the jaw has come away from the skull.
        // Hair and shroud hang down as if it stood under water.
        static void Crier(Sculptor s)
        {
            const uint skin = 0xb3ab9d, dark = 0x575150, pale = 0xcfc7b5, shroud = 0x6f7272;
            Stand(s, .82f, .08f, .29f, .19f, .145f, .5f, .1f, .3f, .33f, .07f, V(0, -.035f, .035f));
            int hem = s.Joint(Man.Pelvis, 0, .4f, -.2f);
            s.Hide = Hide.Skin; s.Dye = skin; s.Belly = pale; s.Mottle = .16f; s.Grain = 18; s.Loose = .05f;
            Frame(s, .84f, dark, pale, .115f, 1.75f, 4, false, true, .2f, .11f);
            Vector3 head = s[Man.Head], jaw = s[Man.Jaw];
            // Cords stand out along the neck.
            foreach (int side in Sides) s.Limb(Man.Chest, V(side * .035f, s[Man.ArmR].Y + .07f, .05f), head + V(side * .04f, 0, .01f), .013f, .012f, pale);
            s.Grow(.0235f, .013f, .32f);
            s.Mottle = .1f; s.Grain = 30; s.Loose = .02f;
            s.Lump(Man.Head, head + V(0, .13f, -.02f), V(.084f, .115f, .108f));
            s.Lump(Man.Head, head + V(0, .055f, .05f), V(.05f, .075f, .05f));
            foreach (int side in Sides)
            {
                s.Limb(Man.Head, head + V(side * .014f, .135f, .088f), head + V(side * .064f, .112f, .062f), .014f, .013f);
                s.Hollow(Man.Head, head + V(side * .036f, .095f, .096f), V(.026f, .033f, .036f), 0x1a1314);
                s.Limb(Man.Head, head + V(side * .053f, .062f, .062f), head + V(side * .048f, .01f, .045f), .013f, .011f, pale);
            }
            s.Hollow(Man.Head, head + V(0, .05f, .108f), V(.011f, .017f, .016f), 0x2a2022);
            s.Hollow(Man.Head, head + V(0, -.02f, .07f), V(.036f, .03f, .05f), 0x1c0f10);
            foreach (int side in Sides) s.Limb(Man.Jaw, jaw + V(side * .046f, .005f, -.005f), jaw + V(side * .016f, -.05f, .058f), .012f, .013f, pale);
            s.Lump(Man.Jaw, jaw + V(0, -.055f, .06f), V(.022f, .017f, .018f), null, pale);
            s.Lump(Man.Jaw, jaw + V(0, -.04f, .025f), V(.03f, .012f, .035f), null, 0x5a2b2b);
            s.Grow(.0125f, .008f, .5f);
            // What still holds it: skin drawn out into strings.
            s.Hide = Hide.Skin;
            foreach (int side in Sides) for (int i = 0; i < 3; i++)
            {
                Vector3 a = head + V(side * (.048f - .006f * i), .018f, .036f + .02f * i), b = jaw + V(side * (.045f - .011f * i), -.012f - .014f * i, .004f + .02f * i);
                s.Tube(t => Vector3.Lerp(a, b, t), t => t < .5f ? (Man.Head, Man.Jaw, t) : (Man.Jaw, Man.Head, 1 - t), t => .008f - .012f * t * (1 - t), 4, 3, (t, x) => Blend(skin, 0x8a5048, 4 * t * (1 - t)), 1.6f);
            }
            Teeth(s, Man.Head, head + V(-.03f, .004f, .082f), head + V(.03f, .004f, .082f), V(0, 0, .018f), 8, .017f, .0045f, false);
            Teeth(s, Man.Jaw, jaw + V(-.02f, -.036f, .05f), jaw + V(.02f, -.036f, .05f), V(0, 0, .016f), 6, .015f, .004f, true);
            // Hair.
            s.Hide = Hide.Fur;
            for (int i = 0; i < 17; i++)
            {
                float a = -2.35f + 4.7f * i / 16 + PI, odd = Sculptor.Noise(V(i * 2.7f, 3, 1));
                float length = .5f + .22f * odd, w = .036f;
                Vector3 root = head + V(Sin(a) * .066f, .2f - .03f * Abs(Cos(a)), -.02f + Cos(a) * .082f), side = V(Cos(a), 0, -Sin(a));
                s.Sheet((u, v) => root + V(Sin(a) * (.055f * Sin(Min(1, v * 3) * 1.6f) + .03f * v), -length * v + .02f * Sin(v * 3), Cos(a) * (.055f * Sin(Min(1, v * 3) * 1.6f) + .05f * v)) + side * ((u - .5f) * w * (1.35f - v) + .02f * Sin(v * 7 + i)),
                    (u, v) => (Man.Head, Man.Chest, Min(.5f, Max(0, v - .25f))), 1, 6, (u, v) => Blend(0x3b3a38, 0x77756c, v * .7f + .15f * odd), .004f);
            }
            // The shroud, caught at the shoulders and open down the front of one arm.
            float top = s[Man.ArmR].Y;
            Gown(s, Man.Pelvis, V(0, .99f, -.01f), .1f, .35f, .015f, shroud, 6, .13f, .1f, .26f, 22, 6, flat: .9f, waist: .03f);
            s.Hide = Hide.Cloth;
            s.Sheet((u, v) =>
            {
                float a = u * 2 * PI, e = Rules.Ease(Min(1, v * 3.2f)), w = .062f + (.128f + .04f * Abs(Sin(a))) * e - .062f * Rules.Ease(Max(0, v * 1.5f - .5f)) + .009f * Cos(a * 8 + v * 5) * e;
                return V(Sin(a) * w, top + .115f - .1f * e * Abs(Sin(a)) - v * .47f, .01f - .025f * e + Cos(a) * w * .84f);
            }, (u, v) => (Man.Chest, Man.Pelvis, v < .5f ? 0 : v - .5f), 19, 6, (u, v) => Shade(shroud, 1.02f - .14f * v + .15f * Cos(u * 2 * PI * 8 + v * 3)), .006f);
            foreach (int side in Sides)
            {
                // Sleeves torn off at the elbow.
                int arm = L(Man.ArmL, side);
                Vector3 a = s[arm], b = s[arm + 1], cross = V(side * Cos(Slant), Sin(Slant), 0);
                s.Sheet((u, v) =>
                {
                    float t = u * 2 * PI, r = .068f + .045f * v + .008f * Cos(t * 5);
                    return Vector3.Lerp(a, b, v * 1.15f - .12f) + cross * Sin(t) * r * .8f + Z * Cos(t) * r - Y * .07f * v * v * (1 + Sin(t * 3)) * .5f;
                }, (u, v) => (arm, arm + 1, v > .75f ? (v - .75f) * 1.5f : 0), 10, 4, (u, v) => Shade(shroud, 1 - .25f * v + .12f * Cos(u * 2 * PI * 5)), .005f);
            }
        }

        // Whoever it was, they were told to keep a door. It carries the door
        // on one arm and the key in the other hand.
        static void Doorward(Sculptor s)
        {
            const uint iron = 0x34302c, edge = 0x4c443a, rust = 0x5e3a26, cloth = 0x4a2622; // it has stood in the wet for a long time
            Stand(s, 1.08f, .15f, .36f, .27f, .29f, .27f, .03f, .35f, .33f, .1f, V(0, -.03f, .04f));
            int door = s.Joint(Man.HandL, s[Man.HandL] + V(-.04f, -.06f, .12f)), key = s.Joint(Man.HandR, s[Man.HandR] + V(.02f, -.1f, .02f));
            float up = s[Man.ArmR].Y;
            s.Hide = Hide.Metal; s.Dye = iron; s.Belly = 0; s.Mottle = .62f; s.Grain = 7; s.Loose = .03f;
            // A cuirass with a keel, over mail.
            s.Lump(Man.Pelvis, V(0, 1.08f, 0), V(.2f, .13f, .155f), null, rust);
            s.Limb(Man.Pelvis, V(0, 1.14f, 0), V(0, 1.4f, 0), .165f, .165f, rust);
            s.Lump(Man.Chest, V(0, up - .14f, 0), V(.265f, .28f, .195f));
            s.Limb(Man.Chest, V(0, up + .02f, .15f), V(0, up - .32f, .16f), .055f, .035f, edge);
            s.Lump(Man.Chest, V(0, up + .06f, -.01f), V(.21f, .1f, .165f));
            s.Limb(Man.Chest, V(0, up + .06f, -.01f), V(0, up + .15f, 0), .105f, .085f, 0x2b2826);
            foreach (int side in Sides)
            {
                int a = L(Man.ArmL, side), t = L(Man.ThighL, side);
                // Three lames to a shoulder.
                for (int i = 0; i < 3; i++) s.Lump(a, s[a] + Vector3.Transform(V(side * .012f, .05f - .075f * i, 0), Hang(side)), V(.135f - .016f * i, .062f, .14f - .014f * i), Hang(side), i == 0 ? edge : iron);
                s.Dye = rust; Meat(s, a, s[a], s[a + 1], .085f, .08f, .068f, .4f); s.Dye = iron;
                s.Lump(a + 1, s[a + 1], V(.085f, .085f, .09f), null, edge);
                Meat(s, a + 1, s[a + 1], s[a + 2], .066f, .085f, .062f, .4f);
                s.Lump(a + 2, s[a + 2], V(.07f, .055f, .07f), Hang(side), edge);
                Meat(s, t, s[t], s[t + 1], .125f, .12f, .085f, .3f);
                s.Lump(t + 1, s[t + 1] + V(0, 0, .03f), V(.085f, .1f, .085f), null, edge);
                Meat(s, t + 1, s[t + 1], s[t + 2] + V(0, .03f, 0), .08f, .095f, .066f, .35f);
                s.Limb(t + 2, s[t + 2] + V(0, -.02f, -.05f), V(s[t + 2].X, .05f, .2f), .075f, .05f, edge);
                s.Limb(Man.Pelvis, V(side * .1f, 1.1f, .06f), V(side * .17f, .88f, .1f), .1f, .06f, rust); // tassets
            }
            s.Grow(.034f, .017f, .3f);
            foreach (int side in Sides) Hand(s, L(Man.HandL, side), side, .16f, .85f, 0x37322d, 0x37322d, 4, .2f, .75f);
            // A helm like a tower, with one slit.
            Vector3 head = s[Man.Head];
            s.Hide = Hide.Metal; s.Loose = .02f; s.Grain = 11;
            s.Limb(Man.Head, head + V(0, .02f, .01f), head + V(0, .2f, .0f), .135f, .118f);
            s.Lump(Man.Head, head + V(0, .235f, 0), V(.115f, .06f, .115f), null, edge);
            s.Limb(Man.Head, head + V(0, .27f, .1f), head + V(0, -.06f, .145f), .018f, .024f, edge);
            s.Limb(Man.Head, head + V(-.13f, .152f, .03f), head + V(.13f, .152f, .03f), .024f, .024f, edge);
            s.Limb(Man.Head, head + V(-.12f, .085f, .04f), head + V(.12f, .085f, .04f), .024f, .024f, edge);
            foreach (int side in Sides) s.Hollow(Man.Head, head + V(side * .062f, .118f, .12f), V(.052f, .014f, .06f), 0x0c0a09);
            s.Grow(.0165f, .008f, .42f);
            foreach (int side in Sides) { s.Hide = Hide.Glow; s.Ball(Man.Head, head + V(side * .048f, .119f, .088f), .0125f, Ember, 6, 4, V(1.6f, .7f, .6f)); }
            // A plume of what is left of a banner.
            s.Hide = Hide.Cloth;
            s.Sheet((u, v) => head + V((u - .5f) * (.03f + .02f * v), .3f - .4f * v * v + .03f * Sin(u * 9), -.02f - .3f * v + .1f * v * v), (u, v) => (Man.Head, Man.Chest, .4f * v), 2, 6, (u, v) => Shade(cloth, 1.1f - .4f * v), .02f);
            Gown(s, Man.Pelvis, V(0, 1.17f, .01f), .215f, .42f, .62f, cloth, 6, .09f, .32f, .04f, 19, 4, flat: .92f);
            s.Hide = Hide.Leather;
            s.Ring(Man.Pelvis, V(0, 1.17f, .0f), .2f, .024f, Quaternion.Identity, 0x3a2a1e, 15, 4);
            // The door: planks, straps, a lock, and the hinges it was torn from.
            var f = new Fittings();
            for (int i = 0; i < 5; i++) f.Plank(V((i - 2) * .163f, 0, 0), .158f, 1.42f - .05f * Abs(i - 2), .055f, i % 2 == 0 ? 0x463627u : 0x524130u);
            foreach (float y in new[] { -.46f, .44f })
            {
                f.Strip(V(0, y, .035f), .84f, .085f, .018f, 0x3f3c38);
                for (int i = 0; i < 5; i++) f.Stud(V((i - 2) * .163f, y, .048f), .021f, 0x77736a);
                f.Strip(V(-.45f, y, 0), .09f, .1f, .07f, 0x3f3c38);
            }
            f.Strip(V(.27f, -.02f, .035f), .15f, .21f, .022f, 0x57524a);
            f.Stud(V(.27f, .02f, .05f), .028f, 0x0c0a09); f.Strip(V(.27f, -.04f, .049f), .018f, .07f, .008f, 0x0c0a09);
            s.Graft(door, f, s[door]);
            // The key.
            Vector3 k = s[key];
            s.Hide = Hide.Metal;
            s.Horn(key, k + V(0, .16f, 0), k - V(0, .98f, 0), .027f, .03f, edge, iron, 8);
            foreach (float y in new[] { .1f, -.12f, -.72f, -.98f }) s.Ring(key, k + V(0, y, 0), .03f, .013f, Quaternion.Identity, edge, 8, 3);
            foreach (int side in Sides) s.Ring(key, k + V(0, .25f, side * .058f), .058f, .019f, Q(0, 0, PI / 2), edge, 10, 4);
            s.Ring(key, k + V(0, .33f, 0), .058f, .019f, Q(0, 0, PI / 2), edge, 10, 4);
            var bit = new Fittings();
            bit.Strip(V(0, -.8f, .13f), .05f, .1f, .24f, 0x453e36); bit.Strip(V(0, -.93f, .15f), .05f, .08f, .28f, 0x453e36); bit.Strip(V(0, -.865f, .22f), .05f, .1f, .07f, 0x453e36);
            s.Graft(key, bit, k);
        }

        // Somebody was cut from the rock with a cloth over the face, so that
        // nobody would have to be looked at. The rock did not agree.
        static void Sentinel(Sculptor s)
        {
            const uint stone = 0x8b8a80, moss = 0x5f6a4b, pale = 0xa7a598, dark = 0x55564f;
            Stand(s, 1.03f, .12f, .33f, .25f, .23f, .29f, .05f, .34f, .33f, .09f, V(0, -.03f, .05f));
            s.Hide = Hide.Rock; s.Dye = stone; s.Belly = dark; s.Mottle = .24f; s.Grain = 8; s.Loose = .035f; s.Rough = .004f; s.RoughGrain = 30;
            Frame(s, 1.22f, dark, pale, .135f, 1.35f, 4, false, false, .24f, .17f);
            foreach (int side in Sides) Foot(s, L(Man.FootL, side), side, .24f, .042f, dark);
            // Drapery over one shoulder, cut in deep folds.
            for (int i = 0; i < 6; i++) s.Limb(Man.Chest, V(-.2f + .026f * i, s[Man.ArmR].Y + .075f - .01f * i, .03f + .016f * i), V(.05f + .026f * i, 1.15f - .012f * i, .16f - .012f * i), .024f, .026f, i % 2 == 0 ? pale : stone);
            s.Grow(.031f, .015f, .3f);
            Vector3 head = s[Man.Head];
            s.Loose = .02f; s.Grain = 16; s.Mottle = .16f; s.Dye = pale;
            // The veil clings: the face is there, without any of its holes.
            s.Lump(Man.Head, head + V(0, .11f, -.01f), V(.1f, .118f, .122f));
            s.Lump(Man.Head, head + V(0, .035f, .055f), V(.062f, .078f, .06f));
            s.Limb(Man.Head, head + V(0, .1f, .103f), head + V(0, .05f, .122f), .012f, .017f);
            foreach (int side in Sides)
            {
                s.Limb(Man.Head, head + V(side * .014f, .108f, .1f), head + V(side * .07f, .108f, .066f), .017f, .016f);
                s.Hollow(Man.Head, head + V(side * .038f, .08f, .12f), V(.023f, .013f, .016f), 0x97958a);
                s.Limb(Man.Head, head + V(side * .085f, .19f, .03f), head + V(side * .13f, -.08f, .01f), .02f, .03f);
                s.Limb(Man.Head, head + V(side * .055f, .2f, .07f), head + V(side * .085f, -.09f, .075f), .014f, .02f, stone);
            }
            s.Limb(Man.Head, head + V(0, .2f, -.06f), head + V(0, -.1f, -.12f), .09f, .13f, stone);
            s.Grow(.0165f, .011f, .36f);
            s.Rough = 0;
            // A broken ring of rays behind it.
            for (int i = 0; i < 9; i++)
            {
                if (i == 6) continue;
                float a = -1.45f + 2.9f * i / 8, far = i == 5 ? .2f : .31f;
                Vector3 way = V(Sin(a), Cos(a), 0);
                s.Horn(Man.Head, head + V(0, .1f, -.09f) + way * .11f, head + V(0, .1f, -.1f) + way * far, .02f, .007f, stone, moss, 5);
            }
            s.Ring(Man.Head, head + V(0, .1f, -.09f), .165f, .014f, Q(PI / 2), stone, 18, 5, 1);
            Gown(s, Man.Pelvis, V(0, 1.2f, .0f), .17f, .33f, .03f, stone, 9, .12f, .03f, .06f, 28, 7, Hide.Rock, .86f);
            s.Ring(Man.Pelvis, V(0, 1.19f, 0), .168f, .026f, Q(.06f), pale, 18, 6);
            // Moss has had time.
            s.Hide = Hide.Rock; s.Dye = moss; s.Grain = 20; s.Rough = .01f; s.RoughGrain = 40;
            s.Lump(Man.Chest, V(.13f, s[Man.ArmR].Y + .075f, -.02f), V(.1f, .03f, .08f)); s.Lump(Man.Head, head + V(-.03f, .215f, -.03f), V(.07f, .022f, .07f));
            s.Lump(Man.ArmR, s[Man.ArmR] + V(.02f, .055f, -.01f), V(.05f, .024f, .055f));
            s.Grow(.024f, .012f, .45f);
        }

        // It looks like part of the hedge. Five arms lie about it with
        // their hooks down, round something red.
        internal const int Leash = 18; // where a tethered one is fastened to the other
        internal const int BriarArms = 5, BriarBones = 4;
        static void Briar(Sculptor s)
        {
            const uint bark = 0x4b3b2d, green = 0x5b6339, young = 0x77763f, thorn = 0x8d6f4a, rose = 0x8c1d26;
            int core = s.Joint(-1, 0, .3f, 0), bloom = s.Joint(core, 0, .58f, .05f);
            s.Hide = Hide.Leather; s.Mottle = .2f;
            for (int i = 0; i < BriarArms; i++)
            {
                float a = i * 2 * PI / BriarArms + .3f;
                Vector3 way = V(Sin(a), 0, Cos(a));
                int at = core;
                for (int k = 0; k < BriarBones; k++) at = s.Joint(at, V(0, .36f + .16f * Sin(k * 1.05f), 0) + way * (.12f + .47f * k));
            }
            // The knot in the middle: stems wound round one another.
            for (int i = 0; i < 6; i++)
            {
                float a = i * PI / 3, r = .24f + .04f * (i % 2), lean = .3f + .3f * (i % 3);
                Quaternion turn = Q(lean, a);
                Vector3 mid = V(0, .24f + .04f * (i % 3), 0);
                s.Tube(t => mid + Vector3.Transform(V(Sin(t * 2 * PI) * r, .06f * Sin(t * 4 * PI + i), Cos(t * 2 * PI) * r), turn), t => (core, core, 0), t => .044f + .01f * Sin(t * 13 + i), 12, 4, (t, x) => Blend(bark, green, .3f + .3f * Sin(t * 9 + i)));
            }
            for (int i = 0; i < 6; i++)
            {
                // Roots that let go of one place and take hold in the next.
                float a = i * PI / 3 + .4f, far = .5f + .1f * (i % 3);
                s.Horn(core, new[] { V(Sin(a) * .08f, .2f, Cos(a) * .08f), V(Sin(a) * .26f, .1f, Cos(a) * .26f), V(Sin(a + .2f) * far * .8f, .035f, Cos(a + .2f) * far * .8f), V(Sin(a + .5f) * far, -.03f, Cos(a + .5f) * far) }, .055f, .018f, bark, Shade(bark, .8f), 6);
            }
            s.Hide = Hide.Cloth;
            for (int i = 0; i < 20; i++)
            {
                // A litter of leaves caught in it.
                float a = i * 2.4f, high = .1f + .34f * (i % 7) / 6f, r = .25f + .05f * Sin(i * 1.7f), l = .14f + .04f * (i % 3);
                Vector3 way = V(Sin(a), .35f - .5f * (i % 3 == 0 ? 1 : 0), Cos(a)), side = V(Cos(a), .2f * Sin(i), -Sin(a)), root = V(Sin(a) * r, high, Cos(a) * r);
                s.Sheet((u, v) => root + way * (l * v) - Y * (.05f * v * v) + side * ((u - .5f) * .11f * Sin(PI * Min(1, .12f + v * .9f))) - Y * (.025f * Abs(u - .5f)), (u, v) => (core, core, 0), 2, 2,
                    (u, v) => Blend(i % 4 == 0 ? 0x74492au : green, i % 3 == 0 ? 0x8a6a34u : 0x6f7a3cu, v), .003f);
            }
            s.Hide = Hide.Leather;
            var arms = new int[BriarArms][];
            for (int i = 0; i < BriarArms; i++)
            {
                int first = 2 + i * BriarBones;
                var row = arms[i] = new[] { core, first, first + 1, first + 2, first + 3 };
                s.Vine(row, .058f, .015f, 12, 5, bark, young, .008f);
                // A second, thinner stem winds round the first.
                float turn = i;
                s.Tube(t => s.Along(row, t * .93f) + V(Sin(t * 17 + turn), Cos(t * 17 + turn), Cos(t * 17 + turn) * .4f) * (.066f - .034f * t), t => Sculptor.Held(row, t * .93f), t => .021f - .012f * t, 13, 3, (t, x) => Blend(green, young, t));
                for (int k = 0; k < 13; k++)
                {
                    float t = .1f + .88f * k / 12, a = k * 2.4f + i;
                    var (one, two, share) = Sculptor.Held(row, t);
                    Vector3 at = s.Along(row, t), next = s.Along(row, Min(1, t + .05f)), way = Vector3.Normalize(next - at + V(0, 1e-4f, 0)), out1 = Vector3.Normalize(Vector3.Cross(way, V(Sin(a), Cos(a), .3f)));
                    float size = .08f + .06f * t;
                    s.Horn(one, at + out1 * .02f, at + out1 * (.02f + size) - way * size * .55f, .015f, .001f, thorn, 0xc9b184, 3);
                    if (k % 3 != 1) continue;
                    // Leaves, already turning.
                    Vector3 leaf = at + out1 * .03f, side = Vector3.Cross(way, out1);
                    float l = .13f;
                    s.Hide = Hide.Cloth;
                    s.Sheet((u, v) => leaf + out1 * (l * v) + Y * (.05f * Sin(v * 2.5f)) + side * ((u - .5f) * .1f * Sin(PI * Min(1, .12f + v * .9f))) + Y * (-.03f * Abs(u - .5f)), (u, v) => (one, one, 0), 2, 2, (u, v) => Blend(green, k % 2 == 0 ? 0x8a5a2cu : 0x6f7a3cu, v), .003f);
                    s.Hide = Hide.Leather;
                }
                // The hook that does the harm.
                Vector3 tip = s[row[4]], back = Vector3.Normalize(tip - s[row[3]]);
                s.Horn(row[4], new[] { tip - back * .02f, tip + back * .1f + Y * .03f, tip + back * .17f - Y * .03f, tip + back * .15f - Y * .12f }, .02f, .002f, thorn, 0xd9c496, 6);
            }
            // The flower, with something wet in it.
            Vector3 heart = s[bloom];
            s.Hide = Hide.Skin;
            for (int ring = 0; ring < 3; ring++) for (int i = 0; i < 5; i++)
            {
                float a = i * 2 * PI / 5 + ring * .63f, open = .38f + .42f * ring, size = .1f + .035f * ring;
                Vector3 way = V(Sin(a), 0, Cos(a)), side = V(Cos(a), 0, -Sin(a));
                s.Sheet((u, v) => heart + way * (size * v * Sin(open) * 1.6f + .012f) + Y * (size * v * Cos(open) - .05f * v * v * ring) + side * ((u - .5f) * size * 1.35f * Sin(PI * Min(1, .18f + v * .74f))) + way * (-.05f * Abs(u - .5f) * v),
                    (u, v) => (bloom, bloom, 0), 3, 2, (u, v) => Blend(Shade(rose, .55f), Shade(rose, 1.25f), v), .004f);
            }
            s.Hide = Hide.Wet;
            s.Ball(bloom, heart + Y * .03f, .034f, 0x2a0a0c, 9, 6);
            s.Hide = Hide.Leather;
            s.Limb(core, V(0, .3f, 0), heart, .05f, .035f, green);
            s.Grow(.03f, .01f, .6f);
        }

        // Its wings carry two eyes that see nothing. The real ones only see light.
        internal static class Wing { public const int Head = 1, Tail = 2, FrontL = 3, OuterL = 4, HindL = 5, FrontR = 6, OuterR = 7, HindR = 8; }
        static void Moth(Sculptor s)
        {
            const uint fur = 0x8a7d69, light = 0xc7b696, dusk = 0x4a4038, eye = 0xc99a3f;
            int body = s.Joint(-1, 0, 0, 0);
            s.Joint(body, 0, .035f, .13f); s.Joint(body, 0, -.02f, -.12f);
            foreach (int side in Sides)
            {
                int front = s.Joint(body, side * .055f, .05f, .05f);
                s.Joint(front, side * .36f, .07f, .1f);
                s.Joint(body, side * .055f, .035f, -.05f);
            }
            s.Hide = Hide.Fur; s.Flow = -Z; s.Dye = fur; s.Belly = light; s.Mottle = .24f; s.Grain = 32; s.Loose = .03f; s.Rough = .006f; s.RoughGrain = 60;
            s.Lump(body, V(0, 0, 0), V(.078f, .076f, .115f)); s.Lump(body, V(0, .03f, .07f), V(.082f, .062f, .05f), null, light);
            s.Lump(Wing.Head, V(0, .03f, .155f), V(.05f, .046f, .048f), null, light);
            for (int i = 0; i < 5; i++) s.Lump(Wing.Tail, V(0, -.02f - .012f * i, -.13f - .06f * i), V(.062f - .008f * i, .058f - .008f * i, .044f), null, i % 2 == 0 ? fur : light);
            s.Grow(.0145f, .008f, .45f);
            s.Hide = Hide.Wet;
            foreach (int side in Sides) s.Ball(Wing.Head, V(side * .036f, .038f, .178f), .021f, 0x2a1708, 9, 6);
            s.Hide = Hide.Leather;
            foreach (int side in Sides) for (int i = 0; i < 3; i++)
            {
                Vector3 a = V(side * .04f, -.05f, .06f - .05f * i), b = a + V(side * .09f, -.05f, .03f - .03f * i), c = b + V(side * .02f, -.14f, -.02f);
                s.Horn(body, new[] { a, b, c }, .009f, .003f, dusk, dusk, 4);
            }
            s.Horn(Wing.Head, new[] { V(0, .0f, .19f), V(0, -.05f, .22f), V(0, -.09f, .19f), V(0, -.07f, .165f) }, .006f, .003f, dusk, dusk, 4);
            // Antennae like feathers.
            s.Hide = Hide.Fur;
            foreach (int side in Sides)
                s.Sheet((u, v) => V(side * (.02f + .15f * v), .07f + .15f * v - .06f * v * v, .18f + .12f * v) + V(side * -.6f, .5f, .4f) * ((u - .5f) * .1f * Sin(PI * Min(1, .1f + .85f * v)) * (.7f + .3f * Cos(v * 50))), (u, v) => (Wing.Head, Wing.Head, 0), 2, 9, (u, v) => u == .5f ? dusk : light, .003f);
            foreach (int side in Sides)
            {
                int inner = side < 0 ? Wing.FrontL : Wing.FrontR, outer = inner + 1, hind = inner + 2;
                uint Pattern(float r, float a, bool lower)
                {
                    // Bands across the wing, a dark rim, and the false eye.
                    float spot = (V(r, a, 0) - V(.58f, lower ? .5f : .46f, 0)).Length();
                    if (spot < .05f) return 0x140d0a;
                    if (spot < .105f) return eye;
                    if (spot < .14f) return 0x1d1512;
                    float band = Sin(r * 15 + 1.2f * Sin(a * 6));
                    return Shade(Blend(Blend(fur, light, .5f + .5f * band), dusk, Pow(Rules.Clamp(r * 1.15f - .1f, 0, 1), 5)), .92f + .1f * Cos(a * 40));
                }
                s.Sheet((u, v) =>
                {
                    float a = -.32f + 1.42f * u, edge = 1 - .2f * Pow(u, 2) + .1f * Sin(u * PI) - .02f * Cos(u * 44), r = .68f * v * edge;
                    return V(side * (.05f + Cos(a) * r), .055f + .03f * Sin(v * 3), .055f + .16f * v * (1 - u) - Sin(a) * r * .8f + .1f * v);
                }, (u, v) => v < .3f ? (inner, inner, 0) : v < .55f ? (inner, outer, (v - .3f) * 2) : (outer, inner, Max(0, .5f - (v - .55f) * 2)), 14, 9, (u, v) => Pattern(v, u, false), .003f);
                s.Sheet((u, v) =>
                {
                    float a = .5f + 1.25f * u, r = .47f * v * (1 - .1f * Cos(u * 38) * .4f + .12f * u);
                    return V(side * (.05f + Cos(a) * r), .035f - .03f * v, -.04f - Sin(a) * r);
                }, (u, v) => (hind, hind, 0), 11, 7, (u, v) => Pattern(v * .95f, u, true), .003f);
            }
        }

        static void Rat(Sculptor s)
        {
            const uint coat = 0x4d443b, pink = 0x9c6f63;
            Crouch(s, .135f, .15f, .19f, .04f, .046f, V(0, .005f, .055f), V(0, .0f, .06f), V(0, -.016f, .018f), .014f, V(0, -.03f, -.13f));
            int end = s.Joint(Cat.Tip, 0, .06f, -.42f);
            s.Hide = Hide.Fur; s.Flow = V(0, -.3f, -1); s.Dye = coat; s.Belly = 0x6d6153; s.Mottle = .3f; s.Grain = 45; s.Loose = .02f; s.Rough = .003f; s.RoughGrain = 90;
            s.Lump(Cat.Chest, V(0, .125f, .08f), V(.056f, .06f, .075f));
            s.Limb(Cat.Chest, V(0, .13f, .04f), V(0, .14f, 0), .058f, .06f);
            s.Lump(Cat.Hips, V(0, .135f, -.07f), V(.07f, .075f, .085f));
            s.Limb(Cat.Neck, s[Cat.Neck] - V(0, 0, .03f), s[Cat.Head], .042f, .034f);
            s.Lump(Cat.Head, s[Cat.Head] + V(0, .005f, .01f), V(.033f, .031f, .04f));
            s.Limb(Cat.Head, s[Cat.Head] + V(0, 0, .03f), s[Cat.Head] + V(0, -.007f, .078f), .024f, .011f);
            s.Limb(Cat.Jaw, s[Cat.Jaw], s[Cat.Jaw] + V(0, -.004f, .036f), .013f, .008f, pink);
            foreach (int side in Sides)
            {
                int f = side < 0 ? Cat.FrontL : Cat.FrontR, h = side < 0 ? Cat.HindL : Cat.HindR;
                Meat(s, f, s[f], s[f + 1], .02f, .017f, .011f); Meat(s, f + 1, s[f + 1], s[f + 2], .011f, .011f, .007f, .3f, default, pink);
                Meat(s, h, s[h], s[h + 1], .034f, .032f, .014f); Meat(s, h + 1, s[h + 1], s[h + 2], .013f, .012f, .008f, .3f, V(0, 0, -.006f), pink);
            }
            s.Grow(.0098f, .008f, .42f);
            s.Hide = Hide.Skin;
            foreach (int side in Sides)
            {
                foreach (int p in new[] { side < 0 ? Cat.FrontL + 2 : Cat.FrontR + 2, side < 0 ? Cat.HindL + 2 : Cat.HindR + 2 })
                    for (int k = -1; k < 2; k++) s.Horn(p, s[p] + V(k * .004f, -.004f, 0), s[p] + V(k * .012f, -.011f, .034f), .0055f, .0015f, pink, Claw, 4);
                Vector3 e = s[Cat.Head] + V(side * .024f, .022f, -.006f);
                s.Sheet((u, v) => e + V(side * (.022f * v + .012f * Sin(PI * v) * (u - .5f) * 2), .036f * v + .004f, (u - .5f) * .036f * Sin(PI * (.16f + .7f * v)) - .006f * v), (u, v) => (Cat.Head, Cat.Head, 0), 3, 3, (u, v) => Shade(pink, .75f + .3f * v), .003f);
                s.Hide = Hide.Wet;
                s.Ball(Cat.Head, s[Cat.Head] + V(side * .024f, .013f, .034f), .0068f, 0x120a08, 7, 5);
                s.Hide = Hide.Skin;
                for (int i = 0; i < 3; i++) s.Horn(Cat.Head, s[Cat.Head] + V(side * .01f, -.004f, .068f), s[Cat.Head] + V(side * .06f, .012f - .013f * i, .055f + .01f * i), .0009f, .0004f, 0x9a917f, 0, 3);
            }
            s.Ball(Cat.Head, s[Cat.Head] + V(0, -.005f, .088f), .006f, pink, 6, 4);
            s.Vine(new[] { Cat.Tail, Cat.Tip, end }, .011f, .002f, 14, 5, pink, 0x7a5a50);
            Teeth(s, Cat.Head, s[Cat.Head] + V(-.004f, -.012f, .08f), s[Cat.Head] + V(.004f, -.012f, .08f), default, 2, .015f, .003f, false, 0xd8b56a, 0);
        }
    }
}
