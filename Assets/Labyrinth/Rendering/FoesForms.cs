using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    // The bodies of whatever lives in the maze. Each is written once as bones
    // with flesh on them. Lightly stylised: true weight and joints, long
    // hands, few colours. Sizes agree with the cards in Contracts/Run/Foes.cs.
    internal static partial class FoesForms
    {
        const uint Tooth = 0xd9cfb0, Claw = 0x2b2520, Ember = 0xff8a34;

        // The rest are people and wear a figure.
        public static bool Has(FoeKind kind) => kind < FoeKind.Count && !(kind is FoeKind.Acolyte or FoeKind.Rival or FoeKind.Porter);

        // Grows a body. Only the workshop does, and whoever checks its work.
        public static Flesh Make(FoeKind kind, float thrift = 0)
        {
            var form = Form(kind);
            if (form == null) return null;
            // There are a dozen of the common ones about, and one boss.
            var s = new Sculptor { Thrift = thrift > 0 ? thrift : Share(kind) };
            form(s);
            return s.Finish();
        }

        // The same body from far off.
        public static Flesh Off(Flesh near) => Sculptor.Far(near, .34f);

        // Of what sculpting yields. At most 4,000 triangles for a common foe and
        // 12,000 for a boss, with what is laid on by hand.
        static float Share(FoeKind kind) => kind switch
        {
            FoeKind.Doorward => .365f, FoeKind.Crier => .44f, FoeKind.Tethered or FoeKind.FalseCoffer => .45f, FoeKind.Pilferer => .48f, FoeKind.Sentinel => .51f, FoeKind.Listener => .55f,
            FoeKind.Warden => .78f, FoeKind.PaleMother => .84f, _ => Foes.Boss(kind) ? .88f : .68f
        };

        static Action<Sculptor> Form(FoeKind kind) => kind switch
        {
            FoeKind.Pilferer => Pilferer, FoeKind.Listener => Listener, FoeKind.Hound => Hound, FoeKind.Tethered => Tethered,
            FoeKind.Crier => Crier, FoeKind.Doorward => Doorward, FoeKind.Sentinel => Sentinel, FoeKind.Briar => Briar,
            FoeKind.Moth => Moth, FoeKind.Rat => Rat, FoeKind.Hunter => Hunter, FoeKind.Lurker => Lurker,
            FoeKind.Crawler => Crawler, FoeKind.FeverSac => FeverSac, FoeKind.FalseCoffer => FalseCoffer,
            FoeKind.Warden => Warden, FoeKind.Rootmother => Rootmother, FoeKind.Weaver => Weaver, FoeKind.PaleMother => PaleMother,
            FoeKind.Carillon => Carillon, FoeKind.BlindKing => BlindKing,
            _ => null
        };

        // ------------------------------------------------------------ shared bones and limbs

        // Joints for two legs and two arms, in the order of Man.
        static void Stand(Sculptor s, float hip, float hips, float waist, float shoulder, float shoulders, float neck, float forward,
                          float upper, float fore, float ankle, Vector3 jaw)
        {
            float chest = hip + waist;
            s.Joint(-1, 0, hip, 0); s.Joint(Man.Pelvis, 0, chest, 0); s.Joint(Man.Chest, 0, chest + neck, forward);
            s.Joint(Man.Head, jaw.X, chest + neck + jaw.Y, forward + jaw.Z);
            foreach (int side in Sides)
            {
                // Held away from the body, so that nothing grows together.
                Vector3 at = V(side * shoulders, chest + shoulder, 0), down = V(side * Sin(Slant), -Cos(Slant), 0);
                int arm = s.Joint(Man.Chest, at);
                s.Joint(arm, at + down * upper - Z * .012f * upper);
                s.Joint(arm + 1, at + down * (upper + fore));
            }
            foreach (int side in Sides)
            {
                int thigh = s.Joint(Man.Pelvis, side * hips, hip - .02f, 0);
                s.Joint(thigh, side * hips * 1.12f, ankle + (hip - ankle) * .5f, .015f);
                s.Joint(thigh + 1, side * hips * 1.2f, ankle, 0);
            }
        }

        const float Slant = .62f; // of the arms at rest, radians from straight down
        static Quaternion Hang(int side) => Q(0, 0, side * Slant);

        static readonly int[] Sides = { -1, 1 };
        static int L(int left, int side) => side < 0 ? left : left + 3;

        // A limb with a belly to it, along one bone.
        static void Meat(Sculptor s, int joint, Vector3 a, Vector3 b, float ra, float belly, float rb, float at = .35f, Vector3 bulge = default, uint dye = 0)
        {
            Vector3 mid = Vector3.Lerp(a, b, at) + bulge;
            s.Limb(joint, a, mid, ra, belly, dye);
            s.Limb(joint, mid, b, belly, rb, dye);
        }

        // A palm with fingers on it, as long as they need to be. They hang down.
        // Fingers are laid on by themselves, or they would grow together.
        static void Hand(Sculptor s, int joint, int side, float size, float reach, uint skin, uint nail, int fingers = 4, float thick = .16f, float curl = .3f)
        {
            Vector3 at = s[joint];
            Quaternion hang = Hang(side);
            Vector3 H(float x, float y, float z) => Vector3.Transform(V(x, y, z), hang);
            s.Lump(joint, at + H(0, -.42f * size, .02f * size), V(.27f, .5f, .4f) * size, hang, skin);
            void Finger(Vector3 a, Vector3 b, Vector3 c, Vector3 tip, float r)
            {
                s.Horn(joint, new[] { a, b, c }, r, r * .72f, skin, Shade(skin, .9f), 5);
                Nail(s, joint, c - (tip - c) * .15f, tip, r * .62f, nail);
            }
            for (int i = 0; i < fingers; i++)
            {
                float z = (i - (fingers - 1) * .5f) * (.7f / fingers) * size, longer = 1 - .16f * Abs(i - (fingers - 1) * .5f);
                Vector3 a = at + H(side * .02f * size, -.7f * size, z), b = a + H(-side * curl * .3f, -.55f, z * .7f / size) * reach * size * longer;
                Vector3 c = b + H(-side * curl, -.5f, z * .3f / size) * reach * size * longer;
                Finger(a, b, c, c + H(-side * (.1f + curl * .6f), -.36f, 0) * size, thick * size);
            }
            Vector3 t = at + H(-side * .04f * size, -.24f * size, .3f * size), u = t + H(-side * .14f, -.24f, .3f) * reach * size, w = u + H(-side * .16f, -.3f, .02f) * reach * size;
            Finger(t, u, w, w + H(-side * .14f, -.3f, -.02f) * size, thick * 1.1f * size);
        }

        static void Nail(Sculptor s, int joint, Vector3 a, Vector3 b, float r, uint dye)
        {
            var was = s.Hide;
            s.Hide = Hide.Leather;
            s.Horn(joint, new[] { a, Vector3.Lerp(a, b, .5f) + (b - a).Length() * .1f * Z, b }, r, .0015f, dye, dye, 4);
            s.Hide = was;
        }

        static void Teeth(Sculptor s, int joint, Vector3 from, Vector3 to, Vector3 bow, int count, float length, float thick, bool up, uint dye = Tooth, float uneven = .35f)
        {
            var was = s.Hide;
            s.Hide = Hide.Rock;
            for (int i = 0; i < count; i++)
            {
                float u = (i + .5f) / count, odd = 1 - uneven * (Sculptor.Noise(new Vector3(i * 1.7f, length * 91, from.X * 50)) * .5f + .5f);
                Vector3 at = Vector3.Lerp(from, to, u) + bow * (4 * u * (1 - u));
                s.Horn(joint, at, at + V(0, up ? length * odd : -length * odd, length * .12f), thick, .001f, dye, 0xefe8d2, 4);
            }
            s.Hide = was;
        }

        // ------------------------------------------------------------ common foes

        // A starved little hoarder: a head too large for it, hands that reach
        // the floor, and somebody else's sack.
        static void Pilferer(Sculptor s)
        {
            const uint skin = 0x8b8a78, dark = 0x5c5a50, pale = 0xa9a48c;
            Stand(s, .44f, .085f, .17f, .12f, .12f, .2f, .06f, .25f, .27f, .05f, V(0, -.035f, .055f));
            int sack = s.Joint(Man.Chest, 0, .72f, -.1f), earL = s.Joint(Man.Head, -.12f, .9f, .05f), earR = s.Joint(Man.Head, .12f, .9f, .05f);
            s.Hide = Hide.Skin; s.Dye = skin; s.Loose = .035f; s.Mottle = .22f; s.Grain = 26; s.Belly = pale;
            s.Lump(Man.Pelvis, V(0, .45f, -.01f), V(.095f, .08f, .08f));
            s.Limb(Man.Pelvis, V(0, .47f, 0), V(0, .56f, .01f), .07f, .068f);
            s.Lump(Man.Chest, V(0, .66f, -.01f), V(.115f, .115f, .095f));
            for (int i = 0; i < 4; i++) s.Limb(Man.Chest, V(0, .6f + i * .045f, -.105f - .004f * i), V(0, .62f + i * .045f, -.108f), .018f, .014f, dark); // the spine shows
            s.Limb(Man.Chest, V(0, .74f, .02f), V(0, .8f, .055f), .045f, .042f);
            foreach (int side in Sides)
            {
                int arm = L(Man.ArmL, side), thigh = L(Man.ThighL, side);
                Meat(s, arm, s[arm], s[arm + 1], .044f, .034f, .026f);
                Meat(s, arm + 1, s[arm + 1], s[arm + 2], .028f, .033f, .02f, .25f);
                s.Lump(arm + 1, s[arm + 1], .03f);
                Hand(s, arm + 2, side, .095f, 1.25f, dark, Claw, 3, .17f);
                Meat(s, thigh, s[thigh], s[thigh + 1], .06f, .055f, .034f, .3f);
                Meat(s, thigh + 1, s[thigh + 1], s[thigh + 2], .035f, .038f, .022f, .3f, V(0, 0, -.012f));
                s.Lump(thigh + 1, s[thigh + 1] + V(0, 0, .012f), .034f);
                s.Lump(thigh + 2, s[thigh + 2] + V(0, -.018f, .05f), V(.036f, .026f, .075f), null, dark);
                for (int k = -1; k < 2; k++) Nail(s, thigh + 2, s[thigh + 2] + V(k * .022f, -.03f, .11f), s[thigh + 2] + V(k * .026f, -.045f, .155f), .012f, Claw);
            }
            s.Grow(.0185f, .014f, .32f);
            // The head by itself, finer than the rest.
            Vector3 head = s[Man.Head];
            s.Mottle = .16f; s.Grain = 40; s.Loose = .02f;
            s.Lump(Man.Head, head + V(0, .075f, -.01f), V(.105f, .09f, .105f));
            s.Lump(Man.Head, head + V(0, .045f, .075f), V(.07f, .045f, .06f));
            foreach (int side in Sides)
            {
                s.Lump(Man.Head, head + V(side * .055f, .09f, .062f), V(.042f, .026f, .03f), Q(0, 0, side * .3f)); // brow
                s.Lump(Man.Head, head + V(side * .066f, .03f, .052f), V(.03f, .026f, .04f), null, pale);
                s.Hollow(Man.Head, head + V(side * .05f, .062f, .093f), V(.03f, .026f, .028f), dark);
                // Ears like a bat's, that say what it feels.
                int ear = side < 0 ? earL : earR;
                s.Limb(ear, s[ear], s[ear] + V(side * .06f, .05f, -.03f), .03f, .045f);
                s.Lump(ear, s[ear] + V(side * .085f, .085f, -.045f), V(.05f, .085f, .014f), Q(.2f, side * .5f, side * -.75f), skin);
                s.Hollow(ear, s[ear] + V(side * .078f, .075f, -.028f), V(.028f, .06f, .014f), 0x7a4a42, Q(.2f, side * .5f, side * -.75f));
            }
            s.Limb(Man.Head, head + V(0, .07f, .12f), head + V(0, .02f, .165f), .018f, .021f, pale); // the nose
            s.Lump(Man.Jaw, s[Man.Jaw] + V(0, -.005f, .045f), V(.066f, .024f, .062f));
            s.Lump(Man.Jaw, s[Man.Jaw] + V(0, -.02f, .1f), V(.026f, .02f, .02f), null, pale);
            s.Hollow(Man.Head, head + V(0, .003f, .11f), V(.058f, .012f, .05f), 0x3a1c1a);
            s.Grow(.0125f, .009f, .34f);
            foreach (int side in Sides)
            {
                s.Hide = Hide.Wet;
                s.Ball(Man.Head, head + V(side * .05f, .062f, .083f), .024f, 0xd8c26a, 10, 8);
                s.Ball(Man.Head, head + V(side * .051f, .062f, .1f), .0095f, 0x14100c, 8, 6, V(1, 1, .7f));
            }
            Teeth(s, Man.Head, head + V(-.05f, .008f, .1f), head + V(.05f, .008f, .1f), V(0, 0, .038f), 8, .02f, .0065f, false);
            Teeth(s, Man.Jaw, s[Man.Jaw] + V(-.045f, .012f, .055f), s[Man.Jaw] + V(.045f, .012f, .055f), V(0, 0, .036f), 7, .018f, .006f, true);
            // The sack, a strap across the chest, and what is left of a shirt.
            s.Hide = Hide.Cloth; s.Dye = 0x6d5a3c; s.Mottle = .2f; s.Grain = 14; s.Rough = .006f; s.RoughGrain = 24; s.Belly = 0; s.Loose = .03f;
            Vector3 load = s[sack];
            s.Lump(sack, load + V(.01f, -.05f, -.13f), V(.135f, .155f, .12f));
            s.Lump(sack, load + V(-.03f, -.13f, -.14f), V(.125f, .1f, .115f));
            s.Limb(sack, load + V(.02f, .06f, -.1f), load + V(.03f, .12f, -.07f), .05f, .035f);
            s.Lump(sack, load + V(.035f, .15f, -.06f), V(.055f, .03f, .05f), null, 0x5a4a32);
            s.Lump(sack, load + V(.09f, -.02f, -.2f), V(.05f, .05f, .05f), null, 0x74603f);
            s.Grow(.028f, .02f, .32f);
            s.Rough = 0; s.Dye = 0x4f3b2a; s.Hide = Hide.Leather;
            s.Limb(Man.Chest, V(-.1f, .77f, .06f), V(.03f, .66f, .095f), .013f, .013f); s.Limb(Man.Chest, V(.03f, .66f, .095f), V(.115f, .56f, .05f), .013f, .013f);
            s.Limb(Man.Chest, V(-.1f, .77f, .06f), V(-.07f, .79f, -.06f), .013f, .013f);
            s.Slab(Man.Chest, V(.02f, .665f, .102f), V(.02f, .016f, .006f), .004f, Q(0, 0, .7f), 0xa88b4a);
            s.Grow(.02f, .008f);
            Rags(s, Man.Pelvis, .1f, .5f, .17f, 0x4d4638, 9, .1f);
        }

        // Torn cloth hung round a pair of hips, or any other joint.
        static void Rags(Sculptor s, int joint, float r, float y, float length, uint dye, int panels, float ragged, float flat = .85f, float flare = .4f, int legL = -1, int legR = -1)
        {
            var was = s.Hide;
            s.Hide = Hide.Cloth;
            for (int i = 0; i < panels; i++)
            {
                float a = i * 2 * PI / panels, wide = 2 * PI / panels * .62f, down = length * (1 - ragged * 2.6f * (Sculptor.Noise(V(i * 3.1f, y * 9, length * 7)) * .5f + .5f));
                float lean = .012f * (i % 2);
                s.Sheet((u, v) =>
                {
                    float t = a + (u - .5f) * 2 * wide * (1 - .35f * v), w = r * (1 + flare * v) + lean + .008f * Sin(u * 9 + i);
                    return V(Sin(t) * w, y - down * v * (1 - .1f * Abs(u - .5f)), Cos(t) * w * flat);
                }, (u, v) => legL < 0 ? (joint, joint, 0) : (joint, Sin(a) < 0 ? legL : legR, Min(.75f, v * Abs(Sin(a)) * 1.1f)), 3, 4,
                (u, v) => Shade(dye, 1 - .35f * v + .12f * Sin(i * 2.3f)));
            }
            s.Hide = was;
        }

        static uint Shade(uint c, float k)
        {
            uint By(int shift) => (uint)Rules.Clamp((c >> shift & 255) * k, 0, 255) << shift;
            return By(16) | By(8) | By(0);
        }

        // Tall, blind and patient. Where its eyes would be there is only skin.
        // Its ears open like the petals of something that grows in caves.
        static void Listener(Sculptor s)
        {
            const uint skin = 0xa79c8e, dark = 0x4d3a38, pale = 0xc4b9a6;
            Stand(s, 1.13f, .1f, .36f, .2f, .19f, .33f, .1f, .5f, .56f, .1f, V(0, -.05f, .05f));
            int earL = s.Joint(Man.Head, -.08f, 1.93f, .1f), earR = s.Joint(Man.Head, .08f, 1.93f, .1f);
            s.Hide = Hide.Skin; s.Dye = skin; s.Belly = pale; s.Mottle = .2f; s.Grain = 13; s.Loose = .06f;
            s.Lump(Man.Pelvis, V(0, 1.14f, -.01f), V(.125f, .1f, .095f));
            foreach (int side in Sides) s.Lump(Man.Pelvis, V(side * .085f, 1.2f, .02f), V(.035f, .06f, .05f), Q(0, 0, side * .5f), pale);
            s.Limb(Man.Pelvis, V(0, 1.18f, 0), V(0, 1.38f, -.01f), .075f, .07f);
            s.Lump(Man.Chest, V(0, 1.6f, -.02f), V(.165f, .2f, .13f));
            s.Lump(Man.Chest, V(0, 1.72f, -.03f), V(.2f, .08f, .1f));
            foreach (int side in Sides) for (int i = 0; i < 5; i++)
            {
                // Ribs, each its own hoop.
                float y = 1.44f + i * .055f, w = .125f + .012f * i;
                s.Limb(Man.Chest, V(side * .02f, y - .02f, .1f + .004f * i), V(side * w, y + .02f, .035f), .012f, .013f, pale);
                s.Limb(Man.Chest, V(side * w, y + .02f, .035f), V(side * w * .8f, y + .045f, -.09f), .013f, .012f);
            }
            for (int i = 0; i < 9; i++) s.Lump(i < 4 ? Man.Pelvis : Man.Chest, V(0, 1.16f + i * .068f, -.095f - .05f * Sin(i * .36f)), V(.018f, .024f, .024f), null, dark);
            s.Limb(Man.Chest, V(0, 1.76f, .01f), V(0, 1.86f, .09f), .058f, .05f);
            foreach (int side in Sides)
            {
                int arm = L(Man.ArmL, side), thigh = L(Man.ThighL, side);
                s.Limb(Man.Chest, V(side * .05f, 1.77f, .04f), s[arm], .02f, .03f, pale); // collar bone
                s.Lump(arm, s[arm], .062f);
                Meat(s, arm, s[arm], s[arm + 1], .055f, .05f, .032f, .4f, V(0, 0, .008f));
                s.Lump(arm + 1, s[arm + 1] + V(0, 0, -.012f), .036f);
                Meat(s, arm + 1, s[arm + 1], s[arm + 2], .036f, .044f, .024f, .22f);
                s.Limb(arm + 1, Vector3.Lerp(s[arm + 1], s[arm + 2], .55f), s[arm + 2], .03f, .025f, dark);
                Hand(s, arm + 2, side, .135f, 1.9f, dark, Claw, 4, .12f);
                Meat(s, thigh, s[thigh], s[thigh + 1], .078f, .078f, .042f, .3f, V(0, 0, .015f));
                s.Lump(thigh + 1, s[thigh + 1] + V(0, .01f, .018f), V(.042f, .05f, .04f), null, pale);
                Meat(s, thigh + 1, s[thigh + 1], s[thigh + 2], .042f, .05f, .026f, .28f, V(0, 0, -.024f));
                s.Limb(thigh + 2, s[thigh + 2], s[thigh + 2] + V(0, -.05f, .13f), .035f, .03f, dark);
                s.Limb(thigh + 2, s[thigh + 2], s[thigh + 2] + V(0, -.06f, -.06f), .034f, .03f, dark);
                for (int k = -1; k < 2; k++)
                {
                    Vector3 toe = s[thigh + 2] + V(k * .04f, -.072f, .2f);
                    s.Limb(thigh + 2, s[thigh + 2] + V(k * .02f, -.055f, .11f), toe, .026f, .017f, dark);
                    Nail(s, thigh + 2, toe, toe + V(k * .006f, -.022f, .07f), .014f, Claw);
                }
            }
            s.Grow(.027f, .015f, .3f);
            // What is left of a shift, and the cord that holds it.
            Gown(s, Man.Pelvis, V(0, 1.215f, 0), .105f, .205f, .52f, 0x4a4238, 5, .1f, .4f, 0, 16, 5, flat: .86f);
            s.Hide = Hide.Leather; s.Ring(Man.Pelvis, V(0, 1.215f, 0), .108f, .012f, Q(.06f), 0x2f241c, 12, 4);
            s.Hide = Hide.Skin;
            Vector3 head = s[Man.Head];
            s.Loose = .03f; s.Grain = 24; s.Mottle = .13f;
            // A long smooth skull with only the suggestion of a face.
            s.Lump(Man.Head, head + V(0, .11f, .02f), V(.092f, .135f, .125f), Q(-.25f));
            s.Lump(Man.Head, head + V(0, .03f, .085f), V(.06f, .075f, .06f));
            foreach (int side in Sides)
            {
                s.Lump(Man.Head, head + V(side * .042f, .115f, .108f), V(.03f, .02f, .024f), null, pale); // skin over where the eyes were
                s.Hollow(Man.Head, head + V(side * .042f, .085f, .142f), V(.026f, .015f, .013f), 0x86756c);
                s.Lump(Man.Head, head + V(side * .055f, .045f, .08f), V(.022f, .034f, .04f), Q(0, 0, side * -.3f));
                s.Hollow(Man.Head, head + V(side * .012f, .045f, .146f), V(.006f, .013f, .01f), dark);
            }
            s.Hollow(Man.Head, head + V(0, -.012f, .125f), V(.034f, .017f, .04f), 0x2a1412);
            s.Lump(Man.Jaw, s[Man.Jaw] + V(0, -.012f, .04f), V(.042f, .026f, .05f));
            s.Lump(Man.Jaw, s[Man.Jaw] + V(0, -.03f, .075f), V(.02f, .018f, .016f), null, pale);
            s.Grow(.016f, .011f, .45f);
            Teeth(s, Man.Head, head + V(-.03f, -.002f, .115f), head + V(.03f, -.002f, .115f), V(0, 0, .024f), 9, .02f, .0045f, false);
            Teeth(s, Man.Jaw, s[Man.Jaw] + V(-.028f, .008f, .06f), s[Man.Jaw] + V(.028f, .008f, .06f), V(0, 0, .02f), 8, .018f, .004f, true);
            // The ears. Ridged, thin at the rim, and redder toward the middle.
            foreach (int side in Sides)
            {
                int ear = side < 0 ? earL : earR;
                Vector3 root = s[ear];
                s.Hide = Hide.Skin;
                s.Sheet((u, v) =>
                {
                    float a = (u - .5f) * 3.9f, r = .035f + .3f * Pow(v, .82f) * (1 - .26f * Abs(Sin(a * 1.02f)) * v) * (1 + .1f * Cos(a * 7) * v), cup = .11f * v * v;
                    Vector3 p = V(Sin(a) * r * .62f, Cos(a) * r, -.02f + cup * (1 - .5f * Cos(a)) + .008f * Cos(a * 14) * v);
                    return root + Vector3.Transform(p, Q(.05f, side * .75f, side * -.92f));
                }, (u, v) => (ear, ear, 0), 14, 4, (u, v) => Shade(v < .85f ? Blend(0x7c3b35, skin, v) : pale, .82f + .16f * Cos((u - .5f) * 3.9f * 14)), .014f);
            }
        }

        static uint Blend(uint a, uint b, float t)
        {
            uint By(int shift) => (uint)((a >> shift & 255) * (1 - t) + (b >> shift & 255) * t) << shift;
            return By(16) | By(8) | By(0);
        }

        // ------------------------------------------------------------ four legs

        // Joints in the order of Cat. Legs are upper, lower and paw.
        static void Crouch(Sculptor s, float shoulder, float hip, float length, float chest, float hips, Vector3 neck, Vector3 head, Vector3 jaw, float paw, Vector3 tail)
        {
            float half = length * .5f;
            s.Joint(-1, 0, hip, -half); s.Joint(Cat.Hips, 0, shoulder, half);
            Vector3 n = V(0, shoulder, half) + neck, h = n + head;
            s.Joint(Cat.Chest, n); s.Joint(Cat.Neck, h); s.Joint(Cat.Head, h + jaw);
            foreach (int side in Sides)
            {
                int leg = s.Joint(Cat.Chest, side * chest, shoulder - .08f * shoulder, half + .02f);
                s.Joint(leg, side * chest, paw + (shoulder * .92f - paw) * .48f, half - .03f * length);
                s.Joint(leg + 1, side * chest, paw, half + .02f);
            }
            foreach (int side in Sides)
            {
                int leg = s.Joint(Cat.Hips, side * hips, hip - .06f * hip, -half);
                s.Joint(leg, side * hips, paw + (hip * .94f - paw) * .54f, -half + .06f * length);
                s.Joint(leg + 1, side * hips, paw, -half - .02f);
            }
            s.Joint(Cat.Hips, 0, hip + .02f, -half - hips); s.Joint(Cat.Tail, tail.X, hip + tail.Y, -half - hips + tail.Z);
        }

        // Pad centre and radii relative to the last joint, in metres.
        internal static readonly Vector3 PadCentre = new Vector3(0, -.018f, .03f);
        internal static readonly Vector3 PadRadii = new Vector3(.036f, .028f, .05f);
        internal static readonly Vector3 PadSole = PadCentre - Vector3.UnitY * PadRadii.Y;

        // All rib and tendon, with the bone of the face showing through.
        static void Hound(Sculptor s)
        {
            const uint coat = 0x45392f, bone = 0xb9ab8c, raw = 0x5b2f2a;
            Crouch(s, .68f, .64f, .6f, .115f, .095f, V(0, .03f, .13f), V(0, .05f, .15f), V(0, -.035f, .03f), .05f, V(0, -.05f, -.24f));
            s.Hide = Hide.Fur; s.Flow = V(0, -.45f, -1); s.Dye = coat; s.Mottle = .3f; s.Grain = 15; s.Loose = .05f;
            s.Lump(Cat.Chest, V(0, .585f, .27f), V(.135f, .185f, .2f));
            s.Lump(Cat.Chest, V(0, .5f, .3f), V(.075f, .09f, .12f));
            s.Limb(Cat.Chest, V(0, .62f, .16f), V(0, .64f, 0), .11f, .078f);
            s.Limb(Cat.Hips, V(0, .64f, 0), V(0, .64f, -.24f), .078f, .085f);
            s.Lump(Cat.Hips, V(0, .63f, -.31f), V(.1f, .1f, .12f));
            for (int i = 0; i < 6; i++) foreach (int side in Sides)
                s.Limb(i < 5 ? Cat.Chest : Cat.Hips, V(side * .05f, .73f - .01f * i, .27f - i * .06f), V(side * (.112f - .008f * i), .56f, .24f - i * .055f), .012f, .014f, 0x3d3532);
            s.Limb(Cat.Neck, s[Cat.Neck] - V(0, .06f, .08f), s[Cat.Head] - V(0, .02f, .03f), .105f, .072f);
            s.Limb(Cat.Tail, s[Cat.Tail], s[Cat.Tip], .03f, .022f);
            s.Limb(Cat.Tip, s[Cat.Tip], s[Cat.Tip] + V(0, -.05f, -.24f), .022f, .008f);
            foreach (int side in Sides)
            {
                int f = side < 0 ? Cat.FrontL : Cat.FrontR, h = side < 0 ? Cat.HindL : Cat.HindR;
                s.Lump(f, s[f] + V(-side * .015f, .03f, -.01f), V(.05f, .11f, .075f), Q(.25f));
                Meat(s, f, s[f], s[f + 1], .056f, .046f, .03f);
                Meat(s, f + 1, s[f + 1], s[f + 2], .03f, .032f, .019f, .2f);
                s.Lump(h, s[h] + V(-side * .01f, 0, .01f), V(.056f, .12f, .095f), Q(-.2f));
                Meat(s, h, s[h], s[h + 1], .066f, .056f, .032f);
                Meat(s, h + 1, s[h + 1], s[h + 2], .032f, .034f, .02f, .2f, V(0, 0, -.015f));
                foreach (int p in new[] { f + 2, h + 2 })
                {
                    s.Lump(p, s[p] + PadCentre, PadRadii);
                    for (int k = -1; k < 2; k++)
                    {
                        s.Limb(p, s[p] + V(k * .018f, -.02f, .05f), s[p] + V(k * .025f, -.028f, .092f), .016f, .013f);
                        Nail(s, p, s[p] + V(k * .025f, -.026f, .09f), s[p] + V(k * .028f, -.046f, .138f), .0105f, Claw);
                    }
                }
            }
            // Hackles, each on whatever flesh it grows from.
            var hackles = new (Vector3 At, int By)[15];
            for (int i = 0; i < 15; i++)
            {
                Vector3 at = s.Out(V(0, .6f, .36f - .72f * i / 14f), Y) + V(.012f * (i % 2 * 2 - 1), -.012f, 0);
                hackles[i] = (at, s.Whose(at));
            }
            s.Grow(.025f, .019f, .42f);
            s.Hide = Hide.Fur;
            for (int i = 0; i < 15; i++) s.Horn(hackles[i].By, hackles[i].At, hackles[i].At + V(0, .11f - .06f * i / 14f, -.07f), .016f, .002f, coat, 0x5a4a3e, 4);
            // A skull that has come most of the way through.
            Vector3 head = s[Cat.Head];
            s.Hide = Hide.Rock; s.Dye = bone; s.Mottle = .22f; s.Grain = 30; s.Loose = .02f;
            s.Lump(Cat.Head, head + V(0, .035f, .01f), V(.068f, .06f, .085f));
            s.Limb(Cat.Head, head + V(0, .02f, .06f), head + V(0, -.004f, .215f), .046f, .03f);
            foreach (int side in Sides)
            {
                s.Lump(Cat.Head, head + V(side * .052f, .01f, .045f), V(.024f, .02f, .055f), Q(0, side * -.25f));
                s.Lump(Cat.Head, head + V(side * .036f, .064f, .06f), V(.026f, .015f, .032f), Q(.3f));
                s.Hollow(Cat.Head, head + V(side * .047f, .038f, .078f), V(.021f, .02f, .026f), 0x1b1210);
                s.Hollow(Cat.Head, head + V(side * .013f, .02f, .225f), V(.009f, .012f, .02f), 0x1b1210);
            }
            s.Hide = Hide.Leather; s.Dye = raw;
            s.Limb(Cat.Jaw, s[Cat.Jaw], s[Cat.Jaw] + V(0, -.02f, .15f), .034f, .02f);
            foreach (int side in Sides) s.Limb(Cat.Head, head + V(side * .055f, .045f, -.02f), s[Cat.Jaw] + V(side * .035f, -.005f, .04f), .022f, .02f, raw);
            s.Grow(.0145f, .01f, .5f);
            Teeth(s, Cat.Head, head + V(-.034f, -.012f, .1f), head + V(-.018f, -.026f, .215f), default, 5, .032f, .0065f, false);
            Teeth(s, Cat.Head, head + V(.034f, -.012f, .1f), head + V(.018f, -.026f, .215f), default, 5, .032f, .0065f, false);
            Teeth(s, Cat.Head, head + V(-.02f, -.022f, .22f), head + V(.02f, -.022f, .22f), V(0, 0, .015f), 4, .026f, .006f, false);
            Teeth(s, Cat.Jaw, s[Cat.Jaw] + V(-.022f, .012f, .06f), s[Cat.Jaw] + V(-.013f, 0, .15f), default, 5, .026f, .0055f, true);
            Teeth(s, Cat.Jaw, s[Cat.Jaw] + V(.022f, .012f, .06f), s[Cat.Jaw] + V(.013f, 0, .15f), default, 5, .026f, .0055f, true);
            foreach (int side in Sides)
            {
                s.Hide = Hide.Glow;
                s.Ball(Cat.Head, head + V(side * .044f, .037f, .077f), .0105f, Ember, 7, 5);
                s.Hide = Hide.Fur;
                s.Sheet((u, v) => head + V(side * (.045f + .03f * (u - .5f) * (1 - v) + .02f * v), .075f + .095f * v, -.03f - .03f * v + .02f * Abs(u - .5f)), (u, v) => (Cat.Head, Cat.Head, 0), 2, 3, (u, v) => Blend(raw, coat, v), .01f);
            }
        }
    }
}
