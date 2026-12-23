using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Furniture of a run. Every piece stands on its own origin and faces +Z,
    // inside the footprint that the plan keeps clear for it.
    internal sealed partial class Fittings
    {
        const byte Weave = 3;
        const byte Ashen = 4; // soot with ash on it, for the bed of a fire: Dress in LabyrinthBuilt.hlsl
        const uint Pale = 0x9a9682, Shade = 0x6f7468, Moss = 0x5d6f45, Bone = 0xcfc3a0, Char = 0x2a2523;
        const uint Flame = 0xffa63c, Ember = 0xff6a2a, Sail = 0xc9b78c, Slate = 0x4f5d63, Bronze = 0x9a6a34;
        const uint Canvas = 0xb9a067, Wine = 0x7a2f35, Sea = 0x2f6a70, Leaves = 0x4f7038;

        internal void Add(Fittings part, Matrix4x4 m)
        {
            int first = Vertices.Count;
            // Boards made one like the other come off different logs once laid.
            int log = (int)(Log(m.Translation) & 7);
            foreach (var v in part.Vertices)
            {
                var t = v.Turned(m);
                Vertices.Add(t.Material == Wood && t.Detail != 0 ? new Vertex(t.Position, t.Normal, t.Color, Wood, t.Detail, (byte)(t.Lean ^ log)) : t);
            }
            foreach (int i in part.Indices) Indices.Add(first + i);
        }

        void Add(Fittings part, Vector3 at, float yaw = 0, float pitch = 0, float roll = 0) =>
            Add(part, Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll) * Matrix4x4.CreateTranslation(at));

        public void Lay(Fittings part, Point at, float y, float yaw) => Add(part, new Vector3(at.X, y, at.Z), yaw);

        // Dressed stone. The bedding pattern comes from the shared glaze.
        void Masonry(Vector3 at, float width, float height, float depth, uint color, float chamfer = .03f, float batter = 0)
        {
            float w = width / 2, d = depth / 2, r = Min(chamfer, Min(w, d) * .48f);
            byte panel = (byte)(DistrictPanels.Stone | (int)Abs(at.X * 7 + at.Y * 5 + at.Z * 3) % 4 << 2);
            Vector3 Corner(int i, float s, float y) => at + Y * y + new Vector3(
                (i == 0 || i == 5 ? -w + r : i == 1 || i == 4 ? w - r : i < 4 ? w : -w) * s, 0,
                (i == 0 || i == 1 ? d : i == 2 || i == 7 ? d - r : i == 3 || i == 6 ? -d + r : -d) * s);
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                var a = Corner(i, 1, -height / 2); var b = Corner(j, 1, -height / 2);
                var c = Corner(j, 1 - batter, height / 2); var e = Corner(i, 1 - batter, height / 2);
                Face(a, b, c, color, Matte, e, panel);
                Face(at + Y * (height / 2), e, c, color, Matte);
                Face(at - Y * (height / 2), b, a, color, Matte);
            }
        }

        // A lumpy closed form for flesh, fruit and boulders. It is round, so
        // each corner faces the way the sides that meet in it do on average.
        // Rough stone and coal broke along their sides and keep most of each
        // edge, worn a little. Moss, turf and smoke are rough and soft.
        void Lump(Vector3 at, Vector3 size, uint color, byte kind = Matte, int sides = 9, int rings = 6, float rough = 0, ulong seed = 1,
                  float taper = 0, bool soft = false)
        {
            Vector3 On(int i, int j)
            {
                float a = 2 * PI * (i % sides) / sides, b = PI * j / rings;
                float bump = j == 0 || j == rings ? 1 : 1 + rough * (Rules.Unit(seed, (ulong)(j * 31 + i % sides)) - .5f);
                var p = new Vector3(Sin(b) * Sin(a), Cos(b), Sin(b) * Cos(a)) * bump;
                float lean = 1 + taper * p.Z;
                return at + new Vector3(p.X * size.X * lean, p.Y * size.Y * lean, p.Z * size.Z);
            }
            if (kind == Glass)
            {
                for (int j = 0; j < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = On(i, j), b = On(i + 1, j), c = On(i + 1, j + 1), e = On(i, j + 1);
                    if (j > 0) Face(a, e, b, color, kind);
                    if (j < rings - 1) Face(e, c, b, color, kind);
                }
                return;
            }
            // The two poles first, then ring after ring.
            var spots = new Vector3[2 + (rings - 1) * sides];
            var turns = new Vector3[spots.Length];
            int Id(int i, int j) => j == 0 ? 0 : j == rings ? 1 : 2 + (j - 1) * sides + i % sides;
            for (int j = 0; j <= rings; j++) for (int i = 0; i < (j == 0 || j == rings ? 1 : sides); i++) spots[Id(i, j)] = On(i, j);
            int first = Vertices.Count;
            bool broken = kind == Matte && rough > .14f && !soft;
            void Facet(int a, int b, int c)
            {
                var n = Vector3.Cross(spots[b] - spots[a], spots[c] - spots[a]);
                turns[a] += n; turns[b] += n; turns[c] += n;
                if (!broken) { Indices.Add(first + a); Indices.Add(first + b); Indices.Add(first + c); }
            }
            for (int j = 0; j < rings; j++)
            for (int i = 0; i < sides; i++)
            {
                int a = Id(i, j), b = Id(i + 1, j), c = Id(i + 1, j + 1), e = Id(i, j + 1);
                if (j > 0) Facet(a, e, b);
                if (j < rings - 1) Facet(e, c, b);
            }
            Vector3 Soft(int i) => turns[i].LengthSquared() < 1e-20f ? Y : Vector3.Normalize(turns[i]);
            void Chip(int a, int b, int c)
            {
                var n = Vector3.Cross(spots[b] - spots[a], spots[c] - spots[a]);
                if (n.LengthSquared() < 1e-20f) return;
                n = 1.5f * Vector3.Normalize(n);
                foreach (int k in new[] { a, b, c }) { Indices.Add(Vertices.Count); Vertices.Add(new Vertex(spots[k], Vector3.Normalize(Soft(k) + n), color, kind)); }
            }
            if (!broken) for (int i = 0; i < spots.Length; i++) Vertices.Add(new Vertex(spots[i], Soft(i), color, kind));
            for (int j = 0; broken && j < rings; j++)
            for (int i = 0; i < sides; i++)
            {
                if (j > 0) Chip(Id(i, j), Id(i, j + 1), Id(i + 1, j));
                if (j < rings - 1) Chip(Id(i, j + 1), Id(i + 1, j + 1), Id(i + 1, j));
            }
        }

        // The edge of a tongue of flame: how far up, how wide, how far aside.
        static readonly Vector3[] Tongue = { new Vector3(.10f, .62f, 0), new Vector3(.30f, 1, -.18f), new Vector3(.55f, .62f, -.24f), new Vector3(.78f, .26f, .06f) };

        void Fire(Vector3 at, float height, int tongues, float spread)
        {
            for (int i = 0; i < tongues; i++)
            {
                float a = 2 * PI * i / tongues, tall = height * (.62f + .38f * Rules.Unit(7, (ulong)i)), curl = i % 2 == 0 ? 1 : -1;
                Vector3 aside = new Vector3(Sin(a), 0, Cos(a)), side = new Vector3(Cos(a), 0, -Sin(a)) * (.15f * height);
                var root = at + aside * spread * (i % 2 == 0 ? .35f : 1);
                var tip = root + Y * tall - aside * (spread * .5f) + side * (.45f * curl);
                // A tongue bellies out low down, narrows and curls at the tip.
                // Both its edges are cool, its spine is hot from root to tip.
                int first = Vertices.Count;
                void Corner(Vector3 p, int corner) => Vertices.Add(new Vertex(p, aside, Flame, Glass, (byte)(DistrictPanels.Flame | corner)));
                Corner(root, 0); Corner(tip, 2);
                foreach (int s in Sides)
                    foreach (var e in Tongue)
                        Corner(root + Y * (tall * e.X) + side * (s * e.Y + curl * e.Z) + aside * (spread * (.35f * Sin(PI * e.X) - .5f * e.X * e.X)), s > 0 ? 1 : 3);
                for (int side_ = 0; side_ < 2; side_++)
                    for (int k = 0; k < 4; k++)
                    {
                        int b = first + 2 + side_ * 4 + k, c = k < 3 ? b + 1 : first + 1;
                        // To be seen from either side.
                        Indices.Add(first); Indices.Add(b); Indices.Add(c); Indices.Add(first); Indices.Add(c); Indices.Add(b);
                    }
            }
        }

        // Thrown on a wheel. A cloth or a slab of wood is tied over the mouth.
        void Jar(Vector3 at, float size, uint color, uint lid)
        {
            Turned(at, 12, color, Fired, (0, 0), (size * .27f, 0), (size * .31f, size * .05f), (size * .40f, size * .34f), (size * .425f, size * .58f), (size * .36f, size * .80f), (size * .23f, size * .95f), (size * .22f, size * 1.0f));
            Turned(at, 10, lid, Wood, (size * .19f, size * .985f), (size * .245f, size * .985f), (size * .25f, size * 1.06f), (size * .20f, size * 1.12f), (0, size * 1.125f));
        }

        void Awning(uint dye, float reach)
        {
            foreach (int s in Sides)
            {
                Rod(new Vector3(s * .95f, 0, -.55f), new Vector3(s * .95f, 2.42f, -.55f), .045f, .035f, Oak, Wood, 7);
                Rod(new Vector3(s * .95f, 0, reach), new Vector3(s * .95f, 2.02f, reach), .04f, .032f, Oak, Wood, 7);
            }
            // Tied at four posts, so the middle hangs. Sun has had most of the
            // dye, and rain has left the hem dark.
            const int folds = 8, down = 4;
            uint faded = Dye(dye, 0x9f9680, .42f);
            Vector3 On(float x, float t) => new Vector3(1.08f * x,
                2.44f - .42f * t - (1 - x * x) * (.15f * Sin(PI * t) + .06f * t) + .012f * Sin(PI * t) * Sin(8 * Abs(x) + 6 * t), -.62f + (reach + .76f) * t);
            for (int i = 0; i < folds; i++)
            foreach (int face in Sides)
            {
                float a = 2f * i / folds - 1, b = a + 1f / folds, c = a + 2f / folds, hem = .13f + .09f * Rules.Unit((ulong)i, dye);
                int first = Vertices.Count;
                for (int j = 0; j <= down + 1; j++)
                for (int k = 0; k < 3; k++)
                {
                    float x = k == 0 ? a : k == 1 ? b : c, t = Min(1, (float)j / down);
                    bool flap = j > down;
                    var n = Vector3.Normalize(Vector3.Cross(On(x, t + .02f) - On(x, t - .02f), On(x + .02f, t) - On(x - .02f, t)));
                    if (flap) n = Vector3.Normalize(Z + n * .2f);
                    float dirt = .08f + .2f * t * t + .18f * Rules.Unit((ulong)(i * 2 + k), 0x72756e73) * (1 - t) + (flap ? .22f : 0);
                    Vertices.Add(new Vertex(On(x, t) - (flap ? Y * (hem + (k == 1 ? .035f : 0)) : default), n * face, Dye(i % 2 == 0 ? faded : 0xb0a487, 0x3a332a, dirt), Weave));
                }
                for (int j = 0; j <= down; j++)
                for (int k = 0; k < 2; k++)
                {
                    int p = first + j * 3 + k, q = p + 1, r = q + 3, s = p + 3;
                    if (face > 0) { Indices.Add(p); Indices.Add(s); Indices.Add(r); Indices.Add(p); Indices.Add(r); Indices.Add(q); }
                    else { Indices.Add(p); Indices.Add(r); Indices.Add(s); Indices.Add(p); Indices.Add(q); Indices.Add(r); }
                }
            }
        }

        void Counter(uint top)
        {
            // Three planks wide. The front one has been leaned on for years.
            for (int i = 0; i < 3; i++)
                Block(new Vector3(.004f * (i - 1), .84f, .454f + .1665f * i), 1.72f - .012f * (i % 2), .07f, .164f, Dye(top, 0x4a3a2c, .10f * (2 - i)), Wood, .022f);
            foreach (int s in Sides) Block(new Vector3(s * .74f, .42f, .62f), .09f, .82f, .4f, Oak, Wood);
            // Nine boards as the saw left them, nailed to a rail above and below.
            const int boards = 9;
            float left = -.72f;
            for (int i = 0; i < boards; i++)
            {
                float luck = Rules.Unit(top, (ulong)i), wide = .16f + .034f * (i % 2 == 0 ? 1 : -1.25f) * (.55f + .45f * Rules.Unit(top, (ulong)(i / 2)));
                if (i == boards - 1) wide = .72f - left;
                Block(new Vector3(left + wide / 2, .4f + .008f * (luck - .5f), .8f - .005f * luck), wide - .006f, .72f - .022f * luck, .032f, Dye(Cedar, i % 3 == 0 ? Ash : Dark, .28f * luck), Wood, .006f);
                foreach (float y in new[] { .16f, .66f }) Rod(new Vector3(left + wide * (.3f + .4f * luck), y, .812f), new Vector3(left + wide * (.3f + .4f * luck), y, .8195f), .0065f, .0045f, Wrought, Metal, 5, false);
                left += wide;
            }
        }

        // Where somebody works. The person stands a little behind the origin.
        public static Fittings Stall(Person who)
        {
            var f = new Fittings();
            switch (who)
            {
                case Person.Smith:
                    f.Awning(0x3b4650, .85f);
                    f.Rod(new Vector3(-.42f, 0, .62f), new Vector3(-.42f, .5f, .62f), .25f, .23f, Oak, Wood, 10);
                    // The anvil: a broad foot, a waist and a bright face, with
                    // its horn to the forge.
                    f.Block(new Vector3(-.42f, .525f, .62f), .30f, .05f, .20f, Iron, Metal, .02f);
                    f.Bent(Iron, Metal, 8, .085f, .085f, new Vector3(-.42f, .54f, .62f), new Vector3(-.42f, .60f, .62f), new Vector3(-.42f, .64f, .62f));
                    f.Block(new Vector3(-.45f, .69f, .62f), .50f, .11f, .15f, Iron, Metal, .02f);
                    f.Block(new Vector3(-.45f, .7475f, .62f), .49f, .009f, .142f, 0x9aa0a2, Metal, .015f);
                    f.Bent(Iron, Metal, 10, .066f, .008f, new Vector3(-.21f, .685f, .62f), new Vector3(-.13f, .693f, .62f), new Vector3(-.05f, .708f, .62f), new Vector3(.02f, .722f, .62f), new Vector3(.08f, .731f, .62f));
                    f.Masonry(new Vector3(.62f, .4f, .4f), .66f, .8f, .66f, Shade);
                    // An iron hearth on the stone, where nothing grows, and a kerb that holds the coals in.
                    f.Block(new Vector3(.62f, .805f, .4f), .67f, .018f, .67f, 0x4a4643, Metal, .012f);
                    f.Strap(new Vector3(.62f, .79f, .4f), .305f, .075f, .045f, 0x5d5a54, 16);
                    f.Coals(new Vector3(.62f, .80f, .4f), .27f, 17, true, 3);
                    f.Fire(new Vector3(.62f, .86f, .4f), .2f, 5, .12f);
                    for (int i = 0; i < 3; i++)
                        f.Rod(new Vector3(-.7f + i * .2f, .1f, -.5f), new Vector3(-.78f + i * .2f, 1.75f, -.62f), .02f, .018f, Ash, Wood, 6);
                    f.Block(new Vector3(-.5f, 1.55f, -.56f), .3f, .2f, .02f, Bright, Metal);
                    f.Lump(new Vector3(-.38f, 1.78f, -.62f), new Vector3(.03f, .17f, .05f), Pale, Metal, 6, 4);
                    break;
                case Person.Healer:
                    f.Awning(0x5f7f62, .85f);
                    f.Counter(Ash);
                    for (int i = 0; i < 5; i++)
                        f.Jar(new Vector3(-.66f + i * .24f, .875f, .56f + .06f * (i % 2)), .17f + .05f * (i % 3),
                            i % 3 == 0 ? Jade : i % 3 == 1 ? 0x8a4b3au : 0xb79a58u, Oak);
                    // Rolled bandages.
                    for (int i = 0; i < 7; i++)
                    {
                        var roll = new Vector3(i < 4 ? .535f + .056f * i : .563f + .056f * (i - 4), i < 4 ? .918f : .964f, .60f + .008f * (i % 3 - 1));
                        f.Rod(roll - Z * .062f, roll + Z * .062f, .027f, .027f, Dye(Bone, 0x8f7f5c, .12f * (i % 3)), Weave, 10);
                        f.Rod(roll + Z * .0625f, roll + Z * .064f, .012f, .010f, 0x7d6f52, Weave, 8);
                    }
                    f.Rod(new Vector3(-.95f, 1.85f, .1f), new Vector3(.95f, 1.85f, .1f), .015f, .015f, Rope, Wood, 5);
                    // Tied at the stalks and hung to dry: sage, lavender, yarrow,
                    // rosemary, peppers and barley. Each has its leaves and its heads.
                    var herbs = new (uint Leaf, uint Head, Vector3 Size)[]
                    {
                        (0x4f8f2c, 0x3f7c22, new Vector3(.013f, .028f, .013f)), (0x587a34, 0x7e4cc0, new Vector3(.011f, .036f, .011f)), (0x5d7a2c, 0xe0a818, new Vector3(.027f, .011f, .027f)),
                        (0x2a6038, 0x255432, new Vector3(.009f, .040f, .009f)), (0x466a20, 0xc02c14, new Vector3(.014f, .046f, .014f)), (0xb0903c, 0xcf9f38, new Vector3(.010f, .044f, .010f))
                    };
                    for (int i = 0; i < 6; i++)
                    {
                        // Nobody hangs them before their own face.
                        var tie = new Vector3(i < 3 ? -.80f + i * .24f : .32f + (i - 3) * .24f, 1.80f, .1f);
                        f.Rod(tie - Y * .012f, tie + Y * .05f, .013f, .009f, Rope, Weave, 6);
                        for (int k = 0; k < 9; k++)
                        {
                            float a = 2.4f * k + i, luck = Rules.Unit((ulong)i, (ulong)k), r = .066f * Sqrt((k + .5f) / 9);
                            var tip = tie + new Vector3(Sin(a) * r, -.21f - .09f * luck, Cos(a) * r);
                            f.Rod(tip, tie, .003f, .003f, Dye(herbs[i].Leaf, 0x5a4a28, .5f), Weave, 4, false, false);
                            for (int j = 0; j < 3; j++)
                                f.Leaf(Vector3.Lerp(tie, tip, .34f + .22f * j), new Vector3(Sin(a + 2.1f * j), -1.2f, Cos(a + 2.1f * j)), .050f + .025f * luck, herbs[i].Leaf, Rules.Unit((ulong)(i * 9 + k), (ulong)(j + 3)));
                            f.Lump(tip, herbs[i].Size, Dye(herbs[i].Head, 0x4a3a20, .25f * luck), Weave, 6, 4);
                        }
                    }
                    break;
                case Person.Builder:
                    f.Awning(0xa8713a, .85f);
                    f.Counter(Cedar);
                    f.Block(new Vector3(0, .93f, .6f), 1.5f, .05f, .16f, Ash, Wood);
                    f.Block(new Vector3(.1f, .98f, .66f), 1.3f, .05f, .14f, Oak, Wood);
                    f.Coil(new Vector3(.86f, 1.5f, -.5f), .17f, 3);
                    for (int i = 0; i < 4; i++)
                        f.Block(new Vector3(-.8f + i * .1f, .95f, -.66f), .08f, 1.9f, .05f, i % 2 == 0 ? Ash : Cedar, Wood);
                    break;
                case Person.Keeper:
                    f.Awning(Wine, .85f);
                    f.Counter(Oak);
                    for (int i = 0; i < 4; i++)
                    {
                        var at = new Vector3(-.55f + i * .26f, .875f, .7f - .1f * (i % 2));
                        f.Mug(at, i % 2 == 1, i switch { 0 => 2.6f, 1 => .4f, 2 => 5.9f, _ => 3.4f });
                    }
                    // A board and a knife. The bread on it is a scan, see Props.
                    f.Block(new Vector3(.52f, .885f, .54f), .42f, .02f, .30f, Ash, Wood, .005f);
                    var knife = new Fittings();
                    knife.Rod(new Vector3(-.11f, 0, 0), default, .011f, .009f, Oak, Wood, 6);
                    knife.Block(new Vector3(.075f, -.002f, 0), .15f, .003f, .024f, Bright, Metal, 0);
                    f.Add(knife, new Vector3(.43f, .906f, .435f), .24f);
                    f.Saucer(new Vector3(.05f, .875f, .46f));
                    f.Candle(new Vector3(.05f, .883f, .46f), .152f);
                    // The sign of the house: two boards in a frame, and a mug.
                    // It hangs from an iron arm on the post, under the hem of the
                    // awning and beside whoever serves.
                    var sign = new Fittings();
                    foreach (int s in Sides)
                    {
                        sign.Block(new Vector3(0, 1.88f + s * .068f, .95f), .68f, .134f, .026f, Dye(Sea, 0x24484c, .2f + .2f * s), Wood, .004f);
                        sign.Block(new Vector3(s * .345f, 1.88f, .95f), .035f, .3f, .04f, Oak, Wood, .008f);
                        sign.Block(new Vector3(0, 1.88f + s * .138f, .95f), .66f, .026f, .04f, Oak, Wood, .008f);
                        sign.Bent(Wrought, Metal, 5, .006f, .006f, new Vector3(s * .25f, 2.03f, .95f), new Vector3(s * .262f, 2.05f, .95f), new Vector3(s * .25f, 2.075f, .95f), new Vector3(s * .238f, 2.05f, .95f), new Vector3(s * .25f, 2.03f, .95f));
                        sign.Rod(new Vector3(s * .25f, 2.065f, .95f), new Vector3(s * .25f, 2.223f, .95f), .0055f, .0055f, Wrought, Metal, 5);
                    }
                    // Carved and painted, so that it shows in the shade as well.
                    var mug = new Fittings();
                    mug.Turned(default, 12, 0xe0a22c, Fired, (0, 0), (.062f, 0), (.066f, .010f), (.058f, .022f), (.056f, .104f), (.062f, .120f), (.056f, .126f), (0, .126f));
                    mug.Bent(0xc98a1e, Fired, 6, .010f, .008f, new Vector3(.055f, .10f, .002f), new Vector3(.091f, .102f, .002f), new Vector3(.103f, .072f, .002f), new Vector3(.091f, .036f, .002f), new Vector3(.055f, .032f, .002f));
                    foreach (int s in new[] { -1, 0, 1 }) mug.Lump(new Vector3(s * .034f, .132f + .008f * (1 - s * s), .002f), new Vector3(.030f, .022f, .024f), 0xf2ead2, Fired, 8, 5);
                    sign.Add(mug, new Vector3(-.02f, 1.777f, .965f), 0, 0, 0, 1.38f);
                    f.Add(sign, new Vector3(.575f, -.13f, -.005f), 0, 0, 0, .9f);
                    f.Rod(new Vector3(.93f, 1.87f, .85f), new Vector3(.31f, 1.87f, .85f), .013f, .010f, Wrought, Metal, 6);
                    f.Lump(new Vector3(.305f, 1.87f, .85f), new Vector3(.017f, .017f, .017f), Wrought, Metal, 7, 5);
                    f.Bent(Wrought, Metal, 6, .010f, .008f, new Vector3(.922f, 1.74f, .85f), new Vector3(.905f, 1.80f, .85f), new Vector3(.88f, 1.845f, .85f), new Vector3(.84f, 1.867f, .85f));
                    break;
                case Person.Peddler:
                case Person.Quint:
                    f.Block(new Vector3(.55f, .5f, -.05f), .62f, .55f, .5f, Cedar, Wood, .03f);
                    f.Sack(new Vector3(.5f, .77f, -.05f), .24f, Canvas);
                    f.Sack(new Vector3(.72f, .0f, .4f), .2f, Wine);
                    foreach (int s in Sides) f.Rod(new Vector3(.55f + s * .36f, .25f, -.05f), new Vector3(.55f + s * .42f, .25f, -.05f), .25f, .25f, Oak, Wood, 12);
                    f.Rod(new Vector3(.86f, 0, -.35f), new Vector3(.86f, 2.0f, -.35f), .025f, .02f, Oak, Wood, 6);
                    f.Rod(new Vector3(.86f, 1.96f, -.37f), new Vector3(.86f, 2.0f, -.12f), .014f, .012f, Iron, Metal, 6);
                    f.Lamp(new Vector3(.86f, 1.65f, -.14f), 1);
                    break;
                case Person.Tobin:
                    for (int i = 0; i < 5; i++)
                        f.Add(Sheet((ulong)i), new Vector3(-.35f + .22f * i, .012f + .003f * i, .35f + .13f * (i % 2)), i * 1.3f);
                    f.Candle(new Vector3(.45f, 0, .2f), .09f);
                    f.Sack(new Vector3(-.5f, 0, -.05f), .2f, Canvas);
                    break;
                case Person.Ansel:
                    f.Candle(new Vector3(.4f, 0, .25f), .3f);
                    f.Candle(new Vector3(.5f, 0, .1f), .2f);
                    f.Candle(new Vector3(-.45f, 0, .2f), .24f);
                    break;
                case >= Person.Una and <= Person.Esker: f.MazeStand(who); break;
                default: f.Stand(who); break;
            }
            return f;
        }

        static Fittings Sheet(ulong seed)
        {
            var f = new Fittings();
            f.Face(new Vector3(-.11f, 0, .15f), new Vector3(.11f, 0, .15f), new Vector3(.11f, 0, -.15f), 0xe2d4a4, Matte, new Vector3(-.11f, 0, -.15f));
            for (int i = 0; i < 4; i++)
            {
                float z = -.1f + i * .06f, x = .09f * Rules.Unit(seed, (ulong)i);
                f.Face(new Vector3(-.08f, .002f, z + .006f), new Vector3(x, .002f, z + .006f), new Vector3(x, .002f, z - .006f), Char, Matte, new Vector3(-.08f, .002f, z - .006f));
            }
            return f;
        }

        void Coil(Vector3 at, float radius, int turns)
        {
            int first = Vertices.Count;
            for (int t = 0; t < turns; t++) Hoop(at + new Vector3(.004f * (t % 3 - 1), t * .034f, .005f * (t % 2)), radius - .012f * (t % 2), .018f, Rope, Weave);
            Laid(first);
        }

        void Lamp(Vector3 at, float size, bool bail = false)
        {
            // A foot, four stays, a chimney with a cap on it and a ring to carry.
            Turned(at, 12, Iron, Metal, (0, 0), (.072f * size, 0), (.076f * size, .008f * size), (.070f * size, .020f * size), (.050f * size, .032f * size), (0, .032f * size));
            Rod(at + Y * .03f * size, at + Y * .17f * size, .045f * size, .05f * size, 0xffc766, Glass, 10, false, false);
            for (int i = 0; i < 4; i++)
            {
                float a = PI / 4 + i * PI / 2;
                var side = new Vector3(Sin(a), 0, Cos(a)) * (.065f * size);
                Rod(at + side + Y * .015f * size, at + side * .96f + Y * .19f * size, .0062f * size, .0062f * size, Iron, Metal, 5, false, false);
            }
            Turned(at, 12, Iron, Metal, (0, .168f * size), (.074f * size, .172f * size), (.082f * size, .184f * size), (.078f * size, .194f * size), (.050f * size, .222f * size), (.030f * size, .236f * size), (.030f * size, .262f * size), (.038f * size, .268f * size), (.016f * size, .284f * size), (0, .286f * size));
            // One that is carried has a bail as wide as four fingers.
            if (bail)
                Bent(Brass, Metal, 5, .0045f * size, .0045f * size, at + new Vector3(-.034f, .256f, 0) * size, at + new Vector3(-.048f, .284f, 0) * size, at + new Vector3(-.047f, .318f, 0) * size, at + new Vector3(-.036f, .331f, 0) * size,
                    at + new Vector3(.036f, .331f, 0) * size, at + new Vector3(.047f, .318f, 0) * size, at + new Vector3(.048f, .284f, 0) * size, at + new Vector3(.034f, .256f, 0) * size);
            else Bent(Brass, Metal, 5, .0055f * size, .0055f * size, at + new Vector3(-.004f, .280f, 0) * size, at + new Vector3(-.026f, .300f, 0) * size, at + new Vector3(-.020f, .326f, 0) * size, at + new Vector3(0, .334f, 0) * size,
                at + new Vector3(.020f, .326f, 0) * size, at + new Vector3(.026f, .300f, 0) * size, at + new Vector3(.004f, .280f, 0) * size);
        }

        // A wave, a crown, an eye and a flame, cut flat and painted. The
        // same four marks appear on pillars, murals and the coffer.
        void Symbol(int kind, Vector3 at, Vector3 right, float size, uint paint)
        {
            var normal = Vector3.Cross(right, Y) * -1;
            normal = Vector3.Normalize(normal);
            at += normal * .012f;
            void Stroke(float x0, float y0, float x1, float y1, float wide)
            {
                var a = at + (right * x0 + Y * y0) * size; var b = at + (right * x1 + Y * y1) * size;
                var along = Vector3.Normalize(b - a);
                var off = Vector3.Cross(normal, along) * (wide * size * .5f);
                a -= along * wide * size * .3f; b += along * wide * size * .3f;
                Face(a - off, b - off, b + off, paint, Matte, a + off);
            }
            switch (kind)
            {
                case 0:
                    for (int row = -1; row <= 1; row++)
                    for (int i = 0; i < 6; i++)
                        Stroke(-.75f + i * .25f, row * .42f + (i % 2 == 0 ? -.12f : .12f), -.5f + i * .25f, row * .42f + (i % 2 == 0 ? .12f : -.12f), .13f);
                    break;
                case 1:
                    Stroke(-.7f, -.5f, .7f, -.5f, .2f); Stroke(-.7f, -.5f, -.8f, .5f, .16f); Stroke(.7f, -.5f, .8f, .5f, .16f);
                    Stroke(-.8f, .5f, -.38f, -.08f, .14f); Stroke(-.38f, -.08f, 0, .72f, .14f);
                    Stroke(.8f, .5f, .38f, -.08f, .14f); Stroke(.38f, -.08f, 0, .72f, .14f);
                    break;
                case 2:
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Stroke(-.85f, 0, -.42f, s * .4f, .13f); Stroke(-.42f, s * .4f, .42f, s * .4f, .13f); Stroke(.42f, s * .4f, .85f, 0, .13f);
                    }
                    Stroke(-.12f, 0, .12f, 0, .42f);
                    break;
                default:
                    Stroke(0, .85f, -.45f, .1f, .15f); Stroke(-.45f, .1f, -.35f, -.55f, .15f); Stroke(-.35f, -.55f, .35f, -.55f, .15f);
                    Stroke(.35f, -.55f, .45f, .1f, .15f); Stroke(.45f, .1f, .16f, .3f, .13f); Stroke(.16f, .3f, 0, .85f, .15f);
                    Stroke(0, -.38f, 0, .02f, .16f);
                    break;
            }
        }

        // One pillar, one symbol a side. A quarter turn shows the next one.
        public static Fittings Pillar()
        {
            var f = new Fittings();
            f.Masonry(Y * .62f, .56f, .74f, .56f, Pale, .02f);
            f.Masonry(Y * 1.03f, .64f, .1f, .64f, Shade, .04f);
            f.Lump(Y * 1.12f, new Vector3(.2f, .12f, .2f), Bronze, Metal, 10, 6);
            for (int i = 0; i < 4; i++)
            {
                // Facing +Z shows 0. A turn of -90 degrees brings up +X.
                float a = i * PI / 2;
                var normal = new Vector3(Sin(a), 0, Cos(a));
                var right = new Vector3(Cos(a), 0, -Sin(a));
                f.Symbol(i, normal * .28f + Y * .62f, right, .2f, i == 0 ? 0x2f7f8cu : i == 1 ? 0xc79a34u : i == 2 ? 0xe4dcc0u : 0xb7492eu);
            }
            return f;
        }

        public static Fittings PillarFoot()
        {
            var f = new Fittings();
            f.Masonry(Y * .1f, .8f, .2f, .8f, Shade, .05f);
            f.Rod(Y * .2f, Y * .26f, .26f, .24f, Bronze, Metal, 14);
            return f;
        }

        public static Fittings Bell(int size, bool lit)
        {
            var f = new Fittings();
            float r = .2f - .028f * size, hang = 1.62f;
            foreach (int s in Sides) f.Rod(new Vector3(s * .27f, 0, 0), new Vector3(s * .24f, 1.84f, 0), .045f, .035f, Oak, Wood, 7);
            f.Block(Y * 1.86f, .72f, .1f, .12f, Oak, Wood);
            uint metal = lit ? 0xffd27au : Bronze;
            byte kind = lit ? Glass : Metal;
            float drop = 1.9f * r;
            f.Rod(Y * (hang - drop), Y * (hang - drop * .82f), r * 1.12f, r * .92f, metal, kind, 14);
            f.Rod(Y * (hang - drop * .82f), Y * (hang - drop * .2f), r * .92f, r * .62f, metal, kind, 14);
            f.Rod(Y * (hang - drop * .2f), Y * hang, r * .62f, r * .22f, metal, kind, 14);
            f.Rod(Y * hang, Y * 1.82f, .018f, .018f, Iron, Metal, 5);
            f.Lump(Y * (hang - drop * 1.02f), new Vector3(.035f, .05f, .035f), Iron, Metal, 7, 5);
            // One knot for the largest, four for the smallest.
            for (int i = 0; i <= size; i++) f.Lump(new Vector3(0, 1.86f, .08f) + X * (.09f * (i - size * .5f)), new Vector3(.028f, .028f, .02f), Bright, Metal, 6, 4);
            return f;
        }

        public static Fittings Chime()
        {
            var f = new Fittings();
            f.Masonry(Y * .3f, .7f, .6f, .5f, Shade, .04f);
            f.Block(Y * .72f, .62f, .24f, .4f, Cedar, Wood, .02f);
            for (int i = 0; i < 4; i++)
                f.Rod(new Vector3(-.21f + i * .14f, .84f, 0), new Vector3(-.21f + i * .14f, 1.36f - .1f * i, 0), .035f, .035f, Bronze, Metal, 8);
            f.Rod(new Vector3(.31f, .72f, .05f), new Vector3(.42f, .72f, .05f), .018f, .018f, Iron, Metal, 6);
            f.Rod(new Vector3(.42f, .72f, .05f), new Vector3(.42f, .86f, .05f), .014f, .014f, Iron, Metal, 6);
            return f;
        }

        // Body and lid apart. The lid turns about its back edge.
        public static Fittings Casket(SpotKind kind, bool lid)
        {
            var f = new Fittings();
            const float w = .92f, d = .56f;
            bool carved = kind is SpotKind.RuneCoffer or SpotKind.Prize, iron = kind == SpotKind.KeyCoffer, bronze = kind == SpotKind.BellCoffer;
            uint side = carved ? Pale : iron ? 0x3b474fu : bronze ? Bronze : Cedar, trim = carved ? Shade : iron ? 0x6b7a80u : Bright;
            byte make = carved ? Matte : iron || bronze ? Metal : Wood;
            if (!lid)
            {
                f.Block(Y * .05f, w, .1f, d, side, make, .02f);
                foreach (int s in Sides)
                {
                    f.Block(new Vector3(0, .28f, s * (d / 2 - .03f)), w, .36f, .06f, side, make, .01f);
                    f.Block(new Vector3(s * (w / 2 - .03f), .28f, 0), .06f, .36f, d - .1f, side, make, .01f);
                    f.Block(new Vector3(s * .3f, .27f, d / 2 + .005f), .07f, .4f, .02f, trim, carved ? Matte : Metal);
                }
                f.Block(Y * .13f, w - .1f, .02f, d - .1f, Char, Weave);
                if (carved) for (int i = 0; i < 3; i++) f.Rod(new Vector3(-.12f + .12f * i, .3f, d / 2), new Vector3(-.12f + .12f * i, .3f, d / 2 + .03f), .035f, .03f, Bronze, Metal, 8);
                else f.Block(new Vector3(0, .36f, d / 2 + .02f), .14f, .16f, .04f, iron ? 0x20282cu : trim, Metal);
                return f;
            }
            const int staves = 6;
            for (int i = 0; i < staves; i++)
            {
                float a = PI * i / staves, b = PI * (i + 1) / staves;
                Vector3 Rim(float t, float x) => new Vector3(x, .2f * Sin(t), d / 2 + d / 2 * Cos(t));
                Face(f, Rim(a, -w / 2), Rim(a, w / 2), Rim(b, w / 2), Rim(b, -w / 2), side, make);
                foreach (int s in Sides)
                {
                    var hub = new Vector3(s * w / 2, 0, d / 2);
                    if (s > 0) f.Face(hub, Rim(b, w / 2), Rim(a, w / 2), side, make); else f.Face(hub, Rim(a, -w / 2), Rim(b, -w / 2), side, make);
                    float x = s * .3f;
                    Vector3 Strap(float t, float o) => new Vector3(x + o, .212f * Sin(t), d / 2 + (d / 2 + .012f) * Cos(t));
                    Face(f, Strap(a, -.035f), Strap(a, .035f), Strap(b, .035f), Strap(b, -.035f), trim, carved ? Matte : Metal);
                }
            }
            f.Face(new Vector3(-w / 2, 0, 0), new Vector3(w / 2, 0, 0), new Vector3(w / 2, 0, d), Char, Matte, new Vector3(-w / 2, 0, d));
            return f;

            static void Face(Fittings f, Vector3 a, Vector3 b, Vector3 c, Vector3 e, uint color, byte kind) => f.Face(a, b, c, color, kind, e);
        }
        public const float CasketRim = .46f, CasketBack = -.28f;

        // What HuntScene leaves alone: drawn with its puzzle or its court, and
        // by Props, MazePieces or IslandPieces. All others have a shape here.
        public static bool Elsewhere(SpotKind kind) =>
            kind is SpotKind.Part or SpotKind.Riddle or SpotKind.Brazier or SpotKind.Grave or SpotKind.Barrel or SpotKind.Ladder or SpotKind.Swing or
                SpotKind.Place or SpotKind.Errand or SpotKind.Lore or SpotKind.Pool or SpotKind.Blind;

        // A fire laid on open ground leans with it, or one side of its bed would
        // lie in the grass. A floor above the ground is level.
        public static Quaternion Lie(IIsland island, in Spot spot)
        {
            const float far = .45f, most = .36f; // boards over a slope are the steepest
            var (at, y) = (spot.At, spot.Y);
            float Rise(float x, float z) => island.Sample(at + new Point(x, z)).Y - y;
            if (Abs(Rise(0, 0)) > .02f) return Quaternion.Identity;
            float Slope(float ahead, float behind) => Max(-most, Min(most, (ahead - behind) / (2 * far)));
            var up = Vector3.Normalize(new Vector3(-Slope(Rise(far, 0), Rise(-far, 0)), 1, -Slope(Rise(0, far), Rise(0, -far))));
            return Quaternion.Normalize(new Quaternion(up.Z, 0, -up.X, 1 + up.Y));
        }

        public static Fittings Prop(SpotKind kind, int arg, RunPlan plan)
        {
            var f = new Fittings();
            switch (kind)
            {
                case SpotKind.Barrel:
                    f.Rod(Y * .0f, Y * .4f, .27f, .33f, Cedar, Wood, 14);
                    f.Rod(Y * .4f, Y * .8f, .33f, .27f, Cedar, Wood, 14);
                    f.Band(.12f, .29f, .014f, Iron, 16); f.Band(.4f, .33f, .014f, Iron, 16); f.Band(.7f, .29f, .014f, Iron, 16);
                    f.Sack(new Vector3(.05f, .74f, 0), .12f, Canvas);
                    break;
                case SpotKind.Board:
                    foreach (int s in Sides) f.Rod(new Vector3(s * .62f, 0, 0), new Vector3(s * .62f, 1.95f, 0), .05f, .045f, Oak, Wood, 7);
                    for (int i = 0; i < 4; i++) f.Block(new Vector3(0, .95f + i * .22f, .03f), 1.2f, .2f, .04f, i % 2 == 0 ? Cedar : Ash, Wood);
                    for (int i = 0; i < 4; i++)
                        f.Add(Sheet((ulong)i + 9), new Vector3(-.4f + i * .27f, 1.3f + .13f * (i % 2), .058f), 0, PI / 2, .08f * (i - 1.5f));
                    f.Block(new Vector3(0, 2, 0), 1.5f, .06f, .3f, Oak, Wood);
                    break;
                case SpotKind.Tablet:
                {
                    var slab = new Fittings();
                    slab.Masonry(Y * .52f, .78f, 1.04f, .16f, Pale, .05f, .08f);
                    for (int i = 0; i < 6; i++) slab.Block(new Vector3(-.02f + .04f * (i % 3 - 1), .85f - i * .12f, .083f - i * .0005f), .5f - .06f * (i % 3), .028f, .012f, Shade, Matte, .002f);
                    f.Add(slab, new Vector3(0, .02f, -.05f), .05f, -.13f, .06f);
                    f.Lump(new Vector3(.38f, .06f, .12f), new Vector3(.16f, .1f, .13f), Shade, Matte, 7, 5, .3f);
                    f.Lump(new Vector3(-.36f, .04f, .1f), new Vector3(.1f, .06f, .12f), Moss, Matte, 7, 5, .3f, 5);
                    break;
                }
                case SpotKind.Mural:
                    f.Masonry(Y * .16f, 1.12f, .32f, .5f, Shade, .06f);
                    f.Masonry(Y * 1.2f, .96f, 1.8f, .26f, 0xb0a88e, .05f, .06f);
                    f.Masonry(Y * 2.16f, 1.12f, .14f, .4f, Shade, .05f);
                    if (arg == 1) for (int i = 0; i < 3; i++) f.Symbol(plan.Rune(i), new Vector3(0, 1.78f - i * .54f, .126f - i * -.004f), X, .2f, 0x8e3b2a);
                    else
                    {
                        // A crowned figure with his hands down, and what is offered to him.
                        f.Symbol(0, new Vector3(0, .62f, .135f), X, .34f, 0x2f6a78);
                        f.Symbol(1, new Vector3(-.2f, 1.86f, .128f), X, .13f, 0xc0912f);
                        f.Block(new Vector3(-.2f, 1.42f, .128f), .17f, .62f, .014f, 0x3a4c56, Matte, .004f);
                        f.Block(new Vector3(.24f, 1.25f, .13f), .12f, .4f, .014f, 0x8e3b2a, Matte, .004f);
                        if (plan.Bane == Ware.Firepot) f.Symbol(3, new Vector3(.2f, 1.62f, .128f), X, .12f, 0xc9562a);
                        else if (plan.Bane == Ware.Salt) for (int i = 0; i < 7; i++) f.Block(new Vector3(.12f + .035f * i, 1.56f + .05f * (i * 3 % 4), .128f), .022f, .022f, .014f, 0xf2ecd6, Matte, .002f);
                        else { f.Rod(new Vector3(.2f, 1.55f, .13f), new Vector3(.2f, 1.7f, .13f), .07f, .03f, 0xc0912f, Matte, 10); }
                    }
                    break;
                case SpotKind.Fallen:
                    // A hunter who sat down to rest. A hat, a cloak, a pack.
                    f.Lump(new Vector3(0, .24f, -.12f), new Vector3(.3f, .26f, .24f), arg == 0 ? 0x6d5a3cu : arg == 1 ? 0x4c5b46u : 0x54465cu, Weave, 9, 6, .2f, 4);
                    f.Lump(new Vector3(-.02f, .5f, -.16f), new Vector3(.23f, .2f, .17f), arg == 0 ? 0x6d5a3cu : arg == 1 ? 0x4c5b46u : 0x54465cu, Weave, 9, 6, .15f, 6);
                    f.Lump(new Vector3(-.03f, .7f, -.08f), new Vector3(.1f, .12f, .1f), Bone, Matte, 8, 6);
                    f.Rod(new Vector3(-.03f, .75f, -.1f), new Vector3(-.03f, .77f, -.07f), .23f, .2f, 0x3a3029, Weave, 12);
                    f.Rod(new Vector3(-.03f, .77f, -.08f), new Vector3(-.04f, .9f, -.11f), .12f, .07f, 0x3a3029, Weave, 10);
                    foreach (int s in Sides)
                    {
                        f.Rod(new Vector3(s * .12f, .13f, 0), new Vector3(s * .17f, .1f, .46f), .075f, .055f, 0x463a30, Weave, 7);
                        f.Lump(new Vector3(s * .18f, .1f, .52f), new Vector3(.055f, .09f, .1f), Char, Matte, 7, 5);
                    }
                    f.Sack(new Vector3(.36f, 0, .06f), .16f, Canvas);
                    break;
                case SpotKind.Herb:
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 2.4f, r = .05f + .018f * i, tall = .3f - .015f * i;
                        var root = new Vector3(Sin(a) * r, 0, Cos(a) * r);
                        var tip = root * 2.1f + Y * tall;
                        f.Rod(root, tip, .008f, .005f, 0x6d8a63, Matte, 4);
                        var side = new Vector3(Cos(a), 0, -Sin(a)) * .055f;
                        var mid = tip - Y * .06f;
                        f.Face(mid - Y * .07f, mid + side, tip + Y * .03f, 0xd9e6d2, Matte, mid - side);
                        f.Face(mid - Y * .07f, mid - side, tip + Y * .03f, 0xb9d0bd, Matte, mid + side);
                        if (i % 3 == 0) f.Lump(tip + Y * .05f, new Vector3(.028f, .02f, .028f), 0xf4f0d8, Glass, 6, 4);
                    }
                    break;
                case SpotKind.Shrine:
                    f.Masonry(Y * .13f, 1.5f, .26f, 1.2f, Shade, .08f);
                    f.Masonry(new Vector3(0, .62f, -.1f), .78f, .72f, .6f, Pale, .04f, .1f);
                    f.Masonry(new Vector3(0, 1.02f, -.1f), .94f, .1f, .74f, Shade, .04f);
                    f.Rod(new Vector3(0, 1.07f, .02f), new Vector3(0, 1.15f, .02f), .1f, .2f, Bronze, Metal, 14);
                    f.Rod(new Vector3(0, 1.13f, .02f), new Vector3(0, 1.135f, .02f), .17f, .17f, 0x274a50, Metal, 14);
                    foreach (int s in Sides)
                    {
                        f.Masonry(new Vector3(s * .6f, 1.05f, -.38f), .2f, 1.6f, .2f, Pale, .03f);
                        f.Candle(new Vector3(s * .33f, 1.07f, .1f), .14f + .03f * s);
                    }
                    f.Masonry(new Vector3(0, 1.94f, -.34f), 1.62f, .18f, .46f, Pale, .05f);
                    f.Masonry(new Vector3(0, 2.1f, -.34f), 1.1f, .16f, .38f, Shade, .06f, .4f);
                    f.Symbol(2, new Vector3(0, .66f, .2f), X, .18f, 0x2f7f8c);
                    break;
                case SpotKind.Hearth:
                    for (int i = 0; i < 9; i++)
                    {
                        float a = 2 * PI * i / 9;
                        f.Lump(new Vector3(Sin(a) * .56f, .09f, Cos(a) * .56f), new Vector3(.17f, .14f, .16f), i % 2 == 0 ? Shade : Pale, Matte, 7, 5, .25f, (ulong)i);
                    }
                    // Burnt ground. Drawn as iron, or moss would grow under the fire.
                    // It ends under the ring, and small stones wedged into the gaps hide its edge.
                    int bed = f.Vertices.Count;
                    f.Lump(Y * .026f, new Vector3(.56f, .036f, .56f), Soot, Metal, 26, 4, .06f, 3);
                    for (int i = bed; i < f.Vertices.Count; i++) { var v = f.Vertices[i]; f.Vertices[i] = new Vertex(v.Position, v.Normal, v.Color, v.Material, Ashen, v.Lean); }
                    for (int i = 0; i < 9; i++) f.Lump(f.Out(2 * PI * (i + .5f) / 9, .57f, .03f), new Vector3(.08f, .066f + .004f * (i % 4), .075f), i % 3 == 0 ? Pale : Shade, Matte, 6, 4, .3f, 80 + (ulong)i);
                    for (int i = 0; i < 11; i++)
                        f.Lump(f.Out(2.4f * i + 1, .30f + .017f * i, .055f), new Vector3(.032f - .001f * i, .018f, .025f), i % 2 == 0 ? Char : Soot, Metal, 6, 4, .4f, 60 + (ulong)i);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = 2 * PI * i / 5 + .3f;
                        f.Rod(new Vector3(Sin(a) * .42f, .05f, Cos(a) * .42f), new Vector3(-Sin(a) * .05f, .36f, -Cos(a) * .05f), .055f, .045f, i % 2 == 0 ? Heart : Char, Wood, 7);
                    }
                    // The ring thaws on the side of the fire, and keeps its snow on the other.
                    f.Warm(0, v => v.Material == Matte ? (.66f - Sqrt(v.Position.X * v.Position.X + v.Position.Z * v.Position.Z)) / .28f : 1);
                    break;
                case SpotKind.Hold:
                    for (int i = 0; i < 12; i++)
                    {
                        float y = .4f + i * .36f;
                        foreach (int s in Sides) f.Rod(new Vector3(s * .19f, y, .96f), new Vector3(s * .19f, y, .8f), .014f, .014f, Iron, Metal, 5);
                        f.Rod(new Vector3(-.2f, y, .8f), new Vector3(.2f, y, .8f), .016f, .016f, 0x6b4a36, Metal, 6);
                    }
                    break;
                case SpotKind.Camp:
                    f.Bedding(default, new Vector3(-.31f, .1f, -.55f), Wine);
                    f.Lump(new Vector3(0, .14f, -.42f), new Vector3(.24f, .065f, .12f), Sail, Weave, 12, 7);
                    f.Sack(new Vector3(.36f, 0, .32f), .19f, Canvas);
                    f.Coil(new Vector3(-.36f, .03f, .34f), .14f, 3);
                    f.Lamp(new Vector3(.38f, 0, -.2f), .9f);
                    break;
                case SpotKind.Hut: f.Hut(); break;
                case SpotKind.Wreck:
                    for (int i = 0; i < 5; i++)
                    {
                        float z = -1.15f + i * .52f, wide = 1 - .1f * i * i * .35f;
                        foreach (int s in Sides)
                        {
                            f.Rod(new Vector3(0, .1f, z), new Vector3(s * .72f * wide, .34f, z), .06f, .05f, Heart, Wood, 6);
                            if (i != 3 || s < 0) f.Rod(new Vector3(s * .72f * wide, .34f, z), new Vector3(s * .98f * wide, 1.05f - .12f * i, z + .08f), .05f, .035f, Heart, Wood, 6);
                        }
                    }
                    f.Rod(new Vector3(0, .1f, -1.4f), new Vector3(0, .12f, 1.2f), .09f, .07f, Dark, Wood, 7);
                    for (int i = 0; i < 4; i++)
                        f.Add(Plank(2.1f - .3f * i), new Vector3(-.62f - .09f * i, .3f + .17f * i, -.2f - .1f * i), 0, .02f * i, 1.05f);
                    f.Add(Plank(1.2f), new Vector3(.7f, .32f, -.5f), .1f, 0, -1);
                    f.Sack(new Vector3(.2f, .12f, .4f), .22f, Canvas);
                    f.Block(new Vector3(-.2f, .3f, -.3f), .44f, .32f, .36f, Cedar, Wood);
                    break;
                case SpotKind.HollowTree: f.Hollow(); break;
                case SpotKind.Cairn:
                    for (int i = 0; i < 26; i++)
                    {
                        float t = i / 26f, a = i * 2.4f, r = .88f * (1 - t);
                        f.Lump(new Vector3(Sin(a) * r, .12f + 1.35f * t, Cos(a) * r), new Vector3(.32f - .16f * t, .19f - .06f * t, .28f - .13f * t),
                            i % 3 == 0 ? Shade : i % 3 == 1 ? Pale : 0x7d8474u, Matte, 7, 5, .25f, (ulong)i);
                    }
                    f.Rod(new Vector3(.1f, .9f, 0), new Vector3(.24f, 2.35f, -.1f), .024f, .02f, Ash, Wood, 6);
                    f.Face(new Vector3(.23f, 2.2f, -.09f), new Vector3(.23f, 1.88f, -.09f), new Vector3(.72f, 1.98f, -.05f), Wine, Weave);
                    f.Face(new Vector3(.23f, 1.88f, -.09f), new Vector3(.23f, 2.2f, -.09f), new Vector3(.72f, 1.98f, -.05f), Wine, Weave);
                    break;
            }
            return f;
        }

        static Fittings Plank(float length)
        {
            var f = new Fittings();
            f.Block(default, .19f, .035f, length, Heart, Wood);
            return f;
        }

        public static Fittings HungRope()
        {
            var f = new Fittings();
            for (int i = 0; i < 14; i++)
            {
                float y = .2f + i * .33f;
                f.Rod(new Vector3(.03f * Sin(i), y, .72f), new Vector3(.03f * Sin(i + 1), y + .33f, .72f), .022f, .022f, Rope, Wood, 6);
                f.Lump(new Vector3(.03f * Sin(i), y, .72f), new Vector3(.045f, .035f, .045f), Rope, Wood, 6, 4);
            }
            return f;
        }


        void Hut()
        {
            const int sides = 12;
            const float r = 1.42f, wall = 1.75f;
            Vector3 At(int i, float radius, float y) { float a = 2 * PI * (i + .5f) / sides; return new Vector3(Sin(a) * radius, y, Cos(a) * radius); }
            for (int i = 0; i < sides; i++)
            {
                bool door = i == sides - 1;
                var a = At(i, r, 0); var b = At(i + 1, r, 0); var c = At(i + 1, r * .97f, wall); var d = At(i, r * .97f, wall);
                if (!door) Face(a, b, c, 0xa9926a, Matte, d, DistrictPanels.Plaster);
                Rod(a, d, .07f, .06f, Heart, Wood, 6);
                Vector3 e = At(i, 1.86f, wall - .22f), g = At(i + 1, 1.86f, wall - .22f), top = new Vector3(.12f, 3.35f, -.1f);
                Vector3 m = Vector3.Lerp(e, top, .55f) - Y * .1f, n = Vector3.Lerp(g, top, .55f) - Y * .1f;
                uint thatch = i % 2 == 0 ? 0x8a7a48u : 0x7a6b3eu;
                Face(e, g, n, thatch, ReedClad, m); Face(m, n, top, thatch, ReedClad);
                Face(g, e, At(i, r * .9f, wall), 0x4c4128, Weave, At(i + 1, r * .9f, wall));
                if (i == 1 || i == 9)
                {
                    var mid = (a + b) * .5f + Y * 1.05f; var out1 = Vector3.Normalize(new Vector3(mid.X, 0, mid.Z)) * .012f; var along = Vector3.Normalize(b - a);
                    Face(mid + out1 - along * .16f - Y * .16f, mid + out1 + along * .16f - Y * .16f, mid + out1 + along * .16f + Y * .16f, 0xffc766, Glass, mid + out1 - along * .16f + Y * .16f);
                }
            }
            // A dark doorway with a curtain half across it.
            Vector3 p = At(sides - 1, r * .93f, 0), q = At(0, r * .93f, 0);
            Face(p, q, q + Y * wall, 0x1a1512, Matte, p + Y * wall);
            var step = (q - p) * .45f;
            Face(p + Y * .1f + Z * .04f, p + step + Y * .06f + Z * .05f, p + step + Y * wall + Z * .04f, Wine, Weave, p + Y * wall + Z * .04f);
            for (int i = 0; i < 4; i++) Lump(new Vector3(-.95f + .1f * i, .72f + .24f * i, 1.22f), new Vector3(.05f, .1f, .04f), i % 2 == 0 ? Leaves : 0x9a5a3au, Weave, 6, 4);
            Rod(new Vector3(.8f, 0, 1.3f), new Vector3(.8f, .3f, 1.3f), .2f, .26f, Iron, Metal, 10);
        }

        void Hollow()
        {
            const int sides = 14, rows = 7;
            Vector3 At(int i, int j)
            {
                float a = 2 * PI * i / sides, t = j / (float)rows;
                float r = (1.18f - .42f * t + .5f * MathF.Pow(1 - t, 5)) * (1 + .1f * Sin(3 * a + t * 2));
                float top = j == rows ? 1.1f * Rules.Unit(5, (ulong)(i % sides)) : 0;
                return new Vector3(Sin(a) * r, t * 4.1f + top, Cos(a) * r - .1f);
            }
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < sides; i++)
            {
                if ((i == 0 || i == sides - 1) && j < 3) continue; // the way in
                Face(At(i, j), At(i + 1, j), At(i + 1, j + 1), (i + j) % 3 == 0 ? 0x5a4431u : 0x6b5139u, Wood, At(i, j + 1));
                Face(At(i + 1, j), At(i, j), At(i, j + 1), 0x3a2a1e, Wood, At(i + 1, j + 1));
            }
            for (int i = 0; i < 6; i++)
            {
                float a = 2 * PI * i / 6 + .5f;
                Rod(new Vector3(Sin(a) * 1.1f, .35f, Cos(a) * 1.1f - .1f), new Vector3(Sin(a) * 1.9f, -.05f, Cos(a) * 1.9f - .1f), .26f, .1f, 0x5a4431, Wood, 7);
                // Shelves of fungus, rooted in the bark at their own height.
                float y = .5f + .35f * i, t = y / 4.1f, b = a + .4f;
                float r = (1.18f - .42f * t + .5f * MathF.Pow(1 - t, 5)) * (1 + .1f * Sin(3 * b + t * 2));
                if (y > 1.9f || Cos(b) < .8f) Lump(new Vector3(Sin(b) * r, y, Cos(b) * r - .1f), new Vector3(.2f, .05f, .2f), 0xc7a066, Matte, 8, 4);
            }
            Rod(new Vector3(.5f, 3.4f, -.2f), new Vector3(1.8f, 4.7f, -.5f), .24f, .07f, 0x5a4431, Wood, 7);
            Rod(new Vector3(-.4f, 3.1f, -.4f), new Vector3(-1.6f, 3.9f, -.9f), .2f, .06f, 0x5a4431, Wood, 7);
            Sack(new Vector3(.1f, 0, .1f), .24f, Canvas);
        }

        // Teeth and the plate they come through.
        public static Fittings SpikePlate()
        {
            var f = new Fittings();
            f.Block(Y * .012f, 2 * Spikes.Half, .03f, 2 * Spikes.Depth, 0x3d4a50, Metal, .05f);
            for (int i = 0; i < 6; i++) for (int j = 0; j < 4; j++)
                f.Rod(new Vector3(-1.1f + i * .44f, .026f, -.66f + j * .44f), new Vector3(-1.1f + i * .44f, .03f, -.66f + j * .44f), .06f, .06f, Char, Matte, 7);
            return f;
        }

        public static Fittings SpikeTeeth()
        {
            var f = new Fittings();
            for (int i = 0; i < 6; i++) for (int j = 0; j < 4; j++)
                f.Rod(new Vector3(-1.1f + i * .44f, -.9f, -.66f + j * .44f), new Vector3(-1.1f + i * .44f, 0, -.66f + j * .44f), .045f, .004f, i % 2 == j % 2 ? 0x8d999cu : 0x6f5a4au, Metal, 6);
            return f;
        }

        // A stretch of old wall across a passage, broken in the falling.
        public static Fittings Rubble(ulong seed)
        {
            var f = new Fittings();
            int n = 0;
            for (int row = 0; row < 7; row++)
            {
                float y = row * .52f, x = -Fall.Half - .2f + .4f * Rules.Unit(seed, (ulong)row);
                while (x < Fall.Half)
                {
                    ++n;
                    float w = .7f + .6f * Rules.Unit(seed, (ulong)(n * 7)), jag = Rules.Unit(seed, (ulong)(n * 7 + 1));
                    if (row < 5 || jag > (row - 4) * .36f)
                    {
                        var stone = new Fittings();
                        stone.Masonry(default, w - .02f, .5f, .84f + .22f * jag, jag > .66f ? Pale : jag > .33f ? Shade : 0x7d8474u, .05f);
                        f.Add(stone, new Vector3(x + w / 2, y + .26f, .16f * (jag - .5f)), .12f * (jag - .5f), 0, .05f * (jag - .5f));
                    }
                    x += w;
                }
            }
            for (int i = 0; i < 16; i++)
            {
                float a = Rules.Unit(seed, (ulong)(i + 900)), b = Rules.Unit(seed, (ulong)(i + 950));
                f.Lump(new Vector3(-Fall.Half + a * 2 * Fall.Half, .14f, (b > .5f ? 1 : -1) * (.6f + .5f * b)), new Vector3(.3f, .2f, .26f) * (.6f + .7f * b), i % 2 == 0 ? Shade : Pale, Matte, 7, 5, .3f, (ulong)i);
            }
            return f;
        }

        // A leaning stake with a rag on it, where a faint way leaves the road,
        // and the flat stones somebody once laid along it.
        public static Fittings Stake()
        {
            var f = new Fittings();
            f.Rod(-Y * .1f, new Vector3(.1f, 1.25f, .04f), .045f, .035f, 0x6e5a40, Wood, 6);
            f.Face(new Vector3(.09f, 1.2f, .05f), new Vector3(.08f, .98f, .05f), new Vector3(.4f, .96f, .1f), Wine, Weave);
            f.Face(new Vector3(.08f, .98f, .05f), new Vector3(.09f, 1.2f, .05f), new Vector3(.4f, .96f, .1f), Wine, Weave);
            return f;
        }
        public static Fittings Flagstone(int kind)
        {
            var f = new Fittings();
            f.Lump(Y * .01f, new Vector3(.28f + .05f * kind, .055f, .23f), kind == 1 ? Shade : Pale, Matte, 7, 4, .22f, (ulong)kind + 3);
            return f;
        }

        // Weapons share the spear's grip: +Z runs out through the closed fist.
        public static Fittings Weapon(Ware ware)
        {
            if (ware == Ware.Spear) return Spear();
            var f = new Fittings();
            switch (ware)
            {
                case Ware.Axe:
                    f.Rod(-Z * .12f, Z * .62f, .021f, .019f, Ash, Wood);
                    f.Rod(-Z * .06f, Z * .1f, .026f, .026f, Dark, Matte);
                    f.Block(Z * .56f, .042f, .05f, .09f, Iron, Metal);
                    foreach (int s in Sides) f.Blade(Z * .56f, Y * s, .115f, .075f, .03f);
                    break;
                case Ware.Maul:
                    f.Rod(-Z * .14f, Z * .66f, .024f, .022f, Heart, Wood);
                    f.Rod(-Z * .06f, Z * .12f, .029f, .029f, Dark, Matte);
                    f.Rod(Z * .62f - Y * .115f, Z * .62f + Y * .115f, .058f, .058f, 0x56646a, Metal, 8);
                    foreach (int s in Sides) f.Rod(Z * .62f + Y * (s * .115f), Z * .62f + Y * (s * .14f), .064f, .054f, Iron, Metal, 8);
                    f.Rod(Z * .54f, Z * .7f, .034f, .034f, Brass, Metal, 8);
                    break;
                case Ware.Count: // the rivals' cudgel
                    f.Rod(-Z * .1f, Z * .3f, .02f, .026f, Oak, Wood);
                    f.Rod(Z * .3f, Z * .56f, .026f, .05f, Oak, Wood);
                    f.Rod(Z * .46f, Z * .5f, .052f, .054f, Iron, Metal);
                    break;
                case Ware.Cutlass: case Ware.Billhook: f.Hooked(ware); break;
                default:
                    f.Rod(-Z * .07f, Z * .06f, .02f, .019f, Dark, Wood);
                    f.Rod(Z * .06f, Z * .075f, .032f, .03f, Brass, Metal);
                    f.Face(Z * .07f + Y * .021f + X * .004f, Z * .07f - Y * .018f + X * .004f, Z * .25f - Y * .008f, 0xb9c4c2, Metal, Z * .2f + Y * .02f);
                    f.Face(Z * .07f - Y * .018f - X * .004f, Z * .07f + Y * .021f - X * .004f, Z * .2f + Y * .02f, 0x93a3a5, Metal, Z * .25f - Y * .008f);
                    break;
            }
            return f;
        }

        void Blade(Vector3 root, Vector3 way, float reach, float half, float thick)
        {
            Vector3 a = root - Z * .04f, b = root + Z * .04f, c = root + way * reach + Z * half, d = root + way * reach - Z * half, e = root + way * (reach + .03f);
            foreach (int s in Sides)
            {
                var off = X * (s * thick * .5f);
                bool flip = (s > 0) == (way.Y > 0);
                void Tri(Vector3 p, Vector3 q, Vector3 r, uint color) { if (flip) Face(p, q, r, color, Metal); else Face(p, r, q, color, Metal); }
                Tri(a + off, c, b + off, 0x73979b); Tri(a + off, d, c, 0x73979b); Tri(d, e, c, 0xd9dcc6);
            }
        }

        // What lies on the ground, by what it is good for.
        public static Fittings Pile(Ware ware)
        {
            var f = new Fittings();
            if (Wares.IsWeapon(ware)) { f.Add(Weapon(ware), new Vector3(0, .05f, -.3f), .4f); return f; }
            switch (ware)
            {
                case Ware.Bandage: f.Rod(new Vector3(-.09f, .07f, 0), new Vector3(.09f, .07f, 0), .07f, .07f, 0xe8dcc0, Weave, 10); break;
                case Ware.Tonic: f.Jar(default, .22f, Jade, Oak); break;
                case Ware.Flask: f.Jar(default, .24f, 0xb7862e, Dark); break;
                case Ware.Firepot: f.Jar(default, .2f, 0x9a4a2c, Char); f.Fire(Y * .22f, .07f, 3, .01f); break;
                case Ware.Bread: f.Lump(Y * .07f, new Vector3(.15f, .08f, .1f), 0xc08848, Matte, 9, 5); break;
                case Ware.Handbell: f.Rod(default, Y * .1f, .07f, .035f, Bronze, Metal, 12); f.Rod(Y * .1f, Y * .2f, .014f, .018f, Dark, Wood, 6); break;
                case Ware.Rope: f.Coil(Y * .02f, .14f, 3); break;
                case Ware.Jerkin: case Ware.Mail: f.Lump(Y * .1f, new Vector3(.26f, .11f, .22f), ware == Ware.Mail ? 0x7a868au : 0x6b4a30u, ware == Ware.Mail ? Metal : Weave, 9, 5, .2f); break;
                default: if (!f.Keepsake(ware)) f.Sack(default, .15f, Canvas); break;
            }
            return f;
        }

        public static Fittings Thrown(int kind)
        {
            var f = new Fittings();
            if (kind == 1) { f.Lump(default, new Vector3(.09f, .09f, .09f), 0xffb04a, Glass, 8, 6, .3f); f.Fire(-Z * .02f, .2f, 4, .05f); }
            else if (kind == 2) { f.Jar(-Y * .09f, .2f, 0x9a4a2c, Char); f.Fire(Y * .12f, .12f, 4, .02f); }
            else if (kind == 4) f.Jar(-Y * .09f, .19f, 0x4b5458, 0xb9b6a8);
            else f.Sack(-Y * .08f, .1f, 0xe2dcc6);
            return f;
        }

        public static Fittings HandLamp() { var f = new Fittings(); f.Lamp(-Y * .33f, 1, true); return f; }

        // Where the light of one stands. At the glass it would only graze whoever
        // is at `at` and leave the chest and sleeves black, and burn the ground
        // white. So it stands a forearm higher and a little ahead, where it falls
        // on their front, and no farther out than the lamp, or a wall would hide it.
        public static Vector3 Flames(in Matrix4x4 lamp, Point at, float y)
        {
            var flame = Vector3.Transform(-Y * .23f, lamp);
            var aside = new Point(flame.X - at.X, flame.Z - at.Z);
            var way = (aside + new Point(lamp.M31, lamp.M33) * .08f).Unit * Max(.5f, aside.Length + .1f);
            return new Vector3(at.X + way.X, Max(flame.Y + .35f, y + .65f), at.Z + way.Z);
        }
    }
}
