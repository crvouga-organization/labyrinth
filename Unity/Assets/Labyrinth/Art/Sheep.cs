using System;
using Labyrinth.Contracts;
using M = System.Numerics.Matrix4x4;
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
            int wool = Rules.Unit(identity, 1) < .42f ? 0xffedc3 : 0xfbe3ad;
            int patch = Rules.Unit(identity, 2) < .41f ? 0x8c4838 : 0xb66036;
            int collar = Rules.Unit(identity, 3) < .66f ? 0x19817a : 0x33567a;
            Section Fleece(float z, float y, float w, float h, int c, int underside) =>
                new Section(Body, new V(0, y, z), X * w, Y * h, c, underside);
            form.Loft(14, Fibre, -Z * .471f, Z * .438f + Y * .051f,
                Fleece(-.423f, .031f, .132f, .171f, patch, 0x914125),
                Fleece(-.313f, .018f, .218f, .245f, patch, 0xaf6641),
                Fleece(-.222f, .005f, .239f, .262f, wool, 0xe7b97b),
                Fleece(-.094f, -.006f, .247f, .267f, wool, 0xeec589),
                Fleece(.098f, .008f, .235f, .264f, wool, 0xf3d39a),
                Fleece(.239f, .026f, .23f, .257f, wool, 0xe8c38c),
                Fleece(.35f, .042f, .185f, .223f, wool, 0xdba86f),
                Fleece(.413f, .037f, .098f, .136f, wool, 0xf4cf8c));

            // Broken rows of locks follow the barrel and continue onto the haunches.
            foreach (int s in Sides)
            {
                for (int i = 0; i < 6; i++)
                {
                    ulong k = (ulong)(41 + i + 6 * s);
                    float z = -.286f + i * .112f, y = .036f + .065f * Rules.Unit(identity, k);
                    float width = .22f - .42f * z * z;
                    bool spot = i < 2 || i == 2 && Rules.Unit(identity, k + 16) < .31f;
                    form.Oval(Body, new V(s * width, y, z), new V(.06f, .105f, .094f),
                              spot ? patch : wool, Fibre);
                    float low = -.113f + .035f * Rules.Unit(identity, k + 27);
                    form.Oval(Body, new V(s * (width - .021f), low, z + .02f), new V(.054f, .09f, .072f),
                              i == 0 ? patch : 0xf6d399, Fibre, 6);
                }
                form.Oval(Body, new V(s * .137f, .174f, -.17f), new V(.078f, .073f, .11f), wool, Fibre);
            }
            form.Loft(8, Fibre, V.Zero, new V(0, .174f, -.22f),
                new Section(Tail, -Z * .034f, X * .064f, Y * .057f, patch),
                new Section(Tail, -Z * .137f + Y * .069f, X * .081f, Y * .074f, patch),
                new Section(Tail, -Z * .188f + Y * .129f, X * .047f, Y * .046f, wool));
            SheepNeck(form, wool, collar);
            SheepFace(form, wool, patch);
            for (int i = 0; i < 4; i++)
                SheepLeg(form, Leg + i * 3, i < 2 ? patch : wool);

            var skin = new AnimalSkin(form, Leg + 12, true, identity, size);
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
