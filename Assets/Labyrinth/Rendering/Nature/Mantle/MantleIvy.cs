using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // How climbers do in one kind of court.
    internal struct IvyLook
    {
        public Vector3 Old, Young;     // dyes over the scanned leaf
        public int Plants;             // that have found a foothold under one wall
        public float Vigour;           // metres the strongest shoot can manage
        public float Curtains;         // share of the top that growth hangs from
        public float Bare, Lost;       // dead twigs among the leaves, leaves gone
        public int Roots;              // of trees, that came over the wall
        public int Ferns;              // small ones that root in the joints
    }

    // One face of a wall and everything that keeps growth off it.
    internal sealed class WallFace
    {
        public Vector3 Foot, Along, Out;   // foot in the plane of the box, at height zero
        public float Half, Top;
        public float Lean;                 // how much farther out it stands at the ground than at the top
        public readonly float[] Ground = new float[13];
        public readonly List<(float X0, float Y0, float X1, float Y1)> Keep = new List<(float, float, float, float)>();
        // What stands in front of it and hides whatever climbs behind.
        public readonly List<Mantle.HedgeBox> Hedges = new List<Mantle.HedgeBox>();
        // Whoever goes through the opening beside it brushes this end.
        public bool PassLeft, PassRight;
        public ulong Seed;

        public Mantle Beyond;
        Stonework.Crown bearing;
        Point direction;
        float datum;

        // A curtain hangs from the course at its root. The other end
        // can stand several metres higher on the same wall.
        public void Bearing(in Stonework.Crown crown, Point along, float floor)
        {
            bearing = crown;
            direction = along;
            datum = floor;
            Top = crown.Head(crown.Bed.Center) - floor;
        }

        public float Head(float x) => bearing.Stepped
            ? bearing.Head(bearing.Bed.Center + direction * x) - datum : Top;

        public float GroundAt(float x)
        {
            float t = Rules.Clamp((x / Half + 1) * .5f, 0, 1) * (Ground.Length - 1);
            int i = Math.Min(Ground.Length - 2, (int)t);
            return Ground[i] + (Ground[i + 1] - Ground[i]) * (t - i);
        }

        public Vector3 At(float x, float y, float z) => Foot + Along * x + Mantle.Up * y + Out * (z + Leans(x, y));

        float Leans(float x, float y)
        {
            if (Lean == 0) return 0;
            float ground = GroundAt(x);
            return Lean * Rules.Clamp((Top - y) / Max(.01f, Top - ground), 0, 1);
        }

        public bool Free(float x, float y)
        {
            if (Abs(x) > Half || y > Head(x) + .2f) return false;
            foreach (var k in Keep) if (x > k.X0 && x < k.X1 && y > k.Y0 && y < k.Y1) return false;
            float high = y - GroundAt(x);
            // Hands and shoulders polish the corner of a passage.
            return !(high > .45f && high < 2 && (PassLeft && x < 1.1f - Half || PassRight && x > Half - 1.1f));
        }
    }

    internal sealed partial class Mantle
    {
        // Stones stand up to ten centimetres behind the box and never before
        // it. Old leaves lie in the joints, new ones stand off.
        const float Joint = -.05f;
        const float Grain = .3f;

        struct Shoot { public float X, Y, Way, Left, Girth; public int Order; public bool Falls; }

        static readonly Stack<Shoot> shoots = new Stack<Shoot>();
        static readonly List<Vector3> stem = new List<Vector3>();
        static byte[] crowd = new byte[0];
        static bool[] laid = new bool[0], crowned = new bool[0];
        // The broad sprays of one wall: where they lie and what they are made of.
        static readonly List<(int Cell, int Corner, int Corners, int Face, int Faces)> sprays = new List<(int, int, int, int, int)>();
        static readonly List<(int, int, int, int)> shaded = new List<(int, int, int, int)>();

        static bool Hidden(WallFace face, Vector3 at)
        {
            foreach (var hedge in face.Hedges) if (Within(hedge, at)) return true;
            return false;
        }

        // Takes the last card back if all of it lies inside a hedge.
        void Unseen(int corners, int faces, WallFace face)
        {
            if (face.Hedges.Count == 0) return;
            for (int i = corners; i < Corners.Count; i++) if (!Hidden(face, Corners[i].Position)) return;
            Corners.RemoveRange(corners, Corners.Count - corners);
            Faces.RemoveRange(faces, Faces.Count - faces);
        }

        // Climbers find their way up a face as they do outdoors: towards the
        // light, round what is in the way and thinner the farther they get.
        // They all begin in the ground.
        internal static void Climb(Mantle solid, Mantle cards, Mantle fine, WallFace face, in IvyLook look)
        {
            var luck = new Luck(face.Seed);
            float low = float.MaxValue;
            foreach (float g in face.Ground) low = Min(low, g);
            int wide = (int)Ceiling(2 * face.Half / Grain) + 1, tall = Math.Max(1, (int)Ceiling((face.Top + 1 - low) / Grain) + 1);
            if (crowd.Length < wide * tall) crowd = new byte[wide * tall];
            Array.Clear(crowd, 0, wide * tall);
            if (laid.Length < wide * tall) laid = new bool[wide * tall];
            Array.Clear(laid, 0, wide * tall);
            if (crowned.Length < wide) crowned = new bool[wide];
            Array.Clear(crowned, 0, wide);
            shoots.Clear(); sprays.Clear(); shaded.Clear(); silhouettes.Clear();
            // Sound leaves close over the wood sooner than sick ones.
            float covered = look.Bare + look.Lost > .3f ? 1 : .6f;
            for (int k = 0; k < look.Plants; k++)
            {
                float x = (2 * luck.Roll() - 1) * (face.Half - .3f);
                shoots.Push(new Shoot { X = x, Y = face.GroundAt(x) - .1f, Way = luck.Bell() * .5f, Left = look.Vigour * luck.Between(.55f, 1.15f), Girth = luck.Between(.014f, .034f) });
            }
            // What came over from the other side hangs down on this one.
            for (float x = -face.Half; x < face.Half; x += .7f)
                if (Field(new Vector3(x * .45f, 0, 3), (uint)face.Seed) < look.Curtains)
                {
                    Spill(cards, face, x, look, ref luck);
                    float start = Rules.Clamp(x + luck.Bell() * .4f, -face.Half, face.Half);
                    shoots.Push(new Shoot { X = start, Y = face.Head(start) + .02f, Way = PI, Left = luck.Between(.5f, 1) * luck.Between(.8f, 4.2f), Girth = .008f, Order = 2, Falls = true });
                }

            int turns = 0;
            while (shoots.Count > 0 && turns < 4000)
            {
                var s = shoots.Pop();
                stem.Clear();
                bool trunk = s.Order == 0, bark = s.Girth > .009f && s.Order < 2;
                float run = 0;
                int knots = 0;
                if (bark) stem.Add(face.At(s.X, s.Y, Joint + .02f));
                while (s.Left > 0 && ++turns < 4000)
                {
                    if (s.Falls) s.Way += (PI - s.Way) * .35f + luck.Bell() * .35f;
                    else s.Way += luck.Bell() * .55f - s.Way * .14f;
                    float x = s.X + Sin(s.Way) * Grain, y = s.Y + Cos(s.Way) * Grain;
                    if (!face.Free(x, y))
                    {
                        bool through = false;
                        for (int k = 0; k < 4 && !through; k++)
                        {
                            float other = s.Way + (k % 2 == 0 ? 1 : -1) * (k < 2 ? .8f : 1.5f);
                            float ox = s.X + Sin(other) * Grain, oy = s.Y + Cos(other) * Grain;
                            if (!face.Free(ox, oy)) continue;
                            x = ox; y = oy; s.Way = other; through = true;
                        }
                        if (!through) break;
                    }
                    if (!s.Falls && y > face.Head(x) - .12f)
                    {
                        int corner = cards.Corners.Count, first = cards.Faces.Count;
                        Crown(cards, fine, face, x, look, ref luck);
                        // There is room for one bush on a metre of coping. Whoever
                        // comes up later grows on through it and hangs down.
                        ref bool full = ref crowned[Math.Min(wide - 1, (int)((x + face.Half) / Grain)) / 4];
                        if (full) shaded.Add((corner, cards.Corners.Count - corner, first, cards.Faces.Count - first));
                        full = true;
                        break;
                    }
                    if (s.Falls && y < face.GroundAt(x) + .5f) break;
                    s.X = x; s.Y = y; s.Left -= Grain; run += Grain;
                    int column = Math.Min(wide - 1, (int)((x + face.Half) / Grain)), row = Math.Max(0, Math.Min(tall - 1, (int)((y - low) / Grain)));
                    ref byte seen = ref crowd[column + wide * row];
                    if (seen > 0) s.Left -= Grain * 1.5f;
                    // Farther up the leaves cover the wood.
                    if (bark && run < (trunk ? 4.5f : 1.3f) && (++knots & 1) == 0)
                    {
                        var knot = face.At(x, y, Joint + .03f + .02f * luck.Roll());
                        if (run < (trunk ? 4.5f : 1.3f) * covered) stem.Add(knot);
                    }
                    // Old wood close to the root has dropped its leaves.
                    bool leafy = !trunk || run > .7f || luck.Roll() < .3f;
                    if (leafy && seen < 2)
                    {
                        // One broad spray covers two steps each way.
                        int cell = column / 2 + wide * (row / 2);
                        ref bool under = ref laid[cell];
                        int corner = cards.Corners.Count, first = cards.Faces.Count;
                        Cover(cards, fine, face, s, look, !under, ref luck);
                        if (cards.Corners.Count > corner && !s.Falls) sprays.Add((cell, corner, cards.Corners.Count - corner, first, cards.Faces.Count - first));
                        under = true; seen++;
                    }
                    if (s.Order < 3 && !s.Falls && luck.Roll() < (s.Order == 0 ? .36f : .2f))
                        shoots.Push(new Shoot { X = x, Y = y, Way = s.Way + (luck.Roll() < .5f ? -1 : 1) * luck.Between(.5f, 1.35f), Left = s.Left * luck.Between(.35f, .7f), Girth = s.Girth * .55f, Order = s.Order + 1 });
                }
                if (stem.Count > 1)
                    solid.Tube(stem, s.Girth * 1.25f, s.Girth * .4f, s.Girth > .02f ? 4 : 3, Skin.Oak, new Sprig(new Vector3(1.15f, .98f, .82f), .55f, luck.Roll()), face);
            }
            // Leaves share out the light. A spray that has others on three sides
            // never opens, and those reach over its place. So however much grows
            // on a wall, it costs no more than one closed cover.
            foreach (var spray in sprays)
            {
                int x = spray.Cell % wide, y = spray.Cell / wide, near = 0;
                if ((x + y & 1) == 0) continue;
                if (x > 0 && laid[spray.Cell - 1]) near++;
                if (x + 1 < wide && laid[spray.Cell + 1]) near++;
                if (y > 0 && laid[spray.Cell - wide]) near++;
                if (y + 1 < tall && laid[spray.Cell + wide]) near++;
                if (near >= 3) shaded.Add((spray.Corner, spray.Corners, spray.Face, spray.Faces));
            }
            shaded.Sort();
            if (face.Beyond != null) cards.Outside(face.Beyond);
            cards.Drop(shaded);
        }

        internal static Sprig Leafy(in IvyLook look, Vector3 at, float height, ref Luck luck, bool young)
        {
            // It stands in cushions a foot across, with dusk between them. That is
            // light it does not get, and no darker leaf. Counted in both, it left
            // whole sprays black where no sun came to them. An open wall still sees
            // half the sky.
            float broad = Field(at * .5f, 71), cushion = Rules.Clamp(1.6f * Field(at * 2.7f, 73) - .3f, 0, 1);
            float t = Rules.Clamp(.02f + .5f * broad + .22f * cushion + (young ? .35f : 0) + .25f * luck.Bell(), 0, 1);
            var s = new Sprig(Vector3.Lerp(look.Old, look.Young, t) * (luck.Between(.85f, 1.12f) * (.92f + .12f * cushion)),
                Rules.Clamp(.44f + .05f * height + .26f * cushion + (young ? .2f : 0), 0, 1), luck.Roll());
            s.Lost = look.Lost;
            return s;
        }

        // At distance only the broad, living sprays survive as masses.
        // Remember the leaf, then discard those under other growth before
        // making the simple outline. Never take another draw for the far cut.
        static readonly List<(int At, int Edge, Sprig Leaf)> silhouettes = new List<(int, int, Sprig)>();

        void Spray(WallFace wall, int cell, Vector3 root, Vector3 along, Vector3 across, Vector3 facing,
                   float size, float swell, Sprig leaf, bool overhead)
        {
            int start = Corners.Count;
            ref readonly var c = ref Leaves.At(cell);
            bool distant = wall.Beyond != null && wall.Hedges.Count == 0 && c.Kind == LeafKind.Ivy &&
                leaf.Reach == Far && c.Width * size >= Grain * 2;
            if (distant) leaf.Reach = 0;  // visible until the bed changes over
            Card(cell, root, along, across, facing, size, swell, leaf, overhead);
            if (distant) silhouettes.Add((start, Corners.Count - 4, leaf));
        }

        void Outside(Mantle distant)
        {
            int discard = 0, page = Leaves.At(Leaves.Find("clipped")).Slice;
            foreach (var (start, edge, leaf) in silhouettes)
            {
                while (discard < shaded.Count && start >= shaded[discard].Item1 + shaded[discard].Item2) ++discard;
                if (discard < shaded.Count && start >= shaded[discard].Item1) continue;
                // A square ivy card has four edge corners, after its
                // optional raised centre. Stay within that silhouette.
                var low = Corners[edge].Position;
                var wide = Corners[edge + 1].Position - low;
                var high = Corners[edge + 3].Position - low;
                var normal = Corners[start].Facing;
                int i = distant.Corners.Count;
                float w = wide.Length(), h = high.Length();
                void Rim(float x, float y) => distant.Corner(low + wide * x + high * y,
                    normal, page, x * w, y * h, leaf);
                Rim(.5f, 0); Rim(1, .5f); Rim(.5f, 1); Rim(0, .5f);
                distant.Face(i, i + 1, i + 2); distant.Face(i + 2, i + 3, i);
            }
        }

        // Leaves along a third of a metre of shoot: a broad spray of old ones
        // flat on the stone and, close to, young ones standing off it.
        static void Cover(Mantle cards, Mantle fine, WallFace face, in Shoot s, in IvyLook look, bool bare, ref Luck luck)
        {
            float height = s.Y - face.GroundAt(s.X);
            var (first, count) = Leaves.Of(LeafKind.Ivy);
            void Put(Mantle to, float size, float lean, float off, float stray, bool young, ref Luck roll, in Shoot at, in IvyLook k)
            {
                float way = at.Way + stray, slip = at.Falls ? .05f : .12f;
                var along = Vector3.Normalize(face.Along * Sin(way) + Up * Cos(way) + face.Out * lean);
                // Each spray turns its own way to the light. One edge comes off
                // the stone, which is all there is to see along a wall.
                float turned = roll.Bell() * (height < 3.2f ? .85f : .35f);
                var root = face.At(at.X + roll.Bell() * slip, at.Y + roll.Bell() * slip, off + Abs(turned) * .11f * size) - along * (.35f * size * .7f);
                var across = Vector3.Normalize(Vector3.Cross(along, face.Out + face.Along * turned));
                var facing = Vector3.Normalize(face.Out + Up * .28f + face.Along * (.8f * turned) + along * .12f);
                var leaf = Leafy(k, root, height, ref roll, young);
                leaf.Sway = at.Falls ? .7f : young ? .35f : .12f;
                bool dead = roll.Roll() < k.Bare;
                if (young) leaf.Reach = roll.Between(20, 36);
                if (dead) { leaf.Lost = 0; leaf.Dye = new Vector3(1.05f, 1, .95f) * roll.Between(.8f, 1.2f); }
                int corners = to.Corners.Count, faces = to.Faces.Count;
                to.Spray(face, dead ? Leaves.Pick(LeafKind.Twig, (uint)(leaf.Draw * 4096)) : first + roll.Pick(count), root, along, across, facing, dead ? size * .9f : size, young || dead ? 0 : .07f * size, leaf, height > 2.4f);
                to.Unseen(corners, faces, face);
            }
            // Leaves are broad on old wood, and small towards the tip of a shoot.
            float tip = Min(1, .55f + .4f * s.Left), broad = luck.Roll();
            if (bare) Put(cards, s.Falls ? luck.Between(.6f, .95f) * Min(1, .5f + .3f * s.Left) : (.82f + 1.0f * broad * broad) * tip, s.Falls ? .10f : .07f, s.Falls ? .05f : Joint, luck.Bell() * .5f, false, ref luck, s, look);
            // Nobody gets within arm's length of what grows higher up.
            if (height > 5) return;
            if (luck.Roll() < .8f)
                Put(fine, luck.Between(.38f, .92f) * tip, luck.Between(.14f, .42f), luck.Between(-.01f, .05f), luck.Bell() * 1.1f, true, ref luck, s, look);
        }

        // A cushion lies over the coping where a curtain hangs from it. The edge
        // of the coping has broken away, so it is rooted well behind.
        static void Spill(Mantle cards, WallFace face, float x, in IvyLook look, ref Luck luck)
        {
            var (first, count) = Leaves.Of(LeafKind.Ivy);
            for (int k = luck.Roll() < .3f ? 0 : 1; k < 2; k++)
            {
                float at = Rules.Clamp(x + luck.Bell() * .5f, -face.Half, face.Half);
                var root = face.At(at, face.Head(at) - .06f, luck.Between(-.7f, -.35f));
                var along = Vector3.Normalize(face.Out + Up * luck.Between(-.05f, .35f) + face.Along * (luck.Bell() * .9f));
                var across = Vector3.Normalize(Vector3.Cross(along, Up));
                var leaf = Leafy(look, root, 5, ref luck, k == 0);
                leaf.Sway = .3f;
                cards.Spray(face, luck.Roll() < look.Bare ? Leaves.Pick(LeafKind.Twig, (uint)k) : first + luck.Pick(count), root, along, across,
                    Vector3.Normalize(Up + face.Out * .4f), luck.Between(.8f, 1.15f), .1f, leaf, face.Head(at) > 4);
            }
        }

        // Where a shoot reaches the top it finds light, bushes out along the
        // coping and hides where the stones have broken away.
        static void Crown(Mantle cards, Mantle fine, WallFace face, float x, in IvyLook look, ref Luck luck)
        {
            int n = 3 + luck.Pick(3);
            var (first, count) = Leaves.Of(LeafKind.Ivy);
            for (int k = 0; k < n; k++)
            {
                float turn = luck.Roll() * 2 * PI, at = x + luck.Bell() * .9f;
                if (Abs(at) > face.Half) continue;
                var root = face.At(at, face.Head(at) - luck.Between(.12f, .4f), luck.Between(-.45f, .02f));
                var along = Vector3.Normalize(Up * luck.Between(.35f, 1) + face.Along * Sin(turn) * .8f + face.Out * (.5f * Cos(turn) + .15f));
                var across = Vector3.Normalize(Vector3.Cross(along, face.Out + Up * .3f));
                var leaf = Leafy(look, root, 5, ref luck, true);
                leaf.Sway = .5f;
                cards.Spray(face, luck.Roll() < look.Bare ? Leaves.Pick(LeafKind.Twig, (uint)k) : first + luck.Pick(count), root, along, across,
                    Vector3.Normalize(Up + face.Out * .6f), luck.Between(.75f, 1.2f), .06f, leaf, face.Head(at) > 4);
            }
            float start = Rules.Clamp(x + luck.Bell() * .5f, -face.Half, face.Half);
            shoots.Push(new Shoot { X = start, Y = face.Head(start) + .02f, Way = PI, Left = luck.Between(.6f, 2.2f), Girth = .006f, Order = 3, Falls = true });
        }

        // Where a root already lies on this wall, by squares as wide as a step.
        static readonly HashSet<int> taken = new HashSet<int>();

        // Roots of the wood outside. They come over the coping, feel their way
        // down the joints and part. A side root that meets another grows into it.
        internal static void Rooted(Mantle solid, Mantle cards, WallFace face, int count, Vector3 dye, in IvyLook look)
        {
            var luck = new Luck(face.Seed ^ 0x526f6f74);
            taken.Clear();
            for (int k = 0; k < count; k++)
            {
                float x = (2 * luck.Roll() - 1) * (face.Half - .6f);
                Strand(solid, face, x, face.Head(x), luck.Between(.045f, .105f), luck.Bell() * .3f, 0, dye, ref luck);
                // Leaves gather where one bends over the coping, or it would end there like a cut pole.
                Spill(cards, face, x + luck.Bell() * .3f, look, ref luck);
            }
        }

        static void Strand(Mantle solid, WallFace face, float x, float y, float girth, float way, int order, Vector3 dye, ref Luck luck)
        {
            var path = new List<Vector3>();
            if (order == 0) { path.Add(face.At(x - way, y - .1f, -.75f)); path.Add(face.At(x - way * .5f, y + .02f, -.35f)); path.Add(face.At(x, y - .12f, -.02f)); }
            else path.Add(face.At(x, y, -.03f));
            float reach = order == 0 ? 60 : luck.Between(1.2f, 4.5f), left = reach;
            bool stopped = false;
            while (left > 0 && path.Count < 60)
            {
                // Now and then along a joint, otherwise down.
                way += luck.Bell() * .6f - way * .22f;
                if (luck.Roll() < .13f) way = (luck.Roll() < .5f ? -1 : 1) * 1.35f;
                float nx = x + Sin(way) * .42f, ny = y - Cos(way) * .42f;
                if (!face.Free(nx, ny)) { way = -way * .8f; nx = x + Sin(way) * .42f; ny = y - Cos(way) * .42f; if (!face.Free(nx, ny)) { stopped = true; break; } }
                x = nx; y = ny; left -= .42f;
                float ground = face.GroundAt(x);
                path.Add(face.At(x, y, -.035f + .03f * luck.Roll()));
                // The first steps still lie beside the root it came from.
                if (!taken.Add((int)((x + face.Half) / .42f) + 256 * (int)((y + 512) / .42f)) && order > 0 && path.Count > 3) break;
                if (y < ground) { path.Add(face.At(x + way * .1f, ground - .15f, .12f)); break; }
                if (order < 2 && luck.Roll() < (order == 0 ? .16f : .08f))
                    Strand(solid, face, x, y, girth * luck.Between(.4f, .65f), way + (luck.Roll() < .5f ? -1 : 1) * luck.Between(.5f, 1.1f), order + 1, dye, ref luck);
            }
            bool ends = order > 0 || stopped;
            solid.Tube(path, girth, ends ? girth * .15f : girth * .5f, girth > .065f ? 5 : girth > .045f ? 4 : 3, Skin.Oak, new Sprig(dye * luck.Between(.85f, 1.15f), .6f, luck.Roll()), face);
        }

        // Small ferns root in the open joints of a wall that never dries. They
        // like company, so one that has taken seeds the joint beside it.
        internal static void Crannies(Mantle cards, WallFace face, in IvyLook look)
        {
            var luck = new Luck(face.Seed ^ 0x4665726e);
            float x = 0, y = 0;
            for (int k = 0; k < look.Ferns; k++)
            {
                if (k == 0 || luck.Roll() < .4f) { x = (2 * luck.Roll() - 1) * (face.Half - .3f); y = face.GroundAt(x) + luck.Between(.15f, 1) * luck.Between(.6f, 3.4f); }
                else { x += luck.Bell() * .8f; y += luck.Bell() * .5f; }
                if (y > face.Head(x) - .5f || y < face.GroundAt(x) + .1f || !face.Free(x, y)) continue;
                var root = face.At(x, y, Joint);
                float size = luck.Between(.28f, .55f);
                int fronds = 4 + luck.Pick(3);
                for (int f = 0; f < fronds; f++)
                {
                    // They spread like a hand and bow under their own weight.
                    float turn = (f + .5f) / fronds * 2.6f - 1.3f + luck.Bell() * .2f;
                    var along = Vector3.Normalize(face.Along * Sin(turn) + Up * (Cos(turn) * .55f - .12f) + face.Out * luck.Between(.45f, .85f));
                    var across = Vector3.Normalize(Vector3.Cross(along, Vector3.Normalize(Up + face.Out * .4f)));
                    var leaf = Leafy(look, root, 1, ref luck, f % 2 == 0);
                    leaf.Sway = .2f;
                    int corners = cards.Corners.Count, faces = cards.Faces.Count;
                    cards.Card(Leaves.Pick(LeafKind.Fern, (uint)(luck.Roll() * 4096)), root, along, across, Vector3.Normalize(Up * .7f + face.Out), size * luck.Between(.75f, 1.15f), 0, leaf);
                    cards.Unseen(corners, faces, face);
                }
            }
        }

        // A plant that stands by itself: a few sprays round one root.
        internal static void Clump(Mantle cards, LeafKind kind, Vector3 root, float size, int sprays, float spread, in Sprig s, ref Luck luck)
        {
            float turn = luck.Roll() * 2 * PI;
            uint sort = (uint)(luck.Roll() * 4096);
            for (int k = 0; k < sprays; k++)
            {
                float a = turn + k * 2 * PI / sprays + luck.Bell() * .4f;
                var away = new Vector3(Sin(a), 0, Cos(a));
                var along = Vector3.Normalize(Up + away * (spread * luck.Between(.5f, 1.2f)));
                var across = Vector3.Normalize(Vector3.Cross(along, away));
                var one = s;
                one.Draw = luck.Roll(); one.Dye *= luck.Between(.88f, 1.14f);
                cards.Card(Leaves.Pick(kind, sort), root + away * (.05f * size), along, across, Vector3.Normalize(Up * .7f + away), size * luck.Between(.8f, 1.15f), 0, one);
            }
        }
    }
}
