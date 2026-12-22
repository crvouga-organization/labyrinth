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
            var side = Vector3.Zero;
            for (int k = 0; k < line.Length; k++)
            {
                var way = Vector3.Normalize(line[Math.Min(k + 1, line.Length - 1)] - line[Math.Max(k - 1, 0)]);
                // Carry the frame along, so that it never twists.
                side = k == 0 ? Vector3.Cross(way, Abs(way.Z) > .9f ? Y : Z) : side - way * Vector3.Dot(side, way);
                side = Vector3.Normalize(side);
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
            Turned(at, 8, Wax, Matte, (.035f, 0), (.030f, .005f), (.0235f, .010f), (.0212f, height * .55f), (.0205f, height - .004f), (.0175f, height), (.012f, height - pool), (0, height - pool - .001f));
            for (int i = 0; i < 2; i++)
            {
                float a = luck + 2.3f * i, long_ = height * (.35f + .3f * i);
                var out_ = new Vector3(Sin(a), 0, Cos(a));
                Rod(at + out_ * .0215f + Y * (height - long_), at + out_ * .0185f + Y * (height - .001f), .0062f, .0035f, Wax, Matte, 5, true, false);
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
                Lump(place, new Vector3(size, size * .74f, size * .86f), hot ? Ember : i % 3 == 0 ? 0x4b4643u : Soot, Matte, 6, 4, .42f, seed * 31 + (ulong)i);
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
            var bed = at + Y * (low + (high - low) * .55f);
            Coals(bed, rim * .86f, 11, lit, seed);
            if (lit) Fire(bed + Y * rim * .30f, rim * 1.15f, 5, rim * .42f);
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
        // teeth. Half of it does for one that lies in a niche.
        void Skull(Vector3 at, float yaw, float size, uint bone, bool half = false)
        {
            const int around = 14, along = 10;
            static float Near(Vector3 d, float x, float y, float z, float wide) { var c = Vector3.Normalize(new Vector3(x, y, z)); return Exp(-(d - c).LengthSquared() / wide); }
            Vector3 Way(float u, float v) { float a = 2 * PI * u, b = PI * v; return new Vector3(Sin(b) * Sin(a), -Cos(b), Sin(b) * Cos(a)); }
            float Hollow(Vector3 d) { d.X = Abs(d.X); return Near(d, .43f, .02f, .90f, .050f) + .7f * Near(d, 0, -.30f, .95f, .020f); }
            Vector3 On(float u, float v)
            {
                var d = Way(u, v); float side = Abs(d.X), down = Max(0, -d.Y), front = Max(0, d.Z);
                float r = 1 - .30f * Hollow(d) + .06f * Near(new Vector3(side, d.Y, d.Z), .62f, -.22f, .75f, .05f) + .05f * Near(new Vector3(side, d.Y, d.Z), .3f, .34f, .9f, .05f);
                var p = d * r * new Vector3(.76f, .92f, 1.04f);
                p.X *= 1 - .34f * down * front; p.Z *= 1 - .10f * down * front;
                // No jaw behind, only the hollow the neck went into.
                if (d.Z < .1f) p.Y *= 1 - .48f * down;
                return at + size * new Vector3(p.X * Cos(yaw) + p.Z * Sin(yaw), p.Y, p.Z * Cos(yaw) - p.X * Sin(yaw));
            }
            uint Tone(float u, float v)
            {
                var d = Way(u, v); float dark = Rules.Clamp(1.25f * Hollow(d), 0, .93f);
                if (d.Z > .3f && d.Y < -.55f && d.Y > -.9f) dark = Max(dark, (int)Round(u * around) % 2 == 0 ? .42f : .08f);
                return Dye(bone, 0x15110d, Max(dark, .30f * Max(0, -d.Y)));
            }
            int first = Indices.Count;
            Skin(around, along, On, Tone, Matte);
            if (!half) return;
            var back = -new Vector3(Sin(yaw), 0, Cos(yaw)) * (.25f * size) + at;
            for (int i = Indices.Count - 3; i >= first; i -= 3)
            {
                bool seen = false;
                for (int k = 0; k < 3; k++) seen |= Vector3.Dot(Vertices[Indices[i + k]].Position - back, new Vector3(Sin(yaw), 0, Cos(yaw))) > 0;
                if (!seen) Indices.RemoveRange(i, 3);
            }
        }

        // A long bone with its two knuckles at either end.
        void Shank(Vector3 from, Vector3 to, float thick, uint bone)
        {
            var way = Vector3.Normalize(to - from); var side = Vector3.Normalize(Vector3.Cross(way, Abs(way.Y) > .9f ? X : Y)) * thick;
            Rod(from, Vector3.Lerp(from, to, .3f), thick * 1.25f, thick * .8f, bone, Matte, 6, false, false);
            Rod(Vector3.Lerp(from, to, .3f), Vector3.Lerp(from, to, .7f), thick * .8f, thick * .8f, bone, Matte, 6, false, false);
            Rod(Vector3.Lerp(from, to, .7f), to, thick * .8f, thick * 1.25f, bone, Matte, 6, false, false);
            foreach (int e in Sides) { Lump(from + side * (.75f * e), new Vector3(1, .9f, 1) * (thick * 1.35f), bone, Matte, 6, 4); Lump(to + side * (.75f * e), new Vector3(1, .9f, 1) * (thick * 1.35f), bone, Matte, 6, 4); }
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

        // Whoever lies here, in stone: a long gown with folds down to the feet,
        // hands laid together and the head on a cushion. Z runs to the head.
        void Effigy(uint stone)
        {
            uint deep = Dye(stone, 0x35343a, .55f);
            const int around = 20, along = 11;
            // Half width, height and how deep the folds are, from the hem up.
            var rows = new[]
            {
                new Vector3(0, 0, 0), new Vector3(.17f, .115f, .10f), new Vector3(.215f, .135f, .11f), new Vector3(.20f, .120f, .10f), new Vector3(.185f, .118f, .085f), new Vector3(.18f, .125f, .06f),
                new Vector3(.175f, .135f, .04f), new Vector3(.19f, .155f, .02f), new Vector3(.215f, .165f, .01f), new Vector3(.225f, .150f, 0), new Vector3(.12f, .115f, 0), new Vector3(0, .07f, 0)
            };
            float[] z = { -.765f, -.76f, -.70f, -.52f, -.32f, -.12f, .06f, .22f, .36f, .46f, .53f, .56f };
            Vector3 Row(float v, out float at) { float t = Rules.Clamp(v, 0, 1) * along; int k = Math.Min((int)t, along - 1); at = z[k] + (z[k + 1] - z[k]) * (t - k); return Vector3.Lerp(rows[k], rows[k + 1], t - k); }
            float Fold(float u) => Sin(2 * PI * u * (around / 2) + PI / 4);
            Skin(around, along, (u, v) =>
            {
                var row = Row(v, out float at); float a = 2 * PI * u, r = 1 + row.Z * Fold(u);
                // Flat underneath, where it was never cut free of the slab.
                return new Vector3(-Sin(a) * row.X * r, Max(-.03f, Cos(a) * row.Y * r), at);
            }, (u, v) => { var row = Row(v, out _); return Dye(stone, 0x35343a, Max(.30f * (Fold(u) < 0 ? 1 : 0) * Min(1, row.Z * 12), Cos(2 * PI * u) < .1f ? .45f : 0)); }, Matte);
            foreach (int s in Sides)
            {
                // Shoulder, elbow and wrist, then the hand.
                Bent(stone, Matte, 7, .062f, .042f, new Vector3(s * .185f, .09f, .44f), new Vector3(s * .225f, .10f, .28f), new Vector3(s * .205f, .125f, .15f), new Vector3(s * .12f, .175f, .16f), new Vector3(s * .035f, .205f, .235f));
                Lump(new Vector3(s * .018f, .225f, .285f), new Vector3(.018f, .026f, .072f), stone, Matte, 7, 5);
                // Two shoes stand up out of the hem.
                Lump(new Vector3(s * .07f, .085f, -.775f), new Vector3(.044f, .085f, .042f), deep, Matte, 7, 5);
                Lump(new Vector3(s * .185f, .035f, .70f), new Vector3(.05f, .035f, .13f), Dye(stone, 0x35343a, .12f), Matte, 8, 5);
            }
            Lump(new Vector3(0, .035f, .70f), new Vector3(.215f, .055f, .145f), Dye(stone, 0x35343a, .12f), Matte, 12, 6);
            Rod(new Vector3(0, .085f, .52f), new Vector3(0, .12f, .62f), .06f, .062f, stone, Matte, 8, false, false);
            // A face under a hood that lies open on the cushion.
            Lump(new Vector3(0, .135f, .70f), new Vector3(.118f, .095f, .145f), Dye(stone, 0x35343a, .10f), Matte, 12, 8);
            Lump(new Vector3(0, .175f, .685f), new Vector3(.072f, .072f, .100f), stone, Matte, 10, 8);
            Rod(new Vector3(0, .238f, .705f), new Vector3(0, .262f, .665f), .010f, .015f, stone, Matte, 6);
            foreach (int s in Sides) Lump(new Vector3(s * .030f, .233f, .705f), new Vector3(.019f, .008f, .010f), deep, Matte, 6, 4);
            Lump(new Vector3(0, .236f, .632f), new Vector3(.024f, .008f, .006f), deep, Matte, 6, 4);
        }
    }
}
