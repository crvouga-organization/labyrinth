using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class GuardianSkin
    {
        const int Ink = 0x142637, Abyss = 0x173d50, Lagoon = 0x267371, Foam = 0x91cdbb;
        const int Wine = 0x773846, Gill = 0xd77653, Lip = 0xeab569, Pearl = 0xf5e4c0, PearlShade = 0x967583;
        static V Hinge(int s) => P(s, .113f, .719f, -.133f);
        static V Palp(int s) => P(s, .086f, 1.219f, .069f);

        void BuildVey()
        {
            // A broad creeping foot. Water-dark crenellations disappear
            // under the first turn of the mantle and stay on the ground.
            int rows = fine ? 9 : 5;
            mesh.Coat(Root, Hide, rows, fine ? 40 : 16, V.Zero, Y * .465f, Ink, Abyss,
                (t, a) =>
                {
                    float u = (t * (rows + 1) - 1) / rows;
                    float flute = .5f + .5f * Cos(8 * a - 4 * u);
                    float r = (.319f + .067f * flute) * (1 - .46f * u) + .026f * Sin(PI * u);
                    V p = new V(r * Cos(a), .455f * u * u, -.93f * r * Sin(a));
                    int dye = u < .1f ? Ink : u < .24f ? Lagoon : u < .28f ? Foam : Abyss;
                    return (p, Workshop.Tint(dye, .72f + .39f * flute));
                });
            for (int i = 0; i < 12; ++i)
            {
                float a = Tau * i / 12;
                V outwards = X * Sin(a) + Z * Cos(a);
                float tip = .072f + .039f * (i % 3);
                Blade(Root, outwards * .134f + Y * .41f, outwards * .284f + Y * .242f,
                    outwards * .348f + Y * tip + V.Cross(outwards, Y) * .046f,
                    V.Cross(Y, outwards) * .082f, .034f, Abyss, i % 2 == 0 ? Lagoon : 0x325669, Foam, Hide);
            }
            mesh.Loft(fine ? 24 : 10, Hide, Y * .19f, Y * 1.269f,
                Waist(Chest, .26f, 0, .159f, .149f, Abyss),
                Waist(Chest, .39f, -.018f, .194f, .171f, Lagoon, 0x227470),
                Waist(Chest, .52f, -.036f, .153f, .145f, Ink, 0x393448),
                Waist(Breast, .71f, -.045f, .185f, .188f, Abyss, 0x792f3e),
                Waist(Breast, .87f, -.032f, .223f, .193f, Abyss, Wine),
                Waist(Breast, .99f, -.012f, .214f, .181f, Lagoon, 0x9e4c45, Neck, .18f),
                Waist(Neck, 1.10f, .009f, .148f, .146f, Ink, 0x593646),
                Waist(Neck, 1.18f, .028f, .122f, .133f, Abyss, PearlShade, Head, .38f),
                Waist(Head, 1.23f, .028f, .102f, .098f, Abyss));
            // Ridged throat sweeps back from the keel towards each hinge.
            int gills = fine ? 10 : 8;
            for (int i = 0; i < gills; ++i)
            {
                float u = i / (gills - 1f), y = .584f + .522f * u;
                float width = .107f + .069f * Sin(PI * u), depth = .126f + .049f * Sin(PI * u * .76f);
                V notch = Y * y + Z * depth;
                foreach (int s in Sides)
                    Blade(Breast, notch - Z * .022f, notch + P(s, width * .58f, .044f, -.018f),
                        notch + P(s, width, .108f, -.119f), Y * (fine ? .030f : .037f), .021f,
                        i % 3 == 1 ? Lip : Gill, i % 3 == 0 ? 0xc06253 : 0xb64a46, Wine, Hide);
            }
            VeyHead();
            // Imbricated plates protect the gap between the two valves.
            int plates = fine ? 9 : 7;
            for (int i = 0; i < plates; ++i)
            {
                float t = i / (plates - 1f), width = .091f + .042f * Sin(PI * t);
                V p = new V(0, .55f + .65f * t, -.143f - .099f * Sin(PI * t));
                Blade(Chest, p + new V(0, .042f, .084f), p - Z * .019f,
                    p - new V(.019f * (i % 2), .119f, .044f),
                    X * width, .037f, Ink, i % 2 == 0 ? 0x386572 : Abyss, Foam, Wet);
            }
            foreach (int s in Sides)
            {
                int j = Side(s);
                VeyValve(s);
                V shoulder = Hinge(s);
                mesh.Oval(Mantle + j, shoulder, new V(.072f, .085f, .063f), PearlShade, Wet, fine ? 10 : 5);
                Blade(Chest, shoulder - Y * .103f, P(s, .202f, .555f, -.008f),
                    P(s, .121f, .292f, .12f), P(s, .049f, 0, .108f), .049f, Ink, 0x4b7479, Lip, Wet);
                if (fine)
                {
                    // Fan muscle wraps from the side of the stem over the
                    // ligament and under the flutes at the back.
                    for (int i = 0; i < 4; ++i)
                    {
                        float x = .034f * i;
                        Strand(Chest, Hide, P(s, .043f + x, .432f, -.105f),
                            P(s, .108f + .71f * x, .556f, -.162f),
                            P(s, .051f + x, .692f, -.208f),
                            shoulder + P(s, x - .057f, .131f, -.036f),
                            .023f, .018f, 0x4b566b, i % 2 == 0 ? PearlShade : 0x497577, 7);
                    }
                    // Raised channels follow the water path from the lowest
                    // gill to the damp margin of the foot.
                    for (int i = 0; i < 3; ++i)
                    {
                        float x = i * .019f;
                        Strand(Chest, Wet, P(s, .072f + x, .379f, .091f),
                            P(s, .12f + x, .423f, .171f - x),
                            P(s, .03f + x, .501f, .105f),
                            P(s, .021f + x, .676f, .127f - .52f * x),
                            .011f - .001f * i, .004f, i == 0 ? Lagoon : 0x437c83,
                            i == 0 ? Foam : 0x9f645a, 9);
                    }
                }
                VeyPalps(s);
            }
        }

        // A continuous valve, folded around a lateral ligament. Across the
        // fan the ribs spread and deepen. Around it both faces converge at
        // the scalloped lip. Only the whole valve may rotate in play.
        static V Shell(int s, float u, float r, float side)
        {
            float ridge = .5f + .5f * Cos(7 * Tau * u);
            V lip = P(s, .142f + .262f * u + .103f * Sin(PI * u),
                      1.518f + .057f * Sin(PI * u) - .413f * u * u + .026f * ridge,
                      -.252f + .437f * u * u + .018f * ridge);
            V p = V.Lerp(Hinge(s) + P(s, .034f * u, 0, .042f * u), lip, r);
            // The outside margin bows around the ribcage. A straight
            // chord from lip to hinge would pass through the soft throat.
            p += P(s, .129f, 0, -.159f) * (4 * u * r * (1 - r));
            V normal = P(s, -.95f * u, 0, 1 - .76f * u);
            return p + normal * (side * (.013f + .026f * r) + .022f * r * ridge);
        }

        void VeyValve(int s)
        {
            int joint = Mantle + Side(s);
            // Keep at least three samples on each of the seven flutes.
            int ribs = fine ? 42 : 21;
            mesh.Coat(joint, Wet, ribs - 1, fine ? 32 : 16, Shell(s, 0, .5f, 0), Shell(s, 1, .5f, 0),
                PearlShade, Lip, (u, angle) =>
                {
                    float r = .5f - .5f * Cos(angle);
                    float front = -s * Sin(angle);
                    float flute = .5f + .5f * Cos(7 * Tau * u);
                    int dye = r > .982f ? Lip : r > .94f && fine ? 0xb67656 : r > .89f ? Pearl :
                              r > .83f ? (front > 0 ? Foam : 0xa68895) :
                              r > .74f ? (front > 0 ? Pearl : 0xdbc7af) :
                              r > .65f ? (front > 0 ? 0xb2a5b8 : 0x908092) :
                              r > .46f ? 0x89baae : r > .28f ? PearlShade : 0x554457;
                    float lamina = r > .1f ? .056f * Sin(62 * r + 3 * u) : 0;
                    return (Shell(s, u, r, front), Workshop.Tint(dye, .71f + .30f * flute + lamina));
                });
            if (!fine) return;
            // A rolled outer margin hides the thin edge when viewed in profile.
            var rim = new Section[ribs + 1];
            for (int i = 0; i <= ribs; ++i)
            {
                float u = i / (float)ribs;
                V p = Shell(s, u, 1, 0);
                V along = V.Normalize(Shell(s, u + .01f, 1, 0) - Shell(s, u - .01f, 1, 0));
                V across = V.Normalize(V.Cross(along, Y));
                rim[i] = new Section(joint, p, across * .009f, V.Cross(along, across) * .009f,
                                     i % 6 == 3 ? 0xb97752 : Pearl, Lip);
            }
            mesh.Loft(6, Wet, rim[0].Center - X * (.004f * s), rim[ribs].Center + Z * .005f, rim);
        }

        void VeyHead()
        {
            mesh.Loft(fine ? 24 : 12, Hide, new V(0, 1.157f, .128f), new V(0, 1.521f, -.078f),
                Waist(Head, 1.193f, .118f, .065f, .073f, Ink, Lagoon),
                Waist(Head, 1.237f, .089f, .103f, .118f, Abyss, 0x5f8891),
                Waist(Head, 1.279f, .064f, .146f, .145f, Lagoon, Foam),
                Waist(Head, 1.326f, .05f, .166f, .159f, Abyss, 0x28485d),
                Waist(Head, 1.367f, .037f, .164f, .171f, Ink, 0x283749),
                Waist(Head, 1.416f, .012f, .151f, .176f, 0x335268, Lagoon),
                Waist(Head, 1.455f, -.018f, .126f, .143f, PearlShade, Foam),
                Waist(Head, 1.492f, -.042f, .071f, .088f, 0xac9499, Pearl));
            // The two lips meet around a dark resonating slit. The lower
            // aperture rotates with the jaw, exposing its copper lining.
            mesh.Loft(fine ? 14 : 7, Hide, new V(0, 1.226f, .118f), new V(0, 1.221f, .263f),
                Face(Head, .161f, 1.226f, .077f, .042f, Wine),
                Face(Head, .217f, 1.22f, .061f, .017f, 0x260f21),
                Face(Head, .251f, 1.22f, .036f, .010f, Ink));
            mesh.Loft(fine ? 14 : 7, Wet, new V(0, 1.305f, .13f), new V(0, 1.22f, .282f),
                Face(Head, .181f, 1.302f, .044f, .056f, Foam, 0x985353),
                Face(Head, .212f, 1.266f, .066f, .043f, Pearl, Wine),
                Face(Head, .253f, 1.241f, .049f, .021f, Lip, 0x994632),
                Face(Head, .274f, 1.228f, .021f, .008f, 0x60303a));
            mesh.Loft(fine ? 14 : 7, Wet, new V(0, 1.216f, .135f), new V(0, 1.212f, .269f),
                Face(Jaw, .182f, 1.208f, .067f, .031f, 0x431c2d, PearlShade),
                Face(Jaw, .236f, 1.199f, .053f, .018f, Gill, Pearl),
                Face(Jaw, .256f, 1.204f, .032f, .011f, 0x532239, Lip));
            if (fine)
            {
                // The throat lining is only visible when the jaw swings
                // clear of the beak. Let it part with the lower lip.
                mesh.Loft(12, Wet, new V(0, 1.226f, .148f), new V(0, 1.219f, .262f),
                    Face(Jaw, .190f, 1.223f, .041f, .009f, 0x843036, Wine),
                    Face(Jaw, .229f, 1.217f, .033f, .008f, 0xb4514b, Wine),
                    Face(Jaw, .25f, 1.218f, .019f, .005f, 0xeb9568, 0x7d343d));
            }
            // Rake the crest back over the crown. A pale ridge continues
            // down the bridge between the dark, forward-looking eyes.
            Blade(Head, new V(0, 1.363f, .161f), new V(0, 1.516f, .063f),
                new V(0, 1.59f, -.148f), X * .069f, .036f, Lagoon, Pearl, Lip, Wet);
            foreach (int s in Sides)
            {
                FaceEye(s, 0x26354c, Foam, 0xe89333, 0xffdb6f);
                Blade(Brow + Side(s), P(s, .016f, 1.371f, .164f), P(s, .116f, 1.388f, .171f),
                    P(s, .204f, 1.434f, -.035f), Y * .026f, .028f, PearlShade, Pearl, Lip, Wet);
                Blade(Head, P(s, .033f, 1.248f, .189f), P(s, .155f, 1.272f, .125f),
                    P(s, .188f, 1.325f, -.019f), Y * .028f, .023f, Foam, Pearl, 0xdb9f73, Wet);
                if (!fine) continue;
                Strand(Head, Wet, P(s, .014f, 1.326f, .184f), P(s, .012f, 1.425f, .225f),
                       P(s, .083f, 1.453f, .14f), P(s, .092f, 1.521f, -.034f), .006f, .002f, Lip, Pearl);
                // Pearl nodules grow on the same crease as the cheek.
                V a = P(s, .024f, 1.274f, .181f), b = P(s, .088f, 1.296f, .246f);
                V c = P(s, .18f, 1.278f, .163f), d = P(s, .148f, 1.342f, .054f);
                Strand(Head, Hide, a, b, c, d, .009f, .006f, 0x35636a, Ink, 11);
                for (int i = 0; i < 6; i++)
                {
                    float t = .132f + .117f * i;
                    V spot = Cubic(a, b, c, d, t) + P(s, .006f * t, .002f, .006f * (1 - t));
                    float r = .004f + .002f * Sin(PI * t);
                    mesh.Oval(Head, spot, new V(r, r * .83f, r), i % 3 == 1 ? Pearl : Lip, Wet, 6);
                }
                Strand(Head, Wet, P(s, .021f, 1.269f, .231f), P(s, .021f, 1.292f, .231f),
                    P(s, .027f, 1.275f, .245f), P(s, .030f, 1.248f, .251f),
                    .0035f, .0016f, 0x482131, Wine, 6);
                for (int i = 0; i < 3; i++)
                {
                    float y = 1.37f + .022f * i;
                    Blade(Head, P(s, .053f, y, .097f), P(s, .154f, y + .059f, .006f),
                        P(s, .11f - i * .028f, 1.514f + i * .029f, -.147f),
                        P(s, .025f, -.034f, 0), .022f, Abyss, Foam, Pearl, Wet);
                }
            }
        }

        void VeyPalps(int s)
        {
            int j = Side(s), arm = Arm + j, tip = Hand + j;
            V root = Palp(s), end = P(s, .124f, .81f, .244f);
            V b = P(s, .257f, 1.102f, .145f), c = P(s, .218f, .92f, .237f);
            mesh.Oval(Head, root, new V(.051f, .067f, .061f), 0x386574, Hide, fine ? 12 : 5);
            Strand(arm, Hide, root, b, c, end,
                   .041f, .026f, 0x2e7281, Foam, 10, 10, tip);
            V curl = P(s, .055f, .768f, .282f);
            Strand(tip, Hide, end + P(s, .018f, .021f, -.004f), P(s, .068f, .752f, .271f),
                   P(s, .058f, .72f, .275f), curl, .027f, .013f, Foam, Lip);
            Blade(tip, end + Y * .028f, P(s, .113f, .766f, .276f), P(s, .069f, .733f, .297f),
                P(s, .034f, -.012f, 0), .016f, Lagoon, Foam, Lip, Wet);
            if (!fine) return;
            Strand(arm, Wet, root + Z * .024f, P(s, .183f, 1.12f, .244f),
                   P(s, .169f, .966f, .217f), P(s, .096f, .903f, .276f),
                   .015f, .005f, 0x804552, Gill, 8, 6, tip);
            for (int i = 0; i < 4; ++i)
            {
                float t = .46f + .139f * i;
                V bud = Cubic(root, b, c, end, t) + Z * (.041f - .015f * t);
                float weight = Rules.Ease((t - .23f) * 1.65f);
                Section Bead(float z, float scale) => new Section(arm, bud + Z * z, X * (.009f * scale),
                    Y * (.011f * scale), i == 0 ? Lip : Pearl, other: tip, weight: weight);
                mesh.Loft(6, Wet, bud - Z * .01f, bud + Z * .008f,
                    Bead(-.006f, .62f), Bead(0, 1), Bead(.005f, .76f));
            }
        }
    }
}
