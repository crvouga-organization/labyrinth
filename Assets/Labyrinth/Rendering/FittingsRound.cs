using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Round and soft things somebody can stand right next to: off the lathe,
    // sewn, cast in wax or carved. Their corners carry true normals, so few of
    // them do, and the scans give wood, iron, cloth and stone their surface.
    internal sealed partial class Fittings
    {
        const uint Wax = 0xe6d8ac, Soot = 0x211d1b, Wrought = 0x44474a, Crumb = 0xc08848;
        // Pottery, wax, bone and rubbed marble: stone without a grain.
        const byte Fired = Finishes.FiredClad;

        // A line turned about the upright, from the foot outside to wherever it
        // ends inside. A sharp bend stays an edge, a soft one is round.
        void Turned(Vector3 at, int sides, uint color, byte kind, params (float R, float Y)[] line)
        {
            Vector2 Facing(int k) => Vector2.Normalize(new Vector2(line[k + 1].Y - line[k].Y, line[k].R - line[k + 1].R));
            for (int k = 0; k + 1 < line.Length; k++)
            {
                Vector2 own = Facing(k), low = own, high = own;
                if (k > 0 && Vector2.Dot(own, Facing(k - 1)) > .5f) low = Vector2.Normalize(own + Facing(k - 1));
                if (k + 2 < line.Length && Vector2.Dot(own, Facing(k + 1)) > .5f) high = Vector2.Normalize(own + Facing(k + 1));
                int first = Vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = 2 * PI * i / sides;
                    var way = new Vector3(Sin(a), 0, Cos(a));
                    for (int e = 0; e < 2; e++)
                    {
                        var (r, y) = line[k + e];
                        var bend = e == 0 ? low : high;
                        var n = Vector3.Normalize(way * bend.X + Y * bend.Y);
                        Vertices.Add(new Vertex(at + way * r + Y * y, n, color, kind, 0, kind == Wood ? Finishes.Lean(n, Abs(n.Y) > .9f ? X : Y, 0) : (byte)0));
                    }
                    int p = first + 2 * i, q = first + 2 * ((i + 1) % sides);
                    if (line[k].R > 0) { Indices.Add(p); Indices.Add(q); Indices.Add(q + 1); }
                    if (line[k + 1].R > 0) { Indices.Add(p); Indices.Add(q + 1); Indices.Add(p + 1); }
                }
            }
        }

        // Any closed skin: u goes round once, v from one end to the other.
        void Skin(int around, int along, Func<float, float, Vector3> on, Func<float, float, uint> dye, byte kind, bool poles = true)
        {
            const float e = .004f;
            int first = Vertices.Count;
            for (int j = 0; j <= along; j++)
            for (int i = 0; i < around; i++)
            {
                float u = (float)i / around, v = (float)j / along, w = poles ? Rules.Clamp(v, .03f, .97f) : v;
                var n = Vector3.Cross(on(u + e, w) - on(u - e, w), on(u, w + e) - on(u, w - e));
                Vertices.Add(new Vertex(on(u, v), n.LengthSquared() < 1e-16f ? Y : Vector3.Normalize(n), dye(u, v), kind));
                if (j == along) continue;
                int a = first + j * around + i, b = first + j * around + (i + 1) % around;
                if (!poles || j > 0) { Indices.Add(a); Indices.Add(b); Indices.Add(b + around); }
                if (!poles || j < along - 1) { Indices.Add(a); Indices.Add(b + around); Indices.Add(a + around); }
            }
        }

        // A cord or a handle through some points, round all the way along.
        void Bent(uint color, byte kind, int sides, float from, float to, params Vector3[] line)
        {
            int first = Vertices.Count;
            Vector3 side = default, was = default;
            for (int k = 0; k < line.Length; k++)
            {
                var way = Vector3.Normalize(line[Math.Min(k + 1, line.Length - 1)] - line[Math.Max(k - 1, 0)]);
                // Turn the frame with the line, however sharp the bend, so that
                // it never twists.
                if (k == 0) side = Vector3.Cross(way, Abs(way.Z) > .9f ? Y : Z);
                else
                {
                    var turn = Vector3.Cross(was, way); float along = Vector3.Dot(was, way);
                    if (along > -.99f) side = side * along + Vector3.Cross(turn, side) + turn * (Vector3.Dot(turn, side) / (1 + along));
                }
                side = Vector3.Normalize(side); was = way;
                var front = Vector3.Cross(side, way);
                float r = from + (to - from) * k / (line.Length - 1);
                for (int i = 0; i < sides; i++)
                {
                    float a = 2 * PI * i / sides;
                    var n = front * Cos(a) + side * Sin(a);
                    Vertices.Add(new Vertex(line[k] + n * r, n, color, kind, 0, kind == Wood ? Finishes.Lean(n, way, 0) : (byte)0));
                    if (k == 0) continue;
                    int p = first + (k - 1) * sides + i, q = first + (k - 1) * sides + (i + 1) % sides;
                    Indices.Add(p); Indices.Add(q); Indices.Add(q + sides); Indices.Add(p); Indices.Add(q + sides); Indices.Add(p + sides);
                }
            }
        }

        // A ring of iron or rope, lying level.
        void Hoop(Vector3 at, float radius, float cord, uint color, byte kind, int around = 14, int sides = 5) =>
            Skin(around, sides, (u, v) =>
            {
                float a = 2 * PI * u, b = 2 * PI * v, r = radius + cord * Cos(b);
                return at + new Vector3(Sin(a) * r, cord * Sin(b), Cos(a) * r);
            }, (_, _) => color, kind, false);

        // Three strands, as the district draws a cord. From here on it is rope.
        void Laid(int first)
        {
            for (int k = first; k < Vertices.Count; k++) Vertices[k] = new Vertex(Vertices[k].Position, Vertices[k].Normal, Vertices[k].Color, Weave, Finishes.Lay);
        }

        // Flat iron bent into a ring, as thick as it is.
        void Strap(Vector3 at, float radius, float high, float thick, uint color, int sides = 14) =>
            Turned(at, sides, color, Metal, (radius - thick, 0), (radius, 0), (radius, high), (radius - thick, high), (radius - thick, 0));

        // How far out and up the skin of a filled sack is, and how deep its folds
        // are, from the middle of the floor to the inside of its mouth.
        static readonly Vector3[] Sacking =
        {
            new Vector3(0, 0, 0), new Vector3(.60f, -.02f, 0), new Vector3(.86f, .07f, .010f), new Vector3(.99f, .32f, .014f),
            new Vector3(1.0f, .60f, .018f), new Vector3(.92f, .90f, .030f), new Vector3(.70f, 1.13f, .060f), new Vector3(.41f, 1.28f, .13f),
            new Vector3(.27f, 1.38f, .17f), new Vector3(.37f, 1.53f, .19f), new Vector3(.48f, 1.73f, .17f), new Vector3(.40f, 1.70f, .17f), new Vector3(.08f, 1.50f, 0)
        };

        // Filled, set down hard and tied at the neck. No two stand alike.
        void Sack(Vector3 at, float size, uint color)
        {
            const int around = 16;
            float luck = Log(at) % 628 / 100f;
            float Row(float v, out int k) { float t = Rules.Clamp(v, 0, 1) * (Sacking.Length - 1); k = Math.Min((int)t, Sacking.Length - 2); return t - k; }
            // The folds lean over, all to the same side, as gathered cloth does.
            float Fold(float u) => Sin(2 * PI * u * (around / 2) + PI / 4);
            Vector3 On(float u, float v)
            {
                float t = Row(v, out int k), a = 2 * PI * u;
                var row = Vector3.Lerp(Sacking[k], Sacking[k + 1], t);
                float full = Sin(PI * Rules.Clamp(row.Y / 1.3f, 0, 1)), r = row.X * (1 + row.Z * Fold(u) + full * (.07f * Sin(2 * a + luck) + .045f * Sin(3 * a + 2.1f * luck)));
                return at + size * new Vector3(Sin(a) * r, row.Y + .06f * full * Sin(a + luck), Cos(a) * r * .9f);
            }
            uint Tone(float u, float v)
            {
                float t = Row(v, out int k); var row = Vector3.Lerp(Sacking[k], Sacking[k + 1], t);
                // Dark in the folds and in the mouth, and where it stood in the wet.
                return Dye(color, 0x2e261e, v > .95f ? .75f : Max(1.6f * row.Z * (1 - Fold(u)), .38f * (1 - Rules.Clamp(row.Y / .35f, 0, 1))));
            }
            Skin(around, Sacking.Length - 1, On, Tone, Weave);
            int first = Vertices.Count;
            Hoop(at + Y * size * 1.375f, size * .30f, size * .035f, Rope, Weave, 12, 4);
            Hoop(at + Y * size * 1.43f, size * .315f, size * .032f, Rope, Weave, 12, 4);
            var knot = at + size * new Vector3(Sin(luck) * .33f, 1.40f, Cos(luck) * .30f);
            Bent(Rope, Weave, 4, size * .032f, size * .018f, knot, knot + size * new Vector3(Sin(luck) * .10f, -.06f, Cos(luck) * .10f), knot + size * new Vector3(Sin(luck + .3f) * .17f, -.26f, Cos(luck + .3f) * .17f));
            Laid(first);
        }

        // Poured, burnt hollow round the wick and run down one side.
        void Taper(Vector3 at, float height)
        {
            float luck = Log(at) % 628 / 100f, pool = Min(.004f, .1f * height);
            Turned(at, 8, Wax, Fired, (.035f, 0), (.030f, .005f), (.0235f, .010f), (.0212f, height * .55f), (.0205f, height - .004f), (.0175f, height), (.012f, height - pool), (0, height - pool - .001f));
            for (int i = 0; i < 2; i++)
            {
                float a = luck + 2.3f * i, long_ = height * (.35f + .3f * i);
                var out_ = new Vector3(Sin(a), 0, Cos(a));
                Rod(at + out_ * .0215f + Y * (height - long_), at + out_ * .0185f + Y * (height - .001f), .0062f, .0035f, Wax, Fired, 5, true, false);
            }
            Rod(at + Y * (height - pool - .002f), at + new Vector3(.0015f, height + .010f, 0), .0022f, .0016f, Soot, Matte, 5, false);
        }

        void Candle(Vector3 at, float height)
        {
            Taper(at, height);
            Fire(at + Y * (height + .004f), .07f, 3, .008f);
        }

        // A dish of iron under a candle, with a ring for the thumb.
        void Saucer(Vector3 at)
        {
            Turned(at, 12, Wrought, Metal, (0, 0), (.052f, 0), (.066f, .014f), (.063f, .016f), (.050f, .006f), (0, .006f));
            Skin(8, 4, (u, v) =>
            {
                float a = 2 * PI * u, b = 2 * PI * v, r = .014f + .003f * Cos(b);
                return at + new Vector3(.078f + r * Cos(a), .013f + r * Sin(a), .003f * Sin(b));
            }, (_, _) => Wrought, Metal, false);
        }

        // Coopered from staves with two hoops, or cast in pewter. X is the hand.
        void Mug(Vector3 at, bool wood, float yaw, uint drink = 0x3a2210)
        {
            var one = new Fittings();
            if (wood)
            {
                one.Turned(default, 12, Oak, Wood, (0, 0), (.049f, 0), (.0515f, .004f), (.0485f, .06f), (.0475f, .126f), (.0465f, .13f), (.042f, .13f), (.041f, .104f));
                one.Strap(Y * .018f, .0535f, .013f, .004f, Wrought, 12); one.Strap(Y * .095f, .0510f, .012f, .004f, Wrought, 12);
            }
            else one.Turned(default, 12, 0x5f432a, Fired, (0, 0), (.048f, 0), (.0515f, .005f), (.051f, .012f), (.0445f, .022f), (.044f, .085f), (.049f, .118f), (.052f, .13f), (.0485f, .13f), (.042f, .104f));
            one.Turned(default, 12, drink, Matte, (.042f, .104f), (0, .1045f));
            uint grip = wood ? Oak : 0x543a24;
            one.Bent(grip, wood ? Wood : Fired, 5, .0075f, .0062f, new Vector3(.043f, .108f, 0), new Vector3(.064f, .112f, 0), new Vector3(.081f, .094f, 0),
                new Vector3(.083f, .064f, 0), new Vector3(.068f, .036f, 0), new Vector3(.045f, .030f, 0));
            Add(one, at, yaw);
        }

        // A round loaf that burst along its cut in the oven.
        void Loaf(Vector3 at, Vector3 size)
        {
            Skin(14, 9, (u, v) =>
            {
                float a = 2 * PI * u, b = PI * v; var d = new Vector3(Sin(b) * Sin(a), -Cos(b), Sin(b) * Cos(a));
                float cut = Exp(-d.X * d.X / .02f - (d.Z * d.Z) / .5f) * Max(0, d.Y);
                return at + new Vector3(d.X * size.X, Max(0, .42f + d.Y * (d.Y < 0 ? .5f : .58f) - .07f * cut) * size.Y, d.Z * size.Z);
            }, (u, v) =>
            {
                float b = PI * v, x = Sin(b) * Sin(2 * PI * u), up = -Cos(b);
                return Dye(Dye(Crumb, 0x7a4a22, Rules.Clamp(up * .55f, 0, .5f)), 0xe2c08a, up > 0 ? Exp(-x * x / .02f) * .8f : .15f);
            }, Matte);
        }

        // What glows between the logs of a camp fire, as long as it burns: pieces
        // no larger than a fist on a bed that shows red wherever they leave a gap.
        public static Fittings CampCoals()
        {
            var f = new Fittings();
            f.Lump(Y * .02f, new Vector3(.22f, .14f, .21f), Ember, Metal, 12, 5, .20f, 7);
            f.Kindle(0);
            f.Coals(Y * .03f, .30f, 30, true, 7, .5f);
            return f;
        }

        // Turns what was laid since then into burning charcoal.
        void Kindle(int first)
        {
            for (int k = first; k < Vertices.Count; k++) Vertices[k] = new Vertex(Vertices[k].Position, Vertices[k].Normal, Ember, Glass, DistrictPanels.Coal);
        }

        // No snow stays on what a fire warms. Whatever has no panels has its
        // corners free to say how warm it is, in the four steps Dress reads.
        void Warm(int first, Func<Vertex, float> near = null)
        {
            for (int k = first; k < Vertices.Count; k++)
            {
                var v = Vertices[k];
                if (v.Material > Metal || (v.Detail & 63) > Ashen) continue;
                float heat = near?.Invoke(v) ?? 1;
                int step = heat < .18f ? 0 : heat < .50f ? 1 : heat < .82f ? 3 : 2;
                Vertices[k] = new Vertex(v.Position, v.Normal, v.Color, v.Material, (byte)(v.Detail | step), v.Lean);
            }
        }

        // Charcoal heaped on whatever holds it. Burning coals are glass to the
        // district, so the lamp that lights the yard sits right among them.
        void Coals(Vector3 at, float reach, int count, bool lit, ulong seed = 1, float small = 1)
        {
            // One run of glass is one lamp, so the burning ones follow each other.
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.4f + seed, far = Sqrt((i + .4f) / count), size = small * reach * (.26f + .13f * Rules.Unit(seed, (ulong)i));
                var place = at + new Vector3(Sin(a) * far, .52f * (1 - far * far) + .10f, Cos(a) * far) * (reach * .82f);
                int first = Vertices.Count;
                // Dead ones are drawn as iron: nothing grows on them.
                Lump(place, new Vector3(size, size * .74f, size * .86f), lit ? Ember : i % 3 == 0 ? Dye(Soot, Wrought, .2f) : Soot, Metal, small < 1 ? 7 : 8, small < 1 ? 4 : 5, .42f, seed * 31 + (ulong)i);
                if (lit) Kindle(first);
            }
        }

        // A fire basket: a dished floor, bars that bow outward and two straps, all
        // of iron with a thickness of its own.
        void Grate(Vector3 at, float low, float high, float foot, float rim, int bars, uint iron = Wrought)
        {
            float tall = high - low, bar = .030f * rim + .0035f;
            Turned(at, 14, Soot, Metal, (0, low - .02f), (foot * .85f, low - .02f), (foot * 1.12f, low + .16f * tall), (foot * 1.02f, low + .17f * tall), (foot * .75f, low + .02f), (0, low + .015f));
            float At(float t) => foot + (rim - foot) * t + .16f * rim * Sin(PI * t) * (1 - .4f * t);
            for (int i = 0; i < bars; i++)
            {
                float a = 2 * PI * (i + .5f) / bars; var way = new Vector3(Sin(a), 0, Cos(a));
                Vector3 On(float t) => at + way * (At(t) - bar) + Y * (low + tall * t);
                Rod(On(.02f), On(.36f), bar, bar, iron, Metal, 4, false, false);
                Rod(On(.36f), On(.70f), bar, bar, iron, Metal, 4, false, false);
                Rod(On(.70f), On(1), bar, bar, iron, Metal, 4, false, true);
            }
            float strap = .10f * tall;
            Strap(at + Y * (low + .42f * tall), At(.47f) + .006f, strap, .010f + .012f * rim, iron);
            Strap(at + Y * (high - 1.15f * strap), At(.94f) + .008f, 1.2f * strap, .012f + .016f * rim, Dye(iron, Rust, .35f));
        }

        // The brazier of a yard on three splayed feet. Its size is that of the
        // pail of coals it replaces.
        void Firebasket(Vector3 at, float high, float rim, bool lit, ulong seed = 1)
        {
            float low = high * .36f;
            for (int i = 0; i < 3; i++)
            {
                float a = 2 * PI * i / 3 + .4f; var way = new Vector3(Sin(a), 0, Cos(a));
                Bent(Wrought, Metal, 5, .013f, .011f, at + way * rim * 1.06f + Y * .004f, at + way * rim * .90f + Y * .02f, at + way * rim * .66f + Y * low * .7f, at + way * rim * .72f + Y * low * 1.15f);
            }
            int basket = Vertices.Count;
            Grate(at, low, high, rim * .72f, rim, 10);
            if (lit) Warm(basket);
            var bed = at + Y * (low + (high - low) * .24f);
            Coals(bed, rim * .92f, 15, lit, seed);
            if (lit) Fire(bed + Y * rim * .42f, rim * 1.15f, 5, rim * .42f);
        }

        // A straw bed with a blanket on it that somebody has slept in. Z runs
        // to the pillow, X and Z are half its width and length.
        void Bedding(Vector3 at, Vector3 size, uint dye)
        {
            static float Blunt(float v) => Sign(v) * Pow(Abs(v), .55f);
            Vector3 On(float u, float v, float high, float reach, float wave)
            {
                float a = 2 * PI * u, b = PI * v, x = Blunt(Sin(b)) * Blunt(Sin(a)), z = Blunt(Sin(b)) * Blunt(Cos(a));
                float rough = wave * (Sin(7 * x + 3 * z) + .7f * Sin(11 * z - 4 * x + 1.3f)) * Max(0, -Cos(b));
                return at + new Vector3(x * size.X * reach, size.Y * high * (.5f - .5f * Blunt(Cos(b))) + rough, z * size.Z * (reach > 1 ? .78f : 1) - (reach > 1 ? .20f * size.Z : 0));
            }
            Skin(18, 7, (u, v) => On(u, v, 1, 1, .004f), (_, v) => Dye(Straw, Canvas, .5f + .3f * v), Weave);
            // The blanket hangs over both sides and is thrown back at the top.
            Skin(22, 9, (u, v) => On(u, v, 1.22f, 1.05f, .011f), (u, v) => Dye(dye, 0x241c1a, .30f * (1 - v) + .12f * Max(0, Sin(9 * u + 5 * v))), Weave);
            var top = at + new Vector3(0, size.Y * 1.16f, size.Z * .52f);
            Skin(8, 8, (u, v) =>
            {
                float a = 2 * PI * u, x = 2 * v - 1, r = .034f * Pow(Max(0, 1 - x * x * x * x), .4f) * (1 + .18f * Sin(9 * x));
                return top + new Vector3(x * size.X * 1.02f, r * Cos(a), r * 1.7f * Sin(a) * Sign(size.X));
            }, (_, _) => Dye(dye, Canvas, .30f), Weave);
        }

        // Bone, by its own measure: a brow over two hollows, a nose, cheeks and
        // teeth. There are more columns in front than behind, where nothing
        // happens. A plain one will do out of reach
        // on a wall.
        void Skull(Vector3 at, float yaw, float size, uint bone, bool plain = false)
        {
            int around = plain ? 12 : 16, along = plain ? 8 : 12, first = Indices.Count;
            static float Gap(Vector3 d, float x, float y, float z) => (d - Vector3.Normalize(new Vector3(x, y, z))).LengthSquared();
            static float Pit(Vector3 d, float x, float y, float z, float wide) => Rules.Clamp((wide - Gap(d, x, y, z)) / (.55f * wide), 0, 1);
            static float Bump(Vector3 d, float x, float y, float z, float wide) => Exp(-Gap(d, x, y, z) / wide);
            static Vector3 Way(float u, float v) { float a = 2 * PI * u - .58f * Sin(2 * PI * u), b = PI * (v + .035f * Sin(2 * PI * v)); return new Vector3(Sin(b) * Sin(a), -Cos(b), Sin(b) * Cos(a)); }
            static float Eye(Vector3 h) => Pit(h, .40f, -.03f, .90f, .078f);
            static float Nose(Vector3 h) => Pit(h, .03f, -.36f, .93f, .022f);
            Vector3 On(float u, float v)
            {
                var d = Way(u, v); var h = new Vector3(Abs(d.X), d.Y, d.Z); float down = Max(0, -d.Y), front = Max(0, d.Z);
                float r = 1 - .26f * Eye(h) - .16f * Nose(h) + .09f * Bump(h, .66f, -.25f, .70f, .03f) + .05f * Bump(h, .36f, .30f, .88f, .04f)
                    - .13f * Bump(h, .72f, -.62f, .35f, .06f) + .05f * Bump(h, .12f, -.66f, .74f, .06f);
                var p = d * r * new Vector3(.76f, .95f, 1.05f);
                p.X *= 1 - .36f * down * front; p.Z *= 1 - .06f * down * front;
                // No jaw behind, only the hollow the neck went into.
                p.Y *= 1 - .50f * down * Rules.Clamp((.12f - d.Z) / .3f, 0, 1);
                return at + size * new Vector3(p.X * Cos(yaw) + p.Z * Sin(yaw), p.Y, p.Z * Cos(yaw) - p.X * Sin(yaw));
            }
            uint Tone(float u, float v)
            {
                var d = Way(u, v); var h = new Vector3(Abs(d.X), d.Y, d.Z); float dark = Max(.96f * Eye(h), .9f * Nose(h));
                if (d.Z > .35f && d.Y < -.62f && d.Y > -.80f) dark = Max(dark, (int)Round(u * around) % 2 == 0 ? .55f : .05f);
                return Dye(bone, 0x15110d, Max(dark, .35f * Rules.Clamp(-1.2f * d.Y - .1f, 0, 1)));
            }
            Skin(around, along, On, Tone, Fired);
            // The back of it lies against a wall.
            var face = new Vector3(Sin(yaw), 0, Cos(yaw));
            for (int i = Indices.Count - 3; plain && i >= first; i -= 3)
            {
                bool behind = true;
                for (int k = 0; k < 3; k++) behind &= Vector3.Dot(Vertices[Indices[i + k]].Position - at, face) < -.4f * size;
                if (behind) Indices.RemoveRange(i, 3);
            }
        }

        // A long bone with its two knuckles at either end.
        void Shank(Vector3 from, Vector3 to, float thick, uint bone)
        {
            var way = Vector3.Normalize(to - from); var side = Vector3.Normalize(Vector3.Cross(way, Abs(way.Y) > .9f ? X : Y)) * thick;
            Rod(from, Vector3.Lerp(from, to, .3f), thick * 1.25f, thick * .8f, bone, Fired, 6, false, false);
            Rod(Vector3.Lerp(from, to, .3f), Vector3.Lerp(from, to, .7f), thick * .8f, thick * .8f, bone, Fired, 6, false, false);
            Rod(Vector3.Lerp(from, to, .7f), to, thick * .8f, thick * 1.25f, bone, Fired, 6, false, false);
            foreach (int e in Sides) { Lump(from + side * (.75f * e), new Vector3(1, .9f, 1) * (thick * 1.35f), bone, Fired, 6, 4); Lump(to + side * (.75f * e), new Vector3(1, .9f, 1) * (thick * 1.35f), bone, Fired, 6, 4); }
        }

        // A long robe that falls in folds from the belt, and the shoulders in it.
        void Robe(uint stone)
        {
            const int around = 24;
            var rows = new[]
            {
                new Vector3(0, 0, 0), new Vector3(.345f, 0, .10f), new Vector3(.325f, .22f, .105f), new Vector3(.290f, .55f, .095f), new Vector3(.245f, .85f, .070f), new Vector3(.212f, 1.06f, .030f),
                new Vector3(.232f, 1.24f, .020f), new Vector3(.262f, 1.42f, .008f), new Vector3(.190f, 1.54f, 0), new Vector3(0, 1.60f, 0)
            };
            Vector3 Row(float v) { float t = Rules.Clamp(v, 0, 1) * (rows.Length - 1); int k = Math.Min((int)t, rows.Length - 2); return Vector3.Lerp(rows[k], rows[k + 1], t - k); }
            float Fold(float u, float v) => Sin(2 * PI * u * (around / 2) + PI / 4);
            Skin(around, rows.Length - 1, (u, v) =>
            {
                var row = Row(v); float a = 2 * PI * u, r = row.X * (1 + row.Z * Fold(u, v) + .035f * Sin(3 * a + 4 * v));
                return new Vector3(Sin(a) * r * (row.Y > 1.1f ? 1.08f : 1), row.Y, Cos(a) * r * (row.Y > 1.1f ? .74f : .86f));
            }, (u, v) => Dye(stone, 0x4a4b42, 3.2f * Row(v).Z * Max(0, -Fold(u, v))), Matte);
            Hoop(Y * 1.06f, .205f, .022f, Dye(stone, 0x4a4b42, .25f), Matte, 18, 5);
        }

        // A cross raised out of the lid of a tomb, on two steps, as masons cut
        // it for whoever had no statue. Some have the ring. Z runs to the head.
        void Cross(uint stone, bool ringed)
        {
            const float at = .42f;
            Masonry(new Vector3(0, .025f, -.80f), .54f, .09f, .14f, stone, .012f, .06f);
            Masonry(new Vector3(0, .028f, -.68f), .35f, .10f, .12f, stone, .012f, .06f);
            Masonry(new Vector3(0, .030f, .10f), .12f, .10f, 1.46f, stone, .012f, .05f);
            Masonry(new Vector3(0, .034f, .81f), .20f, .10f, .08f, stone, .012f, .06f);     // the bevel has shortened the shaft
            foreach (int s in Sides)
            {
                Masonry(new Vector3(s * .20f, .027f, at), .32f, .10f, .12f, stone, .012f, .05f);
                Masonry(new Vector3(s * .385f, .034f, at), .08f, .10f, .20f, stone, .012f, .06f);
            }
            // Thin and wide, so that whoever stands beside it sees through.
            for (int i = 0; ringed && i < 12; i++)
            {
                float a = PI / 4 + PI / 2 * (i / 3) + .385f * (i % 3 - 1);
                var part = new Fittings(); part.Masonry(default, .120f, .09f, .042f, stone, .006f, .06f);
                Add(part, new Vector3(.288f * Sin(a), .020f, at + .288f * Cos(a)), a);
            }
        }

        // A face under a hood: brows, closed eyes in deep sockets, a nose and a
        // mouth. Z is the way it looks. Its corners crowd together in front,
        // where the features are.
        void Hooded(uint stone)
        {
            const uint deep = 0x2c2b27;
            static float Near(float x, float wide) => Exp(-x * x / (wide * wide));
            static Vector3 Way(float u, float v)
            {
                float s = 2 * (u - Floor(u)) - 1, a = PI * s * (.35f + .65f * Abs(s)), b = PI * Rules.Clamp(v, 0, 1);
                return new Vector3(Sin(b) * Sin(a), -Cos(b), Sin(b) * Cos(a));
            }
            // With fewer of them round it the nose ends in a shelf from cheek to cheek.
            Skin(18, 22, (u, v) =>
            {
                var d = Way(u, v); float x = Abs(d.X), y = d.Y;
                float down = Rules.Clamp((.24f - y) / .46f, 0, 1), end = 1 - Rules.Clamp((-.22f - y) / .10f, 0, 1);
                float rise = .036f * Pow(down, .8f) * end * Near(x, .10f + .07f * down) + .011f * Near(y - .27f, .10f) * Near(x, .62f) - .020f * Near(x - .36f, .19f) * Near(y - .10f, .14f)
                    + .007f * Near(x - .52f, .24f) * Near(y + .16f, .20f) + (.010f * Near(y + .46f, .13f) - .014f * Near(y + .45f, .055f) + .010f * Near(y + .80f, .15f)) * Near(x, .30f);
                float chin = Max(0, -y);
                return new Vector3(d.X * .084f * (1 - .24f * chin * chin), 1.700f + y * .116f, .085f + d.Z * .066f + rise * Rules.Clamp(3 * d.Z, 0, 1));
            }, (u, v) =>
            {
                var d = Way(u, v); float x = Abs(d.X);
                return Dye(stone, deep, Min(.85f, .10f + .55f * Near(x - .36f, .17f) * Near(d.Y - .10f, .11f) + .40f * Near(d.Y + .45f, .055f) * Near(x, .34f) + .12f * Near(d.Y + .27f, .07f) * Near(x, .2f)
                    + .35f * Max(0, 1 - 1.6f * Max(0, d.Z))));
            }, Matte);
        }

        // The hood it looks out of: from the dark behind the face to the brow,
        // over the brow to the back of the head, and down on the shoulders.
        void Cowl(uint stone, bool broken)
        {
            if (broken) { Beheaded(stone); return; }
            const uint deep = 0x2c2b27;
            const float middle = 1.68f;
            var rows = new[]
            {
                // How far forward it is, half its width, its top and its bottom.
                new Vector4(.030f, 0, 1.70f, 1.70f), new Vector4(.070f, .080f, 1.832f, 1.600f), new Vector4(.150f, .098f, 1.872f, 1.572f), new Vector4(.200f, .108f, 1.898f, 1.548f),
                new Vector4(.199f, .117f, 1.910f, 1.530f), new Vector4(.135f, .142f, 1.934f, 1.47f), new Vector4(.045f, .156f, 1.934f, 1.43f), new Vector4(-.045f, .152f, 1.896f, 1.43f),
                new Vector4(-.120f, .124f, 1.822f, 1.43f), new Vector4(-.165f, .078f, 1.715f, 1.44f), new Vector4(-.185f, 0, 1.56f, 1.56f)
            };
            Skin(18, rows.Length - 1, (u, v) =>
            {
                float k = Rules.Clamp(v, 0, 1) * (rows.Length - 1); int j = Math.Min((int)k, rows.Length - 2);
                var row = Vector4.Lerp(rows[j], rows[j + 1], k - j); float z = row.X, a = 2 * PI * u - PI, c = Cos(a), up = Max(0, c), down = Max(0, -c), cloth = Rules.Clamp((v - .4f) / .2f, 0, 1);
                float x = row.Y * Sin(a) * (1 - .10f * up * up * up) * (1 + (.10f + 1.05f * cloth) * down * (1.4f - down)) * (1 + .035f * cloth * Sin(9 * a) * Max(0, .6f - c));
                // Both ends close in one point, however far that lies from the middle.
                float heart = Rules.Clamp(middle, row.W, row.Z), y = heart + (c > 0 ? row.Z - heart : heart - row.W) * c;
                if (z > .03f) z -= .045f * down * down;
                return new Vector3(x, y, z);
            }, (u, v) => Dye(stone, deep, Max(0, .66f - .20f * v * (rows.Length - 1)) + (v > .35f ? .10f * Max(0, Cos(2 * PI * u)) : 0)), Matte);
        }

        // The head came off at the neck, and the hood with it. The break is
        // rough, still a little fresh, and the cloth lies in a roll round it.
        void Beheaded(uint stone)
        {
            const uint deep = 0x2c2b27;
            const int along = 9;
            var rows = new[]
            {
                // Half its width, half its depth, how high, and how rough.
                new Vector4(0, 0, 1.668f, 1), new Vector4(.050f, .052f, 1.664f, 1), new Vector4(.086f, .088f, 1.655f, 1), new Vector4(.094f, .096f, 1.600f, .25f), new Vector4(.112f, .108f, 1.585f, 0),
                new Vector4(.160f, .135f, 1.592f, 0), new Vector4(.212f, .168f, 1.556f, 0), new Vector4(.256f, .198f, 1.492f, 0), new Vector4(.266f, .206f, 1.452f, 0), new Vector4(.240f, .178f, 1.436f, 0)
            };
            static float Fold(float a) => Sin(7 * a + .6f) + .6f * Sin(12 * a);
            Skin(18, along, (u, v) =>
            {
                float k = Rules.Clamp(v, 0, 1) * along, a = 2 * PI * u; int j = Math.Min((int)k, along - 1);
                var row = Vector4.Lerp(rows[j], rows[j + 1], k - j); float cloth = Rules.Clamp(k - 4, 0, 1);
                float x = -row.X * Sin(a) * (1 + .028f * cloth * Fold(a)), z = row.Y * Cos(a) * (1 + .028f * cloth * Fold(a));
                float rough = .024f * Sin(43 * x + 2) * Cos(37 * z) + .012f * Sin(71 * x + 29 * z) - .32f * z + .22f * x;
                return new Vector3(x, row.Z + row.W * rough + .006f * cloth * Fold(a), z + .015f);
            }, (u, v) =>
            {
                float k = v * along;
                return k < 2.4f ? Dye(stone, 0xe6dfcf, .30f) : k < 4.5f ? Dye(stone, deep, .42f) : Dye(stone, deep, .06f + .14f * Max(0, -Fold(2 * PI * u)));
            }, Matte);
        }

        // The hands of one that holds up a bowl: five fingers under the bowl,
        // and the other hand flat on the belt.
        void Hands(uint stone)
        {
            uint dark = Dye(stone, 0x2c2b27, .55f);
            void Cuff(Vector3 end, Vector3 way, float r) { way = Vector3.Normalize(way); Rod(end - way * .05f, end - way * .012f, r, r, dark, Matte, 9, false); }
            Cuff(new Vector3(.338f, 1.89f, .19f), new Vector3(.02f, .16f, .075f), .055f);
            Bent(stone, Matte, 7, .026f, .030f, new Vector3(.334f, 1.86f, .176f), new Vector3(.338f, 1.90f, .195f), new Vector3(.340f, 1.94f, .214f));
            Lump(new Vector3(.340f, 1.937f, .214f), new Vector3(.040f, .032f, .036f), stone, Matte, 8, 5);
            foreach (float turn in new[] { -.95f, -.42f, .10f, .62f, 2.9f })
            {
                var way = new Vector3(Sin(turn), 0, Cos(turn));
                Vector3 At(float r, float y) => new Vector3(.34f, 1.962f + y, .22f) + way * r;
                Bent(stone, Matte, 6, .0135f, .007f, At(.018f, -.014f), At(.062f, -.003f), At(.104f, .036f), At(.124f, .068f));
            }
            Cuff(new Vector3(-.07f, 1.125f, .27f), new Vector3(.08f, .01f, .035f), .076f);
            Lump(new Vector3(-.030f, 1.122f, .270f), new Vector3(.062f, .036f, .020f), stone, Matte, 9, 6);
            for (int i = 0; i < 4; i++)
            {
                float y = 1.122f + (i - 1.5f) * .0175f, far = i == 0 ? -.012f : i == 3 ? -.006f : 0;
                Bent(stone, Matte, 6, .0105f, .007f, new Vector3(.008f, y, .272f), new Vector3(.052f + far, y - .001f, .268f), new Vector3(.084f + far, y - .003f, .240f), new Vector3(.090f + far, y - .005f, .198f));
            }
            Bent(stone, Matte, 6, .0125f, .008f, new Vector3(-.036f, 1.144f, .272f), new Vector3(-.004f, 1.164f, .274f), new Vector3(.030f, 1.166f, .264f));
        }
    }
}
