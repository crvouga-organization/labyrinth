using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class AnimalSkin
    {
        const int Breast = 0, Crown = 1, Bill = 2, Feet = 3, Fork = 4, Wing = 6;
        const int Midnight = 0x18213b, Blue = 0x27577a, Ivory = 0xffefce;
        const float Wrist = .089f;

        internal static AnimalSkin Martin(ulong identity)
        {
            var form = new AnimalForm();
            int bib = Rules.Unit(identity, 7) < .59f ? 0xde6031 : 0xc74f2a;
            int mantle = Rules.Unit(identity, 8) < .4f ? 0x335489 : 0x256780;
            int flight = Blue, back = Midnight;
            if (Rules.Unit(identity, 6) < .34f)
            {
                bib = 0xe7d2b0;
                mantle = 0x8b6244;
                flight = 0x8d6a45;
                back = 0x6e5340;
            }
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
                Plume(Crown, -.008f, .002f, .035f, .034f, mantle, bib),
                Plume(Crown, .012f, 0, .032f, .032f, back, bib),
                Plume(Crown, .024f, .002f, .022f, .022f, bib, 0xff9552));
            form.Loft(7, Hide, Z * .017f, new V(0, -.006f, .058f),
                Plume(Crown, .024f, -.002f, .015f, .006f, back, Ink),
                Plume(Crown, .041f, -.003f, .008f, .004f, back, Ink));
            form.Loft(7, Hide, -Z * .003f, Z * .032f,
                Plume(Bill, .002f, 0, .014f, .004f, 0xb96436, Honey),
                Plume(Bill, .022f, 0, .007f, .0024f, 0xffbc57, 0xdd7738));

            foreach (int s in Sides)
            {
                V eye = new V(.031f * s, .005f, .011f);
                form.Oval(Crown, eye, new V(.0056f, .008f, .008f), 0x100e1e, Hide, 8);
                form.Oval(Crown, eye + new V(.0046f * s, .0021f, .0028f),
                          new V(.0017f, .0021f, .0021f), Ivory, Hide, 5);
                form.Loft(5, Fibre, eye - Z * .037f, eye - Z * .005f,
                    new Section(Crown, eye - Z * .023f + X * (.0024f * s), X * .0018f, Y * .004f, Ivory),
                    new Section(Crown, eye - Z * .012f + X * (.003f * s), X * .0017f, Y * .005f, 0xffc595));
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
                new Section(joint, V.Lerp(a, tip, .21f), edge * .84f, Y * .002f, c, Midnight),
                new Section(joint, V.Lerp(a, tip, .51f) + Y * .0018f, edge, Y * .0021f, c, 0x425170),
                new Section(joint, V.Lerp(a, tip, .84f), edge * .51f, Y * .001f, c, Midnight));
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
                V tip = shoulder + new V(.022f * s, .001f, -.076f + u * .023f);
                Feather(form, arm, shoulder, tip, .014f, j % 2 == 0 ? flight : back);
            }
            Feather(form, arm, Y * .009f - Z * .012f,
                    wrist * .69f + Y * .011f - Z * .033f, .005f, Ivory);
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
