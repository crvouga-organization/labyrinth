using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        const int UpperLid = Leg + 16, LowerLid = UpperLid + 1;
        float irisRadius;

        bool Cat => form == Creature.Cat;
        bool Canine => form == Creature.Fox || form == Creature.Wolf;

        int NoseColor => form switch
        {
            Creature.Rodent => 0xb17369, Creature.Boar => 0x714b3f,
            Creature.Cat => 0x864637, Creature.Hare => 0x704b3c,
            Creature.Goat => 0x62483d, _ => 0x30221d
        };

        void Face(V front, float half)
        {
            float r = cut.Cheek;
            bool swine = form == Creature.Boar, pink = form == Creature.Rodent;
            bool hare = form == Creature.Hare;
            float width = half * (Cat ? .548f : swine ? 1.018f : hare ? .452f :
                                  form == Creature.Deer ? .898f : Canine ? .724f : .66f);
            float depth = half * (swine ? .493f : pink || Canine ? .464f : .373f);
            float high = width * (swine ? .887f : hare ? .602f : .538f);
            V nose = front + Z * depth * .675f + Y * half * (swine ? -.096f : .329f);
            int skin = NoseColor;
            int root = Tint(skin, .626f);
            // A broad snout for rooting, a taper below the nostrils
            // elsewhere. Set the nose into the muzzle at the upper edge.
            float taper = swine || pink ? .089f : Cat || hare ? .554f : .304f;
            mesh.Coat(Head, Hide, 4, 10, nose - Z * depth, nose + Z * depth,
                root, Tint(skin, .781f), (t, phi) =>
                {
                    float section = t < .55f ? 2 * t - .7f : .534f + .481f * t;
                    float extent = t < .55f ? 1 : 1 - (t - .56f) * 1.138f;
                    float y = Sin(phi);
                    float x = Cos(phi) * (1 + taper * y);
                    float z = section - (1 - t) * Max(0, y) * .582f;
                    V at = nose + new V(x * width * extent, y * high * extent, z * depth);
                    return (at, Mix(root, skin, Rules.Ease(.519f + y * .733f)));
                });
            if (!swine)
            {
                V groove = front + half * new V(0, -.309f, .364f);
                mesh.Reed(Head, groove, nose + Z * depth * .481f, half * .026f, half * .042f,
                    Mix(cut.Limb, cut.Bib, .25f), Hide, 4);
            }
            foreach (int s in Sides)
            {
                var nostril = nose + new V(s * .582f * width, .078f * high, .923f * depth);
                V lift = V.Normalize(new V(.271f * s, 1, 0));
                V across = X * .232f * width - Z * (.122f * depth * s);
                float slit = high * (swine ? .321f : .252f);
                mesh.Loft(6, Hide, nostril - Z * depth * .255f, nostril + Z * depth * .061f,
                    new Section(Head, nostril - Z * depth * .124f, across * 1.204f, lift * slit * 1.231f, root),
                    new Section(Head, nostril, across, lift * slit, 0x150c09));
                V lip = front + half * new V(.957f * s, -.451f, -.038f);
                V bend = front + half * new V(.771f * s, -.478f, .204f);
                V back = V.Lerp(jaw, front, .837f) + half * new V(s * 1.074f, -.706f, 0);
                V corner = front + half * new V(-s * .018f, -.303f, .379f);
                V seam = Y * (half * (hare || pink ? .046f : .037f));
                int crease = Mix(cut.Limb, 0x3d291c, .662f);
                mesh.Loft(4, Hide, back, corner,
                    new Section(Head, V.Lerp(back, lip, .342f), X * half * .067f, seam * .708f, 0x664a39),
                    new Section(Head, lip, X * half * .059f, seam, crease),
                    new Section(Head, bend, (X + Z * s) * (half * .054f), seam * .898f, crease),
                    new Section(Head, V.Lerp(bend, corner, .522f) - Y * half * .056f,
                        Z * half * s * .04f, seam * .883f, crease),
                    new Section(Head, V.Lerp(bend, corner, .951f), Z * half * s * .026f, seam * .663f, Mix(cut.Pelt, crease, .74f)));
                Socket(s);
                if (swine)
                {
                    var baseTooth = V.Lerp(jaw, front, .776f) + half * new V(s * .787f, -.581f, 0);
                    mesh.Loft(6, Hide, baseTooth - Y * .021f, baseTooth + new V(.028f * s, .106f, .059f),
                        Belt(Head, baseTooth, .013f, .014f, 0x955e39),
                        new Section(Head, baseTooth + new V(.022f * s, .023f, .032f), X * .015f, Z * .017f, 0xe9bf83),
                        new Section(Head, baseTooth + new V(.031f * s, .073f, .053f), X * .009f, Z * .013f, 0xffe1af));
                }
                if (Canine || Cat || form == Creature.Otter || pink || form == Creature.Weasel)
                {
                    int hairs = Canine ? 2 : 3;
                    for (int i = 0; i < hairs; ++i)
                    {
                        V start = front + new V(s * half * .847f, (.07f - i * .176f) * half, -(.25f + i * .215f) * half);
                        V arc = new V(s * (1.17f - i * .076f), .127f - i * .155f, -.245f - i * .219f) * r;
                        V mid = start + arc * .594f + Y * (.076f * r);
                        mesh.Loft(3, Fur, start, start + arc,
                            new Section(Head, V.Lerp(start, mid, .257f), Z * r * .015f, Y * r * .019f, 0x8a755f),
                            new Section(Head, mid, Z * r * .009f, Y * r * .012f, cut.Bib));
                    }
                }
            }
            if (form == Creature.Goat)
            {
                V beard = jaw + Z * r * 1.01f - Y * r * .755f;
                mesh.Loft(7, Fur, beard + Y * .044f, beard - Y * .174f - Z * .058f,
                    new Section(Head, beard, X * .039f, Z * .044f, cut.Bib),
                    new Section(Head, beard - Y * .079f - Z * .016f, X * .028f, Z * .024f, cut.Pelt));
            }
        }

        // A dark lash line around the cornea, with a wider aperture
        // on the sides of a grazer and a frontal one on the cat.
        void Socket(int side)
        {
            float r = cut.Cheek;
            float spacing = Cat ? .602f : Canine ? .667f : .756f;
            float forward = Cat ? .723f : Canine ? .687f : .566f;
            float angle = Cat ? .529f : Canine ? .722f : 1.032f;
            float h = form == Creature.Boar ? .144f : form == Creature.Hare ? .206f :
                      form == Creature.Rodent || Cat || form == Creature.Deer ? .193f : .17f;
            float radius = irisRadius = h * r;
            V p = jaw + new V(spacing * side, .132f, forward) * r;
            V outward = new V(side * Sin(angle), 0, Cos(angle));
            V across = (V.Cross(Y, outward) + side * Y * .179f) * radius, up = Y * radius;
            V gaze = outward * radius * .821f;
            int iris = Cat ? 0x9eaa5b : Canine ? 0xae762b : form == Creature.Goat ? 0xb98946 : 0x795333;
            int dark = 0x180e0b, pupil = 0x0c0a09;
            if (!fine)
            {
                // Keep the dark eye against the light cheek when a
                // separate lid edge is smaller than an image sample.
                mesh.Loft(4, Eye, p - gaze, p + gaze * .871f,
                    new Section(Head, p + gaze * .291f, across * 1.138f, up * .816f, dark));
                return;
            }
            int brow = Mix(cut.Pelt, cut.Limb, .752f);
            int lower = Mix(cut.Bib, cut.Pelt, Canine || form == Creature.Boar ? .75f : .305f);
            mesh.Loft(9, Fur, p - gaze * .908f, p + gaze * .416f,
                new Section(UpperLid, p - gaze * .536f, across * 1.736f, up * 1.61f, cut.Pelt, lower),
                new Section(UpperLid, p + gaze * .289f, across * 1.256f, up * .914f, brow, lower),
                new Section(UpperLid, p + gaze * .396f, across * 1.019f, up * .723f, dark));
            mesh.Loft(10, Eye, p - gaze * .351f, p + gaze * .871f,
                new Section(UpperLid, p + gaze * .364f, across * 1.046f, up * .742f, dark),
                new Section(UpperLid, p + gaze * .647f, across * .806f, up * .609f, Tint(iris, .525f), iris),
                new Section(UpperLid, p + gaze * .814f, across * (Cat ? .235f : .545f), up * (form == Creature.Goat ? .174f : .472f), pupil));
        }

        // The skin at the brow stays fixed, the iris and the edge of
        // each lid approach the same line. The pupil remains covered
        // throughout the brief contact, independent of viewing angle.
        void FitLid(ref Binding b)
        {
            float y = (b.At.Y - jaw.Y - .132f * cut.Cheek) / irisRadius;
            float amount = b.Material == Eye ? 1 : Rules.Ease((1.56f - Abs(y)) * 1.32f);
            b.Joint = Head;
            b.Other = y > 0 ? UpperLid : LowerLid;
            b.Weight = Min(1, Abs(y)) * amount;
        }

        void Ears(bool outline)
        {
            float r = cut.Cheek;
            bool round = form == Creature.Otter || form == Creature.Weasel || form == Creature.Rodent;
            for (int i = 0; i < 2; ++i)
            {
                int s = Sides[i], b = Ear + i;
                V p = ears[i] = jaw + r * new V(s * .556f, .633f, -.116f);
                float flare = form == Creature.Deer || form == Creature.Goat ? .875f : round ? .578f : .338f;
                V tip = p + cut.EarHeight * new V(s * flare, .906f, form == Creature.Hare ? -.26f : -.177f);
                V a = p - Y * r * .215f;
                float width = form == Creature.Hare ? r * .351f : form == Creature.Rodent ? r * .636f :
                              round ? cut.EarHeight * .656f : r * .544f;
                V axis = V.Normalize(tip - a);
                V side = V.Normalize(V.Cross(axis, new V(s * .331f, .061f, 1)));
                V depth = V.Cross(axis, side);
                int edge = form == Creature.Hare || form == Creature.Fox ? 0x31231b : cut.Limb;
                if (fine)
                {
                    // Roll the rim over a hollow central ear. A pinker
                    // inner fold and dark backing turn together at the root.
                    mesh.Coat(b, Fur, round ? 5 : 6, 11, a, tip, cut.Pelt, edge, (t, phi) =>
                    {
                        float d = Sin(phi), rim = Cos(phi);
                        float shape = Sqrt(4 * t * (1 - t)) * (round ? 1 : 1.21f - .66f * t);
                        float fold = .562f * d + .648f * Pow(Max(-d, 0), 4);
                        V at = V.Lerp(a, tip, t) + width * shape * (side * rim + depth * (fold + .118f * t));
                        int outside = Mix(cut.Pelt, edge, Rules.Ease((t - .482f) * 2.155f));
                        int dye = d < -.467f ? Mix(0x41291e, 0xad7456, t * t) :
                                  d < 0 ? Mix(cut.Bib, edge, t * t) : outside;
                        return (at, Mix(dye, edge, Rules.Ease((t - .679f) * 5.837f)));
                    });
                }
                else Blade(b, a, tip, side * width, width * .386f, cut.Pelt, edge, Fur);
                if (form != Creature.Goat) continue;
                var start = jaw + new V(s * r * .541f, .703f * r, .238f * r);
                int rings = fine ? 11 : outline ? 3 : 5;
                var horn = new Section[rings];
                V Curl(float t) => start + new V(.097f * s * t, .191f * Sin(t * 2.29f),
                                                  .163f * (Cos(t * 2.29f) - 1));
                for (int j = 0; j < rings; ++j)
                {
                    float t = (float)j / rings;
                    V tangent = V.Normalize(Curl(t + .01f) - Curl(t - .01f));
                    float radius = .037f * (1 - .88f * t) * ((j & 1) == 1 ? .929f : 1);
                    int shade = Mix(0x82725d, 0x34251d, t);
                    horn[j] = new Section(Head, Curl(t), X * radius, V.Cross(tangent, X) * radius,
                        (j & 1) == 1 ? Tint(shade, .91f) : shade);
                }
                mesh.Loft(fine ? 8 : outline ? 3 : 4, Hide, start - Y * .018f, Curl(1), horn);
            }
        }
    }
}
