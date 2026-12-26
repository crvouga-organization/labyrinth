using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using Apiary = Labyrinth.Art.Apiary;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What the island itself has standing about: the places worth a walk,
    // the things an errand wants touched, and what trouble leaves behind.
    // Every shape keeps inside the footprint its card gives it.
    internal sealed partial class Fittings
    {
        const uint Turf = 0x595c33, Straw = 0xc2a45c, Peat = 0x4a3a2c, Rust = 0x7d4a30, Chalk = 0xe9e4d2, Thorn = 0x5a3b34;

        Vector3 Out(float turn, float radius, float y = 0) => new Vector3(Sin(turn) * radius, y, Cos(turn) * radius);

        // Both sides, for cloth and anything else thin.
        void Sheer(Vector3 a, Vector3 b, Vector3 c, uint color, byte kind, Vector3? d = null)
        {
            Face(a, b, c, color, kind, d);
            if (d.HasValue) Face(a, d.Value, c, color, kind, b); else Face(a, c, b, color, kind);
        }

        void Flag(Vector3 foot, float tall, uint dye, float fly, ulong seed = 1)
        {
            Rod(foot, foot + Y * tall, .035f, .024f, Oak, Wood, 7);
            const int folds = 6;
            float deep = Abs(fly) * .55f;
            for (int i = 0; i < folds; i++)
            {
                Vector3 On(int k, float drop) => foot + new Vector3(fly * k / folds, tall - .06f - drop - .05f * k / folds,
                    .09f * Sin(k * 1.4f + seed) * k / folds);
                float end = i == folds - 1 ? .12f : 0;
                Sheer(On(i, 0), On(i, deep), On(i + 1, deep - end), i % 2 == 0 ? dye : Dye(dye, 0x111111u, .18f), Weave, On(i + 1, end * .4f));
            }
            // Laced to the pole, above, below and between.
            for (int i = 0; i < 3; i++)
            {
                var at = foot + Y * (tall - .075f - (deep - .03f) * i / 2);
                Rod(at - Y * .014f, at + Y * .014f, .033f, .033f, Rope, Weave, 7, false, false);
                Lump(at + new Vector3(Sign(fly) * .036f, 0, 0), new Vector3(.013f, .016f, .013f), Rope, Weave, 6, 4);
            }
        }

        // A dry wall of rounded stones, one course on another.
        void Drystone(float from, float to, float radius, float lean, int courses, int count, ulong seed, float gapAt = -1, float gap = 0)
        {
            for (int j = 0; j < courses; j++)
            {
                float t = (j + .5f) / courses, y = from + (to - from) * t, r = radius * (1 - lean * t * t);
                for (int i = 0; i < count; i++)
                {
                    float a = 2 * PI * (i + .5f * (j % 2)) / count;
                    if (gap > 0 && y < gapAt && Abs(Atan2(Sin(a), Cos(a))) < gap) continue;
                    float luck = Rules.Unit(seed, (ulong)(j * 40 + i));
                    var at = Out(a, r, y);
                    Lump(at, new Vector3(PI * r / count * 1.12f, (to - from) / courses * .62f, .15f + .05f * luck),
                        luck > .7f ? Pale : luck > .35f ? Shade : 0x7d8474u, Matte, 7, 4, .22f, (ulong)(j * 17 + i), 0, a);
                }
            }
        }

        // Something with a light inside it, which shows from dusk. A flame of
        // its own burns by day as well.
        void Lantern(Vector3 at, Vector3 size, uint paper)
        {
            int first = Vertices.Count;
            Lump(at, size, paper, Glass, 12, 7);
            for (int i = first; i < Vertices.Count; i++)
            {
                var v = Vertices[i];
                Vertices[i] = new Vertex(v.Position, v.Normal, v.Color, v.Material, (byte)(DistrictPanels.Lamp | v.Detail & 3));
            }
        }

        // The same closed form, turned to face outward.
        void Lump(Vector3 at, Vector3 size, uint color, byte kind, int sides, int rings, float rough, ulong seed, float taper, float yaw)
        {
            var part = new Fittings();
            part.Lump(default, size, color, kind, sides, rings, rough, seed, taper);
            Add(part, at, yaw);
        }

        public static Fittings Landmark(PlaceKind kind)
        {
            var f = new Fittings();
            switch (kind)
            {
                case PlaceKind.Beacon:
                    f.Masonry(Y * .22f, 2.3f, .44f, 2.3f, Shade, .3f);
                    f.Masonry(Y * .62f, 1.7f, .4f, 1.7f, Pale, .22f);
                    f.Masonry(Y * 1.7f, .9f, 1.8f, .9f, 0x8b8772, .12f, .18f);
                    f.Masonry(Y * 2.68f, 1.05f, .18f, 1.05f, Shade, .14f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = 2 * PI * i / 8;
                        f.Rod(f.Out(a, .3f, 2.78f), f.Out(a, .5f, 3.5f), .022f, .022f, Rust, Metal, 5);
                    }
                    f.Band(2.95f, .35f, .025f, Rust, 16); f.Band(3.42f, .48f, .03f, Rust, 16);
                    for (int i = 0; i < 7; i++) f.Lump(f.Out(i * 2.4f, .06f + .03f * i, 2.95f), new Vector3(.13f, .1f, .12f), Char, Matte, 7, 5, .3f, (ulong)i);
                    for (int i = 0; i < 6; i++) f.Rod(new Vector3(-.2f, .95f + i * .32f, .47f - .03f * i), new Vector3(.2f, .95f + i * .32f, .47f - .03f * i), .02f, .02f, Rust, Metal, 5);
                    break;
                case PlaceKind.Well:
                    f.Drystone(0, .78f, .82f, 0, 4, 13, 3);
                    f.Rod(Y * .02f, Y * .3f, .74f, .74f, 0x10181a, Metal, 16);
                    for (int i = 0; i < 13; i++) f.Lump(f.Out(2 * PI * i / 13, .82f, .82f), new Vector3(.21f, .07f, .2f), Pale, Matte, 7, 4, .15f, (ulong)i, 0, 2 * PI * i / 13);
                    foreach (int s in Sides)
                    {
                        f.Rod(new Vector3(s * .92f, 0, 0), new Vector3(s * .86f, 2.05f, 0), .07f, .055f, Oak, Wood, 7);
                        for (int i = 0; i < 4; i++)
                        {
                            float a = -1.05f + i * .7f, b = a + .7f, tint = i % 2;
                            f.Sheer(new Vector3(a, 2.0f, s * .72f), new Vector3(b, 2.0f, s * .72f), new Vector3(b, 2.5f, 0), tint == 0 ? 0x6e5a40u : 0x5f4d38u, Wood, new Vector3(a, 2.5f, 0));
                        }
                    }
                    f.Rod(new Vector3(-.94f, 1.62f, 0), new Vector3(1.12f, 1.62f, 0), .07f, .07f, Cedar, Wood, 9);
                    f.Rod(new Vector3(1.12f, 1.62f, 0), new Vector3(1.12f, 1.32f, .1f), .022f, .022f, Iron, Metal, 6);
                    for (int i = 0; i < 5; i++) f.Rod(new Vector3(-.2f + i * .075f, 1.62f, 0), new Vector3(-.13f + i * .075f, 1.62f, 0), .092f, .092f, Rope, Wood, 9);
                    f.Rod(new Vector3(.06f, 1.6f, .07f), new Vector3(.06f, 1.06f, .07f), .014f, .014f, Rope, Wood, 5);
                    f.Rod(new Vector3(.06f, .82f, .07f), new Vector3(.06f, 1.04f, .07f), .1f, .13f, Ash, Wood, 10);
                    break;
                case PlaceKind.Barrow:
                    // Turf over stone. The door faces whoever comes up to it.
                    f.Lump(new Vector3(0, .05f, -.35f), new Vector3(1.5f, 1.25f, 1.25f), Turf, Matte, 18, 9, .08f, 5);
                    f.Lump(new Vector3(.35f, .95f, -.5f), new Vector3(.7f, .32f, .6f), 0x63683a, Matte, 10, 5, .2f, 6, soft: true);
                    foreach (int s in Sides) f.Masonry(new Vector3(s * .5f, .52f, .82f), .3f, 1.04f, .42f, s < 0 ? Pale : Shade, .07f, .06f);
                    f.Masonry(new Vector3(0, 1.17f, .82f), 1.5f, .28f, .5f, Pale, .08f);
                    f.Face(new Vector3(-.36f, 0, .74f), new Vector3(.36f, 0, .74f), new Vector3(.36f, 1.05f, .74f), 0x14110f, Matte, new Vector3(-.36f, 1.05f, .74f));
                    for (int i = 0; i < 9; i++)
                    {
                        float a = .75f + (2 * PI - 1.5f) * i / 8;
                        f.Lump(f.Out(a, 1.42f, .12f), new Vector3(.24f, .26f + .08f * (i % 3), .17f), i % 2 == 0 ? Pale : Shade, Matte, 7, 5, .25f, (ulong)i, 0, a);
                    }
                    f.Symbol(1, new Vector3(0, 1.17f, 1.075f), X, .1f, 0x4d4a3e);
                    break;
                case PlaceKind.Gibbet:
                    f.Rod(-Y * .1f, Y * 4.1f, .13f, .1f, Dark, Wood, 8);
                    f.Rod(new Vector3(0, 3.85f, -.2f), new Vector3(0, 3.95f, 1.35f), .08f, .06f, Dark, Wood, 8);
                    f.Rod(new Vector3(0, 3.1f, .06f), new Vector3(0, 3.86f, .8f), .05f, .05f, Dark, Wood, 7);
                    f.Rod(new Vector3(0, 3.92f, 1.2f), new Vector3(0, 3.3f, 1.2f), .02f, .02f, Rust, Metal, 5);
                    for (int i = 0; i < 7; i++)
                    {
                        float a = 2 * PI * i / 7;
                        var o = new Vector3(0, 0, 1.2f);
                        f.Rod(o + f.Out(a, .26f, 1.75f), o + f.Out(a, .31f, 2.8f), .014f, .014f, Rust, Metal, 5);
                        f.Rod(o + f.Out(a, .31f, 2.8f), o + Y * 3.3f, .014f, .014f, Rust, Metal, 5);
                    }
                    foreach (float y in new[] { 1.75f, 2.3f, 2.8f }) for (int i = 0; i < 12; i++)
                    {
                        float a = 2 * PI * i / 12, b = 2 * PI * (i + 1) / 12, r = y < 2 ? .26f : y < 2.5f ? .29f : .31f;
                        f.Rod(new Vector3(0, 0, 1.2f) + f.Out(a, r, y), new Vector3(0, 0, 1.2f) + f.Out(b, r, y), .018f, .018f, Rust, Metal, 5);
                    }
                    for (int i = 0; i < 5; i++) f.Lump(f.Out(2 * PI * i / 5, .28f, .08f), new Vector3(.17f, .13f, .16f), Shade, Matte, 7, 5, .25f, (ulong)i);
                    // Somebody still lives here.
                    f.Lump(new Vector3(.02f, 4.02f, .52f), new Vector3(.06f, .07f, .11f), Char, Weave, 7, 5);
                    f.Lump(new Vector3(.02f, 4.1f, .6f), new Vector3(.04f, .04f, .05f), Char, Weave, 6, 4);
                    f.Rod(new Vector3(.02f, 4.1f, .64f), new Vector3(.02f, 4.09f, .7f), .012f, .002f, Bronze, Matte, 4);
                    break;
                case PlaceKind.Hives:
                    f.Skeps();
                    break;
                case PlaceKind.Kiln:
                    f.Lump(new Vector3(0, .06f, -.15f), new Vector3(1.3f, 1.35f, 1.15f), Peat, Matte, 16, 8, .1f, 8);
                    f.Lump(new Vector3(-.3f, .5f, -.3f), new Vector3(1, .85f, .85f), Turf, Matte, 12, 6, .2f, 9, soft: true);
                    f.Rod(new Vector3(0, 1.28f, -.15f), new Vector3(0, 1.52f, -.15f), .24f, .19f, Shade, Matte, 10);
                    f.Lump(new Vector3(0, 1.52f, -.15f), new Vector3(.15f, .03f, .15f), Ember, Glass, 9, 4, .2f);
                    foreach (int s in Sides) f.Masonry(new Vector3(s * .32f, .28f, .98f), .2f, .56f, .26f, Shade, .05f);
                    f.Masonry(new Vector3(0, .63f, .98f), .86f, .15f, .28f, Pale, .05f);
                    f.Face(new Vector3(-.22f, 0, .99f), new Vector3(.22f, 0, .99f), new Vector3(.22f, .56f, .97f), Char, Matte, new Vector3(-.22f, .56f, .97f));
                    f.Lump(new Vector3(0, .07f, 1.02f), new Vector3(.18f, .05f, .07f), Ember, Glass, 8, 4, .3f);
                    for (int i = 0; i < 6; i++)
                        f.Rod(new Vector3(.86f + .17f * (i % 3) - .05f * (i / 3), .1f + .17f * (i / 3), .15f), new Vector3(.86f + .17f * (i % 3) - .05f * (i / 3), .1f + .17f * (i / 3), .95f), .085f, .08f, i % 2 == 0 ? Heart : 0x6e5a40u, Wood, 8);
                    break;
                case PlaceKind.Tower: return Lookout((x, z) => 0);
                case PlaceKind.Boathouse:
                    foreach (int s in Sides)
                    {
                        for (int i = 0; i < 4; i++) f.Rod(new Vector3(s * 1.12f, -.1f, -1.1f + i * .72f), new Vector3(s * 1.12f, 1.75f, -1.1f + i * .72f), .06f, .05f, Oak, Wood, 6);
                        for (int i = 0; i < 6; i++) f.Block(new Vector3(s * 1.13f, .2f + i * .27f, -.05f), .04f, .25f, 2.25f, i % 3 == 0 ? 0x6f7b74u : i % 3 == 1 ? 0x7f867au : 0x667069u, Wood);
                        for (int i = 0; i < 5; i++)
                        {
                            float z = -1.28f + i * .5f;
                            f.Sheer(new Vector3(s * 1.36f, 1.62f, z), new Vector3(s * 1.36f, 1.62f, z + .5f), new Vector3(0, 2.42f, z + .5f), i % 2 == 0 ? 0x6a5a45u : 0x5a4c3bu, Wood, new Vector3(0, 2.42f, z));
                        }
                    }
                    for (int i = 0; i < 8; i++) f.Block(new Vector3(-.98f + i * .28f, .98f + .1f * (3.5f - Abs(i - 3.5f)), -1.14f), .26f, 1.96f + .2f * (3.5f - Abs(i - 3.5f)), .04f, i % 2 == 0 ? 0x6f7b74u : 0x7f867au, Wood);
                    foreach (int s in Sides) f.Block(new Vector3(s * .42f, .13f, .1f), .12f, .26f, 1.8f, Heart, Wood);
                    f.Coil(new Vector3(-.75f, .02f, .55f), .2f, 4);
                    foreach (int s in Sides) f.Rod(new Vector3(.85f, .1f + .14f * s, -.9f), new Vector3(.95f, 1.5f + .1f * s, .85f), .024f, .03f, Ash, Wood, 6);
                    f.Rod(new Vector3(0, 2.1f, 1.18f), new Vector3(0, 1.7f, 1.18f), .012f, .012f, Rope, Wood, 4);
                    break;
                case PlaceKind.Stones:
                    // One that everybody means, and eight that keep it company.
                    f.Masonry(new Vector3(0, 1.75f, -.1f), .86f, 3.5f, .5f, 0x7f7d6e, .16f, .22f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = 2 * PI * i / 8 + .39f, tall = .95f + .7f * Rules.Unit(21, (ulong)i);
                        var stone = new Fittings();
                        stone.Masonry(Y * (tall / 2 - .06f), .4f, tall, .24f, i % 3 == 0 ? Pale : i % 3 == 1 ? Shade : 0x7d8474u, .08f, .25f);
                        f.Add(stone, f.Out(a, 1.02f), a, .07f * Sin(i * 2.1f), .06f * Cos(i * 1.7f));
                        f.Lump(f.Out(a, 1.12f, .04f), new Vector3(.2f, .09f, .14f), Moss, Matte, 7, 4, .3f, (ulong)i, soft: true);
                    }
                    f.Symbol(0, new Vector3(0, 2.4f, .13f), X, .2f, 0x55594e); f.Symbol(2, new Vector3(0, 1.8f, .15f), X, .2f, 0x55594e);
                    break;
                case PlaceKind.Trap:
                    foreach (int s in Sides) for (int i = 0; i < 9; i++)
                    {
                        var at = new Vector3(s * (.12f + .085f * i), 0, .75f - .18f * i);
                        f.Rod(at - Y * .1f, at + Y * (.62f + .1f * (i % 3)), .024f, .018f, Heart, Wood, 5);
                        if (i > 0) for (int k = 0; k < 3; k++)
                        {
                            var was = new Vector3(s * (.12f + .085f * (i - 1)), 0, .93f - .18f * i);
                            f.Rod(was + Y * (.12f + k * .19f + .02f * (i % 2)), at + Y * (.12f + k * .19f - .02f * (i % 2)), .015f, .015f, 0x8a7350, Wood, 4);
                        }
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        float t = i / 7f, r = .24f * (1 - .55f * t);
                        for (int k = 0; k < 10; k++)
                        {
                            float a = 2 * PI * k / 10, b = 2 * PI * (k + 1) / 10;
                            Vector3 On(float q) => new Vector3(.62f + Cos(q) * r, .26f + Sin(q) * r, .55f - .75f * t);
                            f.Rod(On(a), On(b), .011f, .011f, 0x9a7f52, Wood, 4, false, false);
                        }
                    }
                    f.Lump(new Vector3(.6f, .1f, .35f), new Vector3(.05f, .06f, .17f), 0x8fa3a8, Metal, 7, 5, 0, 1, .4f);
                    f.Rod(new Vector3(-.7f, 0, .4f), new Vector3(-.72f, 1.5f, .42f), .035f, .03f, Oak, Wood, 6);
                    f.Sheer(new Vector3(-.72f, 1.46f, .42f), new Vector3(-.7f, 1.2f, .42f), new Vector3(-.4f, 1.3f, .5f), Sea, Weave);
                    break;
                case PlaceKind.Orchard:
                {
                    Vector3 fork = new Vector3(.06f, 1.35f, 0);
                    f.Rod(-Y * .1f, new Vector3(-.04f, .6f, .03f), .24f, .17f, 0x5a4a3a, Wood, 9);
                    f.Rod(new Vector3(-.04f, .6f, .03f), fork, .17f, .14f, 0x5a4a3a, Wood, 9);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = 2 * PI * i / 6 + .3f;
                        Vector3 elbow = fork + f.Out(a, .55f, .45f + .1f * (i % 2)), end = fork + f.Out(a + .25f, 1.15f, .95f + .2f * (i % 3));
                        f.Rod(fork, elbow, .1f, .06f, 0x5a4a3a, Wood, 7); f.Rod(elbow, end, .06f, .025f, 0x5a4a3a, Wood, 6);
                        // Twigs in leaf all round the end of the bough.
                        for (int k = 0; k < 7; k++)
                        {
                            float b = k * 2.4f + i, luck = Rules.Unit(41, (ulong)(i * 9 + k)); var from = Vector3.Lerp(elbow, end, .35f + .65f * luck);
                            f.Branch(from, from + f.Out(b, .55f + .2f * luck, .34f - .42f * (k % 3) / 2f), .14f, 7, k % 2 == 0 ? 0x55702fu : 0x637a3au, (ulong)(i * 9 + k), .35f);
                        }
                        for (int k = 0; k < 4; k++)
                        {
                            float b = a + k * 1.7f;
                            f.Lump(end + f.Out(b, .52f, -.18f + .13f * (k % 3)), new Vector3(.055f, .055f, .055f), k % 2 == 0 ? 0xb03a2au : 0xc9702eu, Matte, 7, 5);
                        }
                    }
                    for (int k = 0; k < 12; k++)
                    {
                        float b = k * 2.4f, luck = Rules.Unit(42, (ulong)k); var from = fork + f.Out(b, .25f + .3f * luck, .55f + .5f * luck);
                        f.Rod(fork, from, .035f, .016f, 0x5a4a3a, Wood, 5, false, false);
                        f.Branch(from, from + f.Out(b + .4f, .45f, .45f + .3f * luck), .145f, 7, k % 2 == 0 ? 0x637a3au : 0x6d8a40u, (ulong)k + 90, .2f);
                    }
                    for (int i = 0; i < 9; i++) f.Lump(f.Out(i * 2.4f, .4f + .07f * i, .05f), new Vector3(.05f, .05f, .05f), i % 3 == 0 ? 0x8a5a30u : 0xb03a2au, Matte, 7, 5);
                    foreach (int s in Sides) f.Rod(new Vector3(.28f + s * .17f, 0, .72f), new Vector3(.18f + s * .12f, 2.1f, .16f), .022f, .02f, Ash, Wood, 6);
                    for (int i = 0; i < 6; i++) { float t = .12f + i * .15f; f.Rod(new Vector3(.11f - .06f * t, 2.1f * t, .72f - .56f * t), new Vector3(.45f - .14f * t, 2.1f * t, .72f - .56f * t), .016f, .016f, Ash, Wood, 5); }
                    break;
                }
                case PlaceKind.Smokehouse:
                    f.Masonry(Y * .16f, 2, .32f, 1.9f, Shade, .1f);
                    foreach (int s in Sides) for (int i = 0; i < 7; i++)
                    {
                        f.Block(new Vector3(s * .9f, .46f + i * .25f, 0), .05f, .235f, 1.75f, i % 2 == 0 ? Dark : 0x3b2a26u, Wood);
                        if (s < 0 || i > 5) f.Block(new Vector3(0, .46f + i * .25f, s * .87f), 1.8f, .235f, .05f, i % 2 == 0 ? Dark : 0x3b2a26u, Wood);
                        else foreach (int k in Sides) f.Block(new Vector3(k * .66f, .46f + i * .25f, .87f), .5f, .235f, .05f, i % 2 == 0 ? Dark : 0x3b2a26u, Wood);
                    }
                    f.Face(new Vector3(-.42f, .32f, .8f), new Vector3(.42f, .32f, .8f), new Vector3(.42f, 1.85f, .8f), 0x120d0b, Matte, new Vector3(-.42f, 1.85f, .8f));
                    f.Lump(new Vector3(0, .37f, .82f), new Vector3(.3f, .05f, .05f), Ember, Glass, 8, 4, .3f);
                    foreach (int s in Sides) for (int i = 0; i < 4; i++)
                    {
                        float x = -1.1f + i * .55f;
                        f.Sheer(new Vector3(x, 2.05f, s * 1.1f), new Vector3(x + .55f, 2.05f, s * 1.1f), new Vector3(x + .55f, 2.75f, 0), i % 2 == 0 ? 0x6e5a40u : 0x5f4d38u, Wood, new Vector3(x, 2.75f, 0));
                        f.Face(new Vector3(s * .9f, 2.1f, -.85f * s), new Vector3(s * .9f, 2.1f, .85f * s), new Vector3(s * .9f, 2.72f, 0), Dark, Wood);
                    }
                    f.Block(new Vector3(0, 2.86f, 0), .5f, .22f, .34f, Heart, Wood); f.Block(new Vector3(0, 3, 0), .64f, .05f, .5f, Dark, Wood);
                    for (int i = 0; i < 3; i++)
                    {
                        var at = new Vector3(-.28f + i * .28f, 1.45f, .93f);
                        f.Rod(at + Y * .3f, at + Y * .1f, .01f, .01f, Rope, Wood, 4);
                        f.Lump(at, new Vector3(.09f, .16f, .08f), 0x7e3f2c, Matte, 8, 6, .12f, (ulong)i, .3f);
                        f.Rod(at - Y * .13f, at - Y * .24f, .025f, .022f, Bone, Matte, 6);
                    }
                    break;
                case PlaceKind.Cell:
                    f.Drystone(0, 2.05f, 1.12f, .78f, 9, 14, 11, 1.1f, .38f);
                    f.Lump(Y * .95f, new Vector3(1.02f, 1.12f, 1.02f), 0x4d5048, Matte, 14, 8);
                    f.Lump(Y * 2.08f, new Vector3(.34f, .1f, .34f), Pale, Matte, 8, 4, .2f, 3);
                    f.Masonry(new Vector3(0, 1.16f, .96f), .95f, .16f, .34f, Pale, .05f);
                    f.Face(new Vector3(-.34f, 0, 1.03f), new Vector3(.34f, 0, 1.03f), new Vector3(.3f, 1.09f, .99f), 0x100e0c, Matte, new Vector3(-.3f, 1.09f, .99f));
                    f.Block(new Vector3(.75f, .2f, .92f), .5f, .06f, .3f, Ash, Wood); foreach (int s in Sides) f.Lump(new Vector3(.75f + s * .17f, .09f, .92f), new Vector3(.09f, .1f, .12f), Shade, Matte, 7, 5, .2f);
                    f.Candle(new Vector3(.66f, .23f, .92f), .12f); f.Jar(new Vector3(.86f, .23f, .92f), .15f, 0x8a4b3a, Oak);
                    for (int i = 0; i < 4; i++) f.Lump(f.Out(1.6f + i * 1.1f, .95f, .62f + .2f * i), new Vector3(.2f, .07f, .12f), Moss, Matte, 7, 4, .3f, (ulong)i, soft: true);
                    break;
                case PlaceKind.Cart:
                {
                    var bed = new Fittings();
                    for (int i = 0; i < 5; i++) bed.Block(new Vector3(-.4f + i * .2f, 0, 0), .185f, .045f, 1.8f, i % 2 == 0 ? Cedar : 0x7e5236u, Wood);
                    foreach (int s in Sides)
                    {
                        bed.Rod(new Vector3(s * .47f, .04f, -.9f), new Vector3(s * .4f, .02f, 1.9f), .04f, .03f, Oak, Wood, 6);
                        for (int i = 0; i < 4; i++) bed.Rod(new Vector3(s * .49f, 0, -.8f + i * .5f), new Vector3(s * .56f, .45f, -.8f + i * .5f), .024f, .02f, Oak, Wood, 5);
                        if (s < 0) for (int i = 0; i < 2; i++) bed.Block(new Vector3(s * (.52f + .03f * i), .17f + .2f * i, -.05f), .03f, .16f, 1.7f, Ash, Wood);
                    }
                    f.Add(bed, new Vector3(-.05f, .42f, -.25f), .1f, .13f, -.34f);
                    f.Wheel(new Vector3(-.68f, .52f, -.2f), .5f, .18f); // still on
                    var loose = new Fittings();
                    loose.Wheel(default, .5f, 0);
                    f.Add(loose, new Vector3(.82f, .1f, .55f), .3f, 0, PI / 2 - .12f);
                    f.Sack(new Vector3(.45f, 0, -.5f), .24f, Canvas); f.Sack(new Vector3(.75f, 0, -.18f), .19f, 0xa58d5e);
                    f.Block(new Vector3(.2f, .16f, .75f), .45f, .32f, .36f, Cedar, Wood, .02f);
                    break;
                }
                case PlaceKind.Bank:
                    f.Lump(new Vector3(0, -.05f, 0), new Vector3(1.15f, .3f, .85f), 0xcdb98a, Matte, 16, 6, .12f, 4);
                    f.Lump(new Vector3(.4f, -.02f, -.3f), new Vector3(.7f, .34f, .5f), 0xd8c698, Matte, 12, 6, .15f, 5, soft: true);
                    f.Rod(new Vector3(-.85f, .16f, -.25f), new Vector3(.35f, .36f, -.55f), .085f, .05f, 0xa99c86, Wood, 7);
                    f.Rod(new Vector3(-.2f, .28f, -.42f), new Vector3(-.05f, .72f, -.52f), .04f, .015f, 0xa99c86, Wood, 6);
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 2.4f;
                        f.Lump(f.Out(a, .35f + .06f * i, .2f - .012f * i), new Vector3(.055f, .022f, .045f), i % 3 == 0 ? 0xe9ddc6u : i % 3 == 1 ? 0xc98f76u : 0x9fb0acu, Matte, 7, 4, .2f, (ulong)i, soft: true);
                    }
                    break;
            }
            return f;
        }

        // In the plane of its own axle, which is X.
        void Wheel(Vector3 at, float r, float lean)
        {
            var w = new Fittings();
            const int parts = 14;
            for (int i = 0; i < parts; i++)
            {
                float a = 2 * PI * i / parts, b = 2 * PI * (i + 1) / parts;
                Vector3 On(float q, float s) => new Vector3(0, Cos(q) * s, Sin(q) * s);
                w.Rod(On(a, r), On(b, r), .04f, .04f, Oak, Wood, 6, false, false);
                if (i % 2 == 0) w.Rod(On(a, .07f), On(a, r), .024f, .02f, Ash, Wood, 5);
            }
            w.Rod(-X * .1f, X * .1f, .08f, .08f, Heart, Wood, 9);
            Add(w, at, 0, 0, lean);
        }

        // What an errand asks to have touched, before and after.
        public static Fittings Token(Quest quest, bool done)
        {
            var f = new Fittings();
            switch (quest)
            {
                case Quest.Letter:
                    f.Rod(-Y * .1f, Y * .92f, .05f, .045f, Oak, Wood, 7);
                    f.Block(new Vector3(0, 1.04f, 0), .3f, .26f, .24f, Cedar, Wood, .01f);
                    f.Block(new Vector3(0, 1.08f, .123f), .2f, .025f, .01f, Char, Matte, .002f);
                    foreach (int s in Sides) f.Sheer(new Vector3(s * .2f, 1.15f, -.15f), new Vector3(s * .2f, 1.15f, .16f), new Vector3(0, 1.27f, .16f), 0x5f4d38, Wood, new Vector3(0, 1.27f, -.15f));
                    if (done) f.Block(new Vector3(.02f, 1.1f, .15f), .17f, .012f, .1f, Chalk, Matte, .002f);
                    break;
                case Quest.Watch:
                    for (int i = 0; i < 3; i++) { float a = 2 * PI * i / 3; f.Rod(f.Out(a, .3f, 0), f.Out(a + PI, .12f, .85f), .022f, .02f, Iron, Metal, 5); }
                    f.Grate(default, .70f, .97f, .15f, .27f, 11, Dye(Wrought, Rust, .3f));
                    f.Coals(Y * .84f, .23f, 13, done);
                    if (done) f.Fire(Y * .95f, .5f, 7, .12f);
                    break;
                case Quest.Bones:
                    if (done)
                    {
                        for (int i = 0; i < 14; i++) f.Lump(f.Out(i * 2.4f, .05f + .025f * i, .19f - .011f * i), new Vector3(.12f, .08f, .1f), i % 2 == 0 ? Shade : Pale, Matte, 7, 5, .25f, (ulong)i);
                        f.Rod(Y * .2f, Y * .62f, .018f, .016f, Ash, Wood, 5); f.Rod(new Vector3(-.12f, .5f, 0), new Vector3(.12f, .5f, 0), .016f, .016f, Ash, Wood, 5);
                    }
                    else
                    {
                        for (int i = 0; i < 9; i++)
                        {
                            float a = i * 1.9f; var at = f.Out(a, .06f + .02f * i, .05f + .022f * (i % 4)); var way = f.Out(a + 1.1f, .15f);
                            f.Shank(at - way, at + way, .02f, Bone);
                        }
                        f.Skull(new Vector3(.04f, .2f, .05f), 0, .11f, 0xdcd2b4);
                    }
                    break;
                case Quest.Suppers:
                {
                    // A dugout with one door, chalked shut.
                    f.Lump(new Vector3(0, .05f, -.62f), new Vector3(1.05f, 1.75f, .95f), Turf, Matte, 14, 8, .1f, 4);
                    foreach (int s in Sides) f.Rod(new Vector3(s * .5f, -.1f, .2f), new Vector3(s * .47f, 1.62f, .16f), .08f, .07f, Heart, Wood, 7);
                    f.Rod(new Vector3(-.66f, 1.62f, .17f), new Vector3(.66f, 1.62f, .17f), .09f, .08f, Heart, Wood, 7);
                    for (int i = 0; i < 4; i++) f.Block(new Vector3(-.33f + i * .22f, .79f, .16f), .21f, 1.58f, .05f, i % 2 == 0 ? 0x5f6d66u : 0x54625cu, Wood);
                    f.Rod(new Vector3(-.3f, 1.3f, .2f), new Vector3(.3f, .7f, .2f), .02f, .02f, Chalk, Matte, 4); f.Rod(new Vector3(.3f, 1.3f, .2f), new Vector3(-.3f, .7f, .2f), .02f, .02f, Chalk, Matte, 4);
                    f.Block(new Vector3(0, .04f, .5f), .8f, .08f, .4f, Shade, Matte, .05f);
                    if (done) f.Loaf(new Vector3(.05f, .08f, .5f), new Vector3(.16f, .125f, .1f));
                    else f.Rod(new Vector3(.05f, .09f, .5f), new Vector3(.05f, .11f, .5f), .12f, .14f, 0x8a7a5a, Wood, 10);
                    break;
                }
                case Quest.Lamp:
                    f.Rod(-Y * .1f, Y * 1.5f, .06f, .05f, Oak, Wood, 7);
                    f.Rod(new Vector3(0, 1.48f, 0), new Vector3(0, 1.55f, 0), .16f, .16f, Iron, Metal, 10);
                    f.Rod(Y * 1.55f, Y * 1.82f, .11f, .12f, done ? 0xffc766u : 0x39443fu, done ? Glass : Metal, 10);
                    for (int i = 0; i < 5; i++) f.Rod(f.Out(2 * PI * i / 5, .14f, 1.55f), f.Out(2 * PI * i / 5, .14f, 1.85f), .012f, .012f, Rust, Metal, 4);
                    f.Rod(Y * 1.84f, Y * 2.05f, .19f, .03f, Iron, Metal, 10);
                    break;
                case Quest.Rods:
                    if (done) { f.Lump(Y * .02f, new Vector3(.12f, .04f, .12f), Peat, Matte, 8, 4, .3f); break; }
                    f.Rod(-Y * .1f, Y * 2.05f, .024f, .02f, Bright, Metal, 8);
                    for (int i = 0; i < 6; i++) f.Rod(Y * (.3f + i * .3f), Y * (.32f + i * .3f), .032f, .032f, Brass, Metal, 8);
                    f.Lump(Y * 2.08f, new Vector3(.045f, .045f, .045f), Bright, Metal, 8, 5);
                    f.Sheer(new Vector3(0, 1.98f, 0), new Vector3(0, 1.66f, 0), new Vector3(.36f, 1.72f, .06f), 0xb3262e, Weave);
                    break;
                case Quest.Mile:
                    f.Masonry(Y * .5f, .42f, 1, .3f, Pale, .07f, .15f);
                    f.Symbol(1, new Vector3(0, .62f, .14f), X, .12f, done ? 0xb3262eu : 0x6f7468u);
                    f.Coil(new Vector3(0, .98f, 0), .13f, 2);
                    break;
                case Quest.Spring:
                    f.Rod(Y * .0f, Y * .27f, .16f, .2f, Ash, Wood, 11, true, false); f.Band(.08f, .175f, .012f, Iron, 14); f.Band(.2f, .195f, .012f, Iron, 14);
                    f.Rod(Y * .2f, Y * .25f, .18f, .185f, done ? 0x2f5f68u : 0xdcebf0u, done ? Metal : Matte, 11);
                    if (!done) for (int i = 0; i < 6; i++) f.Rod(f.Out(i * 1.05f, .19f, .24f), f.Out(i * 1.05f, .2f, .05f - .03f * (i % 2)), .02f, .002f, 0xdcebf0, Matte, 5);
                    break;
                case Quest.Cart:
                    if (done) { f.Add(Plank(1.2f), new Vector3(-.12f, .06f, 0), .3f, -.06f); f.Add(Plank(1.2f), new Vector3(.12f, .06f, 0), .3f, -.06f); }
                    else f.Lump(Y * .01f, new Vector3(.5f, .05f, .42f), Peat, Metal, 12, 4, .2f, 3);
                    f.Wheel(new Vector3(0, done ? .5f : .3f, 0), .44f, .12f);
                    break;
                case Quest.Hat:
                    f.Rod(-Y * .1f, Y * 1.5f, .06f, .05f, Dark, Wood, 7);
                    f.Rod(new Vector3(0, 1.4f, .03f), new Vector3(0, 1.43f, .14f), .008f, .008f, Iron, Metal, 5);
                    if (done) break;
                    f.Rod(new Vector3(0, 1.39f, .12f), new Vector3(0, 1.42f, .12f), .22f, .23f, 0x17151a, Weave, 14);
                    f.Lump(new Vector3(0, 1.48f, .12f), new Vector3(.12f, .11f, .12f), 0x1d1a20, Weave, 10, 6);
                    foreach (int s in Sides) f.Sheer(new Vector3(s * .22f, 1.41f, .22f), new Vector3(s * .06f, 1.42f, .3f), new Vector3(s * .1f, 1.62f, .24f), 0x1d1a20, Weave);
                    f.Rod(new Vector3(.1f, 1.5f, .1f), new Vector3(.32f, 1.82f, -.02f), .02f, .004f, 0xe6dcc4, Weave, 5);
                    break;
                case Quest.Tideline:
                    f.Rod(new Vector3(.22f, -.1f, -.1f), new Vector3(.3f, 1.05f, -.16f), .022f, .02f, Ash, Wood, 6); f.Block(new Vector3(.21f, .06f, -.09f), .16f, .24f, .02f, Iron, Metal, .005f);
                    if (done)
                    {
                        f.Lump(new Vector3(-.05f, .01f, .08f), new Vector3(.3f, .04f, .26f), 0x5e4f35, Matte, 10, 4, .2f, soft: true);
                        f.Block(new Vector3(-.05f, .1f, .08f), .36f, .2f, .26f, Heart, Wood, .02f); f.Block(new Vector3(-.05f, .2f, .08f), .38f, .03f, .06f, Rust, Metal, .004f);
                    }
                    else foreach (int s in Sides) f.Rod(new Vector3(-.05f - s * .24f, .03f, .08f - .24f), new Vector3(-.05f + s * .24f, .03f, .08f + .24f), .035f, .035f, 0x8a6f4a, Wood, 5);
                    break;
                case Quest.Whispers:
                    f.Rod(-Y * .1f, Y * 1.1f, .07f, .06f, Oak, Wood, 7);
                    f.Rod(new Vector3(0, .95f, .05f), new Vector3(0, .98f, .16f), .012f, .012f, Iron, Metal, 5); f.Rod(new Vector3(0, .98f, .16f), new Vector3(0, 1.05f, .16f), .012f, .012f, Iron, Metal, 5);
                    if (done) { f.Coil(new Vector3(0, .8f, .14f), .1f, 3); f.Rod(new Vector3(.08f, .86f, .14f), new Vector3(.24f, .02f, .2f), .018f, .018f, Rope, Wood, 5); }
                    break;
                case Quest.Bees:
                    f.Rod(-Y * .1f, Y * 1.15f, .045f, .04f, Oak, Wood, 7);
                    f.Block(new Vector3(0, 1.05f, .05f), .34f, .24f, .03f, Ash, Wood);
                    f.Lump(new Vector3(0, 1.03f, .1f), new Vector3(.035f, .045f, .03f), Iron, Metal, 7, 5);
                    if (done) { f.Rod(new Vector3(-.05f, 1.2f, .04f), new Vector3(.05f, 1.2f, .04f), .05f, .05f, 0x17151a, Weave, 8); foreach (int s in Sides) f.Sheer(new Vector3(s * .02f, 1.2f, .06f), new Vector3(s * .1f, 1.18f, .06f), new Vector3(s * .12f, .92f, .08f), 0x17151a, Weave); }
                    break;
                default: f.Sack(default, .16f, Canvas); break;
            }
            return f;
        }

        // Five threads of one story, each on its own cut of stone.
        public static Fittings Writing(int piece)
        {
            var f = new Fittings();
            int thread = piece / 5;
            uint paint = thread switch { 0 => 0x2f7f8cu, 1 => 0x8e3b2au, 2 => 0xc79a34u, 3 => 0x4d4a3eu, _ => 0x5f7f62u };
            var slab = new Fittings();
            slab.Masonry(Y * .68f, .62f - .04f * (thread % 2), 1.36f + .14f * (thread % 3), .2f, thread % 2 == 0 ? 0x8b8772u : Pale, .07f, .16f);
            slab.Symbol(thread % 4, new Vector3(0, 1.02f, .115f), X, .13f, paint);
            for (int i = 0; i < 6; i++) slab.Block(new Vector3(.02f * (i % 3 - 1), .76f - i * .1f, .104f), .36f - .05f * (i * 7 % 3), .024f, .012f, paint, Matte, .002f);
            f.Add(slab, new Vector3(0, -.03f, -.06f), .06f, -.08f, .05f * (thread % 2 * 2 - 1));
            for (int i = 0; i < 5; i++) f.Lump(f.Out(i * 1.4f, .36f, .03f), new Vector3(.13f, .08f, .11f), i % 2 == 0 ? Moss : Shade, Matte, 7, 4, .3f, (ulong)i);
            f.Candle(new Vector3(.24f, 0, .22f), .06f); f.Lump(new Vector3(-.2f, .03f, .24f), new Vector3(.06f, .03f, .06f), 0xe9dcae, Matte, 7, 4);
            return f;
        }

        // A cut branch: a crooked stem with pointed leaves in pairs along it,
        // thicker towards the tip. Withered ones hang.
        void Branch(Vector3 foot, Vector3 tip, float leaf, int pairs, uint green, ulong seed, float droop = .2f)
        {
            Vector3 way = tip - foot, side = Vector3.Normalize(Vector3.Cross(way, Abs(way.Y) > .9f * way.Length() ? Vector3.UnitZ : Y));
            Vector3 up = Vector3.Normalize(Vector3.Cross(side, way));
            Vector3 On(float t) => foot + way * t + (side * Sin(t * 5 + seed) + up * Sin(t * 3)) * (.03f * way.Length());
            const int bends = 3;
            for (int i = 0; i < bends; i++)
                Rod(On(i / (float)bends), On((i + 1) / (float)bends), .016f - .004f * i, .012f - .004f * i, 0x5a4a3a, Wood, 5, false, false);
            for (int i = 0; i < pairs; i++)
            {
                float t = .22f + .78f * i / Max(1, pairs - 1);
                foreach (int s in Sides)
                {
                    float luck = Rules.Unit(seed, (ulong)(i * 2 + (s > 0 ? 1 : 0))), turn = i * 1.1f + luck;
                    Leaf(On(t), (side * Cos(turn) + up * Sin(turn)) * s + way / way.Length() * .7f - Y * droop, leaf * (.75f + .5f * luck), green, luck);
                }
            }
        }

        // One pointed leaf, both sides, a little sunnier or shadier than the next.
        void Leaf(Vector3 from, Vector3 way, float size, uint green, float luck)
        {
            way = Vector3.Normalize(way);
            var across = Vector3.Normalize(Vector3.Cross(way, luck > .5f ? Y : new Vector3(Cos(luck * 9), .5f, Sin(luck * 9)))) * size * .27f;
            var mid = from + way * (size * .42f) + Y * size * .07f;
            Sheer(from, mid + across, from + way * size, Dye(green, luck > .5f ? 0x9a9a55u : 0x1f2a16u, .12f + .22f * luck), Weave, mid - across);
        }

        // A woven hurdle dressed in cut branches, with a gap to look through,
        // or what is left of it.
        public static Fittings Blind(bool pulled)
        {
            var f = new Fittings();
            Vector3 At(float x, float y) => new Vector3(x, y, .3f - .3f * x * x);
            uint Green(ulong i) => (i % 3) switch { 0 => 0x4d5f2cu, 1 => 0x5f6532u, _ => 0x6e6636u };
            if (pulled)
            {
                // Flat on its face, half unwoven, leaves gone brown.
                for (int i = 0; i < 7; i++) f.Rod(new Vector3(-.95f + .3f * i, .04f, -.35f), new Vector3(-.9f + .3f * i, .07f, .55f + .1f * (i % 3)), .02f, .016f, Oak, Wood, 6);
                for (int i = 0; i < 6; i++) f.Rod(new Vector3(-1.02f, .085f, -.2f + .13f * i), new Vector3(.98f - .2f * (i % 3), .09f, -.22f + .14f * i), .012f, .009f, 0x6b553c, Wood, 5);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * 2.4f, u = Rules.Unit(61, (ulong)i); var from = f.Out(a, .35f + .3f * u, .1f);
                    f.Branch(from, from + f.Out(a + .8f, .55f, .1f * u), .1f, 6, i % 3 == 0 ? 0x6b6a38u : 0x7a6338u, (ulong)i, .5f);
                }
            }
            else
            {
                const int stakes = 9;
                for (int i = 0; i < stakes; i++)
                {
                    float x = -1.04f + 2.08f * i / (stakes - 1);
                    f.Rod(At(x, -.1f), At(x + .02f * (i % 3 - 1), 1.12f + .12f * (i % 2)), .022f, .016f, Oak, Wood, 6);
                }
                // Withies pass before one stake and behind the next.
                for (int row = 0; row < 11; row++)
                    for (int i = 0; i < stakes - 1; i++)
                    {
                        float x = -1.04f + 2.08f * i / (stakes - 1), next = x + 2.08f / (stakes - 1), y = .1f + .092f * row;
                        if (row is 8 or 9 && i is 3 or 4) continue;
                        float bow = (row + i) % 2 == 0 ? .026f : -.026f;
                        f.Rod(At(x, y) + new Vector3(0, 0, bow), At(next, y + .01f * (i % 2)) - new Vector3(0, 0, bow), .013f, .012f, row % 3 == 0 ? 0x6b553cu : 0x57462fu, Wood, 5, false, false);
                    }
                // Greenery pushed through it from behind, on the road's side.
                for (int i = 0; i < 30; i++)
                {
                    float u = Rules.Unit(61, (ulong)i), v = Rules.Unit(62, (ulong)i), x = -1.05f + 2.1f * ((i * 7) % 30) / 29, y = .12f + .95f * ((i * 11) % 30) / 29;
                    if (Abs(x) < .24f && y > .55f) x += x < 0 ? -.3f : .3f;
                    var foot = At(x, y); f.Branch(foot, foot + new Vector3(.34f * (u - .5f), .34f + .22f * v, .16f + .14f * u), .12f, 7, Green((ulong)i), (ulong)i + 7);
                }
            }
            // Boots, and what they stood about eating.
            for (int i = 0; i < 4; i++) f.Lump(new Vector3(-.3f + .2f * i, .005f, -.75f + .12f * (i % 2)), new Vector3(.05f, .012f, .13f), Peat, Matte, 8, 4);
            f.Lump(new Vector3(.35f, .02f, -.72f), new Vector3(.025f, .035f, .025f), 0xd8c49a, Matte, 6, 4); f.Rod(new Vector3(.5f, .02f, -.6f), new Vector3(.62f, .02f, -.52f), .012f, .012f, Bone, Matte, 5);
            return f;
        }

        // Thorn grown over something, drawn for a footprint of one metre.
        public static Fittings Bramble(bool cut, int stems = 30)
        {
            var f = new Fittings();
            for (int i = 0; i < (cut ? 16 : stems); i++)
            {
                float a = i * 2.4f, u = Rules.Unit(71, (ulong)i), v = Rules.Unit(72, (ulong)i);
                Vector3 was = f.Out(a, 1.02f + .22f * u, -.05f);
                if (cut) { f.Rod(was, was + f.Out(a + 1, .08f, .16f + .14f * v), .022f, .018f, Thorn, Wood, 5); continue; }
                const int parts = 6;
                for (int k = 1; k <= parts; k++)
                {
                    // An arch from one side to another, over the top of it.
                    float t = k / (float)parts, sweep = a + (.7f + .8f * v) * t * (i % 2 == 0 ? 1 : -1);
                    var now = f.Out(sweep, 1.02f + .22f * u - .25f * Sin(PI * t), (.7f + 1.05f * v) * Sin(PI * t) - .05f);
                    f.Rod(was, now, .03f - .003f * k, .028f - .003f * k, k % 2 == 0 ? Thorn : 0x6b4a3au, Wood, 5, false, false);
                    var mid = (was + now) / 2; var side = f.Out(sweep, .09f, .05f);
                    f.Rod(mid, mid + side, .012f, .001f, Bone, Matte, 4, false, false);
                    for (int n = 0; n < 4; n++)
                    {
                        float luck = Rules.Unit(73, (ulong)(i * 40 + k * 5 + n));
                        f.Leaf(Vector3.Lerp(was, now, n / 4f), f.Out(sweep + 2.1f * n, .7f, .5f - luck), .1f + .06f * luck, u > .5f ? 0x4f6a30u : 0x3f5a2cu, luck);
                    }
                    if ((i * 3 + k) % 11 == 0) f.Lump(now - Y * .05f, new Vector3(.028f, .03f, .028f), 0x7a1f3a, Matte, 6, 4);
                    was = now;
                }
            }
            return f;
        }

        // Something loose, shovelled up: steepest near the top, thin at the
        // foot, and nowhere round.
        void Heap(Vector3 at, Vector3 size, uint color, ulong seed)
        {
            const int sides = 14, rings = 6;
            Vector3 On(float around, float ring)
            {
                float a = 2 * PI * around / sides, r = ring / rings;
                float edge = 1 + .13f * Sin(2 * a + seed) + .08f * Sin(5 * a + 2 * seed);
                float up = Pow(Max(0, 1 - r), 1.35f) * (1 + .12f * r * Sin(3 * a + 3 * seed)) - .05f * r * r * r;
                return at + new Vector3(Sin(a) * r * edge * size.X, up * size.Y, Cos(a) * r * edge * size.Z);
            }
            int first = Vertices.Count;
            for (int j = 0; j <= rings; j++) for (int i = 0; i <= sides; i++)
            {
                float ring = Max(j, .3f);
                var n = Vector3.Cross(On(i + .4f, ring) - On(i - .4f, ring), On(i, Max(.05f, ring - .4f)) - On(i, ring + .4f));
                n = j == 0 || n.LengthSquared() < 1e-12f ? Y : Vector3.Normalize(n);
                Vertices.Add(new Vertex(On(i, j), n.Y < 0 ? -n : n, color, Matte));
                if (j == 0 || i == 0) continue;
                int here = Vertices.Count - 1, inner = here - sides - 1;
                Indices.AddRange(new[] { inner - 1, here - 1, here, inner - 1, here, inner });
            }
        }

        // A filled bag lying on its side: flat where it rests, slumped where
        // it does not, and gathered at one end.
        void Bag(Vector3 at, Vector3 size, float yaw, uint color, ulong seed)
        {
            const int sides = 12, rings = 6;
            Vector3 On(float around, float down)
            {
                float a = 2 * PI * around / sides, b = PI * down / rings;
                float Blunt(float v) => Sign(v) * Pow(Abs(v), .62f);
                float sag = 1 + .05f * Sin(3 * a + seed) * Sin(b) + .03f * Sin(7 * a + 2 * seed);
                var p = new Vector3(Blunt(Sin(b)) * Blunt(Sin(a)) * size.X * sag, Cos(b) * size.Y, Blunt(Sin(b)) * Blunt(Cos(a)) * size.Z * sag);
                float edge = Max(Abs(p.X) / size.X, Abs(p.Z) / size.Z);
                p.Y = Max(p.Y * (1 - .35f * edge * edge), -.8f * size.Y) + .8f * size.Y;
                return at + new Vector3(p.X * Cos(yaw) + p.Z * Sin(yaw), p.Y, p.Z * Cos(yaw) - p.X * Sin(yaw));
            }
            int first = Vertices.Count;
            for (int j = 0; j <= rings; j++) for (int i = 0; i <= sides; i++)
            {
                float down = Rules.Clamp(j, .05f, rings - .05f);
                var n = Vector3.Cross(On(i, Min(rings, down + .3f)) - On(i, Max(0, down - .3f)), On(i + .3f, down) - On(i - .3f, down));
                Vertices.Add(new Vertex(On(i, j), n.LengthSquared() < 1e-12f ? Y : Vector3.Normalize(n), color, Weave));
                if (j == 0 || i == 0) continue;
                int here = Vertices.Count - 1, above = here - sides - 1;
                Indices.AddRange(new[] { above - 1, here - 1, above, here - 1, here, above });
            }
            var end = new Vector3(Cos(yaw), 0, -Sin(yaw)); var neck = at + end * size.X * .97f + Y * size.Y * .75f;
            Rod(neck, neck + end * .05f - Y * .01f, .028f, .05f, color, Weave, 7);
            Rod(neck + end * .012f, neck + end * .024f, .036f, .036f, Rope, Weave, 7, false, false);
        }

        // The bed of a pool and the trodden mud round it, or the ice over it.
        // It settles into the ground it lies on.
        public static Fittings Puddle(in Mire pool, IIsland island, bool frozen)
        {
            var f = new Fittings();
            ulong seed = Rules.Stream(island.Seed, (ulong)(pool.At.X * 8));
            // Dark where it is deep, brown where the bed shows through, and a
            // rim of mud that is wet but not water.
            uint deep = frozen ? 0xb4ccd4u : 0x2f2a20u, thin = frozen ? 0xdde8eau : 0x4d4130u, mud = frozen ? 0xe8eef0u : 0x4b3f2fu;
            for (int ring = 0; ring < PoolRings; ring++) for (int i = 0; i < PoolSides; i++)
            {
                float lift = frozen ? .045f : .02f;
                var a = Shore(pool, island, ring, i, lift); var b = Shore(pool, island, ring + 1, i, lift);
                var c = Shore(pool, island, ring + 1, i + 1, lift); var d = Shore(pool, island, ring, i + 1, lift);
                float shoal = ring / (PoolRings - 2f);
                uint tone = ring == PoolRings - 1 ? mud : Dye(deep, thin, Min(1, shoal * shoal));
                byte skin = ring == PoolRings - 1 || !frozen ? Matte : Metal;
                if (ring == 0) f.Face(a, b, c, tone, skin); else f.Face(a, b, c, tone, skin, d);
            }
            for (int i = 0; i < 16; i++)
            {
                float a = i * 2.4f, tall = .35f + .35f * Rules.Unit(seed, (ulong)i + 90); var foot = Shore(pool, island, PoolRings, i * 3 % PoolSides, .02f) * .96f;
                f.Rod(foot, foot + new Vector3(.06f * Sin(a), tall, .06f * Cos(a)), .012f, .003f, 0x6d7a45, Weave, 4, false, false);
                if (i % 4 == 0) f.Rod(foot + new Vector3(.05f * Sin(a), tall * .86f, .05f * Cos(a)), foot + new Vector3(.06f * Sin(a), tall * 1.05f, .06f * Cos(a)), .022f, .02f, 0x5a4431, Weave, 6);
            }
            return f;
        }

        // The water itself, drawn as the brooks are. Nobody dug the survey
        // out for a flood, so the depth is judged from the distance to the
        // edge.
        internal static WaterBrook.Piece Standing(in Mire pool, IIsland island)
        {
            var corners = new List<BrookCorner>();
            var faces = new List<ushort>();
            for (int ring = 0; ring < PoolRings; ring++) for (int i = 0; i <= PoolSides; i++)
            {
                float t = ring / (PoolRings - 1f);
                var p = Shore(pool, island, ring, i, .05f) + new Vector3(pool.At.X, pool.Y, pool.At.Z);
                corners.Add(new BrookCorner
                {
                    Position = p, Travel = p.X, Across = p.Z, Deep = .7f * (1 - t * t), WayX = 255, WayZ = 128, Share = 255, Bank = 255, Middle = 64
                });
                if (ring == 0 || i == 0) continue;
                int here = corners.Count - 1, inner = here - PoolSides - 1;
                foreach (int k in new[] { inner - 1, here - 1, here, inner - 1, here, inner }) faces.Add((ushort)k);
            }
            return WaterBrook.Finish(corners, faces);
        }

        const int PoolSides = 32, PoolRings = 8;

        // One corner of a pool, from the middle outwards. The outermost ring
        // goes a little way into the ground.
        static Vector3 Shore(in Mire pool, IIsland island, int ring, int i, float lift)
        {
            ulong seed = Rules.Stream(island.Seed, (ulong)(pool.At.X * 8));
            float a = 2 * PI * (i % PoolSides) / PoolSides, t = ring / (float)PoolRings;
            float r = pool.Radius * t * (1 + t * t * (.04f + .13f * Sin(3 * a + seed % 6) + .06f * Sin(7 * a + seed % 5)));
            var at = new Point(Sin(a) * r, Cos(a) * r);
            float ground = island.Sample(pool.At + at).Y;
            return new Vector3(at.X, Max(ground + (ring == PoolRings ? -.05f : lift), pool.Y + lift - .045f) - pool.Y, at.Z);
        }

        // Boards from one side to the other, along the road.
        public static Fittings Boards(float radius)
        {
            var f = new Fittings();
            foreach (int s in Sides) f.Block(new Vector3(s * .4f, .06f, 0), .11f, .12f, 2 * radius + .9f, Heart, Wood);
            int n = (int)((2 * radius + 1) / .29f);
            for (int i = 0; i < n; i++)
                f.Add(Plank(1.15f + .1f * (i % 3)), new Vector3(.03f * (i % 3 - 1), .15f, -radius - .4f + i * .29f), PI / 2 + .02f * (i % 5 - 2), 0, .01f * (i % 3 - 1));
            return f;
        }

        // A bent sapling, a peg and a loop.
        public static Fittings Noose()
        {
            var f = new Fittings();
            Vector3 was = new Vector3(-.42f, -.05f, -.1f);
            for (int i = 1; i <= 6; i++) { float t = i / 6f; var now = new Vector3(-.42f + .52f * t, .85f * Sin(t * 2.2f) - .05f * (1 - t), -.1f + .1f * t); f.Rod(was, now, .026f - .003f * i, .024f - .003f * i, 0x7a6040, Wood, 6, false, false); was = now; }
            f.Rod(was, new Vector3(.1f, .03f, 0), .009f, .009f, Rope, Wood, 4);
            for (int i = 0; i < 14; i++) f.Rod(new Vector3(.1f, .03f, 0) + f.Out(2 * PI * i / 14, .24f), new Vector3(.1f, .03f, 0) + f.Out(2 * PI * (i + 1) / 14, .24f), .011f, .011f, Rope, Wood, 4, false, false);
            foreach (int s in Sides) f.Rod(new Vector3(.1f + s * .26f, 0, .04f), new Vector3(.1f + s * .24f, .16f, .02f), .016f, .012f, Ash, Wood, 5);
            return f;
        }

        public static Fittings Songbird()
        {
            var f = new Fittings();
            f.Lump(Y * .1f, new Vector3(.05f, .055f, .085f), Bright, Metal, 10, 6);
            f.Lump(new Vector3(0, .165f, .06f), new Vector3(.036f, .036f, .04f), Brass, Metal, 9, 6);
            f.Rod(new Vector3(0, .165f, .095f), new Vector3(0, .17f, .135f), .012f, .002f, Iron, Metal, 5);
            foreach (int s in Sides)
            {
                f.Sheer(new Vector3(s * .045f, .12f, .04f), new Vector3(s * .05f, .1f, -.06f), new Vector3(s * .15f, .2f, -.05f), Jade, Metal);
                f.Rod(new Vector3(s * .022f, .055f, .01f), new Vector3(s * .024f, 0, .02f), .006f, .006f, Iron, Metal, 4);
                f.Lump(new Vector3(s * .028f, .175f, .075f), new Vector3(.007f, .007f, .007f), 0x7a1f3a, Metal, 5, 4);
            }
            f.Sheer(new Vector3(-.03f, .1f, -.07f), new Vector3(.03f, .1f, -.07f), new Vector3(0, .15f, -.18f), Jade, Metal);
            f.Rod(new Vector3(.05f, .1f, -.02f), new Vector3(.1f, .1f, -.02f), .008f, .008f, Iron, Metal, 5); f.Lump(new Vector3(.11f, .1f, -.02f), new Vector3(.012f, .028f, .028f), Iron, Metal, 7, 4);
            return f;
        }

        // Set beside a stall. It says what sort of island this is before
        // anybody opens their mouth. X = 1.35 is clear of every counter.
        public static Fittings Dressing(Theme theme, int which, Func<float, float, float> fall = null)
        {
            var f = new Fittings();
            float x = which % 2 == 0 ? 1.45f : -1.45f, away = Sign(x);     // whatever flies here flies clear of the awning
            switch (theme)
            {
                case Theme.Plague:
                    f.Flag(new Vector3(x, 0, -.35f), 3.05f, 0xc9a92e, .62f * away, (ulong)which);
                    f.Firebasket(new Vector3(x, 0, .45f), .42f, .2f, true, (ulong)which % 7 + 1);
                    f.Sack(new Vector3(x * 1.18f, 0, .1f), .19f, Dye(Chalk, Canvas, .35f));
                    break;
                case Theme.Haunted:
                    for (int i = 0; i < 5; i++) f.Candle(new Vector3(x + .13f * Sin(i * 2.4f), 0, .3f + .1f * Cos(i * 2.4f) - .05f * i), .1f + .07f * (i % 3));
                    f.Rod(new Vector3(x, 0, -.4f), new Vector3(x, 1.9f, -.4f), .03f, .025f, Dark, Wood, 6);
                    for (int i = 0; i < 4; i++) f.Lump(new Vector3(x + .02f * i, 1.75f - .22f * i, -.33f), new Vector3(.05f, .1f, .04f), 0x9aa38a, Weave, 6, 4, .4f, (ulong)i);
                    for (int i = 0; i < 12; i++) f.Lump(new Vector3(x - .5f + .09f * i, .008f, .72f + .02f * (i % 2)), new Vector3(.05f, .012f, .03f), Chalk, Matte, 6, 3, .3f, (ulong)i); // salt across the front
                    break;
                case Theme.Overgrown:
                    f.Add(Bramble(false, 12), new Vector3(x, 0, -.45f), which, 0, 0, .42f);
                    for (int i = 0; i < 34; i++)
                    {
                        // Ivy winding up the post and out along the awning.
                        float a = i * 1.3f, luck = Rules.Unit(74, (ulong)(i + 40 * which)); bool up = i < 24;
                        var on = up ? new Vector3(x * .72f + .05f * Sin(a), .1f + .085f * i, .92f + .05f * Cos(a)) : new Vector3(x * (.72f - .06f * (i - 24)), 2.02f - .05f * Sin(a), .98f);
                        f.Leaf(on, up ? f.Out(a, .8f, .3f - .5f * luck) : new Vector3(.4f * Sin(a), -.6f, .5f), .11f + .07f * luck, i % 2 == 0 ? 0x4f6a30u : 0x5d7434u, luck);
                    }
                    break;
                case Theme.Pirates:
                    f.Flag(new Vector3(x, 0, -.4f), 3.3f, 0x1d1a20, .95f * away, (ulong)which);
                    foreach (int s in Sides) f.Rod(new Vector3(x + .28f * away, 2.92f - .08f * s, -.37f), new Vector3(x + .62f * away, 2.92f + .08f * s, -.36f), .018f, .018f, Chalk, Weave, 4);
                    f.Lump(new Vector3(x + .45f * away, 3.02f, -.36f), new Vector3(.08f, .08f, .035f), Chalk, Weave, 8, 5);
                    f.Rod(new Vector3(x, 0, .35f), new Vector3(x, .5f, .35f), .19f, .19f, Cedar, Wood, 12); foreach (float y in new[] { .08f, .42f }) f.Rod(new Vector3(x, y, .35f), new Vector3(x, y + .04f, .35f), .2f, .2f, Iron, Metal, 12);
                    f.Rod(new Vector3(x + .05f, .5f, .35f), new Vector3(x + .05f, .68f, .35f), .04f, .05f, 0x3f5a48, Metal, 8);
                    break;
                case Theme.Flooded:
                    for (int i = 0; i < 6; i++)
                        f.Bag(new Vector3(x + (i < 3 ? -.38f + .38f * i : i < 5 ? -.2f + .39f * (i - 3) : .02f), i < 3 ? 0 : i < 5 ? .15f : .3f, .5f + .03f * (i % 2)),
                              new Vector3(.215f, .085f, .145f), .16f * (i * 7 % 5 - 2), i % 3 == 0 ? 0x86714eu : i % 3 == 1 ? 0x75634au : 0x7f6b45u, (ulong)(i + which * 7));
                    for (int i = 0; i < 4; i++) f.Add(Plank(1.5f), new Vector3(-.45f + i * .3f, .05f, 1.35f), .02f * i);
                    foreach (int s in Sides) f.Block(new Vector3(0, .02f, 1.35f + s * .5f), 1.3f, .05f, .09f, Heart, Wood);
                    f.Rod(new Vector3(x, 0, -.3f), new Vector3(x, .34f, -.3f), .17f, .21f, Ash, Wood, 11, true, false); f.Rod(new Vector3(x, .29f, -.3f), new Vector3(x, .32f, -.3f), .19f, .195f, 0x2f5f68, Metal, 11);
                    break;
                case Theme.Frozen:
                    for (int i = 0; i < 9; i++) f.Rod(new Vector3(-.96f + i * .24f, 1.98f, .98f), new Vector3(-.96f + i * .24f, 1.78f - .16f * Rules.Unit(5, (ulong)(i + which * 9)), .98f), .022f, .002f, 0xdcebf0, Metal, 5);
                    f.Heap(new Vector3(x, 0, -.2f), new Vector3(.62f, .42f, .56f), 0xeef4f6, (ulong)which + 2); f.Heap(new Vector3(x * .86f, 0, .45f), new Vector3(.46f, .2f, .4f), 0xe2ecf0, (ulong)which + 5);
                    f.Rod(new Vector3(x, .1f, .1f), new Vector3(x + .1f, 1.25f, -.1f), .02f, .02f, Ash, Wood, 6); f.Block(new Vector3(x, .14f, .11f), .24f, .26f, .03f, Cedar, Wood);
                    break;
                case Theme.Ashen:
                    f.Heap(new Vector3(x, 0, .1f), new Vector3(.7f, .38f, .6f), 0x77736e, (ulong)which + 2);
                    f.Rod(new Vector3(x + .1f, .15f, .25f), new Vector3(x + .22f, 1.3f, -.25f), .018f, .016f, Ash, Wood, 6);
                    for (int i = 0; i < 7; i++) f.Rod(new Vector3(x + .1f, .22f, .22f), new Vector3(x + .02f + .025f * i, .02f, .3f), .012f, .006f, Straw, Weave, 4);
                    f.Lump(new Vector3(-x * .55f, 1.98f, .3f), new Vector3(.5f, .05f, .5f), 0x77736e, Matte, 10, 4, .2f, 6, soft: true);
                    break;
                case Theme.Masked:
                    f.Rod(new Vector3(x, 0, .4f), new Vector3(x, 2.7f, .4f), .035f, .03f, Oak, Wood, 7);
                    for (int i = 0; i < 6; i++)
                    {
                        float t = i / 5f; var at = new Vector3(x * (1 - 2 * t), 2.62f - .5f * Sin(PI * t), .4f + .55f * Sin(PI * t));
                        float u = (i + 1) / 5f; var next = new Vector3(x * (1 - 2 * u), 2.62f - .5f * Sin(PI * u), .4f + .55f * Sin(PI * u));
                        if (i < 5) f.Rod(at, next, .006f, .006f, Rope, Wood, 4, false, false);
                        uint paper = i % 3 == 0 ? 0xff8a4au : i % 3 == 1 ? 0xffd27au : 0x8fd0b0u;
                        f.Lantern(at - Y * .14f, new Vector3(.1f, .12f, .1f), paper); f.Rod(at - Y * .03f, at, .03f, .03f, Dark, Wood, 7);
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        // Faces for hire: a hare, a fish, a moon.
                        var at = new Vector3(x, 1.8f - .36f * i, .45f); uint paint = i == 0 ? 0xe8dcc0u : i == 1 ? 0x5f8f95u : 0xd9a04au;
                        f.Lump(at, new Vector3(.1f, .13f, .04f), paint, Matte, 10, 6);
                        foreach (int s in Sides) { f.Lump(at + new Vector3(s * .038f, .025f, .037f), new Vector3(.02f, .012f, .01f), Char, Matte, 6, 4); if (i == 0) f.Lump(at + new Vector3(s * .045f, .18f, 0), new Vector3(.022f, .09f, .015f), paint, Matte, 7, 5); }
                        f.Lump(at + new Vector3(0, -.06f, .04f), new Vector3(.03f, .007f, .008f), Wine, Matte, 6, 4);
                    }
                    break;
            }
            if (fall != null) f.Settle(fall);
            return f;
        }

        // Lets down whatever lies low, or stands outside a stall's own feet,
        // to the ground it is really over. What hangs from the stall stays.
        void Settle(Func<float, float, float> fall)
        {
            static float Ease(float v, float from, float to) { float t = Max(0, Min(1, (v - from) / (to - from))); return t * t * (3 - 2 * t); }
            for (int i = 0; i < Vertices.Count; i++)
            {
                var v = Vertices[i];
                float beside = Max(1 - Ease(v.Position.Y, .4f, .8f), Max(Ease(Abs(v.Position.X), 1.1f, 1.3f), Ease(Abs(v.Position.Z), 1.05f, 1.2f)));
                if (beside == 0) continue;
                float drop = Max(-.9f, Min(.9f, fall(v.Position.X, v.Position.Z))) * beside;
                Vertices[i] = new Vertex(v.Position + Y * drop, v.Normal, v.Color, v.Material, v.Detail, v.Lean);
            }
        }

        // The woven courses rise from a slatted stand. Leave the mouth
        // open down to the board where the foragers actually set down.
        void Skeps()
        {
            foreach (int side in Sides)
            {
                foreach (int end in Sides)
                {
                    Vector3 leg = X * (end * .655f) + Z * (side * .188f);
                    Block(leg + Y * .17f, .083f, .34f, .08f, Oak, Wood);
                    Rod(leg + Y * .13f, leg + Y * .335f - X * (end * .26f), .027f, .031f, Oak, Wood, 4);
                }
                Block(Y * .324f + Z * (side * .188f), 1.56f, .078f, .065f, Cedar, Wood);
            }
            for (int i = -1; i <= 1; ++i)
                Block(Y * .38f + Z * (i * .186f), 1.68f, .054f, .181f, Ash, Wood, .009f);

            const int coils = 10, sides = 16;
            for (int k = 0; k < Apiary.Skeps; ++k)
            {
                float x = Apiary.Side(k), tall = .50f + (k == 1 ? .084f : k == 2 ? .024f : 0);
                Vector3 foot = X * x + Y * .407f;
                float Radius(float t) => Apiary.Mouth * Sqrt(1 - t * t * t * .96f);
                Vector3 Course(float angle, float reach, float up)
                {
                    // Hand-bound coils draw in at the willow laths.
                    float rise = (1 - Cos(angle)) * (.0028f * Sin(3 * angle + k + 13 * up));
                    return Out(angle, reach + .003f * Sin(angle * 5 - k + up * 9), up + rise);
                }
                float high = 0, radius = Apiary.Mouth;
                for (int i = 0; i < coils; ++i)
                {
                    float t = (i + 1f) / coils, level = tall * t, next = Radius(t);
                    float ridge = .5f * (high + level), proud = .5f * (next + radius) + .009f;
                    for (int j = 0; j < sides; ++j)
                    {
                        if (i < 2 && j == 0) continue;
                        float a = (j - .5f) * 2 * PI / sides, b = a + 2 * PI / sides;
                        uint straw = (i * 7 + j * 3 + k) % 5 == 0 ? 0xc99b5f : k == 1 ? 0xd8b268u : Straw;
                        Vector3 lo = foot + Course(a, radius, high), bottom = foot + Course(b, radius, high);
                        Vector3 mid = foot + Course(a, proud, ridge), turn = foot + Course(b, proud, ridge);
                        Face(lo, bottom, turn, k == 1 ? 0xb4874bu : 0xb58951u, Weave, mid);
                        Face(mid, turn, foot + Course(b, next, level), straw, Weave, foot + Course(a, next, level));
                    }
                    high = level; radius = next;
                }

                // Willow bindings, a loop securing the last turn and a
                // recessed, dark comb behind the opening.
                for (int j = 1; j < 8; ++j)
                {
                    float turn = j * PI * .25f + .033f * (k - 1);
                    for (int i = 0; i < 5; ++i)
                    {
                        float t = i * .2f, end = t + .2f;
                        Rod(foot + Out(turn, Radius(t) + .012f, tall * t),
                            foot + Out(turn + .027f, Radius(end) + .012f, tall * end),
                            .009f, .008f, 0x78512f, Weave, 4, false, false);
                        turn += .027f;
                    }
                }
                Vector3 crown = foot + Y * tall;
                Lump(crown, new Vector3(.064f, .023f, .064f), Straw, Weave, 8, 3);
                Vector3 loop = crown - X * .057f;
                for (int j = 1; j <= 6; ++j)
                {
                    float angle = PI * j / 6;
                    Vector3 next = crown - X * (.057f * Cos(angle)) + Y * (.085f * Sin(angle));
                    Rod(loop, next, .012f, .012f, Rope, Weave, 5, false, false);
                    loop = next;
                }
                Block(foot + Y * .053f + Z * (Apiary.Mouth - .055f), .15f, .11f, .03f, 0x261a13, Matte);
                const float board = Apiary.Board - .407f;
                Block(X * x + Y * (Apiary.Board - board * .5f) + Z * (Apiary.Lip - .116f),
                    .178f, board, .232f, k == 0 ? Sea : k == 1 ? Cedar : Moss, Wood, .005f);
                foreach (int side in Sides)
                {
                    Vector3 nail = X * (x + side * .061f) + Z * (Apiary.Lip - .13f);
                    Rod(nail + Y * Apiary.Board, nail + Y * (Apiary.Board + .004f), .008f, .008f, Iron, Metal, 6);
                }
            }
        }

        // A two-tier sorting stand. Its feet follow the slope with the
        // rest of the landmark. The loose goods use the actual inventory.
        public Fittings Provisions(in Spot s)
        {
            Point p = Scavenger.Tray(s);
            Vector3 here = X * p.X + Z * p.Z;
            foreach (int side in Sides)
            {
                Vector3 rail = here + X * (side * .178f);
                foreach (int face in Sides)
                    Block(rail + Y * .4f + Z * (face * .102f), .034f, .8f, .035f, Oak, Wood);
                Rod(rail - Z * .1f + Y * .15f, rail + Z * .1f + Y * .51f, .016f, .016f, Dark, Wood, 5);
            }
            for (int i = 0; i < 2; ++i)
            {
                float y = Scavenger.Shelf(i);
                Block(here + Y * (y - .02f), .40f, .04f, .268f, Cedar, Wood, .009f);
                Block(here - Z * .126f + Y * (y + .02f), .4f, .04f, .015f, Dark, Wood);
            }
            return this;
        }

        // Legs, walls and barrels on a slope reach down to it.
        public Fittings Footed(Func<float, float, float> fall)
        {
            for (int i = 0; i < Vertices.Count; i++)
            {
                var v = Vertices[i];
                if (v.Position.Y > .07f) continue;
                float ground = fall(v.Position.X, v.Position.Z) - .05f;
                if (ground < v.Position.Y) Vertices[i] = new Vertex(new Vector3(v.Position.X, Max(-1.4f, ground), v.Position.Z), v.Normal, v.Color, v.Material, v.Detail, v.Lean);
            }
            return this;
        }

        void Add(Fittings part, Vector3 at, float yaw, float pitch, float roll, float size) =>
            Add(part, Matrix4x4.CreateScale(size) * Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll) * Matrix4x4.CreateTranslation(at));

        // Whoever has no stall still has something of their own by them.
        void Stand(Person who)
        {
            switch (who)
            {
                case Person.Captain:
                    foreach (float y in new[] { 0f, .36f }) Rod(new Vector3(.75f, y, .25f), new Vector3(.75f, y + .36f, .25f), y > 0 ? .33f : .27f, y > 0 ? .27f : .33f, Cedar, Wood, 14);
                    foreach (float y in new[] { .1f, .6f }) Rod(new Vector3(.75f, y, .25f), new Vector3(.75f, y + .04f, .25f), .305f, .305f, Iron, Metal, 14);
                    for (int i = 0; i < 5; i++) Block(new Vector3(.62f + .06f * i, .73f + .002f * i, .2f + .03f * (i % 3)), .07f, .004f, .1f, i % 2 == 0 ? Chalk : 0xd8cdb0u, Matte, .002f);
                    for (int i = 0; i < 6; i++) Rod(new Vector3(.88f + .03f * (i % 3), .725f + .006f * (i / 3), .32f + .02f * (i % 2)), new Vector3(.88f + .03f * (i % 3), .731f + .006f * (i / 3), .32f + .02f * (i % 2)), .018f, .018f, Bright, Metal, 8);
                    Lamp(new Vector3(.62f, .72f, .4f), .8f);
                    Rod(new Vector3(1.2f, 0, -.1f), new Vector3(1.2f, .42f, -.1f), .16f, .16f, 0x3f3a36, Metal, 11); Rod(new Vector3(1.2f, .44f, .3f), new Vector3(1.2f, .52f, -.5f), .12f, .15f, 0x33363a, Metal, 12);
                    break;
                case Person.Issa:
                    Block(new Vector3(.6f, .22f, .1f), .5f, .44f, .4f, Oak, Wood, .02f);
                    Block(new Vector3(.6f, .465f, .1f), .22f, .05f, .09f, 0x8d938f, Matte, .01f);
                    Add(Weapon(Ware.Axe), new Vector3(.4f, .47f, -.05f), 1.1f); Add(Weapon(Ware.Spear), new Vector3(.82f, .06f, -.25f), .1f, -1.3f);
                    Coil(new Vector3(-.55f, .02f, .05f), .13f, 2);
                    break;
                case Person.Corin:
                    Block(new Vector3(.55f, .3f, .2f), .7f, .6f, .46f, Cedar, Wood, .02f);
                    Block(new Vector3(.55f, .605f, .2f), .58f, .006f, .4f, 0xe2d4a4, Matte, .003f);
                    for (int i = 0; i < 6; i++) Rod(new Vector3(.32f + .08f * i, .611f, .08f + .05f * (i * 3 % 5)), new Vector3(.4f + .07f * i, .611f, .1f + .05f * ((i * 3 + 3) % 5)), .004f, .004f, i > 3 ? Wine : Char, Matte, 4);
                    Rod(new Vector3(.86f, 0, -.1f), new Vector3(.8f, 1.5f, -.2f), .022f, .016f, Ash, Wood, 6); Candle(new Vector3(.8f, .605f, .32f), .08f);
                    break;
                case Person.Wren:
                    Rod(new Vector3(.5f, 0, .15f), new Vector3(.5f, .24f, .15f), .2f, .26f, 0xa58550, Weave, 13); Band(.24f, .001f, .001f, 0xa58550, 3);
                    for (int i = 0; i < 4; i++) Rod(new Vector3(.4f + .06f * i, .27f, .06f + .05f * i), new Vector3(.46f + .06f * i, .27f, .14f + .05f * i), .05f, .05f, Chalk, Weave, 9);
                    Jar(new Vector3(.78f, 0, .28f), .19f, 0x5f7f62, Oak); Jar(new Vector3(.86f, 0, .08f), .15f, 0x8a4b3a, Oak);
                    Block(new Vector3(-.5f, .16f, 0), .42f, .32f, .32f, Oak, Wood, .02f);
                    break;
                case Person.Perrin:
                    Rod(new Vector3(.45f, 0, .2f), new Vector3(.45f, .2f, .2f), .16f, .21f, 0xa58550, Weave, 12);
                    for (int i = 0; i < 8; i++) Lump(new Vector3(.45f, .2f + .04f * (i / 6), .2f) + Out(i * 2.4f, .05f + .015f * i), new Vector3(.05f, .05f, .05f), i % 3 == 0 ? 0xc9702eu : 0xb03a2au, Matte, 7, 5);
                    break;
            }
        }

        // Both cut on the pull. +Z runs out through the fist.
        // The new things, as they lie on the ground.
        bool Keepsake(Ware ware)
        {
            switch (ware)
            {
                case Ware.Planks: for (int i = 0; i < 4; i++) Add(Plank(1.1f), new Vector3(-.12f + .09f * i, .03f + .036f * (i % 2), 0), .06f * (i - 1.5f)); return true;
                case Ware.Ladder:
                    foreach (int s in Sides) Rod(new Vector3(s * .14f, .03f, -.6f), new Vector3(s * .14f, .03f, .6f), .02f, .02f, Ash, Wood, 6);
                    for (int i = 0; i < 5; i++) Rod(new Vector3(-.14f, .035f, -.48f + i * .24f), new Vector3(.14f, .035f, -.48f + i * .24f), .014f, .014f, Ash, Wood, 5);
                    return true;
                case Ware.Snare: Coil(Y * .02f, .1f, 2); foreach (int s in Sides) Rod(new Vector3(s * .06f, .05f, -.1f), new Vector3(s * .06f, .05f, .12f), .014f, .006f, Ash, Wood, 5); return true;
                case Ware.Smokepot: Jar(default, .19f, 0x4b5458, 0xb9b6a8); Rod(Y * .2f, new Vector3(.03f, .27f, 0), .006f, .006f, Rope, Wood, 4); return true;
                case Ware.Songbird: Add(Songbird(), default); return true;
                case Ware.Whetstone: Block(Y * .03f, .2f, .055f, .08f, 0x8d938f, Matte, .012f); return true;
                case Ware.Honey:
                    Jar(default, .17f, 0xbc6624, Straw);
                    Turned(default, 12, 0x652f18, Fired, (.068f, .054f), (.070f, .066f), (.069f, .068f));
                    Turned(default, 12, 0xf1bf6c, Fired, (.072f, .093f), (.074f, .102f), (.072f, .104f));
                    Band(.157f, .044f, .004f, Rope, 12);
                    return true;
                case Ware.Broth: Jar(default, .22f, 0x6b4a30, Dark); Band(.1f, .085f, .008f, Rope, 12); return true;
                case Ware.Rum: Rod(default, Y * .16f, .05f, .055f, 0x3f5a48, Metal, 9); Rod(Y * .16f, Y * .27f, .05f, .018f, 0x3f5a48, Metal, 9); Rod(Y * .27f, Y * .3f, .016f, .016f, Straw, Wood, 6); return true;
                case Ware.Chart: Rod(new Vector3(-.17f, .035f, 0), new Vector3(.17f, .035f, 0), .032f, .032f, 0xe2d4a4, Weave, 9); Rod(new Vector3(-.01f, .035f, 0), new Vector3(.015f, .035f, 0), .036f, .036f, Wine, Weave, 9); return true;
                case Ware.Buckler:
                    Lump(Y * .035f, new Vector3(.21f, .045f, .21f), Heart, Wood, 14, 5); Rod(Y * .04f, Y * .105f, .075f, .04f, Iron, Metal, 11);
                    for (int i = 0; i < 14; i++) Rod(Out(2 * PI * i / 14, .2f, .045f), Out(2 * PI * (i + 1) / 14, .2f, .045f), .013f, .013f, Iron, Metal, 5);
                    return true;
                case Ware.Cloak: Lump(Y * .07f, new Vector3(.25f, .08f, .19f), 0x5b6a72, Weave, 10, 5, .15f, 2); Lump(new Vector3(.03f, .13f, .02f), new Vector3(.2f, .06f, .15f), 0x6c7c84, Weave, 9, 5, .15f, 4); Lump(new Vector3(-.12f, .15f, 0), new Vector3(.06f, .045f, .12f), Chalk, Weave, 8, 5, .3f); return true;
                case Ware.Charm: Rod(new Vector3(0, .02f, -.05f), new Vector3(0, .02f, .06f), .012f, .012f, Iron, Metal, 5); for (int i = 0; i < 10; i++) Rod(new Vector3(0, .02f, .1f) + Out(2 * PI * i / 10, .05f), new Vector3(0, .02f, .1f) + Out(2 * PI * (i + 1) / 10, .05f), .01f, .01f, Iron, Metal, 5); return true;
                case Ware.Herbmask: Lump(Y * .06f, new Vector3(.09f, .07f, .1f), Leaves, Weave, 9, 6, .3f); Rod(new Vector3(0, .05f, .08f), new Vector3(0, .03f, .22f), .04f, .012f, Bone, Weave, 7); return true;
                default: return false;
            }
        }

        // Boards nailed over a counter. Whoever stood here has gone.
        public static Fittings Shuttered()
        {
            var f = new Fittings();
            for (int i = 0; i < 4; i++)
            {
                f.Add(Plank(2), new Vector3(0, 1.0f + .3f * i, .9f), PI / 2, 0, PI / 2 + .07f * (i % 3 - 1));
                foreach (int s in Sides) f.Rod(new Vector3(s * .86f, 1.0f + .3f * i, .91f), new Vector3(s * .86f, 1.0f + .3f * i, .935f), .014f, .014f, Iron, Metal, 5);
            }
            f.Add(Sheet(3), new Vector3(.1f, 1.42f, .93f), 0, PI / 2, .08f);
            return f;
        }

        // Where one of the dead got up, a little off the road.
        public static Fittings Grave()
        {
            var f = new Fittings();
            f.Block(Y * .012f, .72f, .03f, 1.7f, 0x17120f, Matte, .1f);
            foreach (int s in Sides) for (int i = 0; i < 6; i++) f.Lump(new Vector3(s * .56f, .05f, -.8f + i * .32f), new Vector3(.24f, .14f + .05f * (i % 2), .22f), i % 2 == 0 ? Peat : 0x5a4838u, Matte, 8, 5, .3f, (ulong)(i + s + 2));
            var stone = new Fittings();
            stone.Masonry(Y * .42f, .56f, .92f, .13f, Shade, .05f, .12f);
            stone.Symbol(2, new Vector3(0, .62f, .07f), X, .11f, 0x4d4a3e);
            f.Add(stone, new Vector3(.05f, 0, -1.02f), .08f, -.12f, .09f);
            f.Rod(new Vector3(.9f, 0, .3f), new Vector3(1.0f, 1.1f, .2f), .018f, .016f, Ash, Wood, 6); f.Block(new Vector3(.9f, .06f, .31f), .17f, .22f, .02f, Iron, Metal);
            return f;
        }

        // Two posts and a pole across the road. Down until somebody pays.
        public static Fittings TollPosts()
        {
            var f = new Fittings();
            foreach (int s in Sides)
            {
                f.Rod(new Vector3(s * 2.15f, -.1f, 0), new Vector3(s * 2.15f, 1.35f, 0), .11f, .09f, Dark, Wood, 8);
                f.Rod(new Vector3(s * 2.15f, 1.3f, 0), new Vector3(s * 2.15f, 1.36f, 0), .13f, .13f, Iron, Metal, 8);
            }
            f.Flag(new Vector3(-2.35f, 0, -.15f), 3.4f, 0x1d1a20, 1.15f, 4);
            f.Lump(new Vector3(-1.8f, 3.05f, -.1f), new Vector3(.1f, .1f, .04f), Chalk, Weave, 8, 5);
            foreach (int s in Sides) f.Rod(new Vector3(-2.02f, 2.88f - .08f * s, -.1f), new Vector3(-1.58f, 2.88f + .08f * s, -.09f), .02f, .02f, Chalk, Weave, 4);
            return f;
        }

        // Turns on its foot, which is the origin. +X runs across the road.
        public static Fittings TollPole()
        {
            var f = new Fittings();
            for (int i = 0; i < 8; i++) f.Rod(X * (.55f * i - .2f), X * (.55f * i + .35f), .06f - .002f * i, .058f - .002f * i, i % 2 == 0 ? 0xb3262eu : Chalk, Wood, 8, i == 0, i == 7);
            f.Lump(-X * .32f, new Vector3(.17f, .16f, .15f), Shade, Matte, 8, 5, .15f);
            return f;
        }
    }
}
