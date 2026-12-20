using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class AnimalSkin
    {
        const int Body = 0, Neck = 1, Head = 2, Jaw = 3, Tail = 4, Bell = 5, Ear = 6, Leg = 8;
        const int Ink = 0x211a19, Honey = 0xb8894b, Linen = 0xe3d5bb;
        const float LegLength = .29f, NeckLength = .386f;
        static readonly V JawHinge = new V(0, -.06f, .057f);

        const int Pupil = Leg + 12;
        const float Lateral = 1.19f;
        static V SheepEye(int s) => new V(.138f * s, .026f, .099f);

        internal static AnimalSkin Sheep(ulong identity, float size)
        {
            var form = new AnimalForm();
            float fleece = Rules.Unit(identity, 1);
            int wool = fleece < .12f ? 0x2a2420 : fleece < .28f ? 0x8a8174 :
                fleece < .7f ? 0xeae0ce : 0xd9c7ac;
            if (Rules.Unit(identity, 15) < .16f) wool = 0xb7956a;
            int patch = Rules.Unit(identity, 2) < .41f ? 0x544238 : 0x925e40;
            int collar = Rules.Unit(identity, 3) < .66f ? 0x53695c : 0x614331;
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
                float tuft = Sin(angle * 13 + phase + 41 * z) * Cos(8 * angle + 61 * z);
                float nap = .029f * (curl * .54f + crown * .67f) + .012f * tuft - .011f;
                float w = (.245f + nap) * fullness;
                float h = (.271f + nap + .009f * y) * fullness;
                float spine = -.003f + .03f * q * q + .017f * q;
                V p = new V(x * w, spine + y * h, z);
                bool chestnut = z < -.305f + .075f * part + .044f * x - .09f * y;
                float value = .91f + nap * 5.5f + .093f * y;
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

            var skin = new AnimalSkin(form, Pupil + 2, Species.Sheep, identity, size);
            skin.PoseSheep(default, 0, 0, 0, 0, 0, default, 0, 0);
            skin.lastPose = float.NaN;
            return skin;
        }

        static void SheepNeck(AnimalForm form, int wool, int collar)
        {
            Section Band(float z, float radius, int c) =>
                new Section(Neck, Z * z, X * radius, Y * (radius * 1.033f), c);
            form.Loft(12, Fibre, -Z * .091f, Z * .415f,
                Band(-.034f, .184f, wool), Band(.11f, .193f, wool), Band(.174f, .159f, 0xb29d80),
                Band(.283f, .131f, wool), Band(.357f, .125f, wool));
            form.Loft(14, Textile, Z * .163f, Z * .266f,
                Band(.167f, .169f, 0x4a3427), Band(.178f, .172f, Honey), Band(.184f, .171f, collar),
                Band(.242f, .156f, collar), Band(.25f, .154f, Honey), Band(.258f, .15f, 0x65413a));
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Tau / 6;
                V stud = new V(.165f * Sin(angle), .167f * Cos(angle), .213f);
                form.Oval(Neck, stud, new V(.007f), Honey, Metal, 5);
            }
            Section Lip(float y, float r, int c) => new Section(Bell, -Y * y, X * r, Z * r, c);
            form.Loft(10, Metal, V.Zero, -Y * .131f,
                Lip(.019f, .019f, 0x392b25), Lip(.038f, .04f, Honey), Lip(.063f, .056f, 0xc69a53),
                Lip(.108f, .069f, 0x916129), Lip(.119f, .082f, Honey), Lip(.13f, .081f, 0x854e24));
            form.Oval(Bell, -Y * .138f, new V(.026f), 0x523627, Metal);
        }

        static void SheepFace(AnimalForm form, int wool, int patch)
        {
            Section Muzzle(float z, float y, float width, float height, int c, int underside) =>
                new Section(Head, new V(0, y, z), X * width, Y * height, c, underside);
            form.Loft(16, Fibre, -Z * .159f, new V(0, -.083f, .303f),
                Muzzle(-.116f, .009f, .108f, .121f, wool, patch),
                Muzzle(-.028f, .008f, .144f, .145f, wool, patch),
                Muzzle(.055f, .007f, .144f, .136f, wool, patch),
                Muzzle(.111f, -.004f, .125f, .114f, patch, 0x96765b),
                Muzzle(.149f, .003f, .099f, .091f, 0xc4a887, 0xae9174),
                Muzzle(.207f, -.021f, .078f, .073f, Linen, 0xb39173),
                Muzzle(.25f, -.053f, .072f, .052f, Linen, 0xb99277),
                Muzzle(.279f, -.077f, .066f, .038f, 0xc1a380, 0x7c5a49));
            form.Loft(12, Hide, new V(0, -.068f, .25f), new V(0, -.093f, .313f),
                Muzzle(.275f, -.074f, .062f, .03f, 0x765448, 0x62463a),
                Muzzle(.298f, -.075f, .052f, .025f, 0x896357, 0x624a40),
                Muzzle(.309f, -.084f, .035f, .019f, 0x62483f, 0x43342e));
            form.Oval(Head, new V(0, -.112f, .247f), new V(.066f, .011f, .053f), 0x392926);
            form.Loft(10, Fibre, -Z * .043f, new V(0, -.083f, .236f),
                new Section(Jaw, V.Zero, X * .098f, Y * .051f, 0xa68261),
                new Section(Jaw, new V(0, -.044f, .105f), X * .087f, Y * .043f, 0xb89a79),
                new Section(Jaw, new V(0, -.076f, .209f), X * .062f, Y * .027f, Linen));
            foreach (int s in Sides)
            {
                int joint = Ear + (s + 1) / 2;
                V tip = new V(s * .218f, .021f, -.087f);
                Section Lobe(float t, float h, float thickness, int c) =>
                    new Section(joint, tip * t + Y * (.027f * Sin(PI * t)), Y * h, Z * thickness, c);
                form.Loft(8, Fibre, X * (-.059f * s), tip, Lobe(.19f, .033f, .034f, patch),
                    Lobe(.52f, .049f, .033f, patch), Lobe(.85f, .031f, .019f, patch));
                form.Loft(6, Hide, tip * .212f + Z * .033f, tip * .914f + Z * .021f,
                    new Section(joint, tip * .45f + Y * .025f + Z * .031f, Y * .034f, Z * .009f, 0xbc8871),
                    new Section(joint, tip * .72f + Y * .02f + Z * .028f, Y * .024f, Z * .008f, 0x87554a));
                Eye(form, s, SheepEye(s), Lateral * s, patch, 0xc89047, Pupil + (s + 1) / 2);
                V nostril = new V(.032f * s, -.073f, .304f);
                V slit = new V(.015f * s, .008f, -.005f);
                form.Loft(7, Hide, nostril - slit, nostril + slit,
                    new Section(Head, nostril - slit * .47f, Y * .005f, Z * .0028f, Ink),
                    new Section(Head, nostril + slit * .29f, Y * .007f, Z * .0031f, Ink));
                form.Oval(Head, new V(.03f * s, -.104f, .276f), new V(.036f, .017f, .027f), 0xbf9981, Fibre);
            }
            // The same continuous fleece as the back wraps the poll.
            (V, int) Forelock(float along, float angle)
            {
                float curl = Sin(angle * 7 + 9 * along) * Cos(12 * along + angle);
                float r = Sqrt(4 * along * (1 - along));
                float y = .104f + .018f * (1 - along) + .055f * r * Sin(angle) + .009f * curl;
                float z = -.081f + .211f * along + .013f * curl;
                V at = new V(.121f * r * Cos(angle), y, z);
                return (at, Workshop.Tint(wool, .94f + .18f * curl));
            }
            form.Coat(Head, Fibre, 8, 19, new V(0, .11f, -.087f), new V(0, .089f, .13f), wool, wool, Forelock);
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
                new Section(lower, V.Zero, X * .052f, Z * .054f, 0x998269),
                new Section(lower, -Y * .153f, X * .036f, Z * .039f, 0xc7b193),
                new Section(lower, -Y * .19f, X * .035f, Z * .04f, 0x7e5f47),
                new Section(lower, -Y * .265f, X * .044f, Z * .043f, 0x584033));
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
