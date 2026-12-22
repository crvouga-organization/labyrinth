using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The tombs that open, and what each of them shows to whoever looks.
    internal sealed partial class Fittings
    {
        static int GraveAt(RunPlan plan, in Built b)
        {
            for (int i = 0; i < plan.Graves.Count; i++) if (plan.Built.All[plan.Graves[i].Box].At.Equals(b.At)) return i;
            return -1;
        }

        // What stays when the lid goes: the dark inside with somebody's bones
        // in it, and whatever the sign has left on the floor.
        static void Opened(Mason m, in Built b, in Grave grave, float low)
        {
            var f = m.F;
            Point face = m.Plan.Spots[grave.Spot].Facing;
            float along = Max(b.Half.X, b.Half.Z), deep = Min(b.Half.X, b.Half.Z);
            var inside = new Fittings();
            float x = along - .2f, z = deep - .16f;
            inside.Face(new Vector3(-x, 0, z), new Vector3(x, 0, z), new Vector3(x, 0, -z), 0x0f0f12, Matte, new Vector3(-x, 0, -z));
            // On its back, the crown to the end.
            var head = new Fittings();
            head.Skull(default, 0, .098f, Bone);
            inside.Add(head, new Matrix4x4(0, 0, -1, 0, -1, 0, 0, 0, 0, 1, 0, 0, -x + .22f, -.015f, 0, 1));
            for (int i = 0; i < 6; i++) inside.Rod(new Vector3(-x + .48f + i * .09f, .012f, -.13f), new Vector3(-x + .46f + i * .09f, .012f, .13f), .012f, .012f, Bone, Matte, 5, false, false);
            foreach (int s in Sides) inside.Rod(new Vector3(.2f, .012f, s * .06f), new Vector3(x - .12f, .012f, s * .1f), .018f, .016f, Bone, Matte, 5);
            f.Add(inside, m.Put(b.At, b.Top - .185f), face.Yaw);
            Point foot = b.At + face * deep;
            switch (grave.Sign)
            {
                case GraveSign.Scratches:
                    // Stone dust, white and new, under the rim.
                    for (int i = 0; i < 9; i++)
                    {
                        Point q = foot + face * (.04f + .16f * m.Roll()) + face.Right * ((m.Roll() - .5f) * 1.7f);
                        f.Lump(m.Put(q, m.Ground(q) + .02f), new Vector3(.07f + .07f * m.Roll(), .012f, .05f + .04f * m.Roll()), 0xc9c6be, Matte, 7, 3);
                    }
                    break;
                case GraveSign.Flies:
                    // It has run down the side, and not long ago.
                    for (int i = 0; i < 4; i++)
                    {
                        Point q = foot + face * .012f + face.Right * (.5f + .13f * i);
                        float top = b.Top - .2f, end = top - .18f - .3f * m.Roll();
                        f.Rod(m.Put(q, top), m.Put(q, end), .018f, .008f, 0x2c1e1a, Matte, 4, false, false);
                    }
                    break;
                case GraveSign.Name:
                    for (int i = 0; i < 2; i++) m.Candle(m.Put(foot + face * .22f + face.Right * (i * 1.8f - .9f), m.Ground(foot) + .02f), .05f + .06f * m.Roll());
                    break;
            }
        }

        // Long side along X, the side it is opened from towards +Z.
        internal static Fittings GraveLid(in Built b, in Grave grave)
        {
            var f = new Fittings();
            float along = Max(b.Half.X, b.Half.Z), deep = Min(b.Half.X, b.Half.Z);
            var slab = new Fittings();
            slab.Masonry(default, along * 2, .16f, deep * 2, 0x86848c, .03f, .012f);
            f.Add(slab, default, 0);
            const float top = .08f;
            switch (grave.Sign)
            {
                case GraveSign.Sealed:
                    // Red wax over the joint, all the way round, under old dust.
                    for (int i = 0; i < 9; i++) f.Lump(new Vector3((i - 4) * along * .23f, -.085f, deep + .004f), new Vector3(.055f, .03f, .012f), 0x7c2a22, Matte, 8, 5);
                    foreach (int s in Sides) f.Lump(new Vector3(s * (along + .004f), -.085f, 0), new Vector3(.012f, .035f, .07f), 0x7c2a22, Matte, 8, 5);
                    f.Rod(new Vector3(0, -.05f, deep + .008f), new Vector3(0, -.05f, deep + .03f), .06f, .055f, 0x8c3026, Matte, 12);
                    f.Lump(new Vector3(0, top, 0), new Vector3(along * .86f, .006f, deep * .8f), 0xa8a49a, Matte, 14, 3);
                    break;
                case GraveSign.Flowers:
                    // Dry, but still in their colours, with the petals open to the sky.
                    for (int i = 0; i < 9; i++)
                    {
                        float a = -.5f + i * .125f, r = Rules.Unit((ulong)grave.Box, (ulong)i), wide = .030f + .008f * r;
                        Vector3 root = new Vector3(-.18f, top + .02f, .05f), tip = root + new Vector3(.38f + .16f * r, .03f + .05f * r, a * .8f);
                        f.Rod(root, tip, .006f, .004f, 0x8c9a58, Weave, 4, false, false);
                        f.Lump(Vector3.Lerp(root, tip, .55f + .2f * r), new Vector3(.034f, .006f, .013f), 0x7f9452, Weave, 5, 3);
                        uint petal = i % 3 == 0 ? 0xe89a94u : i % 3 == 1 ? 0xf6ead0u : 0xc4aae0u;
                        for (int k = 0; k < 6; k++)
                        {
                            float turn = 2 * PI * k / 6 + r * 5;
                            f.Lump(tip + new Vector3(Cos(turn) * wide, .006f - .012f * Cos(turn), Sin(turn) * wide), new Vector3(wide * .72f, .007f, wide * .72f), petal, Weave, 5, 3);
                        }
                        f.Lump(tip + Y * .008f, new Vector3(.013f, .010f, .013f), 0xe0b040, Weave, 5, 3);
                    }
                    f.Rod(new Vector3(-.1f, top + .02f, -.05f), new Vector3(-.1f, top + .02f, .12f), .02f, .02f, 0xb09468, Weave, 6);
                    break;
                case GraveSign.Name:
                    // Cut letters, the middle ones worn away.
                    for (int row = 0; row < 3; row++)
                    for (int i = 0; i < 11; i++)
                    {
                        float worn = Abs(i - 5) / 5f;
                        if (Rules.Unit(43, (ulong)(row * 20 + i)) > .35f + .6f * worn) continue;
                        float x = (i - 5) * .12f * (row == 0 ? 1 : .62f), z = -.16f + row * .16f;
                        f.Block(new Vector3(x, top, z), .02f, .006f, row == 0 ? .1f : .06f, 0x55535a, Matte, 0);
                        if (i % 2 == 0) f.Block(new Vector3(x + .025f, top, z + (i % 3 - 1) * .03f), .05f, .006f, .016f, 0x55535a, Matte, 0);
                    }
                    break;
                case GraveSign.Draught:
                    // Cracked across, and not quite shut.
                    for (int i = 0; i < 6; i++)
                        f.Block(new Vector3(-.35f + .03f * Sin(i * 2.7f), top, -deep + .1f + i * deep * .34f), .022f, .006f, deep * .36f, 0x1a191c, Matte, 0);
                    f.Block(new Vector3(-.1f, -.1f, deep - .01f), along * 1.1f, .05f, .04f, 0x0f0f12, Matte, 0);
                    break;
                case GraveSign.Scratches:
                    for (int i = 0; i < 26; i++)
                    {
                        float r = Rules.Unit(47, (ulong)i), x = (r - .5f) * along * 1.7f, tilt = .03f * (Rules.Unit(48, (ulong)i) - .5f);
                        f.Rod(new Vector3(x, -.078f, deep + .003f), new Vector3(x + tilt, -.01f + .05f * Rules.Unit(49, (ulong)i), deep + .003f), .005f, .003f, 0xd8d5cc, Matte, 4, false, false);
                    }
                    break;
            }
            return f;
        }

        // A handful of them round nothing at all.
        internal static Fittings Flies()
        {
            var f = new Fittings();
            for (int i = 0; i < 11; i++)
            {
                float a = i * 2.4f, r = .16f + .34f * Rules.Unit(61, (ulong)i);
                f.Lump(new Vector3(Sin(a) * r, .3f * (Rules.Unit(62, (ulong)i) - .5f), Cos(a) * r), new Vector3(.009f, .007f, .012f), 0x16161a, Matte, 5, 3);
            }
            return f;
        }

        // Hangs from the rim, along Z once the air lifts it.
        internal static Fittings TornShroud()
        {
            var f = new Fittings();
            for (int k = 0; k < 3; k++)
            {
                float x = (k - 1) * .13f, wide = .05f, end = .34f + .12f * (k % 2);
                Vector3 a = new Vector3(x - wide, 0, 0), b = new Vector3(x + wide, 0, 0), c = new Vector3(x + wide * .3f, .02f, end), d = new Vector3(x - wide * .5f, .01f, end * .9f);
                f.Face(a, d, c, 0xb9b09a, Weave, b);
                f.Face(b - Y * .004f, c - Y * .004f, d - Y * .004f, 0xa79e88, Weave, a - Y * .004f);
            }
            return f;
        }
    }
}
