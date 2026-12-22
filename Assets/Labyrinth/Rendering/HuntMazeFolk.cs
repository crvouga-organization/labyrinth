using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What the people of the maze keep about them, and the face of the clock.
    internal sealed partial class Fittings
    {
        void MazeStand(Person who)
        {
            const uint thread = 0xb3262e;
            switch (who)
            {
                case Person.Una:
                    // Lettuces in fish boxes, a can and a sack of loaves.
                    for (int k = 0; k < 2; k++)
                    {
                        var box = new Vector3(.62f - 1.35f * k, .13f, .28f - .1f * k);
                        Block(box, .74f, .26f, .46f, k == 0 ? Ash : Cedar, Wood, .015f);
                        Block(box + Y * .125f, .66f, .03f, .38f, 0x3a2c20, Matte, .01f);
                        for (int i = 0; i < 6; i++)
                        {
                            var at = box + new Vector3(-.22f + .22f * (i % 3), .16f, -.09f + .18f * (i / 3));
                            for (int leaf = 0; leaf < 5; leaf++)
                                Lump(at + Out(leaf * 1.26f + i, .045f), new Vector3(.05f, .055f + .012f * (i % 2), .05f), leaf % 2 == 0 ? 0x7f9a4au : 0x65853du, Weave, 6, 4, .35f, (ulong)(i * 5 + leaf));
                        }
                    }
                    Rod(new Vector3(.95f, 0, -.22f), new Vector3(.95f, .27f, -.22f), .12f, .1f, Bronze, Metal, 11);
                    Rod(new Vector3(.95f, .1f, -.12f), new Vector3(.95f, .33f, .14f), .02f, .014f, Bronze, Metal, 6);
                    Sack(new Vector3(-.98f, 0, -.2f), .2f, Canvas);
                    break;
                case Person.Halvard:
                    // Nine days of one corner: a bedroll, corks, tallies and what is left of a map.
                    Rod(new Vector3(-.95f, .1f, -.2f), new Vector3(-.95f, .1f, .5f), .11f, .11f, 0x5b6a72, Weave, 10);
                    Add(Sheet(3), new Vector3(.42f, .012f, .42f), .5f);
                    Add(Sheet(5), new Vector3(.66f, .014f, .2f), 2.1f);
                    for (int i = 0; i < 3; i++) Rod(new Vector3(.75f + .035f * i, 0, -.3f), new Vector3(.62f + .02f * i, 1.25f, -.34f - .12f * i), .017f, .012f, Ash, Wood, 6);
                    Block(new Vector3(.64f, 1.28f, -.45f), .1f, .07f, .1f, Brass, Metal, .01f);
                    Candle(new Vector3(-.5f, 0, .42f), .05f);
                    break;
                case Person.Merrit:
                case Person.Merrow:
                    // The same stool, the same knitting, the other way about.
                    float side = who == Person.Merrit ? 1 : -1;
                    for (int i = 0; i < 3; i++) Rod(new Vector3(side * .62f, .36f, .1f) + Out(i * 2.1f, .1f), new Vector3(side * .62f, 0, .1f) + Out(i * 2.1f, .17f), .018f, .015f, Oak, Wood, 6);
                    Rod(new Vector3(side * .62f, .35f, .1f), new Vector3(side * .62f, .39f, .1f), .17f, .17f, Oak, Wood, 12);
                    Lump(new Vector3(side * .6f, .46f, .1f), new Vector3(.09f, .08f, .09f), who == Person.Merrit ? 0x8d3f38u : 0x3f5f7au, Weave, 9, 6, .15f);
                    foreach (int s in Sides) Rod(new Vector3(side * .6f, .47f, .1f), new Vector3(side * .6f + s * .13f, .62f, .2f), .005f, .004f, Bone, Matte, 5);
                    Lamp(new Vector3(-side * .55f, 0, .22f), 1);
                    break;
                case Person.Dask:
                    // Everything needed to carry something heavy away.
                    Block(new Vector3(.7f, .2f, .12f), .64f, .4f, .44f, 0x4a3a2c, Wood, .02f);
                    foreach (int s in Sides) Block(new Vector3(.7f + s * .22f, .2f, .12f), .05f, .42f, .46f, Iron, Metal, .006f);
                    Coil(new Vector3(.7f, .41f, .12f), .15f, 3);
                    Lamp(new Vector3(.46f, .41f, .02f), .9f);
                    Rod(new Vector3(-.72f, 0, -.2f), new Vector3(-.66f, 1.5f, -.36f), .02f, .02f, Iron, Metal, 6);
                    Rod(new Vector3(-.66f, 1.5f, -.36f), new Vector3(-.74f, 1.6f, -.24f), .02f, .01f, Iron, Metal, 6);
                    break;
                case Person.Maren:
                    for (int i = 0; i < 9; i++) Candle(new Vector3(-.75f + .19f * i, 0, .34f + .1f * Sin(i * 2.3f)), .1f + .09f * (i * 5 % 4));
                    foreach (int s in Sides) Rod(new Vector3(s * .8f, 0, -.25f), new Vector3(s * .8f, 1.35f, -.25f), .025f, .018f, Iron, Metal, 7);
                    for (int row = 0; row < 3; row++)
                        for (int i = 0; i < 8; i++)
                        {
                            float a = -.8f + .2f * i, b = a + .2f, y = 1.3f - .17f * row, sag = .22f + .05f * row;
                            float D(float x) => y - sag * (1 - x * x / .64f);
                            Rod(new Vector3(a, D(a), -.25f), new Vector3(b, D(b), -.25f), .006f, .006f, thread, Weave, 4, false, false);
                        }
                    break;
                case Person.Ibb:
                    // Books, in the order they fell over.
                    for (int i = 0; i < 9; i++)
                        Block(new Vector3(.62f + .02f * Sin(i * 2.7f), .035f + .07f * i, .1f + .02f * Cos(i * 1.9f)), .3f - .012f * i, .062f, .22f, i % 4 == 0 ? Wine : i % 4 == 1 ? 0x3f5146u : i % 4 == 2 ? 0x6b4a30u : 0x39465eu, Weave, .008f);
                    for (int i = 0; i < 5; i++)
                        Block(new Vector3(-.58f + .03f * Sin(i * 3.1f), .035f + .07f * i, .2f), .32f, .062f, .23f, i % 3 == 0 ? 0x6b4a30u : i % 3 == 1 ? Wine : 0x39465eu, Weave, .008f);
                    Lamp(new Vector3(-.58f, .35f, .2f), 1);
                    Block(new Vector3(.3f, .02f, .5f), .26f, .03f, .34f, Bone, Matte, .004f);
                    break;
                case Person.Esker:
                    Block(new Vector3(0, .8f, .55f), 1.25f, .06f, .5f, Oak, Wood, .01f);
                    foreach (int a in Sides) foreach (int b in Sides) Block(new Vector3(a * .54f, .385f, .55f + b * .18f), .07f, .77f, .07f, Oak, Wood, .008f);
                    for (int i = 0; i < 6; i++)
                    {
                        var at = new Vector3(-.45f + .18f * i, .83f, .5f + .1f * (i % 2));
                        float r = .035f + .02f * (i * 5 % 3);
                        Rod(at, at + Y * .02f, r, r, i % 2 == 0 ? Brass : Iron, Metal, 9);
                        Rod(at + Y * .02f, at + Y * .05f, .008f, .008f, Bright, Metal, 5);
                    }
                    Lamp(new Vector3(.5f, .83f, .66f), .85f);
                    Rod(new Vector3(-.85f, .32f, -.2f), new Vector3(-.85f, .32f, -.12f), .32f, .32f, Bronze, Metal, 16);
                    break;
            }
        }

        // Twelve marks set into the floor, a ring to stay outside of, and the
        // post the hand turns on.
        static void Dial(Mason m, in Built b, float low)
        {
            Point c = b.At;
            Vector3 On(float turn, float r, float lift) { Point p = c + Point.Forward(turn) * r; return m.Put(p, m.Ground(p) + lift); }
            const int parts = 48;
            for (int i = 0; i < parts; i++)
            {
                // The ring lies as far out as the hand can reach a body.
                float a = 2 * PI * i / parts, e = 2 * PI * (i + 1) / parts;
                foreach (var (near, far, paint) in new[] { (4.12f, 4.3f, 0x8a6a34u), (.95f, 1.05f, 0x8a6a34u) })
                    m.F.Flat(On(a, near, .075f), On(e, near, .075f), On(e, far, .075f), On(a, far, .075f), paint, Metal);
            }
            for (int i = 0; i < 12; i++)
            {
                float a = 2 * PI * i / 12, wide = i % 3 == 0 ? .16f : .07f, from = i % 3 == 0 ? 2.7f : 3.2f;
                m.F.Flat(On(a - wide / from, from, .078f), On(a + wide / from, from, .078f), On(a + wide / 3.95f, 3.95f, .078f), On(a - wide / 3.95f, 3.95f, .078f), i % 3 == 0 ? 0xc49a4au : 0x9a7a40u, Metal);
            }
            Vector3 foot = m.Put(c, low);
            float h = b.Top - low;
            m.F.Rod(foot, foot + Y * (h - .35f), b.Half.X, b.Half.X * .72f, 0x4d4740, Metal, 14);
            m.F.Rod(foot + Y * (h - .35f), foot + Y * (h - .28f), b.Half.X * .95f, b.Half.X * .95f, Bronze, Metal, 14);
            m.F.Rod(foot + Y * (h - .28f), foot + Y * h, b.Half.X * .5f, b.Half.X * .42f, 0x4d4740, Metal, 12);
        }

        // Points along +Z at the height of a belt. The edge that leads is bright.
        internal static Fittings ClockHand()
        {
            var f = new Fittings();
            const float reach = Hazard.HandLength;
            float[] at = { -1.2f, -.85f, -.4f, .4f, reach - 1, reach - .7f, reach }, wide = { .16f, .22f, .09f, .13f, .1f, .24f, .015f };
            for (int i = 0; i + 1 < at.Length; i++)
                foreach (int s in Sides)
                {
                    Vector3 rib0 = new Vector3(0, .07f, at[i]), rib1 = new Vector3(0, .07f, at[i + 1]), edge0 = new Vector3(s * wide[i], 0, at[i]), edge1 = new Vector3(s * wide[i + 1], 0, at[i + 1]);
                    f.Flat(rib0, rib1, edge1, edge0, i % 2 == 0 ? 0x57504au : 0x6b635au, Metal);
                    Vector3 low0 = rib0 - Y * .13f, low1 = rib1 - Y * .13f;
                    if (Vector3.Cross(edge0 - low0, edge1 - low0).Y <= 0) f.Face(low0, edge0, edge1, 0x3a3531, Metal, low1); else f.Face(edge0, low0, low1, 0x3a3531, Metal, edge1);
                    Rod(f, edge0, edge1);
                }
            f.Rod(-Y * .1f, Y * .15f, .2f, .17f, Bronze, Metal, 14);
            f.Lump(Y * .17f, new Vector3(.1f, .06f, .1f), Brass, Metal, 9, 5);
            return f;
            static void Rod(Fittings to, Vector3 a, Vector3 b) => to.Rod(a, b, .012f, .012f, 0xc3ccce, Metal, 5, false, false);
        }
    }
}
