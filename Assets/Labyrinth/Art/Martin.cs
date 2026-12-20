using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class AnimalSkin
    {
        const int Breast = 0, Crown = 1, Bill = 2, Feet = 3, Fork = 4, Wing = 6;
        const int Midnight = 0x242833, Blue = 0x32566e, Ivory = 0xece7dc;
        const float Wrist = .089f;

        internal static AnimalSkin Martin(ulong identity)
        {
            var form = new AnimalForm();
            int bib = Rules.Unit(identity, 7) < .59f ? 0xab4931 : 0xb6663e;
            int mantle = Rules.Unit(identity, 8) < .4f ? 0x2c445e : 0x336467;
            int flight = Blue, back = Midnight;
            if (Rules.Unit(identity, 6) < .34f)
            {
                bib = 0xe7d2b0;
                mantle = 0x85684c;
                flight = 0x7c6351;
                back = 0x58493e;
            }
            // A short, broad gape, dark eye stripe and pointed primaries.
            // Shape reference: allaboutbirds.org/guide/Tree_Swallow/id
            Section Plume(int joint, float z, float y, float w, float h, int top, int low) =>
                new Section(joint, new V(0, y, z), X * w, Y * h, top, low);
            form.Loft(12, Fibre, -Z * .104f, Z * .081f + Y * .011f,
                Plume(Breast, -.088f, .008f, .015f, .011f, back, 0x9ca6a9),
                Plume(Breast, -.065f, .006f, .023f, .022f, Ivory, 0xead4a9),
                Plume(Breast, -.039f, .001f, .034f, .032f, mantle, Ivory),
                Plume(Breast, .004f, 0, .043f, .04f, back, Ivory),
                Plume(Breast, .03f, .002f, .042f, .039f, flight, Ivory),
                Plume(Breast, .047f, .006f, .035f, .036f, back, back),
                Plume(Breast, .063f, .011f, .025f, .029f, back, bib));
            form.Loft(12, Fibre, -Z * .041f, Z * .035f,
                Plume(Crown, -.028f, .002f, .024f, .024f, flight, back),
                Plume(Crown, -.008f, .002f, .033f, .031f, mantle, bib),
                Plume(Crown, .012f, 0, .031f, .028f, back, bib),
                Plume(Crown, .024f, .002f, .022f, .018f, back, bib));
            form.Loft(8, Hide, Z * .015f, new V(0, -.006f, .049f),
                Plume(Crown, .024f, -.002f, .019f, .006f, 0x352f27, Ink),
                Plume(Crown, .039f, -.003f, .011f, .0042f, 0x302821, Ink));
            form.Loft(8, Hide, -Z * .004f, Z * .023f,
                Plume(Bill, .002f, 0, .018f, .004f, 0xc3915a, 0x7b573e),
                Plume(Bill, .015f, 0, .008f, .0024f, 0x92653b, 0x413126));

            foreach (int s in Sides)
            {
                V eye = new V(.029f * s, .004f, .011f);
                form.Loft(8, Fibre, eye - Z * .035f - X * (.011f * s), eye + Z * .016f - X * (.008f * s),
                    new Section(Crown, eye - Z * .023f, X * .003f, Y * .005f, back, mantle),
                    new Section(Crown, eye - Z * .009f, X * .0048f, Y * .0076f, Midnight, back),
                    new Section(Crown, eye, X * .0027f, Y * .0083f, Midnight, Ink));
                form.Oval(Crown, eye, new V(.0043f, .0063f, .0065f), 0x936846, Fibre, 8);
                form.Oval(Crown, eye + X * (.0013f * s), new V(.0041f, .0058f, .006f), 0x191714, Cornea, 9);
                V upper = X * (.015f * s), heel = upper - Y * .031f - Z * .008f;
                form.Reed(Feet, upper + Y * .01f, heel, .0037f, .0023f, 0x8d4537);
                for (int j = -1; j <= 1; j++)
                {
                    V toe = heel + new V(j * .008f, -.0013f, .023f - Abs(j) * .005f);
                    form.Reed(Feet, heel, toe, .0023f, .0009f, 0x773f35, Hide, 4);
                }
                form.Reed(Feet, heel, heel - Z * .01f, .0018f, .001f, 0x542b2e, Hide, 4);
                int side = (s + 1) / 2;
                int fork = Fork + side;
                Feather(form, fork, X * (s * .007f), new V(s * .031f, .002f, -.114f), .013f, flight);
                Feather(form, fork, V.Zero, new V(s * .014f, .005f, -.079f), .014f, back);
                Feather(form, fork, X * (s * .022f) + Y * .004f - Z * .062f,
                        new V(s * .027f, .005f, -.084f), .005f, Ivory);
                MartinWing(form, Wing + side * 2, s, mantle, flight, back);
            }

            var skin = new AnimalSkin(form, Wing + 4, Species.Martin, identity, 1);
            skin.PoseMartin(default, 0, 0, 0, 0, 0, false, false, false, 0);
            skin.lastPose = float.NaN;
            return skin;
        }

        static void Feather(AnimalForm form, int joint, V a, V tip, float width, int c)
        {
            V edge = V.Normalize(V.Cross(Y, tip - a)) * width;
            form.Loft(6, Fibre, a, tip,
                new Section(joint, V.Lerp(a, tip, .21f), edge * .87f, Y * .0016f, c, Ink),
                new Section(joint, V.Lerp(a, tip, .51f) + Y * .0018f, edge, Y * .0017f, c, 0x433f3c),
                new Section(joint, V.Lerp(a, tip, .84f), edge * .60f, Y * .0008f, Workshop.Tint(c, 1.23f), 0x594f49));
        }

        static void MartinWing(AnimalForm form, int arm, int s, int mantle, int flight = Blue, int back = Midnight)
        {
            int hand = arm + 1;
            V wrist = X * (s * Wrist);
            Section Cover(float t, float z, float span, float thickness, int color, float weight) =>
                new Section(arm, wrist * t + Z * z, -Z * span, Y * thickness, color, back, hand, wrist, weight);
            form.Loft(10, Fibre, -X * (.012f * s) - Z * .012f, wrist * 1.3f - Z * .013f,
                Cover(0, -.021f, .036f, .008f, back, 0),
                Cover(.41f, -.016f, .037f, .011f, mantle, 0),
                Cover(.78f, -.013f, .034f, .009f, flight, .03f),
                Cover(1, -.011f, .028f, .007f, mantle, .54f),
                Cover(1.17f, -.012f, .021f, .005f, flight, .97f));
            for (int j = 0; j < 5; j++)
            {
                float u = j / 4f;
                V shoulder = wrist * (.13f + .72f * u) - Z * .008f;
                V tip = shoulder + new V(.022f * s, .001f, -.066f + u * .017f);
                Feather(form, arm, shoulder, tip, .014f, j % 2 == 0 ? flight : back);
            }
            Feather(form, arm, Y * .009f - Z * .012f,
                    wrist * .69f + Y * .011f - Z * .033f, .0033f, 0xb8ae93);
            for (int i = 0; i < 7; i++)
            {
                float t = i / 6f;
                V root = new V(-.005f * s, .003f * t, .013f - .05f * t);
                V tip = new V(s * (.151f - .113f * t * t), -.008f + .006f * t,
                              -.045f - .041f * Sin(PI * .81f * t));
                Feather(form, hand, root, tip, .012f, i < 2 ? mantle : i % 2 == 0 ? flight : back);
            }
        }
    }
}
