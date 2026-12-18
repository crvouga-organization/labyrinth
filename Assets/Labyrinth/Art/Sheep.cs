using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class AnimalSkin
    {
        const int Body = 0, Neck = 1, Head = 2, Jaw = 3, Tail = 4, Bell = 5, Ear = 6, Leg = 8;
        const int Ink = 0x281d27, Honey = 0xffb752, Linen = 0xffebbe;
        const float LegLength = .29f, NeckLength = .386f;
        static readonly V JawHinge = new V(0, -.06f, .057f);

        internal static AnimalSkin Sheep(ulong identity, float size)
        {
            var form = new AnimalForm();
            float fleece = Rules.Unit(identity, 1);
            int wool = fleece < .12f ? 0x2a2420 : fleece < .28f ? 0x8a8174 :
                fleece < .7f ? 0xffedc3 : 0xfbe3ad;
            if (Rules.Unit(identity, 15) < .16f) wool = 0xe0b56a;
            int patch = Rules.Unit(identity, 2) < .41f ? 0x8c4838 : 0xb66036;
            int collar = Rules.Unit(identity, 3) < .66f ? 0x19817a : 0x33567a;
            // A single surface carries both the fleece and the chestnut markings.
            // The nap breaks into staggered crests and shorter locks under the belly.
            float phase = Tau * Rules.Unit(identity, 14);
            (V point, int color) Fleece(float along, float angle)
            {
                float t = 2 * along - 1;
                float q = t * (1.23f - .23f * t * t);
                float z = -.015f + .465f * q;
                float y = Sin(angle), x = Cos(angle);
                float fullness = Sqrt(Max(0, 1 - q * q * (.52f + .48f * q * q)));
                float part = Sin(3 * angle + 9 * z + phase);
                float crown = .5f + .5f * Cos(33 * z + 1.08f * part + .711f * Sin(4 * angle));
                float curl = .5f + .5f * Cos(8 * angle + Sin(24 * z + phase) + .38f * part);
                float nap = .036f * (curl * .46f + crown * .69f) - .012f;
                float w = (.245f + nap) * fullness;
                float h = (.271f + nap + .009f * y) * fullness;
                float spine = -.003f + .03f * q * q + .017f * q;
                V p = new V(x * w, spine + y * h, z);
                bool chestnut = z < -.305f + .075f * part + .044f * x - .09f * y;
                float value = .94f + nap * 2.8f + .078f * y;
                return (p, Workshop.Tint(chestnut ? patch : wool, value));
            }
            form.Coat(Body, Fibre, 24, 32, new V(0, .01f, -.48f), new V(0, .044f, .45f),
                      patch, wool, Fleece);
            form.Loft(8, Fibre, V.Zero, new V(0, .174f, -.22f),
                new Section(Tail, -Z * .034f, X * .064f, Y * .057f, patch),
                new Section(Tail, -Z * .137f + Y * .069f, X * .081f, Y * .074f, patch),
                new Section(Tail, -Z * .188f + Y * .129f, X * .047f, Y * .046f, wool));
            SheepNeck(form, wool, collar);
            SheepFace(form, wool, patch);
            for (int i = 0; i < 4; i++)
                SheepLeg(form, Leg + i * 3, i < 2 ? patch : wool);

            var skin = new AnimalSkin(form, Leg + 12, Species.Sheep, identity, size);
            skin.PoseSheep(default, 0, 0, 0, 0, 0, default, 0, 0);
            skin.lastPose = float.NaN;
            return skin;
        }

        static void SheepNeck(AnimalForm form, int wool, int collar)
        {
            Section Band(float z, float radius, int c) =>
                new Section(Neck, Z * z, X * radius, Y * (radius * 1.033f), c);
            form.Loft(12, Fibre, -Z * .091f, Z * .415f,
                Band(-.034f, .184f, wool), Band(.11f, .193f, wool), Band(.174f, .159f, 0xf9d79e),
                Band(.283f, .131f, wool), Band(.357f, .125f, wool));
            form.Loft(14, Fibre, Z * .163f, Z * .266f,
                Band(.167f, .169f, 0x87432d), Band(.178f, .172f, Honey), Band(.184f, .171f, collar),
                Band(.242f, .156f, collar), Band(.25f, .154f, Honey), Band(.258f, .15f, 0x65413a));
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Tau / 8;
                V stud = new V(.165f * Sin(angle), .167f * Cos(angle), .213f);
                form.Oval(Neck, stud, new V(.011f), Honey, Metal, 5);
            }
            Section Lip(float y, float r, int c) => new Section(Bell, -Y * y, X * r, Z * r, c);
            form.Loft(10, Metal, V.Zero, -Y * .131f,
                Lip(.019f, .019f, 0x6b3a29), Lip(.038f, .04f, Honey), Lip(.063f, .056f, 0xfdd883),
                Lip(.108f, .069f, 0xc07939), Lip(.119f, .082f, Honey), Lip(.13f, .081f, 0xbc7537));
            form.Oval(Bell, -Y * .138f, new V(.026f), 0x623639, Metal);
        }

        static void SheepFace(AnimalForm form, int wool, int patch)
        {
            Section Muzzle(float z, float y, float width, float height, int c, int underside) =>
                new Section(Head, new V(0, y, z), X * width, Y * height, c, underside);
            form.Loft(12, Hide, -Z * .159f, new V(0, -.079f, .298f),
                Muzzle(-.116f, .009f, .112f, .126f, wool, 0xe6b980),
                Muzzle(-.028f, .016f, .164f, .164f, wool, 0xf4ce96),
                Muzzle(.071f, .019f, .153f, .138f, wool, 0xf3c788),
                Muzzle(.148f, -.001f, .107f, .089f, 0xffdc9c, 0xdda46f),
                Muzzle(.222f, -.046f, .083f, .067f, 0xffd396, 0xf2ad76),
                Muzzle(.275f, -.075f, .073f, .047f, 0xffdfad, 0xd79e70));
            form.Oval(Head, new V(0, -.071f, .282f), new V(.072f, .039f, .036f), 0x553138, Hide, 10);
            form.Oval(Head, new V(0, -.112f, .247f), new V(.066f, .015f, .047f), 0x5e2d30);
            form.Loft(9, Hide, -Z * .043f, new V(0, -.083f, .236f),
                new Section(Jaw, V.Zero, X * .098f, Y * .051f, 0xf9d79f),
                new Section(Jaw, new V(0, -.044f, .105f), X * .087f, Y * .043f, 0xe8b77e),
                new Section(Jaw, new V(0, -.076f, .209f), X * .062f, Y * .027f, 0xffdb9c));
            foreach (int s in Sides)
            {
                int joint = Ear + (s + 1) / 2;
                V tip = new V(s * .218f, .021f, -.087f);
                Section Lobe(float t, float h, float thickness, int c) =>
                    new Section(joint, tip * t + Y * (.027f * Sin(PI * t)), Y * h, Z * thickness, c);
                form.Loft(8, Hide, V.Zero, tip, Lobe(.19f, .044f, .041f, patch),
                    Lobe(.52f, .068f, .04f, patch), Lobe(.85f, .044f, .028f, patch));
                form.Loft(6, Hide, tip * .212f + Z * .033f, tip * .914f + Z * .021f,
                    new Section(joint, tip * .45f + Y * .025f + Z * .037f, Y * .041f, Z * .009f, 0xffb488),
                    new Section(joint, tip * .72f + Y * .02f + Z * .035f, Y * .031f, Z * .008f, 0xec9069));
                V eye = new V(.122f * s, .026f, .111f);
                form.Oval(Head, eye - Z * .022f, new V(.044f, .063f, .057f), patch);
                form.Oval(Head, eye + X * (.014f * s), new V(.024f, .031f, .028f), 0xffdfae);
                form.Oval(Head, eye + new V(.024f * s, .002f, .009f), new V(.021f, .026f, .025f), Ink);
                form.Oval(Head, eye + new V(.035f * s, .011f, .025f), new V(.0075f), 0xfff6d7, Hide, 5);
                V nostril = new V(.033f * s, -.068f, .311f);
                form.Oval(Head, nostril, new V(.013f, .008f, .006f), Ink, Hide, 5);
                form.Oval(Head, new V(s * .07f, .139f, .081f), new V(.063f, .059f, .062f), wool, Fibre);
            }
            form.Oval(Head, new V(0, .151f, .092f), new V(.067f, .062f, .068f), Linen, Fibre);
        }

        static void SheepLeg(AnimalForm form, int upper, int coat)
        {
            int lower = upper + 1, foot = upper + 2;
            Section Thigh(float t, float width, float depth, float blend) =>
                new Section(upper, -Y * (t * LegLength), X * width, Z * depth, coat, coat,
                            lower, -Y * LegLength, blend);
            form.Loft(8, Fibre, Y * .104f, -Y * .354f, Thigh(-.14f, .112f, .128f, 0),
                Thigh(.39f, .096f, .105f, 0), Thigh(.78f, .066f, .073f, .04f),
                Thigh(.987f, .056f, .055f, .45f), Thigh(1.115f, .048f, .048f, .93f));
            form.Loft(8, Hide, Y * .047f, -Y * .311f,
                new Section(lower, V.Zero, X * .052f, Z * .054f, 0xe1b579),
                new Section(lower, -Y * .153f, X * .036f, Z * .039f, 0xf3d197),
                new Section(lower, -Y * .19f, X * .035f, Z * .04f, 0x904631),
                new Section(lower, -Y * .265f, X * .044f, Z * .043f, 0x5b352b));
            foreach (int s in Sides)
            {
                V root = X * (.025f * s);
                form.Loft(8, Hide, root + Y * .033f, root - Y * .056f,
                    new Section(foot, root + Y * .016f, X * .023f, Z * .039f, 0x674539),
                    new Section(foot, root - Y * .031f + Z * .02f, X * .026f, Z * .065f, 0x453037),
                    new Section(foot, root - Y * .056f + Z * .023f, X * .027f, Z * .067f, 0x2b2430));
            }
        }
    }
}
