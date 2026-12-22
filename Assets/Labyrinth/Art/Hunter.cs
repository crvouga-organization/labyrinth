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
        const int Slate = 0x73695c, Shadow = 0x383533, Smoke = 0xaf9c81, Mist = 0xe4d7bc;
        const float ShoulderLink = .276f, ShinLink = .273f, Pastern = .177f;
        static readonly V FirstBend = new V(0, 0, -.247f), SecondBend = new V(0, 0, -.226f);
        static readonly V HipJoint = new V(0, 0, -.306f), JawHinge = new V(0, -.06f, .057f);

        internal static AnimalSkin Hunter(ulong identity)
        {
            var form = new AnimalForm();
            // The hunter keeps a dark dorsal saddle over a pale undercoat.
            // Ruff and saddle reference: nps.gov/articles/identifying-denali-wolves.htm
            int guard = Rules.Unit(identity, 4) > .46f ? 0x927455 : 0x7c7870;
            Section Barrel(float z, float y, float w, float h, int c, float waist) =>
                new Section(Body, new V(0, y, z), X * w, Y * h, c, 0xab977b, Pelvis, HipJoint, waist);
            form.Loft(14, Fibre, new V(0, .012f, -.577f), new V(0, .079f, .507f),
                Barrel(-.524f, .017f, .145f, .176f, Shadow, 1),
                Barrel(-.412f, .025f, .241f, .249f, guard, 1),
                Barrel(-.293f, .037f, .249f, .263f, Slate, .94f),
                Barrel(-.13f, .04f, .188f, .208f, guard, .61f),
                Barrel(.046f, .009f, .233f, .277f, guard, .21f),
                Barrel(.21f, .022f, .241f, .304f, guard, .03f),
                Barrel(.335f, .057f, .232f, .288f, Shadow, 0),
                Barrel(.445f, .066f, .189f, .221f, Slate, 0));
            float grain = Rules.Unit(identity, 12) * Tau;
            (V, int) Ruff(float along, float angle)
            {
                float t = along * 2 - 1;
                float z = -.176f + .627f * along;
                float y = Sin(angle);
                float wave = Sin(11 * angle + grain + 15 * along);
                float height = .24f - .065f * t + .017f * wave * Cos(6 * angle - 24 * along);
                float radius = height * Sqrt(1 - t * t * t * t);
                V lockAt = new V(Cos(angle) * radius, y * radius * 1.12f - .017f, z);
                float band = y + .17f * wave + .1f * Sin(26 * z);
                int dye = band > .51f ? Shadow : band > -.05f ? Slate :
                          band > -.38f ? guard : band > -.75f ? Smoke : Mist;
                return (lockAt, Workshop.Tint(dye, .94f + .17f * wave));
            }
            form.Coat(Neck, Fibre, 12, 20, -Z * .176f, Z * .451f, Slate, guard, Ruff);
            HunterHead(form, guard);
            HunterTail(form);
            for (int i = 0; i < 4; i++) HunterLeg(form, Leg + 4 * i, i < 2, guard);
            var skin = new AnimalSkin(form, TailEnd + 1, identity, 1);
            skin.PoseHunter(default, 0, 0, default, 0, new Point(0, 1), 0);
            skin.lastPose = float.NaN;
            return skin;
        }

        static void HunterHead(AnimalForm form, int guard)
        {
            Section Skull(float z, float y, float w, float h, int color, int chin) =>
                new Section(Head, new V(0, y, z), X * w, Y * h, color, chin);
            form.Loft(16, Fibre, -Z * .187f, new V(0, -.067f, .327f),
                Skull(-.134f, .016f, .136f, .143f, Shadow, Slate),
                Skull(-.029f, .009f, .175f, .167f, guard, Smoke),
                Skull(.068f, .004f, .156f, .147f, guard, Smoke),
                Skull(.124f, -.004f, .135f, .122f, Slate, Mist),
                Skull(.161f, -.021f, .099f, .085f, guard, Mist),
                Skull(.203f, -.037f, .091f, .071f, guard, Mist),
                Skull(.239f, -.048f, .087f, .064f, Smoke, Mist),
                Skull(.275f, -.056f, .083f, .057f, Smoke, Mist),
                Skull(.297f, -.064f, .071f, .047f, Slate, Mist),
                Skull(.316f, -.071f, .046f, .033f, Shadow, Smoke));
            form.Loft(12, Hide, new V(0, -.044f, .25f), new V(0, -.052f, .345f),
                Skull(.283f, -.036f, .047f, .031f, 0x3f3a34, Shadow),
                Skull(.307f, -.035f, .062f, .038f, 0x252223, 0x191819),
                Skull(.332f, -.043f, .055f, .028f, 0x332c2c, 0x191717));
            form.Oval(Head, new V(0, -.108f, .235f), new V(.077f, .013f, .067f), 0x332222);
            form.Loft(9, Fibre, -Z * .066f, new V(0, -.077f, .258f),
                new Section(Jaw, V.Zero, X * .119f, Y * .079f, Smoke),
                new Section(Jaw, new V(0, -.048f, .136f), X * .086f, Y * .046f, Smoke, Mist),
                new Section(Jaw, new V(0, -.067f, .231f), X * .057f, Y * .033f, Mist));
            foreach (int s in Sides)
            {
                V eye = new V(.106f * s, .027f, .143f);
                Eye(form, s, eye, .59f * s, 0x5c493b, 0xca8d42);
                V muzzle = new V(s * .027f, -.065f, .246f);
                form.Oval(Head, new V(.035f * s, -.04f, .333f), new V(.014f, .009f, .004f), 0x110e0e);
                form.Reed(Head, new V(.063f * s, -.101f, .239f), new V(.071f * s, -.123f, .233f),
                          .008f, .002f, 0xd4c39f);
                for (int i = 0; i < 4; i++)
                {
                    V start = muzzle + new V(s * .046f, .01f - i * .006f, .019f - .012f * i);
                    form.Reed(Head, start, start + new V(.084f * s, .016f - .009f * i, -.043f - .008f * i),
                              .0011f, .0003f, 0x9c8f7a, Fibre, 4);
                }
                // Longer guard hairs sweep into the neck below the ear.
                V cheek = new V(.104f * s, -.017f, .048f);
                V sweep = new V(.057f * s, -.043f, -.174f);
                form.Loft(12, Fibre, cheek + Z * .093f, cheek + sweep,
                    new Section(Head, cheek, X * .044f, Y * .071f, guard, Smoke),
                    new Section(Head, cheek + .31f * sweep, X * .055f, Y * .108f, guard, Smoke),
                    new Section(Head, cheek + .65f * sweep, X * .053f, Y * .101f, Slate, Smoke),
                    new Section(Head, cheek + .89f * sweep, X * .035f, Y * .069f, guard, Smoke));
                int ear = Ear + (s + 1) / 2;
                V point = new V(s * .053f, .192f, -.039f);
                form.Loft(8, Fibre, -Y * .049f, point,
                    new Section(ear, V.Zero, X * .082f, Z * .058f, Shadow),
                    new Section(ear, point * .46f, X * .071f, Z * .046f, guard),
                    new Section(ear, point * .815f, X * .035f, Z * .02f, Shadow));
                form.Loft(6, Hide, Z * .051f, point * .82f + Z * .022f,
                    new Section(ear, point * .26f + Z * .046f, X * .046f, Z * .015f, 0x6f4e3c),
                    new Section(ear, point * .61f + Z * .034f, X * .024f, Z * .011f, 0xb29b81));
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
                new Section(TailEnd, -Z * .174f, X * .064f, Y * .067f, Slate),
                new Section(TailEnd, -Z * .246f, X * .025f, Y * .029f, Shadow));
        }

        static void HunterLeg(AnimalForm form, int thigh, bool hind, int guard)
        {
            int shin = thigh + 1, ankle = thigh + 2, foot = thigh + 3;
            Section Muscle(float y, float w, float d, int c, float weight) =>
                new Section(thigh, -Y * y, X * w, Z * d, c, Slate, shin, -Y * ShoulderLink, weight);
            form.Loft(10, Fibre, Y * .166f, -Y * .352f,
                Muscle(-.082f, .102f, .119f, guard, 0),
                Muscle(.034f, .128f, hind ? .166f : .132f, Slate, 0),
                Muscle(.146f, .094f, hind ? .125f : .098f, guard, 0),
                Muscle(.236f, .069f, .073f, Slate, .12f),
                Muscle(.278f, .061f, .071f, guard, .5f), Muscle(.317f, .056f, .065f, guard, .93f));
            form.Loft(8, Fibre, Y * .044f, -Y * .317f,
                new Section(shin, V.Zero, X * .066f, Z * .068f, guard),
                new Section(shin, -Y * .112f, X * .057f, Z * .072f, Slate),
                new Section(shin, -Y * .241f, X * .043f, Z * .051f, guard),
                new Section(shin, -Y * ShinLink, X * .047f, Z * .049f, guard));
            form.Loft(9, Fibre, Y * .063f, -Y * (Pastern + .058f),
                new Section(ankle, Y * .012f, X * .047f, Z * .05f, guard),
                new Section(ankle, -Y * .069f, X * .039f, Z * .046f, guard),
                new Section(ankle, -Y * .133f, X * .041f, Z * .05f, guard),
                new Section(ankle, -Y * Pastern, X * .052f, Z * .056f, guard));
            form.Oval(foot, Z * .019f, new V(.082f, .06f, .104f), guard, Fibre, 9);
            for (int i = 0; i < 4; i++)
            {
                V toe = new V((i - 1.5f) * .035f, -.023f, .096f - .012f * Abs(i - 1.5f));
                form.Oval(foot, toe, new V(.023f, .041f, .052f), guard, Fibre, 8);
            }
        }
    }
}
