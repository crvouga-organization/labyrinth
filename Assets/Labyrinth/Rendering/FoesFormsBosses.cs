using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    // One of these sits at the heart. Each is a shape nothing else has, to be
    // known at once from the far side of a court and in the dark.
    internal static partial class FoesForms
    {
        const uint Kelp = 0x3f4a2c, Barnacle = 0xb9b19c;

        // A gatekeeper who promised to stay until the tide turned. The sea has
        // been in him and out again. He carries the anchor he was given.
        internal const int Anchor = Man.Extra;
        static void Warden(Sculptor s)
        {
            const uint skin = 0x5f6f69, pale = 0x8f9a8b, dark = 0x36423f, iron = 0x54504a, rust = 0x7a4a2e;
            Stand(s, 1.5f, .24f, .56f, .42f, .5f, .4f, .2f, .58f, .56f, .17f, V(0, -.05f, .1f));
            int anchor = s.Joint(Man.HandR, s[Man.HandR] + V(.02f, -.16f, .02f));
            float up = s[Man.ArmR].Y;
            s.Hide = Hide.Skin; s.Dye = skin; s.Belly = pale; s.Mottle = .3f; s.Grain = 5; s.Loose = .09f; s.Rough = .009f; s.RoughGrain = 9;
            // Swollen: water has weight, and he is full of it.
            s.Lump(Man.Pelvis, V(0, 1.52f, 0), V(.34f, .24f, .28f));
            s.Lump(Man.Pelvis, V(0, 1.78f, .09f), V(.37f, .32f, .33f), null, pale);
            s.Lump(Man.Chest, V(0, 2.22f, .0f), V(.46f, .38f, .33f));
            s.Lump(Man.Chest, V(0, up + .04f, -.07f), V(.54f, .19f, .27f));
            s.Lump(Man.Chest, V(0, up - .02f, -.2f), V(.3f, .26f, .2f)); // a back bent by keeping watch
            foreach (int side in Sides) s.Lump(Man.Chest, V(side * .17f, 2.3f, .2f), V(.2f, .15f, .13f), Q(0, 0, side * .2f));
            s.Limb(Man.Chest, V(0, up + .08f, 0), s[Man.Head] + V(0, .02f, -.03f), .2f, .15f);
            foreach (int side in Sides)
            {
                int a = L(Man.ArmL, side), t = L(Man.ThighL, side);
                float big = side > 0 ? 1.12f : .96f; // the arm that lifts is the larger
                s.Lump(a, s[a], .215f * big);
                Meat(s, a, s[a], s[a + 1], .18f * big, .165f * big, .115f * big, .35f);
                s.Lump(a + 1, s[a + 1] + V(0, 0, -.03f), .118f * big);
                Meat(s, a + 1, s[a + 1], s[a + 2], .115f * big, .15f * big, .09f * big, .3f);
                Meat(s, t, s[t], s[t + 1], .225f, .215f, .14f, .3f);
                s.Lump(t + 1, s[t + 1] + V(0, .01f, .04f), V(.13f, .14f, .13f), null, pale);
                Meat(s, t + 1, s[t + 1], s[t + 2], .135f, .165f, .1f, .32f, V(0, 0, -.04f));
                Foot(s, t + 2, side, .42f, .105f, dark);
            }
            // What the sea left on him. Found while the flesh can still say where it is.
            var shells = new (Vector3 At, Vector3 Way, float R, int By)[46];
            for (int i = 0; i < shells.Length; i++)
            {
                float a = i * 2.4f, y = i < 26 ? up - .02f - .3f * Abs(Sin(i * 1.7f)) : 1.75f + .4f * Abs(Sin(i * 2.3f));
                bool arm = i % 5 == 0;
                Vector3 from = arm ? Vector3.Lerp(s[Man.ArmL], s[Man.ArmL + 1], (i % 7) / 7f) : V(i < 26 ? -.32f : .12f, y, 0), way = Vector3.Normalize(V(Sin(a) - (i < 26 ? .5f : 0), .5f * Cos(i * 3.1f) + .25f, Cos(a) - .2f));
                Vector3 on = s.Out(from, way);
                shells[i] = (on, way, .026f + .02f * ((i * 7) % 5) / 4f, s.Whose(on));
            }
            var links = new (Vector3 At, Vector3 Way)[17];
            for (int i = 0; i < links.Length; i++)
            {
                float t = i / 16f; Vector3 way = V(-.5f + 1.05f * t, .55f - 1.0f * t, 1 - .55f * Abs(t - .5f)), from = V(-.2f + .38f * t, up - .02f - .72f * t, 0);
                links[i] = (s.Out(from, way), Vector3.Normalize(way));
            }
            s.Grow(.055f, .035f, .3f);
            s.Rough = 0; s.Hide = Hide.Rock;
            foreach (var shell in shells)
            {
                s.Horn(shell.By, shell.At - shell.Way * shell.R * .7f, shell.At + shell.Way * shell.R * .9f, shell.R, shell.R * .5f, Barnacle, 0xd9d2bf, 6);
                s.Ball(shell.By, shell.At + shell.Way * shell.R * .85f, shell.R * .34f, 0x1b1a18, 5, 3);
            }
            foreach (int side in Sides) Hand(s, L(Man.HandL, side), side, .33f, .95f, dark, 0x1f2421, 4, .17f, side > 0 ? .7f : .35f);
            // A drowned face, and what grows from it.
            Vector3 head = s[Man.Head];
            s.Hide = Hide.Skin; s.Dye = pale; s.Belly = 0; s.Mottle = .24f; s.Grain = 12; s.Loose = .05f;
            Face(s, head, 2.05f, pale, 0x161d1c, 1.15f, 1.15f);
            Jawbone(s, 2.05f, pale);
            s.Hollow(Man.Head, head + V(0, -.02f, .19f), V(.07f, .03f, .07f), 0x131817);
            s.Grow(.027f, .018f, .42f);
            Teeth(s, Man.Head, head + V(-.06f, .012f, .17f), head + V(.06f, .012f, .17f), V(0, 0, .035f), 7, .03f, .011f, false, 0xa79c78);
            Teeth(s, Man.Jaw, s[Man.Jaw] + V(-.05f, .012f, .075f), s[Man.Jaw] + V(.05f, .012f, .075f), V(0, 0, .035f), 6, .028f, .01f, true, 0xa79c78);
            foreach (int side in Sides) { s.Hide = Hide.Glow; s.Ball(Man.Head, head + V(side * .07f, .152f, .185f), .021f, 0x8fd6bd, 8, 5); }
            // The crown was a mooring ring. Spars of a broken gate stand in it.
            s.Hide = Hide.Metal;
            s.Ring(Man.Head, head + V(0, .31f, -.02f), .185f, .031f, Q(-.1f), rust, 18, 6);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2 * PI / 9, tall = .2f + .1f * ((i * 5) % 4) / 3f;
                Vector3 root = head + V(Sin(a) * .18f, .3f - .018f * Cos(a), -.02f + Cos(a) * .18f), way = Vector3.Normalize(V(Sin(a) * .28f, 1, Cos(a) * .28f));
                s.Hide = i % 3 == 1 ? Hide.Metal : Hide.Bark;
                s.Horn(Man.Head, root - way * .04f, root + way * tall, .027f, i % 3 == 1 ? .004f : .017f, i % 3 == 1 ? iron : 0x4c4132, i % 3 == 1 ? rust : 0x6b5d47, 5);
            }
            // Beard, hair, and weed on both arms.
            s.Hide = Hide.Leather;
            void Weed(int joint, int next, Vector3 root, Vector3 way, float length, float wide, int i)
            {
                Vector3 side = Vector3.Normalize(Vector3.Cross(way, Y));
                s.Sheet((u, v) => root + way * (.07f * Sin(Min(1, v * 3) * 1.6f)) - Y * (length * v) + side * ((u - .5f) * wide * Sin(PI * Min(1, .22f + v * .76f)) * (1 + .22f * Cos(v * 23 + i)) + .035f * Sin(v * 6 + i)) + way * (.03f * Sin(v * 9 + i * 2)),
                    (u, v) => (joint, next, next == joint ? 0 : Min(.5f, v * .6f)), 2, 7, (u, v) => Blend(i % 3 == 0 ? 0x5a5a2cu : Kelp, 0x232b1c, v * .8f + .3f * Abs(u - .5f)), .005f);
            }
            for (int i = 0; i < 9; i++) { float a = -1.15f + 2.3f * i / 8; Weed(Man.Jaw, Man.Chest, s[Man.Jaw] + V(Sin(a) * .1f, -.02f, -.02f + Cos(a) * .15f), Vector3.Normalize(V(Sin(a), 0, Cos(a))), .5f + .25f * Cos(a) + .07f * Sin(i * 4f), .085f, i); }
            for (int i = 0; i < 11; i++) { float a = 1.6f + 3.1f * i / 10; Weed(Man.Head, Man.Chest, head + V(Sin(a) * .16f, .24f, -.03f + Cos(a) * .17f), Vector3.Normalize(V(Sin(a), 0, Cos(a))), .75f + .2f * Sin(i * 2.6f), .1f, i + 20); }
            foreach (int side in Sides) for (int i = 0; i < 5; i++)
            {
                int a = L(Man.ArmL, side) + (i < 3 ? 0 : 1);
                Vector3 at = Vector3.Lerp(s[a], s[a + 1], .15f + .3f * (i % 3));
                Weed(a, a, at + V(side * .08f, -.05f, -.02f), V(side, 0, .3f), .42f + .12f * Sin(i * 3f), .1f, i + 40);
            }
            // The gate's own chain across one shoulder, and a skirt of its timbers and sailcloth.
            s.Hide = Hide.Metal;
            for (int i = 0; i + 1 < links.Length; i++)
            {
                Vector3 a = links[i].At + links[i].Way * .02f, c = links[i + 1].At + links[i + 1].Way * .02f, mid = (a + c) * .5f, on = Vector3.Normalize(c - a), side = i % 2 == 0 ? Vector3.Cross(on, links[i].Way) : links[i].Way;
                float half = (c - a).Length() * .74f; int by = mid.Y > 2.05f ? Man.Chest : Man.Pelvis;
                s.Tube(k => mid + on * (Cos(k * 2 * PI) * half) + side * (Sin(k * 2 * PI) * .042f), k => (by, by, 0), k => .0155f, 9, 5, (k, x) => i % 2 == 0 ? iron : rust);
            }
            Gown(s, Man.Pelvis, V(0, 1.68f, .02f), .37f, .5f, .72f, 0x47503f, 8, .1f, .42f, .06f, 28, 6, flat: .92f);
            s.Hide = Hide.Leather;
            s.Ring(Man.Pelvis, V(0, 1.66f, .02f), .385f, .045f, Q(.08f), 0x3b2d20, 22, 6);
            // The anchor: a head's height of iron, with one fluke worn bright.
            Vector3 k0 = s[anchor];
            s.Hide = Hide.Metal;
            s.Horn(anchor, k0 + V(0, .42f, 0), k0 - V(0, 1.42f, 0), .045f, .06f, iron, rust, 8);
            s.Ring(anchor, k0 + V(0, .53f, 0), .11f, .026f, Q(0, 0, PI / 2), rust, 14, 6);
            s.Hide = Hide.Bark;
            s.Horn(anchor, k0 + V(-.42f, .3f, 0), k0 + V(.42f, .3f, 0), .055f, .05f, 0x4c4132, 0x4c4132, 7);
            s.Hide = Hide.Metal;
            foreach (int side in Sides)
            {
                s.Tube(t => k0 + V(0, -1.42f + .42f * t * t, side * .6f * Sin(t * 1.35f)), t => (anchor, anchor, 0), t => .075f - .035f * t, 9, 7, (t, a) => Blend(iron, rust, .5f + .5f * Sin(t * 9)));
                Vector3 tip = k0 + V(0, -1.05f, side * .585f);
                s.Horn(anchor, new[] { tip + V(0, -.16f, -side * .03f), tip + V(0, .02f, side * .01f), tip + V(0, .2f, -side * .01f) }, .13f, .012f, iron, 0x9a948a, 5, .4f);
            }
            for (int i = 0; i < 4; i++) { float y = -.5f - .28f * i; s.Hide = Hide.Rock; s.Ball(anchor, k0 + V(.05f * Cos(i * 2.2f), y, .05f * Sin(i * 2.2f)), .035f + .012f * (i % 2), Barnacle, 6, 4); }
        }

        // The oldest thing here. A tree that took the shape of whoever was
        // buried under it, and kept her face.
        internal const int Roots = Man.Extra, RootCount = 8;
        static void Rootmother(Sculptor s)
        {
            const uint bark = 0x57473a, pale = 0xa08c6e, dark = 0x33291f, moss = 0x5b6a34, sap = 0xf0a24a;
            Stand(s, 1.55f, .2f, .5f, .4f, .34f, .42f, .12f, .92f, .98f, .3f, V(0, -.04f, .07f));
            for (int i = 0; i < RootCount; i++)
            {
                float a = i * 2 * PI / RootCount + .2f, far = 1 + .16f * Sin(i * 2.3f);
                Vector3 way = V(Sin(a), 0, Cos(a));
                int first = s.Joint(Man.Pelvis, way * .3f + V(0, .75f, 0));
                s.Joint(first, way * .85f * far + V(0, .28f, 0)); s.Joint(first + 1, way * 1.45f * far + V(0, .02f, 0));
            }
            float up = s[Man.ArmR].Y;
            Vector3 head = s[Man.Head];
            s.Hide = Hide.Bark; s.Dye = bark; s.Belly = dark; s.Mottle = .34f; s.Grain = 6; s.Loose = .08f; s.Rough = .016f; s.RoughGrain = 11;
            // The bole, then a waist, then a body like any other.
            s.Limb(Man.Pelvis, V(0, -.4f, 0), V(0, 1.2f, 0), .62f, .24f);
            s.Limb(Man.Pelvis, V(0, 1.2f, 0), V(0, 1.95f, 0), .25f, .155f);
            for (int i = 0; i < 7; i++) { float a = i * .9f; s.Limb(Man.Pelvis, V(Sin(a) * .42f, .3f, Cos(a) * .42f), V(Sin(a + .7f) * .17f, 1.7f, Cos(a + .7f) * .15f), .12f, .04f, i % 2 == 0 ? bark : pale); }
            s.Lump(Man.Chest, V(0, 2.24f, -.01f), V(.25f, .26f, .18f), null, pale);
            foreach (int side in Sides) s.Lump(Man.Chest, V(side * .1f, 2.24f, .12f), V(.105f, .115f, .09f), null, pale);
            s.Lump(Man.Chest, V(0, up + .02f, -.03f), V(.35f, .1f, .13f));
            s.Limb(Man.Chest, V(0, up + .02f, 0), head + V(0, .02f, -.02f), .085f, .072f, pale);
            // Where a heart would be somebody has cut a hollow, and it glows.
            s.Hollow(Man.Chest, V(.03f, 2.1f, .19f), V(.06f, .13f, .1f), 0x2a1208, Q(0, 0, .15f));
            for (int i = 0; i < 6; i++) s.Limb(Man.Chest, V(-.26f + .05f * i, up + .04f, .08f), V(-.1f + .03f * i, 1.95f, .13f), .022f, .02f, i % 2 == 0 ? bark : dark);
            foreach (int side in Sides)
            {
                int a = L(Man.ArmL, side);
                s.Lump(a, s[a], .1f);
                Meat(s, a, s[a], s[a + 1], .095f, .075f, .058f, .3f);
                s.Lump(a + 1, s[a + 1], V(.085f, .08f, .085f));
                Meat(s, a + 1, s[a + 1], s[a + 2], .06f, .082f, .06f, .35f, V(side * .03f, 0, 0));
                s.Lump(a + 2, s[a + 2] + V(side * .04f, -.08f, 0), V(.085f, .13f, .075f), Hang(side));
                // Boughs that broke off, and one that did not.
                s.Limb(a, Vector3.Lerp(s[a], s[a + 1], .4f), Vector3.Lerp(s[a], s[a + 1], .3f) + V(side * .2f, .16f, -.08f), .04f, .018f);
                s.Limb(a + 1, Vector3.Lerp(s[a + 1], s[a + 2], .3f), Vector3.Lerp(s[a + 1], s[a + 2], .2f) + V(side * .24f, .12f, -.1f), .04f, .014f);
            }
            s.Grow(.047f, .03f, .32f);
            s.Rough = 0;
            foreach (int side in Sides)
            {
                // Hands like the ends of branches, long enough to dig with.
                int hand = L(Man.HandL, side);
                Vector3 at = s[hand] + Vector3.Transform(V(0, -.14f, 0), Hang(side));
                for (int i = 0; i < 5; i++)
                {
                    Quaternion turn = Hang(side) * Q(-.55f + .27f * i, 0, side * (i == 0 ? -.35f : .05f * i));
                    float long1 = .42f + .16f * Sin(i * .8f);
                    Vector3 Down(float x, float y) => at + Vector3.Transform(V(-side * x, -y * long1, 0), turn);
                    s.Horn(hand, new[] { Down(0, 0), Down(.05f, .4f), Down(.0f, .72f), Down(.09f, 1.15f) }, .038f, .005f, bark, dark, 6);
                    s.Horn(hand, Down(.03f, .5f), Down(-.12f, .75f), .013f, .003f, bark, dark, 4);
                }
            }
            // The face is the only smooth part of her.
            s.Hide = Hide.Bark; s.Dye = pale; s.Belly = 0; s.Mottle = .14f; s.Grain = 14; s.Loose = .03f;
            Face(s, head, 1.55f, 0xb39e7d, 0x5a4734, .55f, .9f);
            Jawbone(s, 1.55f, 0xb39e7d);
            foreach (int side in Sides) s.Lump(Man.Head, head + V(side * .053f, .112f, .148f), V(.03f, .017f, .017f), null, 0xb39e7d); // lids, shut
            s.Lump(Man.Head, head + V(0, -.004f, .15f), V(.036f, .012f, .018f), null, 0x8a5b45);
            s.Grow(.0215f, .014f, .42f);
            // A crown of boughs, with a few white flowers that never fall.
            for (int i = 0; i < 9; i++)
            {
                float a = -1.75f + 3.5f * i / 8, tall = .72f + .24f * Cos(a) + .12f * Sin(i * 2.9f);
                Vector3 root = head + V(Sin(a) * .11f, .24f, -.06f), way = Vector3.Normalize(V(Sin(a) * .95f, .95f, -.35f + .25f * Sin(i * 1.7f)));
                Vector3 mid = root + way * tall * .45f + Y * .05f, tip = root + way * tall + Y * .14f;
                s.Hide = Hide.Bark;
                s.Horn(Man.Head, new[] { root, mid, tip }, .036f, .006f, bark, pale, 6);
                for (int k = 0; k < 2; k++) { Vector3 at = Vector3.Lerp(mid, tip, .25f + .4f * k); s.Horn(Man.Head, at, at + V(Sin(a + k * 2.4f - 1) * .2f, .2f, Cos(i * 2 + k) * .12f), .014f, .003f, bark, pale, 4); }
                s.Hide = Hide.Cloth;
                for (int k = 0; k < 9; k++)
                {
                    Vector3 at = Vector3.Lerp(mid, tip, .02f + .122f * k) + V(.03f * Sin(k * 3 + i), .02f, .03f * Cos(k * 5 + i)), out1 = Vector3.Normalize(at - head + V(1.1f * Sin(k * 2.4f + i), -.3f * (k % 3), 1.1f * Cos(k * 2.4f + i))), side = Vector3.Normalize(Vector3.Cross(out1, Z + Y * .6f * Sin(k * 1.7f)));
                    Vector3 over = Vector3.Normalize(Vector3.Cross(side, out1));
                    bool flower = (i + k) % 7 == 0;
                    uint leaf = flower ? 0xd9cfb8u : k % 3 == 0 ? moss : k % 3 == 1 ? 0x66743bu : 0x4c5a30u;
                    float size = (flower ? .1f : .15f) + .03f * Sin(k * 2.3f + i);
                    // Broad below the middle, pointed, and folded along the rib.
                    s.Sheet((u, v) => at + out1 * (size * v) - Y * (.28f * size * v * v) + side * ((u - .5f) * size * (v < .3f ? .2f + 1.5f * v : .65f * Pow((1 - v) / .7f, .75f))) + over * (size * .5f * Abs(u - .5f)), (u, v) => (Man.Head, Man.Head, 0), 2, 3, (u, v) => Shade(leaf, .75f + .3f * v + .2f * Abs(u - .5f)), .002f);
                }
            }
            // Hair of hanging moss, to the waist.
            for (int i = 0; i < 17; i++)
            {
                float a = 1.05f + 4.2f * i / 16, length = .95f + .35f * Sin(i * 2.1f);
                Vector3 root = head + V(Sin(a) * .12f, .26f - .03f * Abs(Sin(a)), -.03f + Cos(a) * .14f), way = V(Sin(a), 0, Cos(a)), side = V(Cos(a), 0, -Sin(a));
                s.Hide = Hide.Fur;
                s.Sheet((u, v) => root + way * (.13f * Sin(Min(1, v * 2.5f) * 1.55f)) - Y * (length * v) + side * ((u - .5f) * .1f * (1.15f - v) * (1 + .35f * Cos(v * 31 + i)) + .03f * Sin(v * 6 + i)), (u, v) => (Man.Head, Man.Chest, Min(.5f, v)), 2, 8, (u, v) => Blend(moss, i % 3 == 0 ? 0x8b9358u : 0x3b451fu, v), .004f);
            }
            s.Hide = Hide.Glow;
            s.Ball(Man.Chest, V(.03f, 2.1f, .125f), .042f, sap, 8, 6, V(1, 1.7f, .6f));
            s.Hide = Hide.Bark;
            for (int i = 0; i < RootCount; i++)
            {
                int first = Roots + i * 3;
                var row = new[] { first, first + 1, first + 2 };
                float phase = i * 1.9f;
                s.Tube(t => s.Along(row, t) + V(0, .05f * Sin(t * 7 + phase), 0), t => Sculptor.Held(row, t), t => (.17f - .14f * t) * (1 + .14f * Sin(t * 17 + phase)), 13, 7, (t, a) => Shade(Blend(bark, dark, t), 1 + .22f * Sin(a * 3 + phase)));
                for (int k = 0; k < 2; k++)
                {
                    // Each forks, and forks again.
                    Vector3 at = s.Along(row, .55f + .22f * k), end = s[first + 2], side = Vector3.Normalize(Vector3.Cross(end - s[first], Y)) * (k == 0 ? 1 : -1);
                    var tip = at + (end - at) * .5f + side * (.3f + .1f * Sin(phase)); tip.Y = -.02f;
                    s.Horn(first + 1, new[] { at, Vector3.Lerp(at, tip, .5f) + Y * .05f, tip }, .06f - .015f * k, .012f, bark, dark, 5);
                }
            }
        }

        // She made every web in the maze, and a veil from what was left.
        internal const int SpiderBody = Man.Extra, SpiderRear = Man.Extra + 1, SpiderLegs = Man.Extra + 2;
        static void Weaver(Sculptor s)
        {
            const uint skin = 0xa99b8f, pale = 0xcabdab, shell = 0x2e272b, mark = 0x8c3b2e, veil = 0xb9b6aa;
            Stand(s, 1.02f, .09f, .26f, .2f, .155f, .26f, .07f, .42f, .46f, .5f, V(0, -.03f, .045f));
            // Her own body stands on the front of the other.
            for (int i = 0; i < s.Joints; i++) s.Shift(i, V(0, 0, .3f));
            int body = s.Joint(-1, 0, .86f, .02f); s.Joint(body, 0, .92f, -.34f);
            for (int i = 0; i < 8; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, row = i / 2;
                float turn = 1.05f - .72f * row, far = row == 0 || row == 3 ? 1.12f : 1;
                Vector3 way = V(side * Cos(turn), 0, Sin(turn)), hip = V(side * .2f, .84f, .2f - .13f * row);
                int a = s.Joint(body, hip); s.Joint(a, hip + way * .55f * far + Y * .62f); s.Joint(a + 1, hip + way * 1.18f * far - Y * .82f);
            }
            s.Hide = Hide.Leather; s.Dye = shell; s.Belly = 0x55433d; s.Mottle = .3f; s.Grain = 11; s.Loose = .05f; s.Rough = .006f; s.RoughGrain = 26;
            s.Lump(body, V(0, .86f, .05f), V(.27f, .19f, .33f));
            s.Lump(body, V(0, .95f, .24f), V(.15f, .14f, .13f));
            s.Limb(SpiderRear, V(0, .9f, -.24f), V(0, .95f, -.4f), .13f, .2f);
            s.Lump(SpiderRear, V(0, 1.02f, -.78f), V(.44f, .39f, .52f), Q(.12f));
            s.Lump(SpiderRear, V(0, .86f, -1.24f), V(.13f, .1f, .14f), Q(.3f));
            foreach (int side in Sides) for (int i = 0; i < 4; i++)
            {
                // Marks that look like a face, to whoever comes from behind.
                Vector3 at = s.Out(V(0, 1.02f, -.78f), V(side * (.35f + .12f * i), .8f - .1f * i, .5f - .42f * i));
                s.Lump(SpiderRear, at, V(.075f - .008f * i, .04f, .085f), Q(0, side * .5f), mark);
            }
            s.Grow(.05f, .025f, .34f);
            // Bristles over all of it.
            s.Rough = 0; s.Hide = Hide.Fur;
            for (int i = 0; i < 34; i++)
            {
                float a = i * 2.4f, z = -.35f - .026f * i; Vector3 way = Vector3.Normalize(V(Sin(a) * .9f, .75f + .4f * Cos(a), -.35f)), at = V(0, 1.02f, z) + way * V(.44f, .39f, 0).X * Sqrt(Max(.05f, 1 - Pow((z + .78f) / .54f, 2)));
                s.Horn(SpiderRear, at - way * .03f, at + way * .1f - Z * .08f, .007f, .001f, 0x5b4c44, 0x8c7a68, 3);
            }
            for (int i = 0; i < 8; i++)
            {
                int a = SpiderLegs + i * 3;
                Vector3 hip = s[a], knee = s[a + 1], tip = s[a + 2], way = Vector3.Normalize(V(knee.X - hip.X, 0, knee.Z - hip.Z));
                s.Hide = Hide.Leather;
                s.Tube(t => Vector3.Lerp(hip, knee, t) + way * (.05f * Sin(PI * t)), t => (a, a, 0), t => .05f + .018f * Sin(PI * Min(1, t * 1.5f)) - .014f * t, 7, 7, (t, x) => t > .8f ? mark : shell);
                s.Tube(t => Vector3.Lerp(knee, tip, t) + way * (.13f * Sin(PI * t)), t => (a + 1, a + 1, 0), t => .038f - .035f * t + .009f * Sin(PI * Min(1, t * 2.4f)), 9, 7, (t, x) => Blend(shell, t > .5f && t < .6f ? mark : 0x171315, t));
                s.Ball(a + 1, knee, .042f, 0x4a3c3a, 7, 5);
                s.Hide = Hide.Fur;
                for (int k = 0; k < 4; k++) { Vector3 at = Vector3.Lerp(knee, tip, .12f + .17f * k) + way * .1f * Sin(PI * (.12f + .17f * k)); s.Horn(a + 1, at, at + way * .07f + Y * .035f, .006f, .001f, 0x5b4c44, 0x8c7a68, 3); }
            }
            // Herself.
            s.Hide = Hide.Skin; s.Dye = skin; s.Belly = pale; s.Mottle = .14f; s.Grain = 20; s.Loose = .045f;
            Vector3 mid = V(0, 0, .3f);
            float up = s[Man.ArmR].Y;
            s.Limb(Man.Pelvis, mid + V(0, 1.0f, -.02f), mid + V(0, 1.3f, 0), .1f, .072f);
            s.Lump(Man.Chest, mid + V(0, up - .09f, -.01f), V(.13f, .14f, .1f)); s.Lump(Man.Chest, mid + V(0, up + .02f, -.02f), V(.155f, .055f, .07f));
            foreach (int side in Sides) s.Lump(Man.Chest, mid + V(side * .058f, up - .1f, .066f), V(.055f, .058f, .05f), null, pale);
            s.Limb(Man.Chest, mid + V(0, up + .03f, .01f), s[Man.Head] + V(0, .02f, -.01f), .045f, .04f);
            foreach (int side in Sides)
            {
                int a = L(Man.ArmL, side);
                s.Lump(a, s[a], .047f);
                Meat(s, a, s[a], s[a + 1], .043f, .04f, .028f); Meat(s, a + 1, s[a + 1], s[a + 2], .029f, .036f, .021f, .25f, default, 0x7a655c);
            }
            s.Grow(.0235f, .014f, .36f);
            foreach (int side in Sides)
            {
                // Needles, one to a finger, with thread still in them.
                int hand = L(Man.HandL, side);
                Hand(s, hand, side, .12f, 1.3f, 0x4a3a38, 0x4a3a38, 4, .11f, .12f);
                s.Hide = Hide.Metal;
                for (int i = 0; i < 4; i++)
                {
                    float z = (i - 1.5f) * .034f; Vector3 H(float x, float y, float d) => s[hand] + Vector3.Transform(V(x, y, d), Hang(side));
                    s.Horn(hand, H(0, -.24f, z * 1.4f), H(-side * .015f, -.62f + .04f * Abs(i - 1.5f), z * 2.6f), .0075f, .001f, 0x9c988c, 0xe2ddd0, 5);
                }
            }
            Vector3 head = s[Man.Head];
            s.Hide = Hide.Skin; s.Dye = pale; s.Belly = 0; s.Mottle = .08f; s.Grain = 34; s.Loose = .02f;
            Face(s, head, .98f, pale, 0x4a3638, .7f, .75f);
            Jawbone(s, .98f, pale);
            s.Grow(.0135f, .009f, .42f);
            s.Hide = Hide.Wet;
            foreach (int side in Sides) for (int i = 0; i < 4; i++)
                s.Ball(Man.Head, head + V(side * (.031f + .013f * (i == 0 ? 0 : i)), .074f + (i == 0 ? 0 : .022f + .016f * i), .087f - .011f * i), .0135f - .0025f * i, 0x1c0709, 8, 5);
            foreach (int side in Sides) { s.Hide = Hide.Leather; s.Horn(Man.Jaw, new[] { s[Man.Jaw] + V(side * .022f, .0f, .05f), s[Man.Jaw] + V(side * .035f, -.03f, .085f), s[Man.Jaw] + V(side * .008f, -.075f, .09f) }, .01f, .001f, shell, 0x120d0f, 5); }
            // The veil falls from a comb of bone over her head, shoulders and back.
            s.Hide = Hide.Rock;
            for (int i = 0; i < 7; i++) { float a = -.9f + 1.8f * i / 6; s.Horn(Man.Head, head + V(Sin(a) * .07f, .175f, -.015f), head + V(Sin(a) * .13f, .3f + .05f * Cos(a * 2), -.05f), .009f, .002f, 0xd9cfb0, 0xefe8d2, 4); }
            s.Hide = Hide.Cloth;
            s.Sheet((u, v) =>
            {
                float a = 1.05f + 4.18f * u, r = .105f + .19f * Rules.Ease(Min(1, v * 1.4f)) + .02f * Cos(u * 40) * v;
                return head + V(Sin(a) * r * 1.05f, .2f - .11f * Pow(Abs(Sin(a)), 2) * (1 - v) - .92f * v * (1 - .12f * (Sculptor.Noise(V(u * 17, 1, 3)) * .5f + .5f)), -.02f + Cos(a) * r - .16f * v * v);
            }, (u, v) => v < .22f ? (Man.Head, Man.Head, 0) : (Man.Chest, Man.Head, Max(0, .5f - (v - .22f) * 2)), 24, 8, (u, v) => Shade(veil, 1.05f - .3f * v + .16f * Cos(u * 40)), .003f);
            // Thread wound round her waist, where she joins.
            for (int i = 0; i < 4; i++) s.Ring(Man.Pelvis, mid + V(0, 1.02f + .035f * i, -.01f), .115f - .008f * i, .014f, Q(.12f * Sin(i * 2f), 0, .1f * Cos(i * 3f)), 0xa8a497, 14, 4);
        }

        // Soft, blind and patient. She has been folding her hands for a very
        // long time, and she has a great many of them.
        internal const int SlugBones = 7, SlugArms = 10, Stalks = SlugBones, Arms = SlugBones + 4;
        static void PaleMother(Sculptor s)
        {
            const uint skin = 0x857a7a, belly = 0xa8998a, shade = 0x625459, rose = 0x94595b, dark = 0x33262a;
            // From the tail to the crown of her head.
            var row = new int[SlugBones];
            var spine = new[] { V(0, .14f, -1.95f), V(0, .28f, -1.2f), V(0, .5f, -.5f), V(0, .92f, .04f), V(0, 1.44f, .1f), V(0, 1.95f, .08f), V(0, 2.26f, .24f) };
            for (int i = 0; i < SlugBones; i++) row[i] = s.Joint(i - 1, spine[i]);
            foreach (int side in Sides) { int a = s.Joint(SlugBones - 1, side * .07f, 2.42f, .2f); s.Joint(a, side * .2f, 2.7f, .3f); }
            for (int i = 0; i < SlugArms; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, tier = i / 2;
                s.Joint(tier < 2 ? 3 : tier < 4 ? 4 : 5, side * (.36f - .035f * tier), .8f + .25f * tier, .26f + .015f * tier);
            }
            s.Hide = Hide.Wet; s.Dye = skin; s.Belly = 0; s.Mottle = .34f; s.Grain = 7; s.Loose = .14f; s.Rough = .014f; s.RoughGrain = 9;
            float[] girth = { .09f, .27f, .47f, .52f, .36f, .235f, .17f };
            for (int i = 0; i + 1 < SlugBones; i++) s.Limb(row[i], spine[i], spine[i + 1], girth[i], girth[i + 1]);
            s.Lump(3, V(0, .42f, .1f), V(.6f, .4f, .5f), null, belly); s.Lump(3, V(0, .1f, .06f), V(.76f, .2f, .64f), null, belly); s.Lump(2, V(0, .08f, -.5f), V(.62f, .16f, .6f), null, shade); s.Lump(3, V(0, .92f, .24f), V(.38f, .42f, .31f), null, belly); s.Lump(4, V(0, 1.45f, .22f), V(.25f, .34f, .2f), null, belly);
            for (int i = 0; i < 11; i++)
            {
                // Rings, where she has settled into herself.
                float y = .26f + .15f * i, w = .6f - .036f * i - .012f * i * i * .4f, z = .36f - .02f * Abs(i - 4);
                s.Limb(i < 5 ? 3 : i < 8 ? 4 : 5, V(-w * .62f, y + .03f, z - .1f), V(0, y - .03f, z), .072f, .082f, belly); s.Limb(i < 5 ? 3 : i < 8 ? 4 : 5, V(0, y - .03f, z), V(w * .62f, y + .03f, z - .1f), .082f, .072f, belly);
            }
            for (int i = 0; i < 7; i++) s.Limb(i < 3 ? 1 : 2, V(-.3f - .03f * i, .2f, -1.3f + .17f * i), V(.3f + .03f * i, .2f, -1.3f + .17f * i), .05f, .05f, shade);
            s.Grow(.062f, .026f, .36f);
            // The face is a mask with everything closed.
            s.Rough = 0; s.Loose = .04f; s.Mottle = .1f; s.Grain = 14; s.Dye = belly;
            s.Lump(6, V(0, 2.29f, .3f), V(.115f, .155f, .115f)); s.Lump(6, V(0, 2.17f, .355f), V(.07f, .09f, .07f));
            s.Limb(6, V(0, 2.32f, .41f), V(0, 2.235f, .425f), .014f, .018f);
            foreach (int side in Sides)
            {
                s.Lump(6, V(side * .045f, 2.29f, .395f), V(.03f, .02f, .018f)); s.Hollow(6, V(side * .046f, 2.275f, .42f), V(.028f, .006f, .014f), dark);
                s.Lump(6, V(side * .062f, 2.23f, .365f), V(.026f, .03f, .03f));
            }
            // It was sewn from the chin to the lip, and has torn.
            s.Hollow(6, V(0, 2.155f, .425f), V(.0085f, .055f, .04f), 0x4a1518);
            s.Grow(.0205f, .012f, .45f);
            // A cowl of her own flesh stands round it.
            s.Hide = Hide.Skin;
            s.Sheet((u, v) =>
            {
                float a = .62f + (2 * PI - 1.24f) * u, w = .155f + .16f * Rules.Ease(Min(1, v * 1.15f)) + .05f * v * v + (.012f + .022f * v) * Cos(u * 38 + Sin(u * 9)) * v;
                float peak = Exp(-Pow((u - .5f) / .23f, 2)), y = 2.53f - .1f * (1 - peak) - (.5f + .32f * peak) * v - .1f * (Sculptor.Noise(V(u * 13, 2, 5)) * .5f + .5f) * v;
                return V(Sin(a) * w * 1.02f, y, .2f + Cos(a) * w * (.95f + .25f * v) + .13f * (1 - v) * (1 - v) * (.4f + peak));
            }, (u, v) => v < .3f ? (6, 5, v * 1.5f) : v < .75f ? (5, 4, Min(.5f, v - .3f)) : (4, 5, .3f), 30, 9, (u, v) => Blend(Blend(rose, skin, Min(1, v * 3)), v > .93f ? 0xd3b2a6u : skin, v), .018f);
            foreach (int side in Sides)
            {
                int a = side < 0 ? Stalks : Stalks + 2;
                var stalk = new[] { a, a + 1 };
                s.Hide = Hide.Wet;
                Vector3 root = s[a], tip = s[a + 1], over = tip + V(side * .12f, .2f, .06f);
                s.Tube(t => Vector3.Lerp(Vector3.Lerp(root, tip, Min(1, t * 1.6f)), over, Max(0, t * 1.6f - 1) / .6f) + V(side * .03f * Sin(t * 3), 0, 0), t => t < .5f ? (a, a + 1, t) : (a + 1, a, 1 - t), t => .036f - .02f * t + .016f * Max(0, t * 8 - 7), 12, 8, (t, x) => Blend(skin, rose, t));
                s.Hide = Hide.Glow;
                s.Ball(a + 1, over + V(0, .02f, 0), .026f, 0x5f8f9c, 8, 5);
            }
            // Arms, long and thin, that belong to nobody else either.
            s.Hide = Hide.Skin; s.Dye = belly; s.Mottle = .12f; s.Grain = 22; s.Loose = .03f;
            for (int i = 0; i < SlugArms; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, joint = Arms + i;
                Vector3 a = s[joint], elbow = a + V(side * .16f, -.2f, .16f), wrist = a + V(-side * .1f, -.16f, .36f), palm = wrist + V(-side * .05f, .06f, .05f);
                s.Limb(joint, a - V(side * .08f, 0, .08f), elbow, .06f, .036f); s.Limb(joint, elbow, wrist, .037f, .024f); s.Limb(joint, wrist, palm, .03f, .034f, rose);
            }
            s.Grow(.026f, .014f, .34f);
            for (int i = 0; i < SlugArms; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, joint = Arms + i;
                Vector3 a = s[joint], palm = a + V(-side * .15f, -.1f, .41f);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 way = Vector3.Normalize(V(-side * .5f, .9f - .12f * k, .1f + .16f * k)), p = palm + way * .02f + V(0, 0, .018f * (k - 1.5f)), q = p + way * .065f, e = q + way * .06f + V(-side * .02f, -.012f, 0);
                    s.Horn(joint, new[] { p, q, e, e + way * .02f }, .0125f, .004f, belly, rose, 5);
                }
            }
            // The mantle: a frill down both sides, thin enough to see light through.
            s.Hide = Hide.Skin;
            foreach (int side in Sides)
                s.Sheet((u, v) =>
                {
                    float t = u * .72f;
                    int i = Math.Min(SlugBones - 2, (int)(t * (SlugBones - 1)));
                    float g = girth[i] + (girth[i + 1] - girth[i]) * (t * (SlugBones - 1) - i), wave = Sin(u * 47) * .07f * v;
                    Vector3 at = s.Along(row, t);
                    return V(at.X + side * (g * 1.0f + .07f + .3f * v * (1 - .4f * u)), Max(.03f + .04f * v, at.Y - g * .35f + wave - .16f * v * (1 - u)), at.Z + wave * .8f - .05f * v);
                }, (u, v) => Sculptor.Held(row, u * .72f), 34, 3, (u, v) => Blend(skin, v > .9f ? 0xd9b7ac : rose, v), .006f);
            // Pearls on her back. They are eggs.
            s.Hide = Hide.Wet;
            for (int i = 0; i < 26; i++)
            {
                float t = .2f + .5f * ((i * 7) % 26) / 26f, a = (i * 2.4f) % 1.9f - .95f;
                int k = Math.Min(SlugBones - 2, (int)(t * (SlugBones - 1)));
                float g = girth[k] + (girth[k + 1] - girth[k]) * (t * (SlugBones - 1) - k);
                var (one, two, share) = Sculptor.Held(row, t);
                Vector3 back = t < .45f ? Y : Vector3.Normalize(V(0, .5f, -1));
                s.Ball(one, s.Along(row, t) + (back * Cos(a) + X * Sin(a)) * (g + .01f), .045f + .025f * (i % 3) * .5f, i % 4 == 0 ? 0xcdbb9au : 0xbfc3bbu, 7, 5);
            }
        }

        // The bell that was rung on the night the sea came in. It cracked, and
        // it has been looking for the ringer.
        internal static class Bell { public const int Tongue = 1, Legs = 2, Arms = 14, Chimes = 20, Yoke = 24; }
        static void Carillon(Sculptor s)
        {
            const uint bronze = 0x86683a, green = 0x4f7263, dark = 0x3a3226, bright = 0xb08a45, oak = 0x5a4632, iron = 0x4b4844;
            const float mouth = 1.12f, crown = 2.72f;
            s.Joint(-1, 0, mouth, 0); s.Joint(0, 0, 2.2f, 0);
            for (int i = 0; i < 4; i++)
            {
                float a = PI / 4 + i * PI / 2; Vector3 way = V(Sin(a), 0, Cos(a));
                int hip = s.Joint(0, way * .45f + V(0, 1.42f, 0)); s.Joint(hip, way * .95f + V(0, 1.12f, 0)); s.Joint(hip + 1, way * .98f + V(0, .1f, 0));
            }
            foreach (int side in Sides) { int a = s.Joint(0, side * .62f, 2.5f, .02f); s.Joint(a, side * 1.1f, 1.95f, .06f); s.Joint(a + 1, side * 1.2f, 1.2f, .26f); }
            for (int i = 0; i < 4; i++) { float x = (i < 2 ? -1 : 1) * (i % 3 == 0 ? .86f : .46f); s.Joint(0, x, 2.98f, 0); }
            s.Joint(0, 0, crown, 0);
            // Cast in one piece, with a band of small figures walking round it.
            float Wall(float v) => v < .1f ? .3f + 2.6f * v : v < .3f ? .56f + .35f * (v - .1f) : .63f + .11f * Pow((v - .3f) / .7f, 1.2f) + .24f * Pow(Max(0, (v - .55f) / .45f), 2.4f);
            // Where it cracked, from the lip almost to the shoulder.
            float Crack(float a, float v) => Exp(-Pow((a - 5.72f - .1f * Sin(v * 19) - .05f * Sin(v * 47)) / (.022f + .035f * v), 2)) * Rules.Clamp((v - .3f) * 5, 0, 1);
            s.Hide = Hide.Metal;
            // Outside, where it is looked at. The inside is rough and dark.
            s.Sheet((u, v) =>
            {
                float a = u * 2 * PI, bands = .017f * (Exp(-Pow((v - .3f) / .012f, 2)) + Exp(-Pow((v - .42f) / .01f, 2)) + Exp(-Pow((v - .72f) / .014f, 2)) + Exp(-Pow((v - .9f) / .02f, 2)));
                float r = Wall(v) + bands + (v > .44f && v < .7f ? .012f * Max(0, Sin(a * 14)) * Sin(PI * (v - .44f) / .26f) : 0) - .07f * Crack(a, v);
                return V(Sin(a) * r, crown - (crown - mouth) * v, Cos(a) * r);
            }, (u, v) => (0, 0, 0), 56, 26, (u, v) =>
            {
                float a = u * 2 * PI, run = Sculptor.Noise(V(Sin(a) * 6, v * 2.2f, Cos(a) * 6)), c = Crack(a, v);
                uint tone = Blend(bronze, green, Rules.Clamp(.45f + .75f * run, 0, 1));
                if (Abs(v - .9f) < .03f || Abs(v - .3f) < .02f) tone = Blend(tone, bright, .55f);
                return Blend(tone, 0x0d0b09, Rules.Clamp(c * 1.2f, 0, 1));
            }, .055f, 1);
            s.Sheet((u, v) => { float a = u * 2 * PI, r = Wall(v) - .02f; return V(Sin(a) * r, crown - (crown - mouth) * v, Cos(a) * r); }, (u, v) => (0, 0, 0), 24, 8, (u, v) => Shade(green, .3f + .2f * v), .055f, 0);
            s.Ring(0, V(0, mouth, 0), Wall(1) - .012f, .05f, Quaternion.Identity, bright, 34, 6);
            s.Hide = Hide.Metal; s.Ball(0, V(0, crown + .02f, 0), .3f, bronze, 14, 6, V(1, .35f, 1));
            // Dark inside. Whatever is in there holds on to the clapper.
            s.Hide = Hide.Glow;
            foreach (int side in Sides) s.Ball(0, V(side * .17f, 1.36f, .56f), .036f, 0xe9b45a, 8, 5, V(1.4f, .7f, .7f));
            s.Hide = Hide.Skin;
            s.Sheet((u, v) => { float a = u * 2 * PI, r = .05f + .62f * v; return V(Sin(a) * r, 1.5f - .16f * v + .05f * Sin(a * 5 + v * 9), Cos(a) * r); }, (u, v) => (0, 0, 0), 16, 4, (u, v) => Shade(0x2b1f1c, .7f + .3f * v), .01f);
            s.Hide = Hide.Metal;
            s.Horn(Bell.Tongue, V(0, 2.2f, 0), V(0, 1.12f, 0), .035f, .05f, iron, iron, 7);
            s.Ball(Bell.Tongue, V(0, 1.02f, 0), .15f, iron, 11, 8, V(1, 1.15f, 1));
            // It walks on what held it up: four posts of the belfry.
            for (int i = 0; i < 4; i++)
            {
                int hip = Bell.Legs + i * 3;
                Vector3 a = s[hip], k = s[hip + 1], c = s[hip + 2], way = Vector3.Normalize(V(c.X, 0, c.Z));
                s.Hide = Hide.Bark;
                s.Horn(hip, a, k, .1f, .085f, oak, oak, 8); s.Horn(hip + 1, k + Y * .1f, c + Y * .06f, .1f, .13f, oak, Shade(oak, .7f), 8);
                s.Hide = Hide.Metal;
                s.Ball(hip + 1, k, .135f, iron, 10, 7);
                foreach (float t in new[] { .25f, .62f, .93f }) s.Ring(hip + 1, Vector3.Lerp(k, c, t), .1f + .03f * t, .02f, Quaternion.Identity, iron, 12, 5);
                for (int n = -1; n < 2; n++) s.Horn(hip + 2, c + Y * .03f, c + Vector3.Transform(way, Q(0, n * .75f)) * .29f - Y * .08f, .07f, .012f, iron, 0x77706a, 5);
            }
            // The headstock, with the four that used to answer it.
            s.Hide = Hide.Bark;
            s.Horn(Bell.Yoke, V(-1.08f, 3.04f, 0), V(1.08f, 3.04f, 0), .12f, .12f, oak, Shade(oak, 1.2f), 8);
            foreach (int side in Sides) { foreach (int n in Sides) s.Horn(Bell.Yoke, new[] { V(side * .2f, 2.6f, n * .16f), V(side * .17f, 2.9f, n * .15f), V(side * .15f, 3.2f, n * .05f) }, .04f, .035f, iron, iron, 6); s.Hide = Hide.Metal; s.Ring(Bell.Yoke, V(side * .66f, 3.04f, 0), .125f, .025f, Q(0, 0, PI / 2), iron, 12, 5); s.Ball(Bell.Yoke, V(side * 1.1f, 3.04f, 0), .125f, iron, 9, 6, V(.6f, 1, 1)); s.Hide = Hide.Bark; }
            for (int i = 0; i < 4; i++)
            {
                int joint = Bell.Chimes + i; Vector3 top = s[joint]; float size = .15f + .03f * (i % 2);
                s.Hide = Hide.Metal;
                s.Sheet((u, v) => { float a = u * 2 * PI, r = size * (.35f + .45f * Pow(v, .5f) + .35f * v * v * v); return top + V(Sin(a) * r, -.06f - size * 1.7f * v, Cos(a) * r); }, (u, v) => (joint, joint, 0), 14, 6, (u, v) => Blend(green, bronze, .4f + .5f * v), .014f);
                s.Horn(joint, top, top - Y * .08f, .02f, .03f, iron, iron, 5); s.Ball(joint, top - Y * (.1f + size * 1.75f), .032f, iron, 6, 4);
            }
            // Arms of chain and iron, with a mallet each.
            foreach (int side in Sides)
            {
                int arm = side < 0 ? Bell.Arms : Bell.Arms + 3;
                Vector3 a = s[arm], e = s[arm + 1], h = s[arm + 2], down = Vector3.Normalize(h - e);
                s.Hide = Hide.Metal;
                s.Ball(arm, a, .13f, bronze, 10, 7); s.Horn(arm, a, e, .05f, .045f, iron, iron, 7); s.Ball(arm + 1, e, .09f, bright, 9, 6);
                s.Horn(arm + 1, e, h, .045f, .04f, iron, iron, 7); s.Ring(arm + 1, Vector3.Lerp(e, h, .5f), .055f, .02f, Aim(Y, X, down, X), bright, 10, 5);
                // The hand is a grip of four hooks on the haft.
                for (int k = 0; k < 4; k++) s.Ring(arm + 2, h + down * (.05f + .045f * k), .05f, .016f, Aim(Y, X, down, X), dark, 9, 4, .8f);
                s.Hide = Hide.Bark; s.Horn(arm + 2, h - down * .12f, h + down * .5f, .032f, .036f, oak, oak, 7);
                s.Hide = Hide.Metal;
                Vector3 head = h + down * .54f; s.Horn(arm + 2, head - Z * .23f, head + Z * .23f, .135f, .135f, bright, bright, 11);
                foreach (int n in Sides) s.Ring(arm + 2, head + Z * n * .18f, .135f, .022f, Q(PI / 2), dark, 14, 5);
            }
        }

        // They crowned him with iron, and it was a size too small. Since then
        // he goes by what he hears.
        internal const int Fingers = Man.Extra, Hems = Man.Extra + 8, Ears = Man.Extra + 16;
        static void BlindKing(Sculptor s)
        {
            const uint fur = 0x4a3f3b, light = 0x8a7768, skin = 0x5a4443, web = 0x4a2f33, gold = 0xa88a45;
            Stand(s, 1.02f, .16f, .38f, .25f, .25f, .4f, .2f, .5f, .62f, .1f, V(0, -.03f, .08f));
            foreach (int side in Sides)
            {
                // Three long fingers carry the wing, and a hook for climbing.
                int hand = L(Man.HandL, side);
                for (int i = 0; i < 4; i++) s.Joint(hand, s[hand]);
            }
            foreach (int side in Sides)
            {
                Vector3 tip = Finger(s[L(Man.HandL, side)], side, 2, 1), foot = V(side * .24f, .5f, -.1f);
                for (int i = 0; i < 4; i++) { float t = (i + 1) / 5f; s.Joint(Man.Pelvis, Vector3.Lerp(tip, foot, t) + Y * (.14f * Sin(PI * t))); }
            }
            foreach (int side in Sides) s.Joint(Man.Head, s[Man.Head] + V(side * .085f, .17f, -.01f));
            float up = s[Man.ArmR].Y;
            s.Hide = Hide.Fur; s.Flow = V(0, -1, -.25f); s.Dye = fur; s.Belly = 0; s.Mottle = .3f; s.Grain = 10; s.Loose = .06f; s.Rough = .012f; s.RoughGrain = 20;
            s.Lump(Man.Pelvis, V(0, 1.04f, -.01f), V(.2f, .17f, .17f)); s.Limb(Man.Pelvis, V(0, 1.1f, 0), V(0, 1.4f, .02f), .17f, .19f);
            s.Lump(Man.Chest, V(0, up - .1f, .03f), V(.29f, .27f, .235f)); s.Lump(Man.Chest, V(0, up - .05f, .16f), V(.17f, .2f, .13f), null, light);
            s.Lump(Man.Chest, V(0, up + .03f, -.05f), V(.25f, .13f, .17f));
            // A ruff, as kings have.
            for (int i = 0; i < 13; i++) { float a = i * 2 * PI / 13; s.Lump(Man.Chest, V(Sin(a) * .165f, up + .075f - .03f * Cos(a), .06f + Cos(a) * .15f), V(.06f, .1f, .06f), null, i % 2 == 0 ? light : 0x6e5d51); }
            s.Limb(Man.Chest, V(0, up + .06f, .05f), s[Man.Head] + V(0, .03f, -.02f), .115f, .085f);
            foreach (int side in Sides)
            {
                int a = L(Man.ArmL, side), t = L(Man.ThighL, side);
                s.Lump(a, s[a], .115f); Meat(s, a, s[a], s[a + 1], .1f, .085f, .05f, .35f); s.Hide = Hide.Skin; Meat(s, a + 1, s[a + 1], s[a + 2], .05f, .056f, .036f, .3f, default, skin); s.Lump(a + 2, s[a + 2], .05f, skin); s.Hide = Hide.Fur;
                Meat(s, t, s[t], s[t + 1], .125f, .105f, .055f); s.Hide = Hide.Skin; Meat(s, t + 1, s[t + 1], s[t + 2], .055f, .058f, .036f, .3f, V(0, 0, -.02f), skin);
                s.Hide = Hide.Leather; Foot(s, t + 2, side, .26f, .046f, 0x33282a);
                for (int k = -1; k < 2; k++) Nail(s, t + 2, s[t + 2] + V(side * .016f + k * .04f, -.075f, .19f), s[t + 2] + V(side * .02f + k * .05f, -.1f, .32f), .02f, Claw);
                s.Hide = Hide.Fur;
            }
            s.Grow(.042f, .026f, .32f);
            // The face of something that sees with its mouth.
            Vector3 head = s[Man.Head];
            s.Rough = 0; s.Hide = Hide.Skin; s.Dye = skin; s.Mottle = .2f; s.Grain = 22; s.Loose = .03f;
            s.Lump(Man.Head, head + V(0, .1f, .0f), V(.125f, .125f, .14f)); s.Lump(Man.Head, head + V(0, .045f, .12f), V(.085f, .07f, .085f), null, 0x7a5a56);
            foreach (int side in Sides)
            {
                s.Lump(Man.Head, head + V(side * .075f, .05f, .075f), V(.045f, .045f, .06f)); s.Hollow(Man.Head, head + V(side * .024f, .072f, .205f), V(.014f, .02f, .03f), 0x1e1213);
                // A nose folded like a leaf, to aim the scream.
                s.Lump(Man.Head, head + V(side * .03f, .11f, .17f), V(.018f, .045f, .016f), Q(-.35f, 0, side * -.35f), 0x8f6d66);
            }
            s.Lump(Man.Head, head + V(0, .13f, .165f), V(.014f, .055f, .014f), Q(-.4f), 0x8f6d66);
            s.Hollow(Man.Head, head + V(0, -.012f, .15f), V(.06f, .026f, .08f), 0x2b1013);
            s.Limb(Man.Jaw, s[Man.Jaw] + V(0, .005f, -.02f), s[Man.Jaw] + V(0, -.02f, .1f), .062f, .036f); s.Lump(Man.Jaw, s[Man.Jaw] + V(0, .015f, .05f), V(.035f, .012f, .06f), null, 0x8a3b3f);
            s.Grow(.0215f, .013f, .42f);
            Teeth(s, Man.Head, head + V(-.052f, .008f, .14f), head + V(.052f, .008f, .14f), V(0, 0, .05f), 8, .034f, .008f, false); Teeth(s, Man.Jaw, s[Man.Jaw] + V(-.042f, .02f, .06f), s[Man.Jaw] + V(.042f, .02f, .06f), V(0, 0, .045f), 7, .03f, .0075f, true);
            foreach (int side in Sides) { s.Hide = Hide.Rock; s.Horn(Man.Head, head + V(side * .037f, .0f, .182f), head + V(side * .04f, -.085f, .19f), .011f, .0015f, Tooth, 0xefe8d2, 5); }
            // The crown sits where his eyes were.
            s.Hide = Hide.Metal;
            s.Tube(t => { float a = t * 2 * PI; return head + V(Sin(a) * .137f, .135f + .02f * Cos(a), .01f + Cos(a) * .152f); }, t => (Man.Head, Man.Head, 0), t => .03f, 22, 6, (t, a) => gold, .45f, Y);
            for (int i = 0; i < 9; i++) { float a = i * 2 * PI / 9; Vector3 at = head + V(Sin(a) * .14f, .15f + .02f * Cos(a), .01f + Cos(a) * .155f), out1 = V(Sin(a), 0, Cos(a)); s.Horn(Man.Head, at, at + out1 * .035f + Y * (i % 2 == 0 ? .17f : .1f), .019f, .003f, gold, 0xd8b968, 5); if (i % 2 == 0) { s.Hide = Hide.Wet; s.Ball(Man.Head, at + out1 * .02f, .014f, 0x5c1620, 7, 5); s.Hide = Hide.Metal; } }
            foreach (int side in Sides) { s.Hide = Hide.Leather; Vector3 at = head + V(side * .058f, .11f, .148f); s.Horn(Man.Head, at, at + V(side * .012f, -.1f, .012f), .011f, .002f, 0x4a1518, 0x2c0c0e, 5); } // where it bit
            // Ears as tall as his head.
            foreach (int side in Sides)
            {
                int ear = side < 0 ? Ears : Ears + 1; Vector3 root = s[ear];
                s.Hide = Hide.Skin;
                s.Sheet((u, v) => { float a = (u - .5f) * 2.5f, w = .125f * Sin(PI * (.2f + .72f * v)) * (1 + .06f * Cos(v * 34)); return root + V(side * (.05f * v + .12f * v * v) + Sin(a) * w, -.03f + .4f * v, .05f * v - Cos(a) * w * .75f + .04f); }, (u, v) => (ear, ear, 0), 8, 7, (u, v) => Shade(Blend(0x8a5a55, skin, Abs(u - .5f) * 2), .85f + .2f * Cos(v * 34)), .009f);
            }
            // The wings.
            foreach (int side in Sides)
            {
                int hand = L(Man.HandL, side), first = side < 0 ? Fingers : Fingers + 4, hem = side < 0 ? Hems : Hems + 4, arm = L(Man.ArmL, side);
                s.Hide = Hide.Skin;
                for (int i = 0; i < 3; i++) { int me = i; s.Tube(t => Finger(s[L(Man.HandL, side)], side, me, t), t => (first + me, first + me, 0), t => (.026f - .02f * t) * (1 + .5f * Exp(-Pow((t - .42f) / .04f, 2))), 9, 5, (t, a) => Blend(skin, 0x2f2224, t)); }
                s.Hide = Hide.Leather; Vector3 w = s[hand];
                s.Horn(first + 3, new[] { w, w + V(side * .02f, .1f, .07f), w + V(side * .0f, .16f, .15f), w + V(-side * .01f, .12f, .21f) }, .026f, .002f, 0x33282a, Claw, 6);
                s.Hide = Hide.Skin;
                uint Vein(float u, float v) => Shade(Blend(web, 0x6b4246, .5f + .5f * Cos(u * 25 + 2 * Sin(v * 8))), 1.06f - .35f * v + .08f * Sin(v * 40));
                for (int i = 0; i < 2; i++)
                {
                    int me = i;
                    s.Sheet((u, v) => { float edge = 1 - .16f * Sin(PI * u); return Vector3.Lerp(Finger(s[L(Man.HandL, side)], side, me, v * edge), Finger(s[L(Man.HandL, side)], side, me + 1, v * edge), u) + Z * (-.05f * Sin(PI * u) * v); }, (u, v) => (first + me, first + me + 1, u), 6, 7, (u, v) => Vein(u, v), .005f);
                }
                // From the last finger along the arm to the hip.
                var tops = new[] { first + 2, arm + 1, arm + 1, arm, Man.Chest, Man.Pelvis };
                var lows = new[] { first + 2, hem, hem + 1, hem + 2, hem + 3, Man.Pelvis };
                Vector3 Top(float u) { float at = u * 5; return at < 1 ? Vector3.Lerp(s[hand], Vector3.Lerp(s[hand], s[arm + 1], .35f), at) : at < 2 ? Vector3.Lerp(s[hand], s[arm + 1], .35f + .5f * (at - 1)) : at < 3 ? Vector3.Lerp(Vector3.Lerp(s[hand], s[arm + 1], .85f), Vector3.Lerp(s[arm + 1], s[arm], .4f), at - 2) : at < 4 ? Vector3.Lerp(Vector3.Lerp(s[arm + 1], s[arm], .4f), V(side * .2f, up - .08f, -.06f), at - 3) : Vector3.Lerp(V(side * .2f, up - .08f, -.06f), V(side * .17f, 1.05f, -.08f), at - 4); }
                Vector3 Low(float u) { float at = u * 5; int i = Math.Min(4, (int)at); Vector3 P(int k) => k == 0 ? Finger(s[L(Man.HandL, side)], side, 2, 1) : k == 5 ? V(side * .2f, .55f, -.1f) : s[hem + k - 1]; return Vector3.Lerp(P(i), P(i + 1), at - i); }
                s.Sheet((u, v) => Vector3.Lerp(Top(u), Low(u), v) - Z * (.07f * Sin(PI * v)), (u, v) => { int i = (int)(u * 5 + .5f); return (tops[i], lows[i], tops[i] == lows[i] ? 0 : v); }, 5, 7, (u, v) => Vein(u * 2, v), .005f);
            }
        }

        // Where the wing's long bones lie before anything has moved.
        static readonly float[] turn = { 1.35f, .72f, .1f }, far = { 1.25f, 1.12f, .92f };
        internal static Vector3 Finger(Vector3 wrist, int side, int which, float t)
        {
            float a = turn[which] + .22f * t * t;
            return wrist + V(side * Sin(a), -Cos(a), 0) * far[which] * t - Z * (.05f * Sin(PI * t));
        }
    }
}
