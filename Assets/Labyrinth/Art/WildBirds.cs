using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        bool Bat => form == Creature.Bat;
        bool Heron => form == Creature.Waterbird && Species.Activity == Behaviour.Fish;
        float wing, breast, foldWeight;
        AnimalSkin.Frame[] folded;

        // Secondary rest coordinates. Overlap the primary feathers along
        // the flank as the hand closes. Keep toes outside the wing skin.
        void FoldWings()
        {
            folded = new AnimalSkin.Frame[bind.Length];
            for (int i = 0; i < bind.Length; ++i)
            {
                ref readonly var b = ref bind[i];
                if (b.Joint < Leg || (b.Joint - Leg) % 3 == 2) continue;
                int side = b.Joint < Leg + 3 ? -1 : 1;
                float u = Abs(b.At.X) / wing, chord = b.At.Z / wing;
                float thick = b.At.Y - breast;
                var p = new V(side * (.132f + thick * .528f - .081f * u + .056f * Sin(u * PI)),
                              breast + .021f + chord * .614f + .107f * u, .218f - u * .726f);
                var n = new V(side * b.Normal.Y, b.Normal.Z, -side * b.Normal.X);
                folded[i] = new AnimalSkin.Frame { At = p, Normal = n };
            }
        }
        readonly V[] shoulder = new V[2], wrist = new V[2];

        void BuildBird()
        {
            bool owl = form == Creature.Owl, hawk = form == Creature.Raptor;
            bool song = form == Creature.Songbird, gull = form == Creature.Gull;
            bool teal = form == Creature.Waterbird && !Heron;
            bool hunter = Species.Activity == Behaviour.Hunt;
            bool ocean = Species.Activity == Behaviour.Fish;
            wing = form switch
            {
                Creature.Bat => hunter ? 2.22f : 1.84f,
                Creature.Owl => 1.193f,
                Creature.Raptor => ocean ? 1.41f : 1.12f,
                Creature.Gull => 1.291f,
                Creature.Waterbird => Heron ? 1.075f : .90f,
                _ => .889f
            };
            int back = form switch
            {
                Creature.Bat => hunter ? 0x553931 : 0x372826,
                Creature.Owl => 0x79604a,
                Creature.Raptor => ocean ? 0x604938 : 0xa45933,
                Creature.Gull => 0x8a9ca4,
                Creature.Waterbird => Heron ? 0x829398 : 0x725f48,
                _ => hunter ? 0x77814c : 0x9a5330
            };
            int bib = Bat ? 0x8f5328 : teal ? 0xc5aa80 : song ? 0xe1ba75 : 0xefe7d5;
            int head = gull || ocean ? 0xe8e8db : teal ? 0x2d5350 : back;
            int tips = Bat ? 0x32211f : gull ? 0x242933 : Tint(back, .56f);
            int beak = gull || Heron ? 0xe5ae47 : hawk ? 0xca9654 : song ? 0xaf7750 : 0x353032;
            float y = breast = Heron ? .557f : owl ? .293f : Bat ? .201f : .24f;
            float r = owl ? .217f : Heron ? .081f : Bat ? .124f : .135f;
            float w = owl ? .205f : Bat ? .118f : Heron ? .128f : .158f;
            float h = w * 1.126f;
            float length = gull ? .67f : song ? .63f : .57f;
            collar = new V(0, y + .038f, .134f);
            jaw = new V(0, y + (Heron ? .39f : owl ? .259f : teal ? .208f : Bat ? .151f : .152f), Heron ? .286f : teal ? .34f : .285f);
            hip = new V(0, y, -.185f);
            mesh.Loft(fine ? 12 : 5, Fur, new V(0, y + .014f, Bat ? -.49f : -.387f), new V(0, y + .016f, .341f),
                Belt(Body, new V(0, y + .011f, -.296f), w * .453f, h * .401f, back, bib),
                Belt(Body, new V(0, y + .017f, -.175f), w * .881f, h * .796f, back, bib),
                Belt(Body, new V(0, y + .008f, -.014f), w, h, back, bib),
                Belt(Body, new V(0, y, .124f), w * .962f, h * 1.021f, back, bib),
                Belt(Body, new V(0, y + .012f, .228f), w * .677f, h * .773f, back, bib),
                Belt(Body, new V(0, y + .018f, .289f), w * .446f, h * .471f, back, bib));
            V neckUp = V.Normalize(V.Cross(jaw - collar, X));
            mesh.Loft(fine ? 9 : 4, Fur, collar - Z * .09f, jaw + Z * .049f,
                new Section(Neck, collar, X * w * .87f, neckUp * h * .789f, back, bib, Body, default, .73f),
                new Section(Neck, V.Lerp(collar, jaw, .499f) - Z * (Heron ? .08f : .006f), X * r * .753f, neckUp * r * 1.06f, head, bib),
                new Section(Head, jaw - Z * .026f, X * r * .815f, neckUp * r * .797f, head, bib, Neck, default, .482f));
            Orb(Head, jaw, r, r * .977f, r * 1.129f, head, Fur, 10);
            if (!Bat)
            {
                float l = Heron ? .325f : song ? .096f : teal ? .154f : .144f;
                V baseBill = jaw + Z * (r * .76f) - Y * (r * .235f);
                V end = baseBill + Z * l - Y * (hawk || owl ? .058f : .017f);
                float width = teal ? .067f : Heron ? .023f : .044f;
                float deep = teal ? .018f : .035f;
                mesh.Loft(fine ? 7 : 4, Hide, baseBill - Z * .044f, end,
                    Belt(Head, baseBill, width, deep, beak, 0x382c24),
                    Belt(Head, V.Lerp(baseBill, end, .62f) + Y * (hawk || owl ? .029f : 0), width * (teal ? 1 : .47f),
                         deep * .58f, hawk || owl ? 0x372e21 : beak, 0x423223));
                if (fine && (teal || hawk || gull || Heron))
                    Stem(Head, baseBill - Y * (deep * .71f), end - Y * .004f, deep * .46f, deep * .108f, Tint(beak, .77f));
                int vanes = fine ? 7 : 3;
                for (int i = 0; i < vanes; ++i)
                {
                    float lobe = 2f * i / (vanes - 1) - 1;
                    V start = hip + X * (lobe * w * .458f);
                    V point = new V(lobe * (owl ? .188f : .131f), y + .08f, -length + Abs(lobe) * .057f);
                    Blade(Tail, start, point, X * (fine ? .042f : .092f), .028f, back, tips, Fur);
                }
            }
            else
            {
                Orb(Head, jaw + Z * r - Y * .032f, .063f, .046f, .087f, 0x4b3028, Fur, 6);
                foreach (int side in Sides)
                {
                    var p = jaw + X * (side * .078f) + Y * .041f;
                    Blade(Head, p, p + new V(.067f * side, hunter ? .239f : .164f, -.038f), X * .071f, .023f, 0xa96b50, tips);
                }
            }
            if (owl && fine)
                foreach (int s in Sides)
                {
                    var eye = jaw + new V(s * .087f, .014f, r * .755f);
                    Orb(Head, eye, .112f, .135f, .034f, 0x392a22, Fur, 10);
                    Orb(Head, eye + Z * .012f, .103f, .124f, .038f, 0xd8c4a1, Fur, 10);
                    Blade(Head, eye + Y * .047f, eye + X * (s * .106f) + Y * .148f, Z * .036f, .023f, 0x826649, 0x513d2e, Fur);
                }
            Eyes(Head, owl ? .084f : .799f * r, jaw.Y + .131f * r, jaw.Z + r * (owl ? .799f : .538f),
                 owl ? .041f : r * (song ? .149f : .155f), hawk || owl ? 0xce8937 : 0x483327, !owl);
            for (int i = 0; i < 2; i++)
                BuildWing(i, w, back, tips, teal ? 0xe48038 : beak);
        }

        void BuildWing(int i, float width, int back, int tip, int claw)
        {
            int s = Sides[i], b = Leg + 3 * i;
            float w = wing;
            bool slim = form == Creature.Gull || form == Creature.Songbird;
            int leading = Bat ? 0x513a32 : Tint(back, 1.12f);
            V a = shoulder[i] = new V(s * .61f * width, breast + .068f, .085f);
            V mid = wrist[i] = new V(s * w * .565f, breast + .071f, .077f);
            V end = new V(s * w, breast + .087f, -w * (slim ? .197f : .088f));
            float chord = w * (slim ? .106f : .145f);
            int surface = Bat ? Hide : Fur;
            Section Wing(int j, V c, float span, float deep, int color, int k = 0, float mix = 0) =>
                new Section(j, c, Z * span, Y * deep, color, Tint(color, .85f), k, default, mix);
            mesh.Loft(fine ? 8 : 4, surface, a - X * (.035f * s), end,
                Wing(b, a, chord, .048f, leading),
                Wing(b, V.Lerp(a, mid, .46f) - Z * .054f, chord * 1.176f, .043f, back),
                Wing(b, mid, chord, .032f, back, b + 1, .52f),
                Wing(b + 1, V.Lerp(mid, end, .58f), chord * .768f, .026f, tip),
                Wing(b + 1, V.Lerp(mid, end, .839f), chord * .382f, .014f, tip));
            if (fine)
            {
                int n = Bat ? 5 : slim ? 7 : 9;
                for (int j = 0; j < n; ++j)
                {
                    float t = (j + .5f) / n;
                    V p = V.Lerp(mid, end, .78f * t);
                    V q = new V(s * w * (.54f + .477f * t), breast + .048f,
                                -w * (.231f + .073f * Sin(t * PI)) - (slim ? .08f : .022f) * t);
                    var along = V.Normalize(q - p);
                    var side = V.Cross(along, Y);
                    Blade(b + 1, p, q, side * (w * .41f / n), .009f, back, tip, surface);
                    if (Bat) Stem(b + 1, mid, q, .013f, .004f, tip);
                    if (j % 2 != 0) continue;
                    V from = V.Lerp(a, mid, t);
                    V to = from - Z * (w * .347f) - Y * .034f;
                    Blade(b, from, to, X * (w * .133f), .012f, back, Tint(back, .78f), surface);
                }
            }
            V thigh = new V(s * width * .53f, breast - .045f, -.038f);
            var heel = new V(thigh.X, .44f * breast, -.136f);
            var foot = new V(thigh.X, fine ? .021f : .002f, .024f);
            Stem(b + 2, thigh, heel, .036f, .017f, back, Fur);
            Stem(b + 2, heel + (heel - foot) * .094f, foot, .015f, .012f, claw);
            if (!fine) return;
            for (int k = -1; k <= 1; ++k)
            {
                V toe = foot + new V(.047f * k, -.019f, .109f - .023f * Abs(k));
                Stem(b + 2, foot, toe, .012f, .004f, claw);
                if ((form == Creature.Gull || (form == Creature.Waterbird && !Heron)) && k != 0)
                    Blade(b + 2, foot, toe - X * (k * .025f), X * .031f, .006f, claw, Tint(claw, .71f));
            }
        }

        float Flight(in WildPose pose, float distance, float t)
        {
            bool swim = pose.Support == WildSupport.Water, air = pose.Support == WildSupport.Air;
            bool insectivore = form == Creature.Songbird || Bat;
            float moving = Rules.Ease(pose.Speed / (.69f + .98f * Species.Length));
            float spread = air ? moving : 0;
            if (air && pose.Action != WildAction.Outward && pose.Action != WildAction.Return) spread = 1;
            foldWeight = 1 - spread;
            float hz = Min(Bat ? 13 : 12, 1.85f + 1.78f / Sqrt(Species.Length));
            float beat = t * hz * Tau;
            float drive = spread;
            if (!insectivore && air && pose.Speed > 1)
                drive = Max(.094f, Rules.Ease(.595f + 1.21f * Sin(1.32f * t) + pose.Slope));
            float flap = .69f * Sin(beat) * drive;
            float rise = swim ? -.211f : air ? -.037f * flap : 0;
            float peck = pose.Action == WildAction.Feed || pose.Action == WildAction.Drink ? pose.Effort : 0;
            float pitch = peck * (Heron ? 1.71f : .762f) + .035f * flap;
            bones[Neck] = Hinge(collar, pitch);
            bones[Head] = Hinge(jaw, .279f * peck - .038f * flap, .254f * Sin(1.53f * t) * (air ? .25f : 1),
                                 form == Creature.Owl ? .109f * Sin(2.17f * t) : .018f) * bones[Neck];
            bones[Tail] = Hinge(hip, -.069f * flap - .089f * peck, .065f * Sin(2.26f * t));
            for (int i = 0; i < 2; i++)
            {
                int s = Sides[i], b = Leg + 3 * i;
                float fold = 1 - spread;
                // The wrist folds more during recovery than on the working
                // stroke. Fold the secondaries alongside the breast on land.
                V a = shoulder[i];
                bones[b] = Hinge(a, .047f * flap, s * fold * 1.412f, s * (.128f * spread + flap - .139f * fold));
                bones[b + 1] = Hinge(wrist[i], 0, s * (.388f * fold + .325f * drive * Max(0, Cos(beat))),
                                     -s * .274f * drive * Cos(beat - .42f)) * bones[b];
                V foot = new V(s * .071f, breast - .046f, -.036f);
                float sweep = swim ? -.47f + s * .547f * Sin(t * 6) : spread * (Heron ? 1.56f : 1.717f);
                bones[b + 2] = Hinge(foot, sweep);
            }
            return rise;
        }
    }
}
