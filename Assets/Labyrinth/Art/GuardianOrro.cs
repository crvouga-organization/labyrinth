using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class GuardianSkin
    {
        const int Bark = 0x513029, Loam = 0x302328, Russet = 0xad5736, Flax = 0xe5b770, Cream = 0xffdd9e;
        const int Moss = 0x365743, Reed = 0x778143, Olive = 0xa29953, Pine = 0x1b4038;
        static V Pin(int s) => P(s, .135f, 1.535f, .027f);
        static V Shoulder(int s) => P(s, .202f, 1.079f, .012f);
        static V Crook(int s) => P(s, .294f, .764f, .12f);
        static V Wrist(int s) => P(s, .143f, .838f, .30f);

        void BuildOrro()
        {
            mesh.Loft(fine ? 20 : 10, Hide, V.Zero, Y * .57f,
                Waist(Root, 0, 0, .312f, .28f, Loam),
                Waist(Root, .045f, -.008f, .363f, .302f, Bark),
                Waist(Root, .202f, -.015f, .348f, .283f, 0x705038, Bark),
                Waist(Root, .284f, -.03f, .316f, .276f, Moss, 0x804d34),
                Waist(Root, .38f, -.033f, .251f, .23f, Pine, Bark),
                Waist(Root, .463f, -.027f, .204f, .181f, Loam));
            const int roots = 11;
            for (int i = 0; i < roots; ++i)
            {
                float a = Tau * i / roots;
                V outwards = X * Sin(a) + Z * Cos(a), across = V.Cross(Y, outwards);
                float reach = .382f + .024f * (i * 3 % 5);
                float bend = .042f * (i % 4 - 1.36f);
                V foot = outwards * reach + across * bend - Z * .023f;
                V start = outwards * .148f + Y * .429f - Z * .028f;
                V knee = outwards * (.29f + .041f * (i % 3)) + Y * (.331f - .043f * (i % 4)) + across * bend;
                V heel = foot - outwards * .078f + Y * .032f - across * (.074f + bend);
                // Flatten a knotted buttress where it enters the ground.
                // Exposed fibres and bark ridges follow the same curved load.
                mesh.Coat(Root, Hide, fine ? 9 : 4, fine ? 13 : 5, start, foot, Bark, Loam, (t, angle) =>
                {
                    V p = Cubic(start, knee, heel, foot, t);
                    V tangent = V.Normalize(Cubic(start, knee, heel, foot, t + .01f) -
                                             Cubic(start, knee, heel, foot, t - .01f));
                    V radial = V.Normalize(V.Cross(tangent, across));
                    V width = V.Cross(radial, tangent);
                    float furrow = .5f + .5f * Cos(5 * angle + 2 * t + .6f * i);
                    float scale = (.101f - .064f * t) * (.88f + .19f * furrow);
                    p += (width * Cos(angle) + radial * (Sin(angle) * (1 - .69f * t))) * scale;
                    int dye = t > .78f ? Loam : t < .34f ? 0x6c452f : i % 3 == 0 ? 0x865837 : 0x624231;
                    return (p, Workshop.Tint(dye, .69f + .52f * furrow + .14f * Sin(angle)));
                });
                if (fine && i % 3 != 0)
                    Strand(Root, Hide, Cubic(start, knee, heel, foot, .51f),
                        heel + across * .116f + Y * .19f, foot + across * .032f + Y * .028f,
                        foot + outwards * .047f + across * .061f, .036f, .009f, 0x886347, Loam, 6, 5);
                // Droop over the knot in this particular root. Keep the
                // exit angle and lobes of the skirt at both distances.
                V stem = start + Y * .059f, bendOver = knee + outwards * .084f + Y * .105f;
                V edge = foot + Y * (.103f + .029f * (i % 4)) - across * .057f + outwards * .039f;
                V crown = V.Lerp(stem, bendOver, .68f) + Y * .043f;
                V droop = V.Lerp(bendOver, edge, .26f) + outwards * .099f;
                int rows = fine ? 6 : 4;
                var leaf = new Section[rows];
                for (int j = 0; j < rows; ++j)
                {
                    float t = (j + .41f) / (rows - .02f);
                    V p = Cubic(stem, crown, droop, edge, t);
                    V tangent = Cubic(stem, crown, droop, edge, t + .01f) -
                                Cubic(stem, crown, droop, edge, t - .01f);
                    V up = V.Normalize(V.Cross(tangent, across));
                    int dye = t < .28f ? Pine : t > .79f ? Olive : i % 2 == 0 ? Reed : Moss;
                    leaf[j] = new Section(Root, p, across * (.081f * Sin(PI * t)), up * (.026f - .019f * t),
                                          dye, Workshop.Tint(dye, .67f));
                }
                mesh.Loft(fine ? 7 : 4, Fibre, stem, edge, leaf);
            }
            mesh.Loft(fine ? 20 : 10, Fibre, Y * .261f, Y * 1.482f,
                Waist(Chest, .374f, -.026f, .173f, .174f, Bark),
                Waist(Chest, .482f, -.026f, .195f, .174f, 0x89412e, Russet),
                Waist(Chest, .61f, -.037f, .168f, .157f, Bark, 0x865038),
                Waist(Breast, .797f, -.041f, .184f, .168f, Bark, 0xb97440),
                Waist(Breast, .972f, -.023f, .245f, .196f, Russet, Flax),
                Waist(Breast, 1.069f, -.019f, .237f, .188f, Loam, 0xc58b52, Neck, .1f),
                Waist(Chest, 1.159f, -.046f, .176f, .163f, Bark, Flax, Neck, .66f),
                Waist(Neck, 1.282f, -.049f, .132f, .145f, Bark, Cream),
                Waist(Neck, 1.386f, -.022f, .116f, .111f, Russet, Cream, Head, .45f),
                Waist(Head, 1.434f, .002f, .099f, .09f, Bark));
            if (fine)
            {
                // Pale guard hairs on the bib overlap the dark core.
                for (int i = -3; i <= 3; ++i)
                {
                    float x = .037f * i;
                    Blade(Breast, new V(x, 1.098f, .103f),
                        new V(x * .91f, .961f + .011f * (i & 1), .192f - 1.33f * x * x),
                        new V(x * .81f - .007f, .816f + .81f * Abs(x), .162f - .97f * x * x),
                        X * .034f, .017f, 0xb97940, i == 0 ? Cream : Flax, 0xc48145);
                }
            }
            Sash();
            OrroHead();
            foreach (int s in Sides)
            {
                Mane(s);
                Weaver(s);
            }
            Rushes();
        }

        // The two hands share a growing strip of plait. Bind by distance
        // along the weft, giving both ends the exact motion of the grip.
        void Rushes()
        {
            V Crossbar(float x) => new V(x, .902f - .14f * x, .354f - .77f * x * x);
            float Grip(float x) => Contracts.Rules.Ease((x + .066f) / .132f);
            if (!fine)
            {
                Strand(Hand, Weave, Crossbar(-.131f), Crossbar(-.033f), Crossbar(.033f), Crossbar(.135f),
                       .018f, .012f, Flax, Olive, 10, 5, Hand + 1);
                return;
            }
            for (int row = -1; row <= 1; ++row)
            {
                var strip = new Section[13];
                for (int i = 0; i < strip.Length; ++i)
                {
                    float x = (i - 6) * .021f;
                    V center = Crossbar(x) + Y * (.012f * row) + Z * ((i + row) % 2 == 0 ? .003f : -.003f);
                    strip[i] = new Section(Hand, center, Y * .0064f, Z * .0031f, row == 0 ? Reed : Flax,
                                           other: Hand + 1, weight: Grip(x));
                }
                mesh.Loft(5, Weave, Crossbar(-.154f), Crossbar(.164f), strip);
            }
            for (int i = -2; i <= 2; ++i)
            {
                float x = i * .021f, sign = i % 2 == 0 ? 1 : -1;
                var p = Crossbar(x);
                float weight = Grip(x);
                int color = i == 0 ? 0xbf6134 : sign < 0 ? Olive : Cream;
                Section Rush(V where, float width) =>
                    new Section(Hand, where, X * width, Z * .0033f, color, Bark, Hand + 1, default, weight);
                V loose = p + new V(-.014f, -.044f - .017f * (i + 2), -.005f);
                mesh.Loft(5, Weave, p + Y * (.026f + .006f * sign), loose,
                    Rush(p + Y * .013f + Z * (.005f * sign), .008f),
                    Rush(p - Z * (.005f * sign), .008f),
                    Rush(p - Y * .013f + Z * (.005f * sign), .008f),
                    Rush(p - Y * .026f, .006f), Rush(V.Lerp(p, loose, .75f) + Z * .01f, .003f));
            }
            // Unsplit tips protrude from one hand. The cut end projects
            // past the other thumb and gathers into the last crossing.
            Strand(Hand, Fibre, Crossbar(-.087f), new V(-.15f, .909f, .341f),
                new V(-.186f, 1.013f, .318f), new V(-.206f, .989f, .293f),
                .009f, .002f, Reed, Olive);
            Strand(Hand + 1, Weave, Crossbar(.089f), new V(.151f, .89f, .352f),
                new V(.20f, .914f, .304f), new V(.212f, .829f, .296f),
                .007f, .003f, Flax, 0xa06f37);
        }

        void Sash()
        {
            mesh.Loft(fine ? 20 : 9, Weave, new V(0, .417f, -.033f), new V(0, .656f, -.033f),
                Waist(Chest, .451f, -.03f, .235f, .206f, Bark),
                Waist(Chest, .477f, -.03f, .235f, .207f, 0xc08147),
                Waist(Chest, .55f, -.03f, .213f, .191f, 0x9c6236),
                Waist(Chest, .601f, -.03f, .199f, .178f, 0xdb994d),
                Waist(Chest, .619f, -.03f, .194f, .17f, Bark));
            if (!fine) return;
            // Over and under alternate at the same stations on both cords.
            const int steps = 64;
            for (int k = 0; k < 2; k++)
            {
                var cord = new Section[steps + 1];
                for (int i = 0; i <= steps; ++i)
                {
                    float a = Tau * i / steps;
                    float y = .532f + .041f * Cos(8 * a + k * PI);
                    V outwards = new V(Sin(a), 0, Cos(a));
                    float r = .232f - .29f * (y - .532f) + .011f * Sin(8 * a + k * PI);
                    V p = new V(outwards.X * r, y, outwards.Z * (r - .021f) - .03f);
                    cord[i] = new Section(Chest, p, Y * .012f, outwards * .010f, k == 0 ? Flax : 0x803b28);
                }
                mesh.Loft(5, Weave, cord[0].Center, cord[steps].Center, cord);
            }
        }

        void Mane(int s)
        {
            int joint = Mantle + Side(s);
            if (fine)
            {
                // Short underfur bridges the gap between a lift of the
                // fronds and the deltoid underneath.
                for (int i = 0; i < 4; ++i)
                {
                    float x = .031f * i;
                    Blade(Neck, P(s, .061f + x, 1.33f - 1.28f * x, -.019f),
                        P(s, .115f + x, 1.235f - .97f * x, .131f - .5f * x),
                        P(s, .175f + x, 1.125f - .78f * x, .141f - .51f * x),
                        P(s, .037f, .024f, 0), .029f, Bark, i < 2 ? Cream : Russet, Flax, Fibre, Chest);
                }
            }
            int n = fine ? 8 : 5;
            for (int layer = 0; layer < 3; ++layer)
            for (int i = 0; i < n; ++i)
            {
                float u = (i + .46f - .21f * (layer % 2)) / n;
                float a = .46f + u * (PI - .41f);
                V outwards = P(s, Sin(a), 0, Cos(a));
                V side = V.Cross(Y, outwards);
                int order = (2 * i + layer + (s + 1) / 2) % 3;
                float y = 1.141f + .13f * layer;
                V a0 = new V(0, y, -.043f) + .094f * outwards;
                V mid = new V(0, y - .093f, -.062f) + outwards * (.32f - .033f * layer + .016f * order);
                V tip = new V(0, y - .442f + .046f * order + .033f * layer, -.078f)
                      + outwards * (.388f - .034f * layer) + side * (s * (.063f + .027f * layer));
                // Part the first rank at the shoulder so that the elbow
                // can carry the rush forwards through the open seam.
                if (i == 0)
                {
                    mid = P(s, .127f, y - .078f, .207f - .021f * layer);
                    tip = P(s, .137f, y - .234f + .018f * order, .242f - .032f * layer);
                }
                else if (i == 1)
                {
                    mid = P(s, .355f - .034f * layer, y - .087f, .045f);
                    tip = P(s, .408f - .025f * layer, y - .318f + .015f * order, .025f);
                }
                int dye = layer == 0 ? Moss : order == 0 ? Reed : order == 1 ? 0x42694e : 0x557650;
                float width = (i < 2 ? .072f : .098f) - .011f * layer;
                // The smaller mesh keeps every rank. The leaves broaden
                // over the gaps between their more widely spaced stems.
                if (!fine) width *= 1.24f;
                Frond(joint, a0, mid, tip, side, width, dye, order == 1 ? 0xc1ac58 : Olive);
            }
        }

        void Frond(int joint, V root, V bend, V tip, V side, float width, int dye, int edge)
        {
            // Arch each leaf over the scapula. Split the highlight with
            // a raised midrib. The tip has the most leverage in a gust.
            V up = V.Normalize(V.Cross(tip - root, side));
            var leaf = new Section[fine ? 6 : 3];
            var rib = fine ? new Section[6] : null;
            for (int i = 0; i < leaf.Length; ++i)
            {
                float t = fine ? .056f + .158f * i : .14f + .333f * i;
                V p = Cubic(root, bend + Y * .11f, V.Lerp(bend, tip, .35f), tip, t);
                float breadth = .22f + .78f * Sin(PI * t);
                float depth = (fine ? .026f : .050f) * (1 - .69f * t);
                float influence = Contracts.Rules.Ease((t - .17f) * 1.31f);
                V cross = side + up * (.32f * (t - .5f));
                int color = i == 0 ? Pine : t > .67f ? edge : dye;
                leaf[i] = new Section(Chest, p, cross * (width * breadth), up * depth, color,
                    Workshop.Tint(color, .67f), joint, default, influence);
                if (!fine) continue;
                rib[i] = new Section(Chest, p + up * depth, cross * (.005f * breadth), up * .003f,
                    i < 2 ? Moss : edge, other: joint, weight: influence);
            }
            mesh.Loft(fine ? 8 : 4, Fibre, root, tip, leaf);
            if (fine) mesh.Loft(4, Fibre, root, tip, rib);
        }

        void Weaver(int s)
        {
            int j = Side(s), arm = Arm + j, elbow = Elbow + j, hand = Hand + j, finger = Digit + j;
            V shoulder = Shoulder(s), crook = Crook(s), wrist = Wrist(s);
            mesh.Loft(fine ? 12 : 6, Fibre, shoulder + Y * .08f, crook - Y * .051f,
                new Section(arm, shoulder, X * .102f, Z * .106f, Russet, Bark),
                new Section(arm, V.Lerp(shoulder, crook, .25f), X * .094f, Z * .104f, 0xb0653b, Bark),
                new Section(arm, V.Lerp(shoulder, crook, .51f), X * .074f, Z * .087f, Russet, 0x804832),
                new Section(arm, V.Lerp(shoulder, crook, .78f), X * .054f, Z * .061f, Bark,
                    other: elbow, weight: .10f),
                new Section(arm, crook, X * .062f, Z * .065f, Bark, other: elbow, weight: .59f),
                new Section(arm, crook - Y * .033f, X * .043f, Z * .051f, Bark, other: elbow, weight: .70f));
            V axis = V.Normalize(wrist - crook), side = V.Normalize(V.Cross(Y, axis));
            V up = V.Cross(axis, side);
            Section Forearm(float t, float r, int dye, float bend) =>
                new Section(elbow, V.Lerp(crook, wrist, t), side * r, up * r, dye, Bark, hand, default, bend);
            mesh.Loft(fine ? 12 : 5, Fibre, crook - axis * .049f, wrist + axis * .029f,
                Forearm(-.10f, .049f, Bark, 0), Forearm(.02f, .062f, Bark, 0), Forearm(.32f, .071f, 0xb66d3b, 0),
                Forearm(.70f, .051f, Russet, .08f), Forearm(.96f, .041f, 0xa96842, .48f));
            mesh.Loft(fine ? 9 : 5, Hide, wrist - axis * .031f, P(s, .065f, .907f, .357f),
                new Section(hand, wrist, side * .043f, up * .041f, 0x925035, Bark),
                new Section(hand, P(s, .108f, .859f, .332f), side * .052f, up * .044f, Russet, Bark),
                new Section(hand, P(s, .085f, .881f, .348f), side * .043f, up * .034f, 0xc68049, Bark));
            if (!fine) return;
            mesh.Loft(9, Weave, wrist - axis * .091f, wrist,
                Forearm(.725f, .056f, Bark, 0), Forearm(.75f, .057f, Flax, 0),
                Forearm(.804f, .055f, 0x723829, 0), Forearm(.876f, .054f, Flax, .1f),
                Forearm(.89f, .049f, 0x783f28, .13f));
            for (int i = 0; i < 3; ++i)
            {
                float x = .064f + .023f * i, y = .907f - .014f * i - s * .009f;
                V knuckle = P(s, x, y - .035f, .348f);
                V nail = P(s, x - .011f, y + .013f, .358f);
                Strand(hand, Hide, knuckle, P(s, x, y, .399f), P(s, x - .006f, y + .025f, .383f),
                    nail, .015f, .009f, Russet, Flax, 6, 6, finger);
                mesh.Oval(finger, nail + Z * .004f, new V(.008f, .007f, .013f), 0x493232, Wet, 6);
            }
            Strand(hand, Hide, wrist + Y * .011f, P(s, .111f, .934f, .304f), P(s, .078f, .933f, .318f),
                P(s, .059f, .914f, .348f), .021f, .012f, Russet, Cream);
        }
    }
}
