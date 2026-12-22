using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    internal static partial class FoesForms
    {
        // The one that follows. Long in the leg and deep in the chest, with
        // somebody else's skull for a face. Every time it has been driven off
        // it has kept what drove it.
        internal const int Shafts = Cat.Extra;
        static void Hunter(Sculptor s)
        {
            const uint coat = 0x2f2a28, bone = 0xc3b594, raw = 0x5a2c27, horn = 0x4a3d30;
            Crouch(s, 1.02f, .9f, .98f, .165f, .13f, V(0, .1f, .22f), V(0, .1f, .25f), V(0, -.055f, .045f), .065f, V(0, -.12f, -.4f));
            float half = .49f;
            s.Joint(Cat.Chest, .12f, 1.1f, .32f); s.Joint(Cat.Hips, -.1f, 1.02f, -.3f); s.Joint(Cat.Chest, -.13f, 1.0f, .12f);
            s.Hide = Hide.Fur; s.Flow = V(0, -.55f, -1); s.Dye = coat; s.Belly = 0x3d342e; s.Mottle = .3f; s.Grain = 9; s.Loose = .06f;
            s.Lump(Cat.Chest, V(0, .87f, half - .05f), V(.19f, .28f, .28f));
            s.Lump(Cat.Chest, V(0, .72f, half + .02f), V(.11f, .12f, .18f));
            s.Lump(Cat.Chest, V(0, 1.06f, half - .1f), V(.13f, .1f, .22f));
            s.Limb(Cat.Chest, V(0, .92f, half - .2f), V(0, .93f, 0), .165f, .11f);
            s.Limb(Cat.Hips, V(0, .93f, 0), V(0, .91f, -half + .1f), .108f, .115f);
            s.Lump(Cat.Hips, V(0, .89f, -half - .03f), V(.135f, .14f, .17f));
            for (int i = 0; i < 7; i++) foreach (int side in Sides)
                s.Limb(i < 5 ? Cat.Chest : Cat.Hips, V(side * .07f, 1.07f - .012f * i, half - .1f - i * .085f), V(side * (.165f - .012f * i), .8f + .012f * i, half - .14f - i * .08f), .015f, .018f, 0x413833);
            s.Limb(Cat.Neck, s[Cat.Neck] - V(0, .1f, .16f), s[Cat.Head] - V(0, .03f, .05f), .15f, .095f);
            s.Limb(Cat.Tail, s[Cat.Tail], s[Cat.Tip], .042f, .028f);
            s.Limb(Cat.Tip, s[Cat.Tip], s[Cat.Tip] + V(0, -.1f, -.36f), .028f, .008f);
            foreach (int side in Sides)
            {
                int f = side < 0 ? Cat.FrontL : Cat.FrontR, h = side < 0 ? Cat.HindL : Cat.HindR;
                s.Lump(f, s[f] + V(-side * .015f, .06f, -.02f), V(.07f, .17f, .115f), Q(.25f));
                Meat(s, f, s[f], s[f + 1], .08f, .068f, .042f);
                Meat(s, f + 1, s[f + 1], s[f + 2], .043f, .046f, .027f, .2f);
                s.Lump(h, s[h] + V(-side * .01f, 0, .01f), V(.08f, .18f, .14f), Q(-.2f));
                Meat(s, h, s[h], s[h + 1], .095f, .08f, .045f);
                Meat(s, h + 1, s[h + 1], s[h + 2], .046f, .048f, .028f, .2f, V(0, 0, -.02f));
                foreach (int p in new[] { f + 2, h + 2 })
                {
                    s.Lump(p, s[p] + V(0, -.02f, .045f), V(.055f, .036f, .075f));
                    for (int k = -1; k < 2; k++)
                    {
                        s.Limb(p, s[p] + V(k * .026f, -.024f, .08f), s[p] + V(k * .034f, -.036f, .15f), .022f, .016f);
                        Nail(s, p, s[p] + V(k * .034f, -.036f, .15f), s[p] + V(k * .038f, -.062f, .225f), .015f, Claw);
                    }
                }
            }
            s.Grow(.034f, .024f, .3f);
            // The mane: locks that lie one over another, thick at the root and
            // drawn out to nothing.
            for (int i = 0; i < 68; i++)
            {
                float t = i / 4 / 16f, across = (i % 4 - 1.5f) * .66f + .24f * Sin(i * 2.1f), length = .43f - .13f * t + .08f * Sin(i * 1.3f), rise = .015f + (.07f + .03f * Sin(i * 3.7f)) * (1 - t), thick = .034f + .006f * Sin(i * 5.3f);
                Vector3 back = t < .45f ? Vector3.Lerp(s[Cat.Head] + V(0, .05f, -.06f), s[Cat.Neck] + V(0, .05f, -.03f), t / .45f) : Vector3.Lerp(s[Cat.Neck] + V(0, .05f, -.03f), V(0, 1.12f, .1f), (t - .45f) / .55f);
                Vector3 root = back + V(across * .075f, -.055f * Abs(across), 0), fall = Vector3.Normalize(V(across * .7f, -.25f - .55f * Abs(across), -.8f)), side = Vector3.Normalize(Vector3.Cross(fall, Y));
                int by = t < .2f ? Cat.Head : t < .5f ? Cat.Neck : Cat.Chest, next = by == Cat.Neck ? Cat.Chest : Cat.Neck;
                float shade = .86f + .2f * Sin(i * 4.1f);
                s.Tube(v => root + fall * (length * v) + Y * (rise * Sin(v * 2.6f) - (.1f + .03f * t) * v * v) + side * (.03f * Sin(v * 3 + i)), v => (by, next, .3f * v), v => .001f + thick * (1 - v * v), 4, 4,
                       (v, a) => Shade(Blend(0x1f1b1a, 0x5b4c3e, v * v), shade), .42f, side);
            }
            // The mask. It does not quite fit.
            Vector3 head = s[Cat.Head];
            s.Hide = Hide.Rock; s.Dye = bone; s.Belly = 0; s.Mottle = .2f; s.Grain = 20; s.Loose = .02f;
            s.Lump(Cat.Head, head + V(0, .055f, .0f), V(.095f, .085f, .12f));
            s.Limb(Cat.Head, head + V(0, .035f, .08f), head + V(0, -.02f, .33f), .068f, .036f);
            s.Limb(Cat.Head, head + V(0, .1f, .02f), head + V(0, .015f, .3f), .03f, .018f, 0xd8ccac);
            foreach (int side in Sides)
            {
                s.Lump(Cat.Head, head + V(side * .075f, .015f, .06f), V(.032f, .028f, .085f), Q(0, side * -.22f));
                s.Limb(Cat.Head, head + V(side * .03f, .105f, .09f), head + V(side * .092f, .085f, .035f), .022f, .02f);
                s.Hollow(Cat.Head, head + V(side * .068f, .057f, .1f), V(.031f, .029f, .036f), 0x14100f);
                s.Hollow(Cat.Head, head + V(side * .02f, .012f, .33f), V(.012f, .018f, .035f), 0x14100f);
                s.Hollow(Cat.Head, head + V(side * .062f, -.02f, .15f), V(.014f, .012f, .07f), 0x2a1c18);
            }
            s.Hollow(Cat.Head, head + V(.034f, .1f, .13f), V(.004f, .03f, .06f), 0x241a16, Q(0, .5f)); // the crack
            s.Hide = Hide.Leather; s.Dye = raw;
            s.Limb(Cat.Jaw, s[Cat.Jaw], s[Cat.Jaw] + V(0, -.03f, .235f), .047f, .026f);
            foreach (int side in Sides) s.Limb(Cat.Head, head + V(side * .078f, .05f, -.04f), s[Cat.Jaw] + V(side * .045f, -.005f, .05f), .03f, .026f, raw);
            s.Grow(.0185f, .012f, .4f);
            foreach (int side in Sides)
            {
                Teeth(s, Cat.Head, head + V(side * .052f, -.026f, .13f), head + V(side * .026f, -.05f, .32f), default, 7, .042f, .009f, false);
                Teeth(s, Cat.Jaw, s[Cat.Jaw] + V(side * .034f, .015f, .08f), s[Cat.Jaw] + V(side * .018f, -.005f, .23f), default, 6, .034f, .0075f, true);
                s.Hide = Hide.Rock;
                s.Horn(Cat.Head, head + V(side * .02f, -.04f, .335f), head + V(side * .026f, -.135f, .345f), .012f, .0015f, Tooth, 0xefe8d2, 5, V(0, 0, .02f));
                // Horns that sweep back over its shoulders.
                Vector3 root = head + V(side * .055f, .085f, -.02f);
                s.Hide = Hide.Leather;
                s.Tube(t => root + V(side * (.05f + .28f * t - .12f * t * t), .02f + .26f * Sin(t * 2.1f), -.06f - .42f * t), t => (Cat.Head, Cat.Head, 0), t => (.034f - .03f * t) * (1 + .1f * Cos(t * 80)), 20, 7, (t, a) => Blend(horn, 0x8c7c60, t));
                // Nothing in the socket but the dark, and a wet eye that the lamp finds.
                s.Ball(Cat.Head, head + V(side * .041f, .057f, .099f), .027f, 0x130e0c, 10, 6);
                s.Hide = Hide.Wet;
                s.Ball(Cat.Head, head + V(side * .0585f, .057f, .101f), .0152f, 0x1c0e09, 10, 7);
            }
            // What has been left in it.
            var stuck = new (Vector3 Way, float Long)[] { (V(.35f, 1, -.35f), .42f), (V(-.5f, 1, -.1f), .3f), (V(-.95f, .55f, .1f), .36f) };
            for (int i = 0; i < 3; i++)
            {
                int joint = Shafts + i;
                Vector3 at = s[joint], way = Vector3.Normalize(stuck[i].Way);
                s.Hide = Hide.Leather;
                s.Horn(joint, at - way * .06f, at + way * stuck[i].Long, .0135f, .012f, 0x7a5f3f, 0x9a7d55, 6);
                s.Horn(joint, at + way * stuck[i].Long, at + way * (stuck[i].Long + .05f), .012f, .002f, 0xb99c70, 0xd2b88a, 5);
                s.Hide = Hide.Wet;
                s.Ball(joint, at - way * .01f, .04f, 0x46100f, 8, 5, V(1, .5f, 1.4f));
            }
        }

        // Blind, and as long as a man and a half. It rests on the bottom with
        // only its back out of the water.
        internal const int EelBones = 10;
        static void Lurker(Sculptor s)
        {
            const uint back = 0x3a4137, belly = 0xa39a7c, fin = 0x6b5a45, gill = 0x9a3a34;
            var row = new int[EelBones];
            for (int i = 0; i < EelBones; i++) row[i] = s.Joint(i - 1, 0, 0, -1.8f + .2f * i);
            int jaw = s.Joint(EelBones - 1, 0, -.045f, .03f);
            Vector3 head = s[EelBones - 1];
            float Girth(float t) => .022f + .125f * Pow(Sin(PI * Min(1, .06f + t * .72f)), .8f) * (t < .85f ? 1 : 1 - (t - .85f) * 1.3f);
            s.Hide = Hide.Wet;
            s.Tube(t => s.Along(row, t), t => Sculptor.Held(row, t), Girth, 26, 11, (t, a) =>
            {
                // Dark above, pale below, and spotted between.
                float up = Sin(a), spot = Sculptor.Noise(V(t * 34, a * 1.6f, 3)) + .5f * Sculptor.Noise(V(t * 70, a * 3.2f, 9));
                return Shade(Blend(back, belly, Rules.Clamp(.5f - up * 1.3f, 0, 1)), 1 + .28f * spot);
            }, .86f, X);
            s.Dye = back; s.Belly = belly; s.Mottle = .22f; s.Grain = 26; s.Loose = .03f;
            // Mostly mouth.
            s.Lump(EelBones - 1, head + V(0, .025f, .02f), V(.128f, .1f, .15f));
            s.Limb(EelBones - 1, head + V(0, .025f, .1f), head + V(0, .008f, .4f), .098f, .055f);
            foreach (int side in Sides)
            {
                s.Lump(EelBones - 1, head + V(side * .074f, .055f, .16f), V(.034f, .03f, .06f));
                s.Hollow(EelBones - 1, head + V(side * .034f, .045f, .435f), V(.012f, .012f, .024f), 0x1a1a16);
            }
            s.Hollow(EelBones - 1, head + V(0, -.045f, .27f), V(.074f, .03f, .21f), 0x5c2320);
            s.Limb(jaw, s[jaw], s[jaw] + V(0, -.02f, .38f), .082f, .04f, belly);
            s.Hollow(jaw, s[jaw] + V(0, .046f, .23f), V(.06f, .04f, .17f), 0x5c2320);
            s.Grow(.0185f, .012f, .42f);
            foreach (int side in Sides)
            {
                Teeth(s, EelBones - 1, head + V(side * .068f, -.02f, .13f), head + V(side * .03f, -.028f, .435f), default, 9, .075f, .0085f, false, 0xcfc9ae, .6f);
                Teeth(s, jaw, s[jaw] + V(side * .056f, .01f, .12f), s[jaw] + V(side * .022f, .002f, .4f), default, 8, .085f, .0085f, true, 0xcfc9ae, .6f);
                s.Hide = Hide.Wet;
                s.Ball(EelBones - 1, head + V(side * .096f, .064f, .168f), .019f, 0xbfc4b4, 8, 5);
                // Gills that stand open like red leaves.
                s.Hide = Hide.Skin;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 root = head + V(side * .11f, .04f - .045f * i, -.07f - .035f * i), way = V(side * (.9f - .1f * i), .7f - .7f * i, -.8f);
                    s.Sheet((u, v) => root + Vector3.Normalize(way) * (.24f * v) + V(0, side * .3f, .6f) * ((u - .5f) * .11f * Sin(PI * Min(1, .15f + .8f * v)) * (1 + .3f * Cos(v * 40))), (u, v) => (EelBones - 1, EelBones - 1, 0), 2, 6, (u, v) => Shade(gill, 1.15f - .5f * v + .2f * Cos(v * 40)), .003f);
                }
            }
            // One fin from the neck to the tip of the tail and round it.
            s.Hide = Hide.Skin;
            s.Sheet((u, v) =>
            {
                float t = u * .86f;
                Vector3 at = s.Along(row, t);
                return at + V(.012f * Sin(u * 60), Girth(t) * .78f + v * (.04f + .11f * Sin(PI * Min(1, .1f + u))) * (1 - .22f * Abs(Sin(u * 58))), -.05f * v);
            }, (u, v) => Sculptor.Held(row, u * .86f), 34, 2, (u, v) => Blend(back, fin, v * (.8f + .3f * Cos(u * 116))), .004f);
        }

        // Plates like slate and six legs. On a wall it is one more dark stone.
        internal static class Bug { public const int Body = 0, Head = 1, Rear = 2, Legs = 3, FangL = 21, FangR = 22; }
        static void Crawler(Sculptor s)
        {
            const uint shell = 0x453f45, rim = 0x7c6c5c, under = 0x8a6a55, dark = 0x2a2529;
            s.Joint(-1, 0, .33f, 0); s.Joint(0, 0, .33f, .2f); s.Joint(0, 0, .36f, -.14f);
            for (int i = 0; i < 6; i++)
            {
                int side = i % 2 == 0 ? -1 : 1; float z = .13f - .13f * (i / 2), turn = .55f - .55f * (i / 2);
                Vector3 way = V(side * Cos(turn), 0, Sin(turn)), hip = V(side * .13f, .33f, z);
                int a = s.Joint(Bug.Body, hip); s.Joint(a, hip + way * .3f + Y * .24f); s.Joint(a + 1, hip + way * .56f - Y * .32f);
            }
            foreach (int side in Sides) s.Joint(Bug.Head, side * .05f, .3f, .31f);
            s.Hide = Hide.Leather; s.Dye = shell; s.Belly = under; s.Mottle = .3f; s.Grain = 13; s.Loose = .02f; s.Rough = .004f; s.RoughGrain = 34;
            s.Lump(Bug.Body, V(0, .32f, .01f), V(.155f, .085f, .19f), null, under);
            for (int i = 0; i < 3; i++) s.Lump(Bug.Body, V(0, .372f - .006f * i, .12f - .085f * i), V(.17f + .008f * i, .058f, .075f), Q(-.22f), i == 1 ? shell : 0x504a4e);
            for (int i = 0; i < 5; i++) s.Lump(Bug.Rear, V(0, .372f - .022f * i, -.2f - .085f * i), V(.18f - .024f * i, .098f - .012f * i, .072f), Q(-.3f), i % 2 == 0 ? shell : 0x55494a);
            foreach (int side in Sides) for (int i = 0; i < 4; i++) s.Limb(Bug.Rear, V(side * (.15f - .02f * i), .35f - .02f * i, -.2f - .085f * i), V(side * (.24f - .02f * i), .37f - .02f * i, -.28f - .09f * i), .018f, .004f, rim);
            s.Lump(Bug.Head, V(0, .335f, .25f), V(.095f, .062f, .08f));
            s.Lump(Bug.Head, V(0, .365f, .24f), V(.105f, .035f, .07f), Q(.15f), 0x55494a);
            s.Grow(.0225f, .011f, .4f);
            s.Rough = 0;
            for (int i = 0; i < 6; i++)
            {
                int a = Bug.Legs + i * 3;
                Vector3 hip = s[a], knee = s[a + 1], tip = s[a + 2], way = Vector3.Normalize(V(knee.X - hip.X, 0, knee.Z - hip.Z));
                s.Hide = Hide.Leather;
                s.Tube(t => Vector3.Lerp(hip, knee, t) + Y * (.05f * Sin(PI * t)), t => (a, a, 0), t => .034f + .012f * Sin(PI * t) - .008f * t, 6, 6, (t, x) => Blend(under, shell, t * 2));
                s.Tube(t => Vector3.Lerp(knee, tip, t) + way * (.055f * Sin(PI * t)), t => (a + 1, a + 1, 0), t => Mix(.032f, .003f, t) + .012f * Sin(PI * Min(1, t * 2)), 7, 6, (t, x) => Blend(shell, dark, t));
                s.Ball(a + 1, knee, .036f, rim, 7, 5);
                for (int k = 0; k < 3; k++) { Vector3 at = Vector3.Lerp(knee, tip, .2f + .22f * k) + way * .06f; s.Horn(a + 1, at, at + way * .05f + Y * .02f, .009f, .001f, rim, Tooth, 4); }
            }
            foreach (int side in Sides)
            {
                int fang = side < 0 ? Bug.FangL : Bug.FangR;
                Vector3 r = s[fang];
                s.Hide = Hide.Leather;
                s.Horn(fang, new[] { r, r + V(side * .05f, -.01f, .06f), r + V(side * .045f, -.03f, .13f), r + V(side * -.012f, -.045f, .17f) }, .021f, .002f, rim, dark, 6);
                s.Horn(Bug.Head, new[] { V(side * .04f, .38f, .3f), V(side * .12f, .46f, .42f), V(side * .22f, .43f, .56f) }, .007f, .002f, dark, dark, 4);
                s.Hide = Hide.Wet;
                for (int i = 0; i < 3; i++) s.Ball(Bug.Head, V(side * (.03f + .024f * i), .365f - .006f * i, .312f - .013f * i), .0135f - .002f * i, 0xa8d8c0, 7, 5);
            }

            static float Mix(float a, float b, float t) => a + (b - a) * t;
        }

        // Something the fever grew. Every pore of it is a mouth.
        internal const int SacLegs = 5;
        static void FeverSac(Sculptor s)
        {
            const uint skin = 0xa08c78, vein = 0x7d3f49, root = 0x5a4a44;
            int sac = s.Joint(-1, 0, .5f, 0), crown = s.Joint(sac, 0, .82f, 0);
            for (int i = 0; i < SacLegs; i++)
            {
                float a = i * 2 * PI / SacLegs;
                int hip = s.Joint(sac, Sin(a) * .16f, .3f, Cos(a) * .16f);
                s.Joint(hip, Sin(a) * .36f, .03f, Cos(a) * .36f);
            }
            s.Hide = Hide.Skin; s.Dye = skin; s.Belly = vein; s.Mottle = .26f; s.Grain = 12; s.Loose = .05f; s.Rough = .008f; s.RoughGrain = 16;
            s.Lump(sac, V(0, .53f, 0), V(.27f, .3f, .26f));
            for (int i = 0; i < 7; i++) { float a = i * 2.4f, y = .36f + .065f * i; s.Lump(sac, V(Sin(a) * .19f, y, Cos(a) * .19f), .115f + .02f * (i % 3), i % 2 == 0 ? skin : 0xa9917c); }
            s.Lump(crown, V(.03f, .84f, .02f), V(.12f, .11f, .12f)); s.Lump(crown, V(-.07f, .9f, -.03f), V(.07f, .08f, .07f)); s.Lump(crown, V(.08f, .93f, .03f), V(.05f, .06f, .05f));
            var pores = new (Vector3 At, float R, int By)[11];
            for (int i = 0; i < pores.Length; i++)
            {
                float a = i * 2.4f + .4f, y = .4f + .052f * i; bool top = i > 8;
                Vector3 way = Vector3.Normalize(V(Sin(a), (y - .55f) * 2.2f, Cos(a)));
                pores[i] = (s.Out(V(0, .55f, 0), way), .036f + .013f * (i % 3), top ? crown : sac);
                s.Lump(pores[i].By, pores[i].At, pores[i].R * 1.35f, 0xb08a78);
                s.Hollow(pores[i].By, pores[i].At + way * pores[i].R * 1.2f, new Vector3(pores[i].R), 0x5a2a2c);
            }
            s.Grow(.0265f, .02f, .36f);
            s.Rough = 0;
            foreach (var pore in pores)
            {
                Vector3 way = Vector3.Normalize(pore.At - V(0, .55f, 0));
                s.Hide = Hide.Glow;
                s.Ball(pore.By, pore.At + way * pore.R * .2f, pore.R * .6f, 0x8f8a3c, 7, 5);
            }
            // Veins that stand out when it fills.
            s.Hide = Hide.Skin;
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.26f + .5f;
                s.Tube(t => { float y = .28f + .5f * t, r = .3f * Sqrt(Max(.05f, 1 - Pow((y - .53f) / .34f, 2))) + .012f; float b = a + .35f * Sin(t * 5 + i); return V(Sin(b) * r, y, Cos(b) * r); }, t => (sac, sac, 0), t => .012f * (1.1f - t), 10, 4, (t, x) => vein);
            }
            s.Hide = Hide.Leather;
            for (int i = 0; i < SacLegs; i++)
            {
                int hip = 2 + i * 2;
                var row = new[] { hip, hip + 1 };
                Vector3 a = s[hip], c = s[hip + 1], way = Vector3.Normalize(V(c.X, 0, c.Z));
                s.Tube(t => Vector3.Lerp(a, c, t) + way * (.06f * Sin(PI * t)), t => t < .5f ? (hip, hip + 1, t) : (hip + 1, hip, 1 - t), t => .06f - .035f * t + .012f * Cos(t * 22), 8, 6, (t, x) => Blend(vein, root, t * 1.4f));
                for (int k = -1; k < 2; k++) s.Horn(hip + 1, c, c + Vector3.Transform(way, Q(0, k * .7f)) * .13f - Y * .025f, .022f, .003f, root, root, 4);
            }
        }

        // The boards are real. So was whoever reached into it.
        internal static class Box { public const int Lid = 1, Tongue = 2, Bones = 4, Arms = 6; }
        static void FalseCoffer(Sculptor s)
        {
            const uint skin = 0x9d8f80, dark = 0x5b4840, gum = 0x7a2f33, tongue = 0x96404a;
            s.Joint(-1, 0, 0, 0); s.Joint(0, 0, Fittings.CasketRim, Fittings.CasketBack);
            for (int i = 0; i < Box.Bones; i++) s.Joint(i == 0 ? 0 : 1 + i, 0, .22f + .03f * i, -.14f + .1f * i);
            for (int i = 0; i < 4; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, end = i < 2 ? 1 : -1;
                int a = s.Joint(0, side * .34f, .09f, end * .16f); s.Joint(a, side * .62f, .3f, end * .24f); s.Joint(a + 1, side * .7f, .035f, end * .34f);
            }
            s.Graft(0, Fittings.Casket(SpotKind.Chest, false), default, true);
            s.Graft(Box.Lid, Fittings.Casket(SpotKind.Chest, true), s[Box.Lid], true);
            // A wet mouth lines it, back to front.
            s.Hide = Hide.Wet;
            float rim = Fittings.CasketRim;
            s.Sheet((u, v) => V((u - .5f) * .8f, rim - .015f - .2f * Sin(PI * v) * Sin(PI * Min(1, .15f + u * .7f)) - .02f * Cos(u * 25), -.21f + .42f * v), (u, v) => (0, 0, 0), 10, 6, (u, v) => Shade(gum, .55f + .5f * Abs(v - .5f) * 2), .004f);
            s.Sheet((u, v) => V((u - .5f) * .84f, rim - .006f - .045f * Sin(PI * v) * Sin(PI * u) - .012f * Cos(v * 31), -.24f + .48f * v), (u, v) => (Box.Lid, Box.Lid, 0), 8, 8, (u, v) => Shade(gum, .7f + .3f * Cos(v * 31)), .004f);
            foreach (int side in Sides)
            {
                Teeth(s, 0, V(-.41f, rim - .03f, side * .225f), V(.41f, rim - .03f, side * .225f), default, 13, .13f, .024f, true, Tooth, .55f);
                Teeth(s, 0, V(side * .41f, rim - .03f, -.18f), V(side * .41f, rim - .03f, .18f), default, 6, .085f, .018f, true, Tooth, .55f);
            }
            Teeth(s, Box.Lid, V(-.4f, rim + .03f, .205f), V(.4f, rim + .03f, .205f), default, 11, .15f, .026f, false, Tooth, .5f);
            foreach (int side in Sides) Teeth(s, Box.Lid, V(side * .39f, rim + .03f, -.1f), V(side * .39f, rim + .03f, .16f), default, 5, .08f, .018f, false, Tooth, .5f);
            s.Hide = Hide.Glow;
            foreach (int side in Sides) s.Ball(Box.Lid, V(side * .15f, rim - .035f, -.1f), .024f, 0xd8e08a, 7, 5, V(1.5f, .6f, 1));
            s.Hide = Hide.Wet;
            var row = new[] { 2, 3, 4, 5 };
            s.Tube(t => s.Along(row, t), t => Sculptor.Held(row, t), t => (.115f - .06f * t) * (t > .93f ? .7f : 1), 14, 9, (t, a) => Shade(tongue, .85f + .25f * t + .1f * Cos(a * 3)), .5f, X);
            // Whose hands these were nobody can say. There are four of them.
            s.Hide = Hide.Skin; s.Dye = skin; s.Mottle = .24f; s.Grain = 18; s.Loose = .03f;
            for (int i = 0; i < 4; i++)
            {
                int a = Box.Arms + i * 3;
                Meat(s, a, s[a], s[a + 1], .05f, .056f, .036f); s.Lump(a + 1, s[a + 1], .04f);
                Meat(s, a + 1, s[a + 1], s[a + 2], .037f, .046f, .024f, .28f);
                s.Lump(a + 2, s[a + 2] + V(Sign(s[a].X) * .035f, -.008f, 0), V(.055f, .022f, .045f), null, dark);
            }
            s.Grow(.0225f, .012f, .36f);
            for (int i = 0; i < 4; i++)
            {
                int hand = Box.Arms + i * 3 + 2; float side = Sign(s[hand].X);
                for (int k = 0; k < 5; k++)
                {
                    float a = (k - 1.7f) * .42f; Vector3 way = V(side * Cos(a), 0, Sin(a)), p = s[hand] + V(side * .05f, -.005f, 0) + way * .025f, q = p + way * .055f + Y * .028f, e = q + way * .05f - Y * .035f;
                    s.Horn(hand, new[] { p, q, e }, .0145f, .01f, dark, dark, 5); Nail(s, hand, e, e + way * .032f - Y * .012f, .008f, Claw);
                }
            }
        }
    }
}
