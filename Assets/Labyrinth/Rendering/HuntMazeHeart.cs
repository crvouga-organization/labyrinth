using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The court of the drowned king, the oldest work on the island. He was cut
    // into its walls when they were laid, and the same courses run through his
    // face. Up to a man's height over the floor the stone stays plain, up to
    // six metres it is cut no deeper than a hand is wide, because whoever
    // climbs or fights here must find the wall where it is.
    internal sealed partial class Fittings
    {
        const uint Verdigris = 0x4f7f6e, Drowned = 0x6e4f2c;
        const float Shallow = 3, Deep = 6.2f;       // metres over the floor

        // Under the dark crust of the wall the rock is still its own colour.
        static uint Bare(Mason m) => Dye(MazeStone.Fresh(m.Rock), 0x83867a, .45f);
        static uint Crust(Mason m) => Dye(MazeStone.Fresh(m.Rock), 0x4c544c, .58f);

        // A carved face takes its courses along the wall it was cut from.
        const byte CutAlongX = Coursed | 16, CutAlongZ = Coursed | 8;

        static float Bump(float x, float y, float wide, float tall) => Exp(-(x * x) / (wide * wide) - y * y / (tall * tall));
        static float Step(float from, float to, float v) { float t = Rules.Clamp((v - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }

        // Half his width at a height over his chin, six metres to the brim.
        static float Broad(float y) => y < 0 ? 1.65f + .30f * y : y < 2 ? 1.65f + .19f * y : 2.03f - .05f * (y - 2);

        // How far he stands out of the wall, in metres.
        static float King(float x, float y)
        {
            float a = Abs(x), edge = 1 - x * x / (Broad(y) * Broad(y));
            if (edge <= 0) return 0;
            float body = y < 0 ? .84f + .22f * y : .84f + .20f * Step(0, 2, y) - .16f * Step(4.2f, 5.2f, y);
            float d = body * 1.08f * Pow(edge, .46f);
            d += .19f * Exp(-Pow((y - 3.66f + .16f * a * a) / .19f, 2)) * Step(1.62f, 1.1f, a);
            d -= .30f * Bump(a - .76f, y - 3.13f, .48f, .30f);
            // His eyes are shut. The lid is heavy and has a sharp lower rim.
            d += .25f * Bump(a - .76f, y - 3.10f, .37f, .19f) * Step(2.86f, 2.97f, y + .10f * (a - .76f) * (a - .76f));
            float up = Rules.Clamp((y - 1.98f) / 1.6f, 0, 1);
            d += .56f * (1 - .68f * up) * Exp(-Pow(x / (.19f + .12f * (1 - up)), 2)) * Step(1.80f, 2.02f, y) * Step(3.95f, 3.4f, y);
            d += .19f * Bump(a - .30f, y - 2.03f, .15f, .15f);
            d += .15f * Bump(a - 1.12f, y - 2.50f, .42f, .40f) - .13f * Bump(a - 1.16f, y - 1.62f, .36f, .42f);
            d += .17f * Bump(x, y - 1.45f, .56f, .11f) + .18f * Bump(x, y - 1.10f, .46f, .13f) - .15f * Bump(x, y - 1.275f, .66f, .05f);
            // The beard runs down in waves and takes the jaw with it.
            float beard = Rules.Clamp(Step(1.0f, .55f, y) + Step(1.0f, 1.32f, a) * Step(2.5f, 1.7f, y), 0, 1);
            d += beard * (.10f + .10f * Sin(a * 9.2f + 1.3f * Sin(y * 2.7f + .8f * a)));
            float hair = Step(1.50f, 1.72f, a) * Step(1.9f, 2.6f, y);
            d += hair * (.05f + .07f * Sin(y * 5.4f + 5 * a));
            return Max(0, d) * Min(1, edge * 7);
        }

        // Hollows that the sky cannot reach, 0 to 1.
        static float Hollow(float x, float y)
        {
            float a = Abs(x);
            return Rules.Clamp(.75f * Bump(a - .60f, y - 3.36f, .52f, .12f) + .6f * Bump(a - .76f, y - 2.84f, .40f, .07f) + .9f * Bump(x, y - 1.275f, .60f, .06f) +
                .6f * Bump(a - .22f, y - 1.84f, .22f, .08f) + .5f * Bump(a - .36f, y - 2.55f, .14f, .5f), 0, 1);
        }

        // How far a place lies back behind the stone around it, below zero on a
        // ridge. Centuries of soot and rain have darkened the one and washed
        // the other.
        static float Sunk(float x, float y)
        {
            const float r = .17f;
            float round = King(x - r, y) + King(x + r, y) + King(x, y - r) + King(x, y + r);
            return Rules.Clamp((round / 4 - King(x, y)) / .075f, -1, 1) * Min(1, 3 * (1 - x * x / (Broad(y) * Broad(y))));
        }

        static readonly float[] Cheeks = { 0, .11f, .22f, .34f, .46f, .60f, .74f, .88f, 1.02f, 1.18f, 1.36f, 1.55f, 1.74f, 1.90f, 2.03f };
        static readonly float[] Rises = { -1.3f, -1, -.7f, -.4f, -.1f, .2f, .45f, .7f, .9f, 1.02f, 1.12f, 1.21f, 1.28f, 1.35f, 1.45f, 1.57f, 1.72f, 1.86f, 1.98f, 2.12f, 2.32f,
            2.56f, 2.78f, 2.88f, 2.97f, 3.08f, 3.20f, 3.33f, 3.48f, 3.62f, 3.78f, 3.98f, 4.22f, 4.5f },
            Slight = { 0, .20f, .42f, .62f, .84f, 1.10f, 1.42f, 1.74f, 2.03f },
            Lesser = { -1.3f, -.7f, -.1f, .45f, .9f, 1.12f, 1.28f, 1.45f, 1.72f, 1.98f, 2.2f, 2.56f, 2.86f, 2.97f, 3.15f, 3.36f, 3.6f, 3.8f, 4.1f, 4.5f };

        // One head: `chin` metres over the foot of the side, at a scale, and as
        // deep as `relief` allows. Its crown is a band of the same bronze that
        // hangs over the court.
        static void Head(Mason m, Side s, float chin, float scale, float relief, ulong key)
        {
            var f = m.F;
            // Towards his outline he is still the wall he was cut from, or the
            // shadow of the recess that he looks out of.
            uint wall = relief < 1 ? Crust(m) : Dye(Crust(m), 0x14160f, .62f);
            // Low relief is all in how it takes the light, so it needs half the cuts.
            var rises = relief < 1 ? Lesser : Rises;
            var cheeks = relief < 1 ? Slight : Cheeks;
            int n = 2 * cheeks.Length - 1, first = f.Vertices.Count;
            byte lean = s.Way % 2 == 0 ? CutAlongZ : CutAlongX;
            uint tone = Dye(Bare(m), 0x8f8b79, .5f * Rules.Unit(key, 1));
            // One side of him has gone since, along a crack.
            float lost = Rules.Unit(key, 2) < .55f ? (Rules.Unit(key, 3) < .5f ? -1 : 1) * (.9f + .7f * Rules.Unit(key, 4)) : 9;
            float Out(float x, float y)
            {
                float d = King(x, y), over = (x - .35f * (y - 2.2f)) * Sign(lost) - Abs(lost);
                if (over > 0) d = Min(d, Max(0, .42f * d - .25f * over + .05f * Sin(x * 11 + y * 7)));
                return d;
            }
            for (int j = 0; j < rises.Length; j++)
            for (int i = 0; i < n; i++)
            {
                int k = i - cheeks.Length + 1;
                float y = rises[j], x = Sign(k) * cheeks[Math.Abs(k)] / 2.03f * Broad(y), e = .035f, a = Abs(x);
                float dx = (Out(x + e, y) - Out(x - e, y)) / (2 * e), dy = (Out(x, y + e) - Out(x, y - e)) / (2 * e);
                // Low relief is cut to read as if it were deeper.
                float gain = Max(relief, .45f);
                var normal = Vector3.Normalize(s.Out - s.Along * (dx * gain) - Y * (dy * gain));
                float tears = Exp(-Pow((a - .78f - .05f * Sin(y * 3)) / .15f, 2)) * Step(2.95f, 2.6f, y) * Step(-1.2f, 1.6f, y);
                float sunk = Sunk(x, y);
                uint cut = Dye(Dye(tone, sunk > 0 ? 0x23261fu : 0xb0ab96u, sunk > 0 ? Max(.80f * Hollow(x, y), .74f * sunk) : .80f * Hollow(x, y) - .45f * sunk * (1 - Hollow(x, y))), Verdigris, .75f * tears);
                bool rim = Math.Abs(k) == cheeks.Length - 1 || j == 0;
                float edge = 1 - x * x / (Broad(y) * Broad(y)), inward = Step(-.02f, relief < 1 ? .52f : .34f, edge) * Step(-1.36f, -.5f, y);
                cut = Dye(wall, cut, rim ? 0 : inward);
                f.Vertices.Add(new Vertex(s.At(x * scale, chin + y * scale, rim ? -.04f : Out(x, y) * scale * relief + .005f), normal, cut, Matte, DistrictPanels.Stone, lean));
            }
            bool turned = Vector3.Dot(Vector3.Cross(s.Along, Y), s.Out) < 0;
            for (int j = 0; j + 1 < rises.Length; j++)
            for (int i = 0; i + 1 < n; i++)
            {
                int a = first + j * n + i, b = a + 1, c = b + n, d = a + n;
                if (turned) { f.Indices.Add(a); f.Indices.Add(c); f.Indices.Add(b); f.Indices.Add(a); f.Indices.Add(d); f.Indices.Add(c); }
                else { f.Indices.Add(a); f.Indices.Add(b); f.Indices.Add(c); f.Indices.Add(a); f.Indices.Add(c); f.Indices.Add(d); }
            }
            // The crown: a band round his brow and points that lean out.
            const int parts = 14;
            float brim = Broad(4.5f) + .03f;
            Vector3 On(float t, float y, float more)
            {
                float x = brim * Sin(t * PI / 2);
                return s.At(x * scale, chin + y * scale, (King(x * .985f, 4.4f) + .10f + more) * scale * relief);
            }
            for (int i = 0; i < parts; i++)
            {
                float a = 2f * i / parts - 1, b = 2f * (i + 1) / parts - 1, c = (a + b) / 2;
                uint metal = Dye(Drowned, Verdigris, .25f + .5f * Rules.Unit(key, (ulong)(20 + i)));
                void Plate(Vector3 p, Vector3 q, Vector3 r, Vector3? t) { if (turned) f.Face(q, p, t ?? r, metal, Metal, t.HasValue ? r : (Vector3?)null); else f.Face(p, q, r, metal, Metal, t); }
                Plate(On(a, 4.38f, 0), On(b, 4.38f, 0), On(b, 5.02f, .06f), On(a, 5.02f, .06f));
                Plate(On(a, 5.02f, .06f), On(b, 5.02f, .06f), On(b, 5.02f, -.7f), On(a, 5.02f, -.7f));
                if (i % 2 == 0 || Rules.Unit(key, (ulong)(40 + i)) < .2f) continue;
                float tall = 5.62f + .5f * (1 - c * c);
                Plate(On(a + .02f, 5, .05f), On(b - .02f, 5, .05f), On(c, tall, .16f), null);
                Plate(On(b - .02f, 5, .05f), On(c, 5, -.12f), On(c, tall, .16f), null);
                Plate(On(c, 5, -.12f), On(a + .02f, 5, .05f), On(c, tall, .16f), null);
            }
        }

        // A round limb through a few points, smooth across its length.
        void Limb(Vector3[] way, float[] thick, uint color, byte kind, byte panel, byte lean)
        {
            const int sides = 7;
            int first = Vertices.Count, n = way.Length;
            var across = Vector3.Normalize(Vector3.Cross(way[1] - way[0], way[2] - way[1]));
            for (int j = 0; j < n; j++)
            {
                var run = Vector3.Normalize(way[Math.Min(n - 1, j + 1)] - way[Math.Max(0, j - 1)]);
                var over = Vector3.Cross(run, across);
                for (int i = 0; i < sides; i++)
                {
                    float t = 2 * PI * i / sides;
                    var normal = across * Cos(t) + over * Sin(t);
                    Vertices.Add(new Vertex(way[j] + normal * thick[j], normal, color, kind, panel, lean));
                }
            }
            for (int j = 0; j + 1 < n; j++)
            for (int i = 0; i < sides; i++)
            {
                int a = first + j * sides + i, b = first + j * sides + (i + 1) % sides, c = b + sides, d = a + sides;
                Indices.Add(a); Indices.Add(b); Indices.Add(c); Indices.Add(a); Indices.Add(c); Indices.Add(d);
            }
            for (int i = 1; i + 1 < sides; i++) { int e = first + (n - 1) * sides; Indices.Add(e); Indices.Add(e + i); Indices.Add(e + i + 1); }
        }

        // The wall over him was carried out on corbels, and he looks out of an
        // opening that was left in it. It follows his cheeks and shuts over his
        // crown, so that the same courses run from the wall into his hair.
        static void Recess(Mason m, Side s, float from, float top, float chin, float scale)
        {
            const float half = 5.34f, near = .10f;
            var f = m.F;
            uint stone = 0x7d7a70, dark = Dye(Crust(m), 0x0d0f0a, .80f);
            byte cut = s.Way % 2 == 0 ? CutAlongZ : CutAlongX;
            // Half the opening at a height over his chin.
            float Wide(float y) => y < 4.5f ? (Broad(y) + near) * scale : (Broad(4.5f) + near) * scale * Sqrt(Max(0, 1 - Pow(Max(0, y - 4.95f) / .80f, 2)));
            var steps = new List<float> { from };
            foreach (float y in new[] { -.8f, -.1f, .7f, 1.5f, 2.3f, 3.2f, 4.2f, 4.95f, 5.2f, 5.4f, 5.55f, 5.66f, 5.75f })
                if (chin + y * scale > from + .1f && chin + y * scale < top - .1f) steps.Add(chin + y * scale);
            steps.Add(top);
            var turned = Vector3.Dot(Vector3.Cross(s.Along, Y), s.Out) < 0;
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint color, byte panel, byte lean)
            {
                var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                if (n.LengthSquared() > .5f) f.Stone(turned ? new[] { b, a, d, c } : new[] { a, b, c, d }, turned ? -n : n, color, panel, lean);
            }
            for (int i = 0; i + 1 < steps.Count; i++)
            {
                float y0 = steps[i], y1 = steps[i + 1], w0 = Wide((y0 - chin) / scale), w1 = Wide((y1 - chin) / scale);
                if (w0 < .05f && w1 < .05f)
                {
                    Quad(s.At(-half, y0, Out0), s.At(half, y0, Out0), s.At(half, y1, Out0), s.At(-half, y1, Out0), stone, DistrictPanels.Stone, Coursed);
                    continue;
                }
                Quad(s.At(-half, y0, Out0), s.At(-w0, y0, Out0), s.At(-w1, y1, Out0), s.At(-half, y1, Out0), stone, DistrictPanels.Stone, Coursed);
                Quad(s.At(w0, y0, Out0), s.At(half, y0, Out0), s.At(half, y1, Out0), s.At(w1, y1, Out0), stone, DistrictPanels.Stone, Coursed);
                // The sides of the opening, and the wall at the back of it.
                Quad(s.At(-w0, y0, Out0), s.At(-w0, y0, 0), s.At(-w1, y1, 0), s.At(-w1, y1, Out0), dark, DistrictPanels.Stone, 0);
                Quad(s.At(w0, y0, 0), s.At(w0, y0, Out0), s.At(w1, y1, Out0), s.At(w1, y1, 0), dark, DistrictPanels.Stone, 0);
                Quad(s.At(-w0, y0, .012f), s.At(w0, y0, .012f), s.At(w1, y1, .012f), s.At(-w1, y1, .012f), dark, DistrictPanels.Stone, cut);
            }
            // Its foot, its ends and the ledge on top.
            float open = Wide((from - chin) / scale);
            foreach (int e in Sides)
            {
                float a = e < 0 ? -half : open, b = e < 0 ? -open : half;
                Quad(s.At(a, from, 0), s.At(b, from, 0), s.At(b, from, Out0), s.At(a, from, Out0), Dye(stone, 0x1c1c18, .5f), DistrictPanels.Stone, 0);
                Quad(s.At(half * e, from, e < 0 ? 0 : Out0), s.At(half * e, from, e < 0 ? Out0 : 0), s.At(half * e, top, e < 0 ? Out0 : 0), s.At(half * e, top, e < 0 ? 0 : Out0), stone, DistrictPanels.Stone, Coursed);
                for (float x = open + .45f; x < half - .2f; x += 1.02f)
                    f.Block(s.At(e * x, from - .15f, .14f), Abs(s.Along.X) > .5f ? .40f : .28f, .30f, Abs(s.Along.X) > .5f ? .28f : .40f, stone, Matte, .03f);
            }
            Quad(s.At(-half, top, Out0), s.At(half, top, Out0), s.At(half, top, 0), s.At(-half, top, 0), stone, DistrictPanels.Stone, 0);
        }
        const float Out0 = .36f;

        // One flat stone face with its own courses.
        void Stone(Vector3[] c, Vector3 n, uint color, byte panel, byte lean)
        {
            int first = Vertices.Count;
            foreach (var p in c) Vertices.Add(new Vertex(p, n, color, Matte, panel, lean));
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) Indices.Add(first + i);
        }

        // He still holds the gate: both hands over one bar of bronze.
        static void Grip(Mason m, Side s, float y, float scale, ulong key)
        {
            var f = m.F;
            const float away = .60f, thick = .15f;
            f.Rod(s.At(-4.7f, y, away), s.At(4.7f, y, away), thick, thick, Dye(Drowned, Verdigris, .5f), Metal, 9);
            foreach (int e in Sides)
            {
                f.Rod(s.At(e * 4.45f, y, -.05f), s.At(e * 4.45f, y, away + .2f), .21f, .19f, Dye(Drowned, Verdigris, .35f), Metal, 8, false);
                float x = e * 2.95f * scale + e * .35f;
                uint skin = Dye(Bare(m), 0x8f8b79, .3f);
                f.Lump(s.At(x, y + .40f, .26f), new Vector3(Abs(s.Along.X) > .5f ? .78f : .36f, .30f, Abs(s.Along.X) > .5f ? .36f : .78f), skin, Matte, 10, 6);
                for (int i = 0; i < 4; i++)
                {
                    if (Rules.Unit(key, (ulong)(60 + i + 4 * e)) < .12f) continue;
                    float u = x + (i - 1.5f) * .37f, k = i == 0 || i == 3 ? .9f : 1;
                    f.Limb(new[] { s.At(u, y + .40f, .28f), s.At(u, y + .40f, .63f), s.At(u, y + .12f, .92f), s.At(u, y - .22f * k, .92f), s.At(u, y - .42f * k, .78f) },
                        new[] { .17f, .185f, .175f, .16f, .10f }, Dye(skin, 0x2a2d26, .08f * i), Matte, 0, 0);
                }
            }
        }

        // The wall of the king's court that a visitor sees first, and the rest.
        static void Throne(Mason m, Side s, int d)
        {
            // The side is measured from the lowest ground at its foot.
            float floor = m.Bay.Y - (s.At(0, 0).Y + m.Origin.Y), top = s.Height;
            var f = m.F;
            ulong key = Rules.Stream(m.Seed, 0x6b696e67UL + (ulong)d);
            foreach (float y in new[] { 2.86f, 4.42f })
                if (floor + y + .1f < top) f.Board(s, 0, floor + y, .02f, 10.4f, .13f, .07f, Dye(Drowned, Verdigris, .45f + .3f * Rules.Unit(key, (ulong)y)), Metal);
            if (Foremost(m) != d) return;
            // Heights to climb and fight in count from the highest ground there.
            float stand = floor;
            Point way = Maze.Ways[d], foot = m.Bay.At + way * 5.34f;
            for (float x = -4.8f; x <= 4.8f; x += 1.2f)
                for (float z = 0; z <= 2.4f; z += .8f) stand = Max(stand, m.Ground(foot - way * z + way.Right * x) - (m.Bay.Y - floor));
            // As high as the wall stands along all of its length.
            float over = top + .34f;
            for (float x = -5.1f; x <= 5.1f; x += .85f) over = Min(over, m.Plan.Crest(foot + way * .6f + way.Right * x, way.Right) - m.Bay.Y + floor - .06f);
            float room = over - stand - Deep;
            if (room > 4.7f)
            {
                // 1.3 of beard, 5.8 to where the opening shuts over his brow.
                float scale = Min(1.15f, (room - .6f) / 7.05f), chin = stand + Deep + .25f + 1.3f * scale;
                Head(m, s, chin, scale, 1, key);
                float from = stand + Deep + .32f;
                Recess(m, s, from, over, chin, scale);
                Grip(m, s, stand + Deep + .55f, scale, key);
                m.Keep(s, d, 0, (from + over) / 2, 10.4f, over - from + .8f);
                return;
            }
            room = top - stand - Shallow;
            if (room < 2.2f) return;
            float small = Min(.62f, room / 6.4f);
            Head(m, s, stand + Shallow + 1.3f * small, small, .10f / (small * 1.8f), key);
            m.Keep(s, d, 0, stand + Shallow + 3.2f * small, 4.4f * small, 6.6f * small);
        }

        // Opposite a way in if a wall stands there, and the highest of those.
        static int Foremost(Mason m)
        {
            int best = -1;
            float most = float.MinValue;
            for (int d = 0; d < 4; d++)
            {
                if ((m.Bay.Links & 1 << d) != 0) continue;
                float worth = Min(18, m.Plan.Crest(m.Bay.At + Maze.Ways[d] * 5.94f, Maze.Ways[d].Right) - m.Bay.Y) + ((m.Bay.Links & 1 << (d ^ 2)) != 0 ? 6 : 0);
                if (worth > most) { most = worth; best = d; }
            }
            return best;
        }

        // His crown, on chains from the corners of the court where he waits.
        static void Crown(Mason m)
        {
            const float clear = 7.3f, wide = 2.3f, half = Maze.Pitch / 2;
            var holds = new List<(Point At, float Top)>();
            foreach (int x in Sides)
            foreach (int z in Sides)
            {
                Point at = m.Bay.At + new Point(x, z) * half;
                float top = float.MinValue;
                foreach (var wall in m.Island.Walls) if (wall.Contains(at, .05f)) top = Max(top, wall.Top);
                if (top - m.Bay.Y > clear + 2) holds.Add((m.Bay.At + new Point(x, z) * (half - .75f), Min(top - .5f, m.Bay.Y + 15)));
            }
            if (holds.Count < 3) return;
            float ground = float.MinValue, low = float.MaxValue;
            for (int x = -4; x <= 4; x += 2) for (int z = -4; z <= 4; z += 2) ground = Max(ground, m.Ground(m.Bay.At + new Point(x, z)));
            foreach (var h in holds) low = Min(low, h.Top);
            float y = Max(ground + clear, Min(low - 1.8f, ground + 9.5f));
            if (y > low - .8f) return;
            var f = m.F;
            // Three chains hold it, so one side hangs lower than the other.
            Point tip = default;
            foreach (var h in holds) tip += (h.At - m.Bay.At) * (1f / holds.Count);
            tip = tip * (holds.Count == 3 ? .07f : .02f);
            Vector3 On(float a, float r, float up) { Point p = new Point(Sin(a), Cos(a)) * r; return m.Put(m.Bay.At + p, y + up + Max(0, .55f + p.Dot(tip))); }
            const int parts = 24;
            for (int i = 0; i < parts; i++)
            {
                float a = 2 * PI * i / parts, b = 2 * PI * (i + 1) / parts, c = (a + b) / 2;
                uint metal = Dye(Drowned, Verdigris, .2f + .5f * Rules.Unit(m.Seed, (ulong)(900 + i)));
                f.Face(On(a, wide, 0), On(b, wide, 0), On(b, wide + .07f, .62f), metal, Metal, On(a, wide + .07f, .62f));
                f.Face(On(b, wide - .09f, 0), On(a, wide - .09f, 0), On(a, wide - .02f, .62f), metal, Metal, On(b, wide - .02f, .62f));
                f.Face(On(a, wide - .09f, 0), On(b, wide - .09f, 0), On(b, wide, 0), metal, Metal, On(a, wide, 0));
                if (i % 2 == 0) continue;
                float tall = 1.35f + (i % 4 == 1 ? .5f : 0);
                f.Face(On(a, wide + .06f, .58f), On(b, wide + .06f, .58f), On(c, wide + .24f, tall), metal, Metal);
                f.Face(On(b, wide - .03f, .58f), On(a, wide - .03f, .58f), On(c, wide + .24f, tall), metal, Metal);
            }
            foreach (var h in holds)
            {
                var from = m.Put(h.At, h.Top);
                var to = On(Atan2(h.At.X - m.Bay.At.X, h.At.Z - m.Bay.At.Z), wide + .02f, .5f);
                int links = (int)Rules.Clamp(Round(Vector3.Distance(from, to) / .5f), 6, 18);
                Vector3 At(float t) => Vector3.Lerp(from, to, t) - Y * (1.4f * t * (1 - t) * Min(1, (from.Y - to.Y) / 4));
                for (int i = 0; i < links; i++)
                    f.Rod(At((i - .1f) / links), At((i + 1.1f) / links), i % 2 == 0 ? .075f : .035f, i % 2 == 0 ? .075f : .035f, Dye(Iron, Verdigris, .3f), Metal, 4, false, false);
            }
        }
    }
}
