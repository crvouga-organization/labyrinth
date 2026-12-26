using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using H = Labyrinth.Contracts.WoodlandHut;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // The foot of the frame and every piece of furniture are in the
        // counter's space. The lowest course runs down into the bank.
        void WoodlandRoom(H hut, ulong seed)
        {
            const float w = H.Half, d = H.Depth, h = H.Eaves;
            float foot = hut.Base - hut.Deck;
            uint oak = Dye(Heart, Dark, .2f), pale = Dye(0xd8bf92, 0xb9ad8c, Rules.Unit(seed, 440));
            uint stain = Dye(0x294c46, 0x425769, Rules.Unit(seed, 441));

            Block(Y * ((foot - .095f) / 2), w * 2, -foot - .095f, d * 2, 0x655947, RubbleClad);
            // Bed joints are staggered around the timber sill. The depth
            // changes with the full survey of the foundation, in metres.
            int rows = (int)Ceiling((-foot - .10f) / .27f);
            float course = (-foot - .1f) / rows;
            for (int j = 0; j < rows; j++)
            {
                float y = -.1f - course * (j + .5f);
                for (int side = 0; side < 4; ++side)
                {
                    bool end = side < 2;
                    float extent = end ? w + .12f : d - .12f, corner = -extent;
                    float half = (side % 2 == 0 ? 1 : -1) * (end ? d : w);
                    for (int k = 0; corner < extent; k++)
                    {
                        ulong key = (ulong)(k + 40 * side + 200 * j);
                        float size = .37f + .42f * Rules.Unit(seed, key);
                        if (k == 0 && j % 2 != 0) size *= .57f;
                        if (corner + size + .18f > extent) size = extent - corner;
                        float along = corner + size / 2;
                        uint gray = Dye(0x625d51, Lichened, Rules.Unit(seed, key + 1031) * .81f);
                        Masonry(new Vector3(end ? along : half, y, end ? half : along), end ? size : .24f,
                            course, end ? .24f : size, gray, .023f, .027f);
                        corner += size;
                    }
                }
            }
            for (int i = 1; i <= hut.Steps; i++)
            {
                float step = -H.Rise * i, run = hut.Along(i), depth = step - foot;
                Masonry(new Vector3(0, step - depth / 2, run), 2 * H.Reach, depth, H.Tread, Shade, .038f);
                for (int j = -1; j <= 1; j++) Masonry(new Vector3(j * .71f, step - .04f, run),
                    .711f, .081f, H.Tread + .02f, j == 0 ? Lichened : 0x7e7b69, .032f);
            }
            const int boards = 22;
            const float plank = (2 * d + H.Skin) / boards;
            for (int i = 0; i < boards; i++)
                Block(new Vector3(0, -.055f, (i - (boards - 1) * .5f) * plank), 2 * w + H.Skin, .11f, plank,
                    Dye(0x785339, 0xa78059, Rules.Unit(seed, 730 + (ulong)i)), Wood, .005f);

            void Panel(float x, float z, float across, float depth, float bottom, float top)
            {
                var pos = new Vector3(x, (top + bottom) / 2, z);
                // Lime on the inside of the daub. Keep the cross rails proud.
                Block(pos, across, top - bottom, depth, pale, Matte, .006f);
                bool wide = across > depth;
                Vector3 side = wide ? X : Z, normal = wide ? Z : -X;
                Vector3 u = side * ((wide ? across : depth) * .5f), v = Y * ((top - bottom) * .5f);
                foreach (int s in Sides)
                {
                    var a = pos + normal * (s * ((wide ? depth : across) * .5f + .002f));
                    uint lime = s * (wide ? z : -x) < 0 ? 0xd4bd92u : pale;
                    Face(a - u * s - v, a + u * s - v, a + u * s + v, lime, Matte, a - u * s + v, DistrictPanels.Plaster);
                }
            }
            Panel(0, -d, 2 * w, .14f, 0, h);
            Panel(0, d, H.Door * 2, .14f, H.Lintel, h);
            foreach (int s in Sides)
            {
                Panel(s * (w + H.Door) / 2, d, w - H.Door, .14f, 0, h);
                Panel(w * s, 0, .14f, 2 * H.Window, 0, H.Sill);
                Panel(w * s, 0, .14f, 2 * H.Window, H.Head, h);
                foreach (int e in Sides)
                {
                    Panel(w * s, (d + H.Window) * e / 2, .14f, d - H.Window, 0, h);
                    Block(new Vector3(w * s, h / 2, e * d), .22f, h, .22f, oak, Wood, .018f);
                    Block(new Vector3(w * s, h / 2, e * (H.Window + .064f)), .205f, h, .13f, Heart, Wood);
                    var knee = new Vector3(w * s, h - .92f, d * e);
                    Rod(knee, knee - e * Z * 1.12f + Y * .87f, .11f, .085f, Heart, Wood, 5);
                    Rod(knee, knee - s * X * .79f + Y * .86f, .11f, .075f, oak, Wood, 5);
                }
                Block(new Vector3(s * (H.Door + .094f), h / 2, d), .19f, h, .23f, oak, Wood, .017f);
                Block(new Vector3(s * w, H.Sill - .07f, 0), .36f, .14f, 1.76f, Oak, Wood);
                Block(new Vector3(s * w, H.Head + .06f, 0), .23f, .12f, 1.52f, oak, Wood);
                Block(new Vector3(s * w, (H.Head + H.Sill) / 2, 0), .14f, H.Head - H.Sill, .067f, Heart, Wood);
                // Shutters are pinned back outside the reveal.
                for (int e = -1; e <= 1; e += 2)
                {
                    for (int j = 0; j < 4; j++)
                        Block(new Vector3(s * (w + .135f), 1.53f, e * (.76f + j * .166f)), .053f, .97f, .165f, stain, Wood);
                    for (int j = -1; j <= 1; j += 2)
                        Block(new Vector3(s * (w + .18f), 1.53f + .31f * j, e * .995f), .058f, .071f, .67f, Cedar, Wood);
                }
                Block(new Vector3(s * w, h - .055f, 0), .24f, .19f, 2 * d + .72f, oak, Wood);
                Block(new Vector3(0, h - .055f, s * d), w * 2 + .33f, .2f, .245f, oak, Wood);
                Block(new Vector3(s * w, .105f, 0), .213f, .21f, d * 2, Heart, Wood);
                Block(new Vector3(s * (w + H.Door) / 2, .105f, d), w - H.Door, .21f, .21f, Heart, Wood);
            }
            Block(new Vector3(0, .105f, -d), 2 * w, .21f, .213f, Heart, Wood);
            Block(new Vector3(0, H.Lintel + .097f, d), 2.51f, .194f, .27f, Oak, Wood, .022f);
            // Held open against the front wall, outside the clear width.
            for (int j = 0; j < 11; j++)
                Block(new Vector3(-H.Door - .076f - .153f * j, 1.12f, d + .168f), .152f, 2.2f, .063f,
                    Dye(stain, Cedar, Rules.Unit(seed, (ulong)j + 212) * .28f), Wood);
            foreach (float y in new[] { .35f, 1.88f })
            {
                Block(new Vector3(-H.Door * 2, y, d + .22f), 1.62f, .148f, .07f, Heart, Wood);
                Block(new Vector3(-1.38f, y, d + .262f), 1.01f, .069f, .017f, Wrought, Metal);
                Rod(new Vector3(-.91f, y - .13f, d + .24f), new Vector3(-.91f, y + .13f, d + .24f), .039f, .042f, Iron);
                foreach (float x in new[] { -1.04f, -1.39f, -1.83f })
                    Rod(new Vector3(x, y, d + .27f), new Vector3(x, y, d + .283f), .022f, .016f, Brass, Metal, 7);
            }
            Rod(new Vector3(-2.33f, .38f, d + .224f), new Vector3(-1.12f, 1.83f, d + .224f), .09f, .086f, Cedar, Wood, 5);
            CottageRoof(seed, oak);
            SedgeStock(seed, stain);
        }

        // The pairs of bent crucks carry the purlins. A darker underthatch
        // over the laths is visible from inside and under the dripping eaves.
        const float RearTie = -.93f, TieHeight = 3.25f;

        void CottageRoof(ulong seed, uint oak)
        {
            const float span = H.Half + .53f, end = H.Depth + .48f, eave = 2.21f, rise = 2.64f;
            float Height(float t) => eave + rise * (1 - t) - .13f * Sin(PI * t);
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float z in new[] { -H.Depth, RearTie, .96f, H.Depth })
                {
                    var a = new Vector3(side * (H.Half - .15f), 0, z);
                    var b = new Vector3(side * (H.Half - .16f), 2.23f, z);
                    var c = new Vector3(side * 2.23f, 2.88f, z);
                    var tip = new Vector3(-side * .085f, 4.78f, z);
                    Rod(a, b, .118f, .105f, oak, Wood, 7);
                    Rod(b, c, .113f, .119f, oak, Wood, 7);
                    Rod(c, tip, .122f, .083f, Heart, Wood, 7);
                    if (side == 1) Block(new Vector3(0, TieHeight, z), 3.69f, .166f, .147f, Cedar, Wood);
                }
                for (int k = 1; k <= 4; k++)
                {
                    float t = k / 5f;
                    var at = new Vector3(span * t * side, Height(t) - .042f, 0);
                    Rod(at - Z * end, at + Z * end, .058f, .063f, Cedar, Wood, 6);
                }

                // Keep the two gable vents open above the crosspiece.
                float endZ = H.Depth * side;
                for (int j = -12; j <= 12; j++)
                {
                    float x = j * .222f;
                    float top = Height(Abs(x) / span) + .026f;
                    float foot = Abs(j) <= 1 ? 3.91f : H.Eaves - .03f;
                    Block(new Vector3(x, (top + foot) / 2, endZ), .224f, top - foot, .084f,
                        Dye(0x69503d, Oak, Rules.Unit(seed, (ulong)(j + 93))), Wood, .005f);
                    if (Abs(j) <= 1) Block(new Vector3(x, 2.88f, endZ), .224f, .68f, .086f, Cedar, Wood);
                }
                Block(new Vector3(0, 3.57f, endZ), .075f, .73f, .113f, oak, Wood);
                for (int j = 0; j < 5; j++)
                {
                    float a = j * .2f, b = (j + 1) * .2f;
                    Vector3 E(float t, float z) => new Vector3(t * side * span, Height(t), side * z);
                    var u = E(a, -end); var v = E(a, end); var w = E(b, end); var x = E(b, -end);
                    Face(u, x, w, 0x625032, ReedClad, v);
                    // Bound courses overlap towards the eave. Each has a
                    // slightly different cut at the verge and lower edge.
                    const int bundles = 22;
                    for (int k = 0; k < bundles; k++)
                    {
                        Vector3 Edge(float t, int n)
                        {
                            ulong key = (ulong)(4600 + 331 * j + n + side * 63);
                            float creep = .011f * (Rules.Unit(seed, key) - .52f);
                            float level = .255f + .04f * (Rules.Unit(seed, key + 100) - .5f);
                            return E(t == 0 ? 0 : t + creep, end * (2f * n / bundles - 1)) + Y * level;
                        }
                        var a0 = Edge(a, k) - .085f * Y;
                        var a1 = Edge(a, k + 1) - .085f * Y;
                        var b0 = Edge(b, k);
                        var b1 = Edge(b, k + 1);
                        uint reeds = Dye(0x88703e, 0xb49c61, Rules.Unit(seed, (ulong)(900 + k + j * 61)) * .65f);
                        Face(a0, a1, b1, reeds, ReedClad, b0);
                        float below = j == 4 ? .29f : .126f;
                        Face(b0, b1, b1 - Y * below, 0x715731, ReedClad, b0 - Y * below);
                        if (k == 0) Face(a0, b0, b0 - Y * .29f, 0x8a7248, ReedClad, a0 - Y * .23f);
                        if (k + 1 == bundles) Face(a1, a1 - Y * .23f, b1 - Y * .29f, 0x8a7248, ReedClad, b1);
                    }
                }
            }
            var ridge = new Vector3(0, Height(0) + .092f, 0);
            Rod(ridge - Z * (end + .09f), ridge + Z * (end + .09f), .196f, .203f, 0x8c7041, ReedClad, 11);
            for (int k = -5; k <= 5; k++)
            foreach (int side in Sides)
            {
                var at = ridge + Z * (k * .55f + side * .028f);
                var toe = at + X * (.49f * side) - Y * .22f;
                Rod(toe, at - X * (.147f * side) + Y * .275f, .025f, .019f, 0x795539, Wood, 6);
            }
        }

        void SedgeStock(ulong seed, uint stain)
        {
            Vector3 table = new Vector3(H.Trade, H.Bench, H.Counter);
            // The inner end of the bench takes a single lantern hung
            // from the rear tie. The same glass lights the caller, the
            // shelf and the way back to bed. Clear a tall visitor's head.
            var foot = new Vector3(H.Trade - H.Board + .121f, 2.058f, H.Counter);
            var timber = new Vector3(foot.X, TieHeight - .083f, RearTie);
            var arm = new Vector3(foot.X, timber.Y - .176f, foot.Z);
            Block(timber, .09f, .035f, .145f, Wrought, Metal);
            Rod(timber, arm, .021f, .015f, Wrought, Metal, 7);
            Rod(timber + .16f * Y, Vector3.Lerp(timber, arm, .78f), .018f, .011f, Wrought, Metal, 6);
            var hanger = foot + .4f * Y;
            Bent(Brass, Metal, 6, .008f, .006f, arm, hanger + .027f * Z, hanger - Y * .015f,
                hanger - .023f * Z, hanger - .026f * Z + .03f * Y);
            Lamp(foot, 1.2f, true);
            foreach (int i in Sides)
            {
                float x = H.Trade + i * (H.Board - .12f);
                foreach (int s in Sides)
                {
                    Vector3 leg = new Vector3(x, .44f, H.Counter + s * .195f);
                    Block(leg, .101f, .88f, .106f, Heart, Wood);
                    Block(leg - Y * .29f, .125f, .065f, .131f, Oak, Wood);
                }
                Block(new Vector3(x, .175f, H.Counter), .079f, .102f, .49f, Oak, Wood);
            }
            Block(table - .74f * Y, 2.05f, .071f, .122f, Heart, Wood);
            Block(table - .146f * Y, 2.02f, .196f, .36f, stain, Wood);
            for (int j = -1; j <= 1; j++)
                Block(table + Z * (j * 2 * H.Lip / 3) - .043f * Y, 2 * H.Board, .086f, H.Lip * 2 / 3,
                    j == 0 ? 0x9f794bu : 0x906c4bu, Wood, .008f);
            // Her working stock matches the local offer. The clockwork
            // bird has the same wings and winding key when set down in play.
            Block(table - .556f * X + .019f * Y, .51f, .038f, .365f, Heart, Wood);
            Block(table - .556f * X + .041f * Y, .49f, .012f, .34f, Wine, Weave);
            Add(Songbird(), table - .556f * X + .047f * Y, .72f);
            Handbell(table + X * H.BellSide + H.BellFront * Z, 1);
            Handbell(table + X * .854f - .096f * Z, .84f);
            var bowl = table + X * H.BowlSide + Z * H.BowlFront;
            Turned(bowl, 12, 0x954d34, Fired, (0, 0), (.083f, 0), (.131f, .079f),
                (.134f, .106f), (.115f, .106f), (.103f, .071f), (.055f, .021f), (0, .021f));
            Lump(bowl + .094f * Y, new Vector3(.109f, .044f, .11f), 0xe1d6ba, Matte, 11, 6, .22f, seed);
            Rod(bowl + .11f * Y + .04f * X, bowl + H.PestleY * Y + H.PestleSide * X + H.PestleFront * Z, .013f, .018f, Cedar, Wood, 6);

            // The old joke about missing spoons belongs to the rack. One
            // hook is empty. The little shelf above them carries her stores.
            Vector3 rack = new Vector3(H.Rack, 0, H.RackFront);
            foreach (int s in Sides) Block(rack + X * (.542f * s) + Y * .975f, .067f, 1.95f, .41f, Heart, Wood);
            for (int j = 0; j < 9; j++) Block(rack + X * ((j - 4) * .124f) + Y * .96f - Z * .168f, .125f, 1.82f, .04f, stain, Wood);
            foreach (float y in new[] { .13f, .65f, 1.033f, 1.89f })
                Block(rack + Y * y, 1.18f, .06f, .422f, Cedar, Wood);
            Block(rack + Y * 1.674f - Z * .072f, 1.03f, .083f, .1f, Oak, Wood);
            for (int j = 0; j < 5; j++)
            {
                var hook = rack + new Vector3(H.Hook(j), 1.665f, .069f);
                Rod(hook - Z * .106f, hook, .015f, .014f, Brass, Metal, 6);
                if (j == 2) continue;
                var cup = new Vector3(H.Rack + H.SpoonSide(j), H.SpoonY(j), H.SpoonFront);
                Rod(hook + Y * .029f - Z * .034f, cup, .011f, .018f, Ash, Wood, 7);
                Lump(cup, new Vector3(.047f, .067f, .015f), Ash, Wood, 7, 5, .052f, (ulong)j);
                Lump(cup + .009f * Z, new Vector3(.035f, .051f, .007f), Heart, Wood, 7, 5, .031f, (ulong)j);
            }
            Jar(rack + new Vector3(-.275f, .16f, .01f), .375f, 0x864730, Canvas);
            Jar(rack + new Vector3(.167f, .16f, .04f), .312f, 0x9a673d, Bone);
            for (int i = 0; i < 4; i++)
            {
                var at = rack + new Vector3(-.36f + .235f * i, .68f, .02f);
                if (i % 3 == 0) Jar(at, .24f, 0x557773, Cedar);
                else Mug(at, i == 2, 1.46f * i);
            }
            Jar(rack + new Vector3(.265f, 1.92f, 0), .424f, 0x7a4732, Sail);
            Mug(rack + new Vector3(-.175f, 1.92f, .025f), true, 1.9f);
            Mug(rack + new Vector3(-.265f, 1.063f, .066f), false, .35f);
            Loaf(rack + new Vector3(.185f, 1.063f, .032f), new Vector3(.153f, .121f, .14f));

            // The cot lies end-on to the morning light of the side shutter.
            Vector3 cot = new Vector3(H.Cot, 0, H.Pillow);
            foreach (int s in Sides)
            {
                foreach (int k in Sides)
                {
                    float top = k > 0 ? .608f : .468f;
                    Block(cot + new Vector3(s * .468f, top / 2, k * .939f), .087f, top, .089f, Heart, Wood);
                }
                Block(cot + new Vector3(s * .478f, .242f, 0), .065f, .144f, 1.93f, Cedar, Wood);
                Block(cot + new Vector3(0, .274f, .953f * s), 1.01f, .177f, .083f, Heart, Wood);
            }
            Block(cot + Y * .267f, .94f, .075f, 1.96f, Oak, Wood);
            Bedding(cot + .294f * Y, new Vector3(.492f, (H.Quilt - .294f) / 1.22f, .932f), 0x834137);
            Lump(cot + H.Bolster * Z + (H.HeadY - .058f) * Y, new Vector3(.41f, .058f, .16f), Canvas, Weave, 12, 6, .03f, seed);

            // Twine and bunches cut from the hedge hang from a peg rail
            // behind the counter. Clear both the caller and Sedge's head.
            Vector3 beam = new Vector3(1.47f, 2.23f, -H.Depth + .198f);
            Block(beam, 2.21f, .102f, .212f, Heart, Wood);
            for (int j = 0; j < 4; j++)
            {
                Vector3 hook = beam + X * ((j - 1.5f) * .517f) + Z * .214f;
                Rod(hook - Z * .17f, hook, .02f, .018f, Oak, Wood, 7);
                var tie = hook - Y * (.101f + .083f * Rules.Unit(seed, 2140 + (ulong)j));
                Rod(hook, tie, .008f, .01f, Rope, Finishes.RopeClad, 5);
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 tip = tie + new Vector3(k * .1f, -.36f - .064f * Cos(3 * j + 2 * k), .034f);
                    Branch(tie, tip, .106f, 4, j % 2 == 0 ? Moss : 0x73814d, (ulong)(167 + j * 7 + k), .58f);
                }
                Rod(tie - Y * .053f, tie - Y * .016f, .032f, .024f, Canvas, Finishes.RopeClad, 7);
            }

            // A full-size bell on the shop bracket carries the trade out
            // to the path, visible through the trees from a shallow angle.
            Vector3 bracket = new Vector3(1.64f, H.Lintel + .093f, H.Depth);
            Block(bracket - .443f * Y, .151f, 1.14f, .241f, Heart, Wood);
            Block(bracket + Z * .62f, .122f, .117f, 1.31f, Oak, Wood);
            Rod(bracket - Y * .547f, bracket + Z * .709f, .067f, .053f, Heart, Wood, 6);
            var grip = bracket + Z * 1.04f;
            Rod(grip, grip - .20f * Y, .021f, .02f, Iron, Metal, 7);
            Handbell(grip - .806f * Y, 2.1f);
            Block(new Vector3(1.73f, .825f, H.Depth + .158f), 1.48f, .109f, .27f, Cedar, Wood);
            Jar(new Vector3(1.67f, .882f, H.Depth + .168f), .31f, 0x924e30, Sail);
            Jar(new Vector3(2.017f, .882f, H.Depth + .16f), .255f, 0x597871, Cedar);
        }

        // This room has a single chimney of lit glass. Measure the same
        // vertices that the district lamp picker and offline viewer see.
        internal Lantern WorkLight()
        {
            Lantern light = default;
            foreach (var v in Vertices) if (v.Material == Glass) light.Extend(v.Position);
            return light;
        }

        void Handbell(Vector3 at, float scale)
        {
            float s = scale;
            Turned(at, 14, 0xb48740, Metal, (.097f * s, 0), (.102f * s, .012f * s),
                (.086f * s, .024f * s), (.066f * s, .067f * s), (.051f * s, .124f * s),
                (.033f * s, .141f * s), (.017f * s, .145f * s), (.016f * s, .119f * s),
                (.049f * s, .092f * s), (.072f * s, .019f * s), (.091f * s, 0), (.097f * s, 0));
            Rod(at + Y * (.138f * s), at + Y * (.288f * s), .022f * s, .015f * s, Heart, Wood, 8);
            Rod(at + Y * (.266f * s), at + Y * (.297f * s), .026f * s, .028f * s, Brass, Metal, 9);
            Rod(at + Y * (.044f * s), at + Y * (.13f * s), .007f * s, .008f * s, Iron, Metal, 6);
            Lump(at + Y * (.026f * s), new Vector3(.018f * s), Bronze, Metal, 7, 5);
        }
    }
}
