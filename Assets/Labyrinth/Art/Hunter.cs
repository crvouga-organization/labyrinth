using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public static partial class Wildlife
    {
        public static AnimalSkin Hunter(ulong identity) => AnimalSkin.Hunter(identity);
    }

    public sealed partial class AnimalSkin
    {
        const int TailMiddle = 5, Pelvis = 24, TailEnd = 25;
        const int Slate = 0x384c65, Shadow = 0x20283e, Smoke = 0x81979f, Mist = 0xc9cfbb;
        const float ShoulderLink = .276f, ShinLink = .273f, Pastern = .177f;
        static readonly V FirstBend = new V(0, 0, -.247f), SecondBend = new V(0, 0, -.226f);
        static readonly V HipJoint = new V(0, 0, -.306f);

        internal static AnimalSkin Hunter(ulong identity)
        {
            var form = new AnimalForm();
            int blue = Rules.Unit(identity, 4) > .46f ? Slate : 0x385364;
            Section Barrel(float z, float y, float w, float h, int c, float waist) =>
                new Section(Body, new V(0, y, z), X * w, Y * h, c, 0x586979, Pelvis, HipJoint, waist);
            form.Loft(14, Fibre, new V(0, .012f, -.577f), new V(0, .079f, .507f),
                Barrel(-.524f, .017f, .145f, .176f, Shadow, 1),
                Barrel(-.412f, .025f, .241f, .249f, blue, 1),
                Barrel(-.293f, .037f, .249f, .263f, Slate, .94f),
                Barrel(-.13f, .037f, .207f, .223f, blue, .61f),
                Barrel(.046f, .009f, .233f, .277f, blue, .21f),
                Barrel(.21f, .022f, .267f, .313f, blue, .03f),
                Barrel(.335f, .057f, .274f, .302f, Shadow, 0),
                Barrel(.445f, .066f, .189f, .221f, Slate, 0));
            form.Loft(12, Fibre, -Z * .176f, Z * .451f,
                new Section(Neck, -Z * .043f, X * .236f, Y * .245f, Slate, Smoke),
                new Section(Neck, Z * .099f, X * .258f, Y * .286f, Shadow, Smoke),
                new Section(Neck, Z * .246f, X * .223f, Y * .243f, blue, Mist),
                new Section(Neck, Z * .376f, X * .159f, Y * .162f, blue, Smoke));
            foreach (int s in Sides)
            {
                for (int i = 0; i < 4; i++)
                {
                    V root = new V(.156f * s, .177f - .095f * i, .194f);
                    V tip = root + new V(s * (.148f - .014f * i), -.082f, -.284f - .027f * i);
                    form.Loft(7, Fibre, root + Z * .083f, tip,
                        new Section(Neck, root, X * .061f, Y * .086f, Shadow, Slate),
                        new Section(Neck, V.Lerp(root, tip, .4f), X * .067f, Y * .081f,
                                    i == 0 ? Shadow : blue, i == 3 ? Smoke : Slate));
                }
            }
            form.Loft(8, Fibre, new V(0, -.138f, .318f), new V(0, -.349f, .007f),
                new Section(Neck, new V(0, -.186f, .228f), X * .125f, Y * .093f, Smoke, Mist),
                new Section(Neck, new V(0, -.268f, .119f), X * .096f, Y * .077f, Smoke, Mist));
            HunterHead(form, blue);
            HunterTail(form);
            for (int i = 0; i < 4; i++) HunterLeg(form, Leg + 4 * i, i < 2, blue);
            var skin = new AnimalSkin(form, TailEnd + 1, Species.Hunter, identity, 1);
            skin.PoseHunter(default, 0, 0, default, 0, new Point(0, 1), 0);
            skin.lastPose = float.NaN;
            return skin;
        }

        static void HunterHead(AnimalForm form, int blue)
        {
            Section Skull(float z, float y, float w, float h, int color, int chin) =>
                new Section(Head, new V(0, y, z), X * w, Y * h, color, chin);
            form.Loft(14, Fibre, -Z * .187f, new V(0, -.065f, .324f),
                Skull(-.134f, .016f, .136f, .143f, Shadow, Slate),
                Skull(-.029f, .009f, .196f, .198f, blue, Smoke),
                Skull(.083f, .003f, .169f, .165f, Slate, Smoke),
                Skull(.161f, -.011f, .111f, .093f, blue, Mist),
                Skull(.245f, -.049f, .096f, .062f, Smoke, Mist),
                Skull(.297f, -.067f, .071f, .041f, Shadow, Smoke));
            form.Oval(Head, new V(0, -.04f, .305f), new V(.082f, .049f, .05f), 0x191a2b, Hide, 10);
            form.Oval(Head, new V(0, -.106f, .24f), new V(.085f, .023f, .088f), 0x341f2c);
            form.Loft(9, Fibre, -Z * .066f, new V(0, -.077f, .258f),
                new Section(Jaw, V.Zero, X * .119f, Y * .079f, Smoke),
                new Section(Jaw, new V(0, -.048f, .136f), X * .086f, Y * .046f, Smoke, Mist),
                new Section(Jaw, new V(0, -.067f, .231f), X * .057f, Y * .033f, Mist));
            foreach (int s in Sides)
            {
                V eye = new V(.111f * s, .027f, .138f);
                form.Oval(Head, eye - Z * .042f, new V(.069f, .06f, .065f), Shadow, Fibre, 9);
                form.Oval(Head, eye + Z * .019f, new V(.04f, .024f, .024f), 0xf7ab3c, Hide, 10);
                form.Oval(Head, eye + Z * .04f, new V(.01f, .019f, .008f), 0x180f20);
                form.Oval(Head, eye + new V(-.009f * s, .008f, .045f), new V(.005f), 0xfff4ce, Hide, 5);
                form.Reed(Head, eye + new V(-s * .052f, .013f, .042f),
                          eye + new V(s * .061f, .072f, -.048f), .016f, .035f, Shadow, Fibre, 8);
                V muzzle = new V(s * .049f, -.083f, .252f);
                form.Oval(Head, muzzle, new V(.064f, .043f, .072f), Mist, Fibre, 9);
                form.Oval(Head, new V(.039f * s, -.042f, .346f), new V(.016f, .011f, .009f), 0x0e101c);
                for (int i = 0; i < 3; i++)
                {
                    V start = muzzle + new V(s * .051f, .011f - i * .01f, .019f - .013f * i);
                    form.Reed(Head, start, start + new V(.126f * s, .018f - .019f * i, -.067f),
                              .0034f, .0008f, 0xe1cfac, Fibre, 4);
                    V root = new V(s * .122f, .026f - .049f * i, .048f);
                    V tip = root + new V(s * (.149f - .022f * i), -.082f, -.128f);
                    form.Loft(6, Fibre, root + Z * .039f, tip,
                        new Section(Head, root, X * .056f, Y * .061f, blue, Smoke),
                        new Section(Head, V.Lerp(root, tip, .54f), X * .063f, Y * .055f, Smoke,
                                    i == 2 ? Mist : Slate));
                }
                int ear = Ear + (s + 1) / 2;
                V point = new V(s * .075f, .192f, -.039f);
                form.Loft(8, Fibre, -Y * .049f, point,
                    new Section(ear, V.Zero, X * .082f, Z * .058f, Shadow),
                    new Section(ear, point * .46f, X * .062f, Z * .046f, blue),
                    new Section(ear, point * .815f, X * .024f, Z * .02f, Shadow));
                form.Loft(6, Hide, Z * .051f, point * .82f + Z * .022f,
                    new Section(ear, point * .26f + Z * .046f, X * .046f, Z * .015f, 0xb47559),
                    new Section(ear, point * .61f + Z * .034f, X * .024f, Z * .011f, 0xdd986a));
            }
        }

        static void HunterTail(AnimalForm form)
        {
            Section Root(float z, float r, int c, float weight) =>
                new Section(Tail, -Z * z, X * r, Y * r, c, Slate, TailMiddle, FirstBend, weight);
            form.Loft(9, Fibre, Z * .082f, -Z * .322f,
                Root(.023f, .066f, Shadow, 0), Root(.137f, .082f, Slate, 0),
                Root(.216f, .079f, Shadow, .163f), Root(.269f, .08f, Shadow, .8f), Root(.306f, .078f, Slate, 1));
            Section Brush(float z, float r, int c, float weight) =>
                new Section(TailMiddle, -Z * z, X * r, Y * r, c, Smoke, TailEnd, SecondBend, weight);
            form.Loft(9, Fibre, Z * .036f, -Z * .378f,
                Brush(.014f, .073f, Slate, 0), Brush(.087f, .103f, Slate, 0),
                Brush(.182f, .108f, Shadow, .09f), Brush(.221f, .101f, Slate, .47f),
                Brush(.262f, .091f, Shadow, .871f), Brush(.353f, .078f, Shadow, 1));
            form.Loft(9, Fibre, -Z * .073f, -Z * .284f,
                new Section(TailEnd, -Z * .116f, X * .076f, Y * .08f, Shadow),
                new Section(TailEnd, -Z * .174f, X * .064f, Y * .067f, Smoke),
                new Section(TailEnd, -Z * .246f, X * .025f, Y * .029f, Mist));
        }

        static void HunterLeg(AnimalForm form, int thigh, bool hind, int blue)
        {
            int shin = thigh + 1, ankle = thigh + 2, foot = thigh + 3;
            Section Muscle(float y, float w, float d, int c, float weight) =>
                new Section(thigh, -Y * y, X * w, Z * d, c, Slate, shin, -Y * ShoulderLink, weight);
            form.Loft(10, Fibre, Y * .166f, -Y * .352f,
                Muscle(-.082f, .102f, .119f, blue, 0),
                Muscle(.034f, .128f, hind ? .166f : .132f, Slate, 0),
                Muscle(.146f, .094f, hind ? .125f : .098f, blue, 0),
                Muscle(.236f, .069f, .073f, Slate, .12f),
                Muscle(.278f, .061f, .071f, blue, .5f), Muscle(.317f, .056f, .065f, blue, .93f));
            form.Loft(8, Fibre, Y * .044f, -Y * .317f,
                new Section(shin, V.Zero, X * .066f, Z * .068f, blue),
                new Section(shin, -Y * .112f, X * .057f, Z * .072f, Slate),
                new Section(shin, -Y * .241f, X * .042f, Z * .051f, Shadow),
                new Section(shin, -Y * ShinLink, X * .047f, Z * .049f, Shadow));
            form.Reed(ankle, Y * .034f, -Y * (Pastern + .024f), .046f, .04f, Shadow, Fibre, 8);
            form.Oval(foot, Z * .019f, new V(.082f, .06f, .104f), Shadow, Fibre, 9);
            for (int i = 0; i < 4; i++)
            {
                V toe = new V((i - 1.5f) * .035f, -.023f, .096f - .012f * Abs(i - 1.5f));
                form.Oval(foot, toe, new V(.023f, .041f, .052f), i % 2 == 1 ? Slate : Shadow, Fibre, 8);
            }
        }
    }
}
