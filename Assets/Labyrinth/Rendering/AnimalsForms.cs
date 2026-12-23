using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    // The joints of anything on four legs, and of anything with feathers.
    internal static class Beast
    {
        public const int Hips = 0, Chest = 1, Neck = 2, Head = 3, Jaw = 4, FrontL = 5, FrontR = 8, HindL = 11, HindR = 14, Tail = 17, EarL = 18, EarR = 19;
    }

    internal static class Fowl
    {
        // Wings are laid out for flight. Closed they are another pair of
        // shapes, on a joint of their own, because feathers slide and a sheet
        // cannot. Whichever is not in use is drawn up into its joint.
        public const int Body = 0, Neck = 1, Head = 2, Bill = 3, Tail = 4, ArmL = 5, HandL = 6, ArmR = 7, HandR = 8, LegL = 9, FootL = 10, LegR = 11, FootR = 12, Closed = 13, ToeL = 14, ToeR = 15;
    }

    // Bodies of the small animals, in metres, facing +Z over the origin. Built
    // once a session at three distances from the same measurements.
    internal static partial class AnimalForms
    {
        static readonly int[] Sides = { -1, 1 };

        public static Flesh Grow(AnimalKind kind, int level)
        {
            var s = new Sculptor { Mottle = .12f, Grain = 14, Loose = .05f };
            switch (kind)
            {
                case AnimalKind.Sheep: Sheep(s, level); break;
                case AnimalKind.Martin: Bird(s, Martin, level); break;
                case AnimalKind.Gull: Bird(s, Gull, level); break;
                case AnimalKind.Crow: Bird(s, Crow, level); break;
                case AnimalKind.Hen: Hen(s, level); break;
                case AnimalKind.Heron: Wader(s, level); break;
                case AnimalKind.Dog: Dog(s, level); break;
                case AnimalKind.Goat: Goat(s, level); break;
                case AnimalKind.Crab: Crab(s, level); break;
                case AnimalKind.Fish: Fish(s, level); break;
                case AnimalKind.Butterfly: Flutterer(s, level, true); break;
                case AnimalKind.Moth: Flutterer(s, level, false); break;
                case AnimalKind.Bat: Bat(s, level); break;
                case AnimalKind.Frog: Frog(s, level); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            return s.Finish();
        }

        static uint Shade(uint c, float by)
        {
            float R(int k) => Rules.Clamp((c >> k & 255) * by, 0, 255);
            return (uint)R(16) << 16 | (uint)R(8) << 8 | (uint)R(0);
        }

        static uint Blend(uint a, uint b, float t)
        {
            t = Rules.Clamp(t, 0, 1);
            float R(int k) => (a >> k & 255) * (1 - t) + (b >> k & 255) * t;
            return (uint)R(16) << 16 | (uint)R(8) << 8 | (uint)R(0);
        }

        static float Step(float from, float to, float x) => Rules.Ease(Rules.Clamp((x - from) / (to - from), 0, 1));

        // ------------------------------------------------------------ on four legs

        // Where the joints of a quadruped rest. Fronts and hinds from the
        // shoulder and the hip down to the ankle.
        static void Four(Sculptor s, Vector3 hips, Vector3 chest, Vector3 neck, Vector3 head, Vector3 jaw, Vector3[] front, Vector3[] hind, Vector3 tail, Vector3 ear)
        {
            s.Joint(0, hips); s.Joint(0, chest); s.Joint(Beast.Chest, neck); s.Joint(Beast.Neck, head); s.Joint(Beast.Head, jaw);
            foreach (var leg in new[] { front, hind }) foreach (int side in Sides)
                for (int k = 0; k < 3; k++) s.Joint(k == 0 ? leg == front ? Beast.Chest : Beast.Hips : s.Joints - 1, V(leg[k].X * side, leg[k].Y, leg[k].Z));
            s.Joint(Beast.Hips, tail);
            foreach (int side in Sides) s.Joint(Beast.Head, V(ear.X * side, ear.Y, ear.Z));
        }

        static int Front(int side) => side < 0 ? Beast.FrontL : Beast.FrontR;
        static int Hind(int side) => side < 0 ? Beast.HindL : Beast.HindR;
        static int Ear(int side) => side < 0 ? Beast.EarL : Beast.EarR;

        // The bare part of a leg with its knee and fetlock, and two toes, or a paw where there is no hoof.
        static void Shank(Sculptor s, int joint, float r, uint dye, uint hoof, int level, float toe = .03f, float from = .0f, uint high = 0, float full = 0)
        {
            int sides = level == 0 ? 7 : level == 1 ? 5 : 3, rings = level == 0 ? 9 : level == 1 ? 4 : 2;
            var row = new[] { joint, joint + 1, joint + 2 };
            Vector3 foot = s[joint + 2];
            s.Tube(t => t < .94f ? s.Along(row, from + t / .94f * (1 - from)) : foot + V(0, -(t - .94f) / .06f * foot.Y * .45f, .012f * (t - .94f) / .06f), t => Sculptor.Held(row, Min(1, from + t * (1 - from))),
                t => full * (1 - Step(.35f, .85f, t)) + r * (1.25f - .45f * Step(0, .45f, t) + .28f * Exp(-Pow((t - (.5f - from) / (1 - from)) * 11, 2)) + .3f * Exp(-Pow((t - .95f) * 13, 2))), rings, sides, (t, a) => hoof == 0 ? Blend(high, dye, Step(.60f, .92f, t)) : Blend(dye, Shade(dye, .7f), t * t));
            if (hoof == 0)
            {
                // Broad, round in front, and flat on the ground.
                s.Wear(Coat.Fur, 8);
                s.Ball(joint + 2, foot + V(0, -foot.Y * .52f, toe * .42f), toe, dye, level == 0 ? 8 : level == 1 ? 6 : 4, level == 0 ? 6 : 4, V(.80f, foot.Y * .48f / toe, 1.28f));
                return;
            }
            s.Wear(Coat.Horn);
            foreach (int side in level == 0 ? Sides : new[] { 0 })
                s.Horn(joint + 2, new[] { foot + V(side * toe * .38f, -foot.Y * .3f, 0), foot + V(side * toe * .5f, -foot.Y * .68f, toe * .7f), foot + V(side * toe * .45f, -foot.Y + toe * .36f, toe * 1.15f) },
                    level == 0 ? toe * .52f : toe * .8f, toe * .42f, hoof, Shade(hoof, .8f), level == 0 ? 6 : 4);
        }

        static void Eyes(Sculptor s, int joint, Vector3 at, float r, uint dye, int level)
        {
            if (level == 2) return;
            s.Wear(Coat.Eye);
            // Level with the skin, or a little proud of it where that is only a few flat faces.
            at.X = s.Side(at) + r * (level == 0 ? .05f : .3f);
            foreach (int side in Sides) s.Ball(joint, V(at.X * side, at.Y, at.Z), r, dye, level == 0 ? 8 : 5, level == 0 ? 6 : 3);
        }

        // A leaf-shaped ear that hangs or stands along the given way.
        static void Ears(Sculptor s, Vector3 way, float wide, Vector3 facing, uint outside, uint inside, int level, float fold = 0)
        {
            s.Wear(Coat.Membrane);
            foreach (int side in Sides)
            {
                int j = Ear(side);
                Vector3 root = s[j], along = V(way.X * side, way.Y, way.Z), front = V(facing.X * side, facing.Y, facing.Z);
                Vector3 across = Vector3.Normalize(Vector3.Cross(along, front));
                s.Sheet((u, v) =>
                {
                    float w = wide * Sin(PI * Min(1, .22f + .78f * v)) * (u - .5f) * 2;
                    return root + along * v + across * w + front * (.55f * wide * (4 * (u - .5f) * (u - .5f) - .4f) * (1 - v * .5f)) + V(side * .25f, -1, .8f) * (fold * Max(0, v - .5f));
                }, (u, v) => (j, j, 0), level == 0 ? 4 : 2, level == 0 ? 4 : 2, (u, v) => Blend(inside, outside, .35f + 2.2f * Abs(u - .5f)), .005f);
            }
        }

        static void Sheep(Sculptor s, int level)
        {
            const uint wool = 0xd6ccb8, dirt = 0x9d8f78, face = 0x3a322c, shank = 0x352e29, hoof = 0x201c1a;
            Four(s, V(0, .63f, -.28f), V(0, .62f, .2f), V(0, .68f, .31f), V(0, .90f, .53f), V(0, .868f, .565f),
                 new[] { V(.105f, .50f, .25f), V(.1f, .275f, .262f), V(.1f, .062f, .245f) },
                 new[] { V(.115f, .55f, -.30f), V(.112f, .31f, -.375f), V(.11f, .062f, -.325f) }, V(0, .70f, -.48f), V(.062f, .945f, .515f));
            s.Wear(Coat.Fleece); s.Dye = wool; s.Belly = dirt; s.Mottle = .2f; s.Grain = 7; s.Rough = level == 0 ? .013f : .008f; s.RoughGrain = 17; s.Loose = .1f;
            s.Flow = V(0, -1, -.25f);
            s.Lump(Beast.Chest, V(0, .615f, .20f), V(.195f, .225f, .22f));
            s.Lump(Beast.Chest, V(0, .61f, .02f), V(.215f, .225f, .24f));
            s.Lump(Beast.Hips, V(0, .61f, -.16f), V(.22f, .225f, .24f));
            s.Lump(Beast.Hips, V(0, .635f, -.32f), V(.185f, .20f, .18f));
            s.Limb(Beast.Neck, V(0, .67f, .29f), V(0, .83f, .435f), .145f, .098f);
            s.Lump(Beast.Head, V(0, .955f, .49f), V(.058f, .04f, .06f));
            s.Limb(Beast.Tail, V(0, .70f, -.475f), V(0, .53f, -.515f), .045f, .034f, dirt);
            foreach (int side in Sides)
            {
                s.Limb(Front(side), V(side * .115f, .54f, .24f), V(side * .1f, .37f, .262f), .092f, .05f);
                s.Limb(Hind(side), V(side * .12f, .56f, -.31f), V(side * .112f, .39f, -.36f), .13f, .058f);
            }
            s.Grow(level == 0 ? .047f : level == 1 ? .075f : .125f, .03f, level == 0 ? .42f : level == 1 ? .36f : .42f);

            // A bare, narrow face with a long nose.
            s.Wear(Coat.Fur, 8); s.Dye = face; s.Belly = 0; s.Mottle = .16f; s.Grain = 30; s.Rough = 0; s.Loose = .02f; s.Flow = V(0, -.4f, 1);
            Vector3 h = s[Beast.Head];
            s.Lump(Beast.Head, h + V(0, .005f, .005f), V(.066f, .074f, .085f));
            s.Limb(Beast.Head, h + V(0, .005f, .05f), h + V(0, -.072f, .185f), .056f, .034f);
            s.Lump(Beast.Head, h + V(0, -.083f, .2f), V(.034f, .028f, .03f), null, 0x4a3d36);
            s.Limb(Beast.Jaw, h + V(0, -.045f, .03f), h + V(0, -.098f, .165f), .043f, .021f);
            foreach (int side in Sides)
            {
                s.Limb(Beast.Head, h + V(side * .045f, .038f, .04f), h + V(side * .042f, .02f, .085f), .02f, .012f);
                if (level == 0) s.Hollow(Beast.Head, h + V(side * .016f, -.08f, .228f), V(.007f, .009f, .008f), 0x120e0c);
            }
            s.Grow(level == 0 ? .0185f : level == 1 ? .032f : .055f, .012f, level == 0 ? .42f : .5f);
            Eyes(s, Beast.Head, h + V(.052f, .02f, .062f), .0125f, 0x8a6a2c, level);
            Ears(s, V(.115f, -.022f, -.03f), .03f, V(.25f, .1f, .96f), face, 0x5c4a42, level);
            for (int i = 0; i < 4; i++)
            {
                s.Wear(Coat.Fur, 8);
                Shank(s, Beast.FrontL + 3 * i, .024f, shank, hoof, level, .032f, .22f);
            }
        }

        static void Goat(Sculptor s, int level)
        {
            const uint coat = 0x9a8468, belly = 0xb9ab95, stripe = 0x3d3028, shank = 0x2f2722, hoof = 0x1d1917, horn = 0x6d6353;
            Four(s, V(0, .635f, -.27f), V(0, .635f, .2f), V(0, .72f, .29f), V(0, 1.0f, .45f), V(0, .955f, .50f),
                 new[] { V(.088f, .52f, .235f), V(.084f, .29f, .247f), V(.082f, .066f, .228f) },
                 new[] { V(.092f, .57f, -.285f), V(.09f, .33f, -.375f), V(.088f, .066f, -.32f) }, V(0, .735f, -.425f), V(.055f, 1.035f, .425f));
            s.Wear(Coat.Fur, 40); s.Dye = coat; s.Belly = belly; s.Mottle = .3f; s.Grain = 4.5f; s.Rough = .004f; s.RoughGrain = 11; s.Loose = .09f; s.Flow = V(0, -.75f, -.7f);
            s.Lump(Beast.Chest, V(0, .61f, .17f), V(.122f, .19f, .18f));
            s.Lump(Beast.Chest, V(0, .60f, .0f), V(.155f, .185f, .22f));
            s.Lump(Beast.Hips, V(0, .625f, -.16f), V(.145f, .150f, .20f));
            s.Lump(Beast.Hips, V(0, .632f, -.29f), V(.108f, .118f, .120f));
            s.Limb(Beast.Hips, V(0, .728f, -.36f), V(0, .765f, -.05f), .026f, .03f, stripe);
            s.Limb(Beast.Chest, V(0, .765f, -.05f), V(0, .78f, .2f), .03f, .038f, stripe);
            s.Limb(Beast.Neck, V(0, .68f, .24f), V(0, .962f, .425f), .094f, .046f);
            s.Limb(Beast.Tail, V(0, .720f, -.390f), V(0, .820f, -.460f), .036f, .034f, stripe);
            foreach (int side in Sides)
            {
                s.Limb(Front(side), V(side * .095f, .58f, .215f), V(side * .084f, .32f, .247f), .068f, .029f);
                s.Lump(Hind(side), V(side * .086f, .555f, -.280f), V(.060f, .125f, .100f));
                s.Limb(Hind(side), V(side * .09f, .49f, -.315f), V(side * .09f, .345f, -.366f), .050f, .026f);
            }
            s.Grow(level == 0 ? .042f : level == 1 ? .068f : .115f, .022f, level == 0 ? .42f : level == 1 ? .4f : .46f);

            s.Wear(Coat.Fur, 8); s.Belly = 0; s.Mottle = .18f; s.Grain = 22; s.Rough = 0; s.Loose = .02f; s.Flow = V(0, -.4f, 1);
            Vector3 h = s[Beast.Head];
            s.Lump(Beast.Head, h + V(0, .004f, .0f), V(.054f, .062f, .078f));
            s.Limb(Beast.Head, h + V(0, .012f, .04f), h + V(0, -.07f, .185f), .049f, .03f);
            s.Lump(Beast.Head, h + V(0, -.078f, .198f), V(.029f, .025f, .026f), null, 0x584a3e);
            s.Limb(Beast.Head, h + V(0, .05f, .035f), h + V(0, -.03f, .17f), .022f, .015f, stripe);
            s.Limb(Beast.Jaw, h + V(0, -.046f, .02f), h + V(0, -.102f, .16f), .036f, .018f);
            if (level == 0) foreach (int side in Sides) s.Hollow(Beast.Head, h + V(side * .014f, -.074f, .223f), V(.006f, .008f, .007f), 0x120e0c);
            s.Grow(level == 0 ? .0175f : level == 1 ? .031f : .052f, .011f, level == 0 ? .42f : .5f);
            Eyes(s, Beast.Head, h + V(.044f, .018f, .05f), .0115f, 0xa07c34, level);
            Ears(s, V(.105f, .008f, -.03f), .024f, V(.2f, .2f, .96f), coat, 0x8a6a58, level);
            s.Wear(Coat.Fur, 60);
            if (level < 2) s.Horn(Beast.Jaw, new[] { h + V(0, -.112f, .145f), h + V(0, -.165f, .148f), h + V(0, -.215f, .13f) }, .02f, .003f, Shade(coat, .85f), Shade(coat, .6f), level == 0 ? 6 : 4, .7f);
            s.Wear(Coat.Horn, 16);
            foreach (int side in Sides)
                s.Horn(Beast.Head, level == 2 ? new[] { h + V(side * .024f, .05f, .02f), h + V(side * .055f, .18f, -.075f), h + V(side * .085f, .175f, -.2f) } :
                    new[] { h + V(side * .024f, .045f, .022f), h + V(side * .034f, .125f, .0f), h + V(side * .05f, .185f, -.06f), h + V(side * .068f, .205f, -.135f), h + V(side * .088f, .185f, -.21f) }, .021f, .005f, horn, 0x3b352d, level == 0 ? 7 : 4, 1.35f);
            for (int i = 0; i < 4; i++) { s.Wear(Coat.Fur, 8); Shank(s, Beast.FrontL + 3 * i, .0195f, shank, hoof, level, .029f, .12f); }
        }

        // A shepherd's dog: black, with a white collar, feet and tail tip.
        static void Dog(Sculptor s, int level)
        {
            const uint coat = 0x2a2420, light = 0xddcfb8, tan = 0x7a5534;
            Four(s, V(0, .475f, -.215f), V(0, .47f, .15f), V(0, .525f, .25f), V(0, .638f, .385f), V(0, .606f, .425f),
                 new[] { V(.072f, .40f, .185f), V(.068f, .205f, .165f), V(.066f, .045f, .178f) },
                 new[] { V(.072f, .435f, -.225f), V(.07f, .20f, -.31f), V(.068f, .045f, -.275f) }, V(0, .525f, -.325f), V(.038f, .684f, .378f));
            s.Wear(Coat.Fur, 48); s.Dye = coat; s.Belly = tan; s.Mottle = .06f; s.Grain = 9; s.Rough = .004f; s.RoughGrain = 13; s.Loose = .06f; s.Flow = V(0, -.55f, -.85f);
            s.Lump(Beast.Chest, V(0, .437f, .145f), V(.108f, .152f, .150f));
            s.Lump(Beast.Chest, V(0, .448f, .0f), V(.110f, .130f, .18f));
            s.Lump(Beast.Hips, V(0, .475f, -.12f), V(.092f, .100f, .17f));
            s.Lump(Beast.Hips, V(0, .468f, -.235f), V(.084f, .108f, .108f));
            s.Limb(Beast.Neck, V(0, .492f, .205f), V(0, .618f, .350f), .084f, .058f);
            // The white goes round the neck and down the breast.
            s.Limb(Beast.Neck, V(0, .512f, .235f), V(0, .562f, .300f), .088f, .072f, light);
            s.Lump(Beast.Chest, V(0, .410f, .245f), V(.066f, .100f, .060f), null, light);
            // Behind the ears it is dark again, as the skull is that joins it there.
            s.Limb(Beast.Neck, V(0, .612f, .338f), V(0, .640f, .372f), .066f, .062f);
            s.Limb(Beast.Tail, V(0, .520f, -.320f), V(0, .465f, -.41f), .024f, .033f);
            s.Limb(Beast.Tail, V(0, .465f, -.41f), V(0, .425f, -.55f), .033f, .036f);
            s.Limb(Beast.Tail, V(0, .425f, -.55f), V(0, .420f, -.64f), .036f, .010f, light);
            foreach (int side in Sides)
            {
                // Ends inside the leg, which is the thicker of the two from there on, so that no hem shows.
                s.Limb(Front(side), V(side * .078f, .415f, .168f), V(side * .068f, .235f, .165f), .060f, .016f);
                s.Lump(Hind(side), V(side * .088f, .400f, -.215f), V(.064f, .125f, .122f));
                s.Limb(Hind(side), V(side * .072f, .34f, -.235f), V(side * .07f, .215f, -.302f), .054f, .015f);
            }
            s.Grow(level == 0 ? .034f : level == 1 ? .056f : .092f, .024f, level == 0 ? .42f : level == 1 ? .4f : .46f);

            s.Wear(Coat.Fur, 8); s.Belly = 0; s.Mottle = .05f; s.Grain = 26; s.Rough = 0; s.Loose = .018f; s.Flow = V(0, -.2f, 1);
            Vector3 h = s[Beast.Head];
            s.Lump(Beast.Head, h + V(0, .018f, .018f), V(.064f, .058f, .070f));
            s.Limb(Beast.Head, h + V(0, .0f, .06f), h + V(0, -.018f, .148f), .037f, .025f, light);
            s.Limb(Beast.Head, h + V(0, .066f, .03f), h + V(0, .012f, .11f), .014f, .013f, light);
            s.Lump(Beast.Head, h + V(0, -.008f, .170f), V(.0145f, .012f, .011f), null, 0x0e0c0c);
            s.Limb(Beast.Jaw, h + V(0, -.03f, .03f), h + V(0, -.042f, .136f), .028f, .015f, light);
            foreach (int side in Sides) s.Lump(Beast.Head, h + V(side * .038f, -.012f, .03f), V(.029f, .034f, .042f));
            s.Grow(level == 0 ? .0165f : level == 1 ? .029f : .05f, .009f, level == 0 ? .45f : .5f);
            Eyes(s, Beast.Head, h + V(.034f, .026f, .069f), .0085f, 0x5a3416, level);
            Ears(s, V(.040f, .068f, -.010f), .036f, V(.5f, .05f, .86f), coat, 0x4a3a34, level, .085f);
            for (int i = 0; i < 4; i++) { s.Wear(Coat.Fur, 8); Shank(s, Beast.FrontL + 3 * i, .0255f, light, 0, level, .031f, .1f, tan, i < 2 ? .014f : .011f); }
        }
    }
}
