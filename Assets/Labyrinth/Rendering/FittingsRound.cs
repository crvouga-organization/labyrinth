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
            else one.Turned(default, 12, 0x8d8f8c, Metal, (0, 0), (.048f, 0), (.0515f, .005f), (.051f, .012f), (.0445f, .022f), (.044f, .085f), (.049f, .118f), (.052f, .13f), (.0485f, .13f), (.042f, .104f));
            one.Turned(default, 12, drink, Matte, (.042f, .104f), (0, .1045f));
            uint grip = wood ? Oak : 0x7c7e7b;
            one.Bent(grip, wood ? Wood : Metal, 5, .0075f, .0062f, new Vector3(.043f, .108f, 0), new Vector3(.064f, .112f, 0), new Vector3(.081f, .094f, 0),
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

        // Charcoal heaped on whatever holds it. Burning coals are glass to the
        // district, so the lamp that lights the yard sits right among them.
        void Coals(Vector3 at, float reach, int count, bool lit, ulong seed = 1)
        {
            void One(int i, bool hot)
            {
                float a = i * 2.4f + seed, far = Sqrt((i + .4f) / count), size = reach * (.26f + .13f * Rules.Unit(seed, (ulong)i));
                var place = at + new Vector3(Sin(a) * far, .52f * (1 - far * far) + .10f, Cos(a) * far) * (reach * .82f);
                int first = Vertices.Count;
                // Dead ones are drawn as iron: nothing grows on them.
                Lump(place, new Vector3(size, size * .74f, size * .86f), hot ? Ember : i % 3 == 0 ? 0x4b4643u : Soot, Metal, 6, 4, .42f, seed * 31 + (ulong)i);
                for (int k = first; hot && k < Vertices.Count; k++) Vertices[k] = new Vertex(Vertices[k].Position, Vertices[k].Normal, Ember, Glass, DistrictPanels.Coal);
            }
            // The dead ones first: one run of glass is one lamp.
            for (int i = 0; i < count; i++) if (!lit || i % 4 == 3) One(i, false);
            for (int i = 0; lit && i < count; i++) if (i % 4 != 3) One(i, true);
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
            Grate(at, low, high, rim * .72f, rim, 10);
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

        // Between two points of a line it bends the way the whole line does.
        static Vector3[] Curve(params Vector3[] line)
        {
            const int steps = 3;
            var on = new Vector3[(line.Length - 1) * steps + 1];
            for (int i = 0; i < on.Length; i++)
            {
                int k = Math.Min(i / steps, line.Length - 2); float t = (float)i / steps - k;
                Vector3 a = line[Math.Max(k - 1, 0)], b = line[k], c = line[k + 1], d = line[Math.Min(k + 2, line.Length - 1)];
                on[i] = b + .5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
            }
            return on;
        }

        // Whoever lies here, in stone: a long gown with folds down to the feet,
        // hands laid together and the head under a veil on a cushion. Z runs to
        // the head.
        void Effigy(uint stone, Fittings small)
        {
            const uint deep = 0x2c2b31;
            const int around = 24;
            static Vector3 Row((float At, Vector3 Is)[] rows, float v, out float at)
            {
                float t = Rules.Clamp(v, 0, 1) * (rows.Length - 1); int k = Math.Min((int)t, rows.Length - 2); t -= k;
                at = rows[k].At + (rows[k + 1].At - rows[k].At) * t; return Vector3.Lerp(rows[k].Is, rows[k + 1].Is, t);
            }
            static float Blunt(float v, float e) => Sign(v) * Pow(Abs(v), e);
            // Half width, height and how deep the folds are, from the hem up.
            var gown = new (float, Vector3)[]
            {
                (-.765f, default), (-.76f, new Vector3(.150f, .100f, .16f)), (-.70f, new Vector3(.215f, .140f, .19f)), (-.52f, new Vector3(.200f, .125f, .17f)), (-.32f, new Vector3(.180f, .118f, .14f)), (-.12f, new Vector3(.165f, .122f, .09f)),
                (.03f, new Vector3(.155f, .130f, .03f)), (.22f, new Vector3(.180f, .155f, .01f)), (.36f, new Vector3(.215f, .165f, 0)), (.46f, new Vector3(.228f, .140f, 0)), (.55f, new Vector3(.13f, .105f, 0)), (.58f, new Vector3(0, .06f, 0))
            };
            static float Fold(float u) => Sin(2 * PI * u * (around / 3) + .6f);
            Skin(around, gown.Length - 1, (u, v) =>
            {
                var row = Row(gown, v, out float at); float a = 2 * PI * u, r = 1 + row.Z * Fold(u);
                // Flat underneath, where it was never cut free of the slab.
                return new Vector3(-Sin(a) * row.X * r, Max(-.03f, Cos(a) * row.Y * r), at);
            }, (u, v) => Dye(stone, deep, Max(3.4f * Row(gown, v, out _).Z * Max(0, -Fold(u)), Cos(2 * PI * u) < .1f ? .45f : 0)), Fired);
            foreach (int s in Sides)
            {
                // Shoulder, elbow and wrist, then the hand.
                small.Bent(stone, Fired, 10, .056f, .040f, Curve(new Vector3(s * .180f, .090f, .46f), new Vector3(s * .220f, .085f, .33f), new Vector3(s * .226f, .092f, .21f), new Vector3(s * .180f, .128f, .135f),
                    new Vector3(s * .105f, .165f, .150f), new Vector3(s * .035f, .192f, .215f)));
                small.Lump(new Vector3(s * .017f, .215f, .275f), new Vector3(.017f, .024f, .070f), stone, Fired, 8, 5);
                // Two shoes stand up out of the hem.
                small.Lump(new Vector3(s * .065f, .080f, -.780f), new Vector3(.042f, .080f, .040f), Dye(stone, deep, .3f), Fired, 8, 5);
            }
            // The cushion, drawn out to its corners and pressed down in the middle.
            small.Skin(20, 8, (u, v) =>
            {
                float a = 2 * PI * u, b = PI * v, x = Blunt(Sin(b), .55f) * Blunt(Sin(a), .6f), z = Blunt(Sin(b), .55f) * Blunt(Cos(a), .6f), corner = x * x * z * z, rim = Max(Abs(x), Abs(z));
                return new Vector3(x * .235f * (1 + .10f * corner), .045f + .050f * Blunt(-Cos(b), .8f) * (1 - .45f * rim * rim * rim), .70f + z * .150f * (1 + .12f * corner));
            }, (_, v) => Dye(stone, deep, .18f + .12f * Max(0, Cos(PI * v))), Fired);
            // The veil, from the shoulders over the crown of the head.
            var veil = new (float, Vector3)[]
            {
                (.47f, new Vector3(.20f, .075f, 0)), (.525f, new Vector3(.150f, .110f, 0)), (.575f, new Vector3(.098f, .125f, 0)), (.625f, new Vector3(.092f, .140f, 0)), (.69f, new Vector3(.108f, .170f, 0)),
                (.745f, new Vector3(.112f, .182f, 0)), (.80f, new Vector3(.098f, .160f, 0)), (.835f, new Vector3(.055f, .115f, 0)), (.845f, new Vector3(0, .08f, 0))
            };
            small.Skin(16, veil.Length - 1, (u, v) =>
            {
                var row = Row(veil, v, out float at); float a = 2 * PI * u;
                return new Vector3(-Sin(a) * row.X, .045f + Cos(a) * (Cos(a) > 0 ? row.Y - .045f : .05f), at);
            }, (u, _) => Dye(stone, deep, .22f + .10f * Max(0, -Cos(2 * PI * u))), Fired);
            small.Visage(stone, deep, new Vector3(0, .150f, .690f));
            // What light there is comes from above. Dust has settled there, and
            // the hollows and the sides down to the slab have kept their dark.
            foreach (var part in new[] { this, small })
            for (int i = 0; i < part.Vertices.Count; i++)
            {
                var v = part.Vertices[i];
                float low = Rules.Clamp(1 - v.Position.Y / .13f, 0, 1), under = .5f - .5f * v.Normal.Y;
                part.Vertices[i] = new Vertex(v.Position, v.Normal, Dye(v.Color, deep, .72f * (1 - (1 - .60f * low * low) * (1 - .75f * under))), v.Material);
            }
        }

        // A face lying on its back, its chin toward -Z: a nose, closed eyes and
        // a mouth.
        void Visage(uint stone, uint deep, Vector3 at, int around = 16, int along = 11)
        {
            static float Near(Vector3 d, float x, float y, float z, float wide) => Exp(-(d - Vector3.Normalize(new Vector3(x, y, z))).LengthSquared() / wide);
            static Vector3 Way(float u, float v) => new Vector3(-Sin(PI * v) * Sin(2 * PI * u), Sin(PI * v) * Cos(2 * PI * u), -Cos(PI * v));
            Skin(around, along, (u, v) =>
            {
                var d = Way(u, v); var h = new Vector3(Abs(d.X), d.Y, d.Z);
                float r = 1 + .17f * Near(h, 0, .96f, -.10f, .012f) + .07f * Near(h, 0, .97f, .12f, .010f) - .10f * Near(h, .30f, .93f, .16f, .020f)
                    + .05f * Near(h, .30f, .86f, .40f, .03f) + .05f * Near(h, .12f, .86f, -.45f, .012f) - .05f * Near(h, 0, .88f, -.62f, .01f);
                return at + new Vector3(d.X * .070f * r * (d.Z < 0 ? 1 - .22f * d.Z * d.Z : 1), d.Y * .060f * r, d.Z * .098f);
            }, (u, v) =>
            {
                var d = Way(u, v); d.X = Abs(d.X);
                return Dye(stone, deep, .55f * Near(d, .30f, .93f, .13f, .012f) + .45f * Near(d, .06f, .88f, -.52f, .006f));
            }, Fired);
        }

        // The same face, upright. Z is the way it looks.
        void Hooded(uint stone)
        {
            const uint deep = 0x2c2b27;
            var face = new Fittings();
            face.Visage(Dye(stone, deep, .16f), deep, default);
            Add(face, new Matrix4x4(-1.16f, 0, 0, 0, 0, 0, 1.16f, 0, 0, 1.16f, 0, 0, 0, 1.700f, .092f, 1));
        }

        // The hood it looks out of: from the dark behind the face to the brow,
        // over the brow to the back of the head, and down on the shoulders. A
        // broken one ends at the neck.
        void Cowl(uint stone, bool broken)
        {
            const uint deep = 0x2c2b27;
            const float middle = 1.68f;
            var rows = new[]
            {
                // How far forward it is, half its width, its top and its bottom.
                new Vector4(.030f, 0, 1.70f, 1.70f), new Vector4(.070f, .080f, 1.832f, 1.605f), new Vector4(.150f, .092f, 1.862f, 1.580f), new Vector4(.196f, .102f, 1.885f, 1.545f),
                new Vector4(.194f, .122f, 1.912f, 1.515f), new Vector4(.135f, .146f, 1.936f, 1.47f), new Vector4(.045f, .158f, 1.934f, 1.43f), new Vector4(-.045f, .152f, 1.896f, 1.43f),
                new Vector4(-.120f, .124f, 1.822f, 1.43f), new Vector4(-.165f, .078f, 1.715f, 1.44f), new Vector4(-.185f, 0, 1.56f, 1.56f)
            };
            Skin(18, rows.Length - 1, (u, v) =>
            {
                float k = Rules.Clamp(v, 0, 1) * (rows.Length - 1); int j = Math.Min((int)k, rows.Length - 2);
                var row = Vector4.Lerp(rows[j], rows[j + 1], k - j); float z = row.X, a = 2 * PI * u - PI, c = Cos(a), up = Max(0, c), down = Max(0, -c), cloth = Rules.Clamp((v - .4f) / .2f, 0, 1);
                float x = row.Y * Sin(a) * (1 - .10f * up * up * up) * (1 + (.10f + 1.05f * cloth) * down * (1.4f - down)) * (1 + .035f * cloth * Sin(9 * a) * Max(0, .6f - c));
                float y = middle + (c > 0 ? row.Z - middle : middle - row.W) * c;
                if (z > .03f) z -= .045f * down * down;
                if (broken) y = Min(y, 1.625f + .028f * Sin(23 * x + 1) * Cos(19 * z) + .12f * z);
                return new Vector3(x, y, z);
            }, (u, v) => Dye(stone, deep, Max(0, .66f - .20f * v * (rows.Length - 1)) + (v > .35f ? .10f * Max(0, Cos(2 * PI * u)) : 0)), Matte);
        }
    }
}
