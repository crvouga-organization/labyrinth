using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What hangs on the surveyed walls and over the lanes. All of it stands
    // clear above a head or lies flat on the stone, so nobody bumps into it.
    internal sealed partial class Fittings
    {
        static void Dress(Mason m, int index)
        {
            float ground = m.Ground(m.Bay.At);
            if (m.Area == AreaKind.Heart && m.Plan.Arena.Distance(m.Bay.At) < 3) Crown(m);
            foreach (var rib in m.Plan.Vaults)
                if (rib.Bay == index) Arch(m.F, m.Put(rib.At, rib.Spring), rib);
            for (int d = 0; d < 4; d++)
            {
                Point way = Maze.Ways[d], foot = m.Bay.At + way * 5.34f;
                bool open = (m.Bay.Links & 1 << d) != 0;
                if (!open)
                {
                    // Looking at the wall from the court, so out of it is back.
                    int back = (d + 2) & 3;
                    float low = Min(m.Ground(foot), Min(m.Ground(foot + way.Right * 4), m.Ground(foot - way.Right * 4)));
                    float top = Min(m.Area == AreaKind.Heart ? 40 : 9.5f, m.Plan.Crest(foot + way * .6f, way.Right) - low - .4f);
                    if (top < 3.5f) continue;
                    // Nothing hangs where a ladder leans.
                    bool leant = false;
                    foreach (var spot in m.Plan.Spots) leant |= spot.Kind == SpotKind.Ladder && spot.Arg < 2 && spot.Facing.Dot(way) > .5f && spot.At.Distance(foot) < 4;
                    if (leant) continue;
                    Lightly(m, () => Hang(m, new Side(m.Put(foot, low), back, 10.4f, top, true), d));
                    continue;
                }
                int next = m.Plan.Maze.Beside(index, d);
                bool border = next >= 0 && m.Plan.AreaOf(next) != m.Area;
                if (next < 0 || next < index && !border) continue;
                Over(m, m.Bay.At + way * (border ? 5.5f : 6), way.Right, ground, d);
            }
        }

        // A pointed or a round timber rib, from wall to wall across an opening.
        static void Rib(Mason m, Point at, Point along, float spring, float crown, float power, float thick, float deep, uint color)
        {
            const int n = 10;
            Vector3 On(float t, float grow)
            {
                float x = t * 2 - 1, y = spring + (crown - spring) * Pow(1 - Pow(Abs(x), power), 1 / 1.6f);
                return m.Put(at + along * (x * (5.4f + grow)), y + grow);
            }
            var side = new Vector3(-along.Z, 0, along.X) * (deep * .5f);
            for (int i = 0; i < n; i++)
            {
                float t0 = (float)i / n, t1 = (i + 1f) / n;
                uint shade = Dye(color, 0x3a3a38, .25f * m.Roll());
                Wedge(m, On(t0, 0), On(t1, 0), On(t1, thick), On(t0, thick), side, side, shade, Wood, false, false);
            }
        }

        // The ends of a span lie in the walls. Two stones step out of a wall
        // under a timber. Where a wall has come down below it, a post on what is
        // left of the wall carries that end. Without a wall on both sides there
        // is nothing to span.
        static bool Carried(Mason m, Point at, Point along, float y, float wide, uint color, byte kind)
        {
            Point Foot(int e) => at + along * (e * 5.6f);
            float Top(int e) => m.Plan.Crest(at + along * (e * 5.8f), along);
            foreach (int e in Sides) if (Top(e) < m.Ground(Foot(e)) + 1.5f) return false;
            foreach (int e in Sides)
            {
                float low = Top(e) - .1f, high = y + wide;
                if (Top(e) < y) m.F.Block(m.Put(Foot(e), (low + high) / 2), wide, high - low, wide, color, kind, .02f);
                else if (kind == Wood)
                    for (int k = 0; k < 2; k++)
                        Across(m, at + along * (e * (5.33f + .05f * k)), y + .03f - .23f * k, along, .34f - .1f * k, .22f, .6f - .08f * k, k == 0 ? 0x8a867bu : 0x757167u);
            }
            return true;
        }

        // A solid between two faces a hand or a wall apart. The four corners go
        // round it: inner edge, then outer edge. The ends are drawn if they show.
        static void Wedge(Mason m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 near, Vector3 far, uint color, byte kind, bool first, bool last, byte panel = 0)
        {
            var mid = (a + b + c + d) / 4;
            void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 t, uint dye)
            {
                if (Vector3.Dot(Vector3.Cross(q - p, r - p), (p + r) / 2 - mid) >= 0) m.F.Face(p, q, r, dye, kind, t, panel);
                else m.F.Face(q, p, t, dye, kind, r, panel);
            }
            Quad(a + near, b + near, c + near, d + near, color);
            Quad(a - far, b - far, c - far, d - far, color);
            Quad(a - far, b - far, b + near, a + near, Dye(color, 0x1c1c1c, .16f));
            Quad(d - far, c - far, c + near, d + near, color);
            if (first) Quad(a - far, d - far, d + near, a + near, color);
            if (last) Quad(b - far, c - far, c + near, b + near, color);
        }

        // An arch of cut stones across an opening, as deep as the walls it stands
        // on. Each side springs from a corbel above head height, and the wall is
        // made up behind its lowest stones. An old one has lost its middle: it
        // stands as far as each side can carry itself, and ends in whole stones.
        // Where there is no wall to spring from there is no arch.
        static float? Arch(Mason m, Point at, Point along, float ground, float spring, float crown, float power, float thick, float deep, uint color, bool broken = false)
        {
            const float half = 4.96f, face = 5.34f, key = .32f;
            float left = m.Plan.Crest(at - along * 5.8f, along), right = m.Plan.Crest(at + along * 5.8f, along), low = Min(left, right);
            if (!broken && low < spring + .3f)
            {
                // Lower walls carry a lower arch, while a tall sailor can still pass.
                float drop = spring + .3f - low;
                spring -= drop; crown -= drop;
                if (low < -900 || spring < ground + 2.9f) return null;
            }
            var luck = new Luck(Rules.Stream(m.Seed, 0x41726368UL + (ulong)(long)Round(at.X * 4 + at.Z * 1024)));
            var side = new Vector3(-along.Z, 0, along.X) * (deep * .5f);
            Vector2 crownstone = default;
            foreach (int e in Sides)
            {
                float top = e < 0 ? left : right, from = spring;
                if (broken)
                {
                    from = Min(spring, top - .7f);
                    if (from < ground + 2.9f) continue;
                }
                float rise = crown - spring;
                // The curve from this side's springing, and square out of it.
                Vector2 On(float u)
                {
                    float x = Cos(PI * u);
                    return new Vector2(half * x, from + rise * Pow(Max(0, 1 - Pow(Abs(x), power)), 1 / 1.6f));
                }
                Vector2 Out(float u)
                {
                    var t = On(Min(1, u + .004f)) - On(Max(0, u - .004f));
                    t /= t.Length();
                    return new Vector2(t.Y, -t.X);
                }
                Vector3 Put(Vector2 p) => m.Put(at + along * (e * p.X), p.Y);
                // Joints a forearm apart along the curve, up to the keystone.
                const int fine = 120;
                var run = new float[fine + 1];
                for (int i = 1; i <= fine; i++) run[i] = run[i - 1] + Vector2.Distance(On(.5f * (i - 1) / fine), On(.5f * i / fine));
                int n = (int)Round((run[fine] - key) / .62f);
                float Joint(int i)
                {
                    float want = (run[fine] - key) * i / n;
                    int k = 1;
                    while (k < fine && run[k] < want) k++;
                    return .5f * (k - 1 + (want - run[k - 1]) / Max(1e-4f, run[k] - run[k - 1])) / fine;
                }
                int stands = broken ? 3 + (int)(luck.Roll() * 3.99f) : e < 0 ? n + 1 : n;
                var spans = new Vector2[stands + 1];    // from where to where each stone goes, square out of the curve
                for (int i = 0; i < stands; i++)
                {
                    // No two stones were cut alike. An open joint parts each from
                    // the next, and what broke off left the last one split.
                    bool end = broken && i == stands - 1;
                    float open = .022f / run[fine] * .5f, u0 = Joint(i), u1 = i < n ? Joint(i + 1) - open : 1 - u0, slip = end ? .05f + .05f * luck.Roll() : 0;
                    float set = .05f * (luck.Roll() - .5f);
                    Vector2 p = Out(u0), q = Out(u1), a = On(u0) + p * set, b = On(u1) + q * set, down = new Vector2(0, -slip);
                    float tall = thick + .09f * luck.Roll(), other = end ? tall * (.72f + .3f * luck.Roll()) : tall;
                    spans[i] = new Vector2(set, set + tall * (end ? .75f : 1));
                    if (!broken && i == n) crownstone = spans[i];
                    float near = 1 - .11f * luck.Roll(), far = 1 - .11f * luck.Roll();
                    uint shade = Dye(color, luck.Roll() < .5f ? 0xb3a993u : 0x514d45u, .10f + .38f * luck.Roll());
                    if (!end) { Wedge(m, Put(a), Put(b + down), Put(b + q * other + down), Put(a + p * tall), side * near, side * far, shade, Matte, true, true, Courses(i)); continue; }
                    // Split along the wall: one half reaches further than the other.
                    float split = .5f * (luck.Roll() - .5f);
                    for (int k = 0; k < 2; k++)
                    {
                        float length = k == 0 ? 1 : .35f + .3f * luck.Roll(), lower = k == 0 ? .75f : 1, lean = .10f * (luck.Roll() - .5f);
                        Vector2 c = Vector2.Lerp(a, b, length) + down * length, r = Vector2.Normalize(Vector2.Lerp(p, q, length)), way = new Vector2(-r.Y, r.X);
                        Wedge(m, Put(a), Put(c + way * lean), Put(c + r * (tall * lower) - way * lean), Put(a + p * tall), k == 0 ? side * near : side * (split - .02f), k == 0 ? side * -(split + .02f) : side * far, shade, Matte, true, true, Courses(i + k));
                    }
                }
                // The lime in each joint, a finger in from the stones on both sides
                // of it. Without it the sky would shine through.
                spans[stands] = crownstone;
                for (int i = 1; i <= (broken ? stands - 1 : n); i++)
                {
                    float by = .045f / run[fine] * .5f, foot = Max(spans[i - 1].X, spans[i].X) + .010f, head = Min(spans[i - 1].Y, spans[i].Y) - .012f;
                    Vector2 a = On(Joint(i) - by), b = On(Joint(i) + by), p = Out(Joint(i) - by), q = Out(Joint(i) + by);
                    Wedge(m, Put(a + p * foot), Put(b + q * foot), Put(b + q * head), Put(a + p * head), side * .84f, side * .84f, Dye(color, 0x3f3b33, .6f), Matte, false, false);
                }
                // The wall made up behind the lowest stones, in level beds.
                float reach = Min(top - .12f, On(Joint(stands < n ? stands : n)).Y + .1f), y = from;
                for (int row = 0; row < 7 && y + .3f < reach; row++)
                {
                    float bed = .34f + .12f * luck.Roll(), mid = y + bed * .5f, x = 0;
                    for (int k = 0; k < 60; k++)
                    {
                        float u = .5f * k / 60;
                        var p = On(u) + Out(u) * (thick * .7f);
                        if (p.Y >= mid) { x = p.X; break; }
                    }
                    if (broken && x < face - .5f) x = Max(x, face - .5f - .5f * luck.Roll());
                    float wide = face + .12f - x;
                    if (wide > .12f) Across(m, at + along * (e * (x + wide / 2)), mid, along, wide, bed - .012f, deep * (.86f + .06f * luck.Roll()), Dye(color, 0x5b574e, .3f * luck.Roll()));
                    y += bed;
                }
                // Three stones step out of the wall under it, each further than the last.
                float under = from;
                for (int k = 0; k < 3; k++)
                {
                    float step = k == 0 ? .22f : .3f, proud = face - half + .07f - .13f * k;
                    Across(m, at + along * (e * (face + .1f - (proud + .1f) / 2)), under - step / 2, along, proud + .1f, step - .012f, deep + .08f - .07f * k, Dye(color, k == 0 ? 0xa79d88u : 0x5b574eu, .2f));
                    under -= step;
                }
            }
            return broken ? null : crown;
        }

        // A dressed stone that lies along a wall line, whichever way that runs.
        static void Across(Mason m, Point at, float y, Point along, float wide, float high, float deep, uint color)
        {
            bool x = Abs(along.X) > .5f;
            m.F.Block(m.Put(at, y), x ? wide : deep, high, x ? deep : wide, color, Matte, .03f);
        }

        // A rope, chain or line that sags between two points.
        static void Line(Mason m, Vector3 a, Vector3 b, float sag, float r, uint color, byte kind, int n = 8)
        {
            Vector3 last = a;
            for (int i = 1; i <= n; i++)
            {
                float t = (float)i / n;
                var p = Vector3.Lerp(a, b, t) - Y * (sag * 4 * t * (1 - t));
                m.F.Rod(last, p, r, r, color, kind, 4, false, false);
                last = p;
            }
        }

        // Washing on a line. It is gathered at the pegs, falls in folds and
        // swings out at the hem. Both faces are drawn.
        void Sheet(Vector3 peg, Vector3 wide, float drop, Vector3 blow, uint color, float fall)
        {
            const int across = 9, down = 3;
            var side = Vector3.Normalize(Vector3.Cross(wide, Y));
            Vector3 At(float u, float v) => peg + wide * (u + .035f * Sin(fall + 5 * u) * v) + blow * (v * v) + side * ((.03f + .035f * v) * Sin(fall + 11 * u)) -
                Y * (drop * v * (.95f + .05f * Sin(fall * 2 + 3 * u)) + .10f * u * (1 - u) * (1 - v));
            foreach (int face in Sides)
            {
                int first = Vertices.Count;
                for (int j = 0; j <= down; j++)
                for (int i = 0; i <= across; i++)
                {
                    float u = (float)i / across, v = (float)j / down;
                    var n = Vector3.Normalize(Vector3.Cross(At(u + .02f, v) - At(u - .02f, v), At(u, v - .02f) - At(u, v + .02f)));
                    Vertices.Add(new Vertex(At(u, v), n * face, Dye(color, 0x3a332a, .30f * v), Weave));
                }
                for (int j = 0; j < down; j++)
                for (int i = 0; i < across; i++)
                {
                    int a = first + j * (across + 1) + i, b = a + 1, c = a + across + 2, d = a + across + 1;
                    if (face > 0) { Indices.Add(a); Indices.Add(d); Indices.Add(c); Indices.Add(a); Indices.Add(c); Indices.Add(b); }
                    else { Indices.Add(a); Indices.Add(c); Indices.Add(d); Indices.Add(a); Indices.Add(b); Indices.Add(c); }
                }
            }
        }

        // A hanging on a rod against a wall. Its folds are shallow under the rod
        // and deepen as the cloth falls. The hem is worn and darkened with damp.
        // The wall hides its back, so only the front is drawn.
        static void Hanging(Mason m, Side s, float x, float top, float drop, float w, uint cloth, float away = .1f)
        {
            const int across = 14, down = 4;
            float turn = 6.28f * m.Roll();
            var worn = new float[across + 1];
            for (int i = 0; i <= across; i++) worn[i] = (i % 5 == 2 ? .75f : .3f) * m.Roll();
            Vector3 At(int i, float v)
            {
                float u = (float)i / across;
                return s.At(x + w * (u - .5f) * (1 - .06f * v), top - v * (drop - worn[i < 0 ? 0 : i > across ? across : i] * v), away + (.012f + .026f * v) * Sin(turn + 15 * u + 1.1f * Sin(turn + 4 * u)));
            }
            var f = m.F;
            int first = f.Vertices.Count;
            bool turned = false;
            for (int j = 0; j <= down; j++)
            for (int i = 0; i <= across; i++)
            {
                float v = (float)j / down;
                var n = Vector3.Normalize(Vector3.Cross(At(i + 1, v) - At(i - 1, v), At(i, v - .05f) - At(i, v + .05f)));
                turned = Vector3.Dot(n, s.Out) < 0;
                f.Vertices.Add(new Vertex(At(i, v), turned ? -n : n, Dye(cloth, 0x201b17, .08f + .42f * v * v * v), Weave));
            }
            for (int j = 0; j < down; j++)
            for (int i = 0; i < across; i++)
            {
                int a = first + j * (across + 1) + i, b = a + 1, c = a + across + 2, d = a + across + 1;
                if (turned) { f.Indices.Add(a); f.Indices.Add(c); f.Indices.Add(d); f.Indices.Add(a); f.Indices.Add(b); f.Indices.Add(c); }
                else { f.Indices.Add(a); f.Indices.Add(d); f.Indices.Add(c); f.Indices.Add(a); f.Indices.Add(c); f.Indices.Add(b); }
            }
        }

        static void Over(Mason m, Point at, Point along, float ground, int d)
        {
            Vector3 On(float x, float y) => m.Put(at + along * x, ground + y);
            switch (m.Area)
            {
                case AreaKind.Halls: Arch(m, at, along, ground, ground + 4.6f, ground + 8.2f, 1.25f, .55f, .9f, 0x8d897du); break;
                case AreaKind.Crypt:
                    float? soffit = Arch(m, at, along, ground, ground + 3.4f, ground + 5.4f, 2.1f, .7f, 1.1f, 0x6a686eu);
                    for (int i = 0; i < 3; i++)
                    {
                        float x = (i - 1) * 2.6f + m.Roll();
                        // Hang the lamp and the two cut cords only from
                        // surviving masonry, including a lowered arch.
                        if (!soffit.HasValue) continue;
                        float rise = 2 * Pow(1 - Pow(Abs(x) / 4.96f, 2.1f), 1 / 1.6f);
                        float anchor = soffit.Value - ground - 2 + rise + .12f;
                        Line(m, On(x, anchor), On(x + .05f, 3.6f), 0, .018f, Iron, Metal, 1);
                        if (i != 1) continue;
                        m.F.Lamp(On(x + .05f, 3.24f), 1.1f);
                        m.Glow(On(x + .05f, 3.34f), GlowKind.Cold);
                    }
                    break;
                case AreaKind.Flood: Arch(m, at, along, ground, ground + 3.2f, ground + 6.2f, 2, .6f, .9f, 0x6e5348u); break;
                case AreaKind.Library:
                    if (!Carried(m, at, along, ground + 5.2f, .42f, 0x5b3f2b, Wood)) break;
                    Rib(m, at, along, ground + 5.2f, ground + 7.4f, 1.6f, .4f, .5f, 0x5b3f2b);
                    Line(m, On(0, 7.3f), On(0, 4.3f), 0, .02f, Bronze, Metal, 1);
                    for (int i = 0; i < 8; i++) { float a = i * PI / 4; m.F.Rod(On(0, 4.3f), On(0, 4.2f) + new Vector3(Sin(a), .06f, Cos(a)) * .72f, .018f, .018f, Bronze, Metal, 4); m.Candle(On(0, 4.23f) + new Vector3(Sin(a), .04f, Cos(a)) * .72f, .12f); }
                    break;
                case AreaKind.Clock:
                    if (!Carried(m, at, along, ground + 5.86f, .3f, 0x4c4a46, Metal)) break;
                    for (int e = -1; e <= 1; e += 2)
                        m.F.Block(On(0, 6.2f + e * .32f), Abs(along.X) > .5f ? 11.4f : .3f, .09f, Abs(along.X) > .5f ? .3f : 11.4f, 0x4c4a46, Metal, .01f);
                    for (int i = -7; i < 7; i++) m.F.Rod(On(i * .75f, i % 2 == 0 ? 5.92f : 6.48f), On((i + 1) * .75f, i % 2 == 0 ? 6.48f : 5.92f), .035f, .035f, 0x5d5348, Metal, 4, false, false);
                    Line(m, On(1.2f, 5.9f), On(1.2f, 4.1f), 0, .02f, Iron, Metal, 1);
                    m.F.Rod(On(1.2f, 4.1f), On(1.2f, 3.92f), .06f, .34f, 0x3f4a48, Metal, 10);
                    m.Glow(On(1.2f, 3.86f), GlowKind.Lamp);
                    break;
                case AreaKind.Alleys:
                {
                    // Somebody hung this out a long time ago.
                    float h = 4.9f + .8f * m.Roll();
                    Vector3 a = On(-5.4f, h), b = On(5.4f, h + .3f);
                    bool tied = m.Plan.Crest(at - along * 5.8f, along) >= ground + h &&
                                m.Plan.Crest(at + along * 5.8f, along) >= ground + h + .3f;
                    if (tied) Line(m, a, b, .5f, .012f, Rope, Weave);
                    for (int i = 0; i < 7; i++)
                    {
                        if (m.Roll() < .3f) continue;
                        float t = (i + 1.2f) / 9, w = .55f + .4f * m.Roll(), drop = .7f + .7f * m.Roll(), blow = .16f * (m.Roll() - .2f);
                        var p = Vector3.Lerp(a, b, t) - Y * (.5f * 4 * t * (1 - t));
                        var x = new Vector3(along.X, 0, along.Z) * w;
                        var o = new Vector3(-along.Z, 0, along.X) * blow;
                        uint cloth = new[] { 0xb8ae98u, 0x7d5a4eu, 0x66717au, 0x9c8f6cu }[(int)(m.Roll() * 3.99f)];
                        if (tied) m.F.Sheet(p, x, drop, o, cloth, i * 1.7f + drop * 9);
                    }
                    break;
                }
                case AreaKind.Ruins:
                    if (m.Roll() < .75f) Arch(m, at, along, ground, ground + 4.2f, ground + 6.4f, 2, .5f, 1.05f, 0x857866, true);
                    else
                    {
                        // One tie beam is still up, wherever both walls carry it.
                        float y = Min(ground + 5.2f, Min(m.Plan.Crest(at - along * 5.8f, along), m.Plan.Crest(at + along * 5.8f, along)) - .4f);
                        if (y > ground + 3) m.F.Block(m.Put(at, y), Abs(along.X) > .5f ? 11 : .24f, .28f, Abs(along.X) > .5f ? .24f : 11, 0x4b3f34, Wood, .02f);
                    }
                    break;
                case AreaKind.Garden:
                    if (!Carried(m, at, along, ground + 4.2f, .28f, 0x7d6a4c, Wood)) break;
                    foreach (int end in Sides)
                        m.F.Block(On(end * 5.4f, 4.06f), Abs(along.X) > .5f ? .36f : 1.4f, .16f,
                            Abs(along.X) > .5f ? 1.4f : .36f, 0x67543f, Wood, .02f);
                    for (int e = -1; e <= 1; e += 2) m.F.Block(On(0, 4.2f) + new Vector3(-along.Z, 0, along.X) * (e * .5f), Abs(along.X) > .5f ? 10.8f : .12f, .16f, Abs(along.X) > .5f ? .12f : 10.8f, 0x7d6a4c, Wood);
                    for (int i = -7; i <= 7; i++)
                    {
                        m.F.Block(On(i * .72f, 4.33f), Abs(along.X) > .5f ? .09f : 1.7f, .1f, Abs(along.X) > .5f ? 1.7f : .09f, 0x74624a, Wood);
                    }
                    MantleGrowth.Arbour(m.Bed, m.Plan.Theme, On(0, 4.4f), new Vector3(along.X, 0, along.Z), 5.2f, .85f, Rules.Stream(m.Seed, 0x4172626fUL + (ulong)d));
                    break;
            }
        }

        // How far down a cloth may hang: over the heads of whoever stands on a
        // floor built against this wall, and not at all behind the gallows of a
        // swing, whose posts stand there.
        static float Free(Mason m, Side s, int d, float x, float half)
        {
            foreach (var loft in m.Plan.Lofts)
                if (loft.Bay == m.Index && loft.Gap == GapKind.Rope && ((loft.Near + loft.Far) * .5f - m.Bay.At).Dot(Maze.Ways[d]) > 2) return float.MaxValue;
            var at = s.At(x, 0) + m.Origin;
            float low = 0;
            foreach (var b in m.Plan.Built.All)
                if (b.Bay == m.Index && b.Kind is BuiltKind.Deck or BuiltKind.Stairs or BuiltKind.Trap &&
                    Abs(b.At.X - at.X) < b.Half.X + half * Abs(s.Along.X) + .3f && Abs(b.At.Z - at.Z) < b.Half.Z + half * Abs(s.Along.Z) + .3f)
                    low = Max(low, b.Top + b.Rise.Length - at.Y + 1.9f);
            return low;
        }

        // How high the fire in the middle of a wall hangs. Over the head of a
        // statue that stands before it, and nowhere if there is no room for it.
        static float Clear(Mason m, Side s, float y)
        {
            var at = s.At(0, 0, .5f) + m.Origin;
            foreach (var b in m.Plan.Built.All)
            {
                if (b.Bay != m.Index || b.Kind is BuiltKind.Raft or BuiltKind.Riser or BuiltKind.Door || b.Top < at.Y + y - .5f || b.Bottom > at.Y + y + 1 ||
                    Abs(b.At.X - at.X) > b.Half.X + .35f || Abs(b.At.Z - at.Z) > b.Half.Z + .35f) continue;
                if (b.Kind != BuiltKind.Statue) return 0;
                y = b.Top - at.Y + .5f;
            }
            return y + 1 < s.Height ? y : 0;
        }

        static void Hang(Mason m, Side s, int d)
        {
            float h = s.Height;
            var f = m.F;
            float pick = m.Roll();
            switch (m.Area)
            {
                case AreaKind.Halls:
                    foreach (float x in new[] { -4.9f, 0, 4.9f })
                    {
                        f.Board(s, x, h * .46f, .08f, .7f, h * .92f, .2f, 0x8a867a, Matte, .05f);
                        f.Board(s, x, h * .92f, .12f, .95f, .32f, .3f, 0x99958a, Matte, .05f);
                    }
                    f.Board(s, 0, h * .92f + .3f, .12f, 10.4f, .26f, .3f, 0x99958a, Matte, .04f);
                    // The painting ends under a course that stands out, level
                    // with the floor of the court: Fresco in LabyrinthBuilt.
                    float sill = m.Bay.Y - s.At(0, 0).Y - m.Origin.Y + 5.24f;
                    if (sill < h * .92f - .5f) f.Board(s, 0, sill, .03f, 10.4f, .15f, .14f, 0xa39d8c, Matte, .04f);
                    foreach (int e in Sides)
                    {
                        if (m.Roll() < .35f) continue;
                        // The same device on each: his crown, over the water.
                        float x = e * 2.45f, top = h * .84f, w = 1.5f, drop = Min(4.6f, top - Max(2.4f, Free(m, s, d, x, w / 2)));
                        if (drop < 1.6f) continue;
                        m.Keep(s, d, x, top - drop / 2, w + .2f, drop + .4f);
                        uint cloth = m.Plan.Theme == Theme.Haunted ? 0x33495cu : m.Plan.Theme == Theme.Plague ? 0x5c5a2cu : 0x6c2a28u;
                        Hanging(m, s, x, top, drop, w, cloth, .15f);
                        f.Rod(s.At(x - w * .56f, top, .17f), s.At(x + w * .56f, top, .17f), .035f, .035f, Bronze, Metal, 6);
                        f.Symbol(1, s.At(x, top - drop * .36f, .21f), s.Reading, .4f, 0xb08a3c);
                    }
                    float fire = Clear(m, s, 2.9f);
                    if (pick < .6f && fire > 0) Brazier(m, s, 0, fire);
                    break;
                case AreaKind.Heart: Throne(m, s, d); break;
                case AreaKind.Crypt:
                    f.Board(s, 0, Min(h, 4.9f), .1f, 10.4f, .3f, .24f, 0x6f6d74, Matte, .05f);
                    float facing = Atan2(s.Out.X, s.Out.Z);
                    // The first of them were laid in the wall itself, three
                    // deep, and some of the shelves have been walled up since.
                    for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 3; j++)
                    {
                        float x = (i - 1.5f) * 2.5f, y = 1.0f + j * 1.05f, luck = m.Roll();
                        if (y + .9f > Min(h, 4.9f) || luck < .16f) continue;
                        const float w = 1.95f, tall = .56f;
                        if (luck < .40f)
                        {
                            f.Board(s, x, y, .015f, w + .04f, tall + .06f, .05f, Dye(0xb3ac9a, 0x6a675f, .5f * m.Roll()), Matte);
                            if (luck < .30f) f.Symbol((int)(m.Roll() * 3.99f), s.At(x - .6f, y, .045f), s.Reading, .15f, 0x3a3630);
                            continue;
                        }
                        f.Panel(s, x - w / 2, y - tall / 2, x + w / 2, y + tall / 2, .012f, 0xa8a290, Matte, DistrictPanels.Niche);
                        f.Board(s, x, y - tall / 2 - .04f, .03f, w + .12f, .08f, .08f, 0xa8a290, Matte);
                        if (luck < .50f) m.Fine.Skull(s.At(x - w * .36f, y - tall / 2 + .082f, .03f), facing + 1.2f * (m.Roll() - .5f), .105f, Dye(Bone, 0x4f4838, .62f));
                        if (luck > .88f) { m.Candle(s.At(x + w * .3f, y - tall / 2 + .005f, .05f), .12f); m.Candle(s.At(x + w * .3f - .09f, y - tall / 2 + .005f, .04f), .07f); }
                    }
                    for (int i = 0; i < 4; i++)
                    {
                        // Skulls on a ledge, all looking the same way.
                        float x = (i - 1.5f) * 2.5f;
                        for (int k = 0; k < 4; k++) if (m.Roll() < .45f) m.Fine.Skull(s.At(x + (k - 1.5f) * .3f, Min(h, 4.9f) + .235f, .11f), facing, .11f, Dye(Bone, 0x4f4838, .48f + .28f * m.Roll()));
                    }
                    if (h > 6.8f)
                        foreach (int e in Sides) Cross(m.Fine, s, e * 2.6f, 6.5f);
                    break;
                case AreaKind.Library:
                    if (pick < .62f) { Books(m, s, 3.4f, Min(h, 7.6f)); m.Keep(s, d, 0, (3.4f + Min(h, 7.6f)) / 2, 10.4f, Min(h, 7.6f) - 3.3f); }
                    else
                    {
                        // A tall window with the night behind it, and heavy curtains.
                        foreach (int e in Sides)
                        {
                            float x = e * 2.5f, top = Min(h, 7.8f);
                            m.Keep(s, d, x, (3.3f + top) / 2, 2.6f, top - 3.2f);
                            f.Panel(s, x - .75f, 3.3f, x + .75f, top - .5f, .02f, 0x24333c, Matte, DistrictPanels.DarkPane);
                            for (int i = -1; i <= 1; i++) f.Board(s, x + i * .74f, (3.3f + top) / 2 - .2f, .06f, .09f, top - 3.6f, .1f, 0x5b3f2b);
                            for (int i = 0; i < 4; i++) f.Board(s, x, 3.3f + i * (top - 3.8f) / 3, .05f, 1.5f, .07f, .08f, 0x5b3f2b);
                            foreach (int o in Sides)
                                for (int i = 0; i < 3; i++) f.Rod(s.At(x + o * (.85f + i * .13f), 3.0f, .14f), s.At(x + o * (.85f + i * .13f), top - .3f, .12f), .09f, .07f, Dye(0x4e2b25, 0x1d1412, .3f * i), Weave, 6, false, false);
                            f.Rod(s.At(x - 1.3f, top - .25f, .14f), s.At(x + 1.3f, top - .25f, .14f), .035f, .035f, Bronze, Metal, 6);
                        }
                    }
                    break;
                case AreaKind.Clock:
                    if (pick < .45f && h > 6)
                    {
                        // A dial that has lost the hour but kept the hand.
                        float r = Min(2.3f, h * .28f), y = h - r - .4f;
                        m.Keep(s, d, 0, y, 2.2f * r, 2.2f * r);
                        const int n = 20;
                        for (int i = 0; i < n; i++)
                        {
                            float a = 2 * PI * i / n, b = 2 * PI * (i + 1) / n;
                            Vector3 P(float t, float k, float z) => s.At(Sin(t) * k, y + Cos(t) * k, z);
                            void One(Vector3 p, Vector3 q, Vector3 u, Vector3 v, uint c, byte k) { if (Vector3.Dot(Vector3.Cross(q - p, u - p), s.Out) >= 0) f.Face(p, q, u, c, k, v); else f.Face(q, p, v, c, k, u); }
                            One(P(a, 0, .05f), P(a, r, .05f), P(b, r, .05f), P(b, 0, .051f), Dye(0xb9ad8c, 0x8c8064, .4f * m.Roll()), Matte);
                            One(P(a, r, .16f), P(a, r * 1.09f, .14f), P(b, r * 1.09f, .14f), P(b, r, .16f), 0x8a6530, Metal);
                        }
                        for (int i = 0; i < 12; i++) { float a = PI * i / 6; f.Rod(s.At(Sin(a) * r * .8f, y + Cos(a) * r * .8f, .07f), s.At(Sin(a) * r * .93f, y + Cos(a) * r * .93f, .07f), .04f, .04f, 0x1f1c18, Metal, 4); }
                        float t0 = m.Roll() * 6.28f;
                        f.Rod(s.At(-Sin(t0) * .3f, y - Cos(t0) * .3f, .13f), s.At(Sin(t0) * r * .78f, y + Cos(t0) * r * .78f, .13f), .07f, .02f, 0x1f1c18, Metal, 5);
                        f.Rod(s.At(0, y, .05f), s.At(0, y, .2f), .16f, .12f, Bronze, Metal, 8);
                    }
                    else
                    {
                        float r = Min(1.1f + .6f * m.Roll(), (h - .4f) * .39f);
                        float x = 3 * (m.Roll() - .5f), y = Min(h - 1.25f * r - .18f, 5.2f);
                        float tilt = .28f + .25f * m.Roll();
                        float rise = m.Roll() < .5f ? tilt : -tilt;
                        float bearing = PI / 2 - rise + .05f * (m.Roll() - .5f);
                        m.Keep(s, d, x, y, 4 * r, 2.5f * r);
                        Train(m, s, x, y, .08f, r, 18, bearing);
                    }
                    for (int i = 0; i < 3; i++) f.Rod(s.At(-5.2f, 2.9f + i * .22f, .12f), s.At(5.2f, 2.9f + i * .22f, .12f), .06f, .06f, i == 1 ? 0x8a5a34u : 0x6f6a62u, Metal, 6, false, false);
                    break;
                case AreaKind.Alleys:
                {
                    if (m.Plan.Edition >= 3) { LostFloor(m, s, d, pick); break; }
                    // More of the town, up and up, with nobody at the windows.
                    uint plaster = Plasters[(int)(pick * 5.99f)], paint = Paints[(int)(m.Roll() * 4.99f)];
                    float top = Min(h, 8.6f);
                    m.Keep(s, d, 0, (2.9f + top) / 2, 10.2f, top - 2.9f);
                    f.Panel(s, -5.2f, 2.6f, 5.2f, top, .04f, plaster, Matte, DistrictPanels.Plaster);
                    for (float y = 2.7f; y < top; y += 2.45f) f.Board(s, 0, y, .1f, 10.4f, .2f, .16f, Oak);
                    for (int i = 0; i <= 5; i++) f.Board(s, (i - 2.5f) * 2.05f, (top + 2.7f) / 2, .08f, .16f, top - 2.7f, .12f, Oak);
                    for (float y = 4.0f; y + .6f < top; y += 2.45f)
                        for (int i = 0; i < 5; i++) if (m.Roll() < .6f) Window(m, s, (i - 2) * 2.05f, y, .7f, 1, paint, m.Roll() < .16f);
                    f.Board(s, 0, top, .22f, 10.6f, .16f, .5f, 0x3b332b);
                    break;
                }
                case AreaKind.Ruins:
                    var full = new bool[2];     // where an opening leaves no room for a joist
                    for (int i = 0; i < 3; i++)
                    {
                        float x = (i - 1) * 3.1f + m.Roll(), y = 3.3f + 1.6f * m.Roll(), luck = m.Roll();
                        if (y + 1.2f > h) continue;
                        foreach (int e in Sides) full[e < 0 ? 0 : 1] |= Abs(x - e * 3.4f) < .95f && y + 1.05f > 5;
                        m.Keep(s, d, x, y, luck < .52f ? 1.9f : 1.6f, 2.1f);
                        const uint Dressed = 0x948a76;
                        f.Panel(s, x - .5f, y - .75f, x + .5f, y + .75f, .03f, 0x8a7d6c, Matte, DistrictPanels.Opening);
                        f.Board(s, x, y + .87f, .07f, 1.5f, .24f, .18f, Dressed, Matte, .04f);
                        f.Board(s, x, y - .83f, .09f, 1.4f, .16f, .22f, Dressed, Matte, .04f);
                        // Long and short stones up the sides.
                        foreach (int e in Sides)
                        for (int k = 0; k < 3; k++)
                        {
                            float wide = (k & 1) == 0 ? .34f : .2f;
                            f.Board(s, x + e * (.5f + wide / 2), y - .5f + k * .5f, .05f, wide, .48f, .14f, Dye(Dressed, 0x6d675a, .6f * m.Roll()), Matte, .025f);
                        }
                        if (luck < .28f) Boarded(m, s, x, y - .1f, 1, 1.25f, .13f);
                        else if (luck < .52f)
                        {
                            // One shutter left, on one hinge.
                            float e = luck < .40f ? -1 : 1, lean = e * (.10f + .14f * m.Roll()), hinge = x + e * .5f;
                            for (int k = 0; k < 3; k++)
                            {
                                float near = hinge + e * (.09f + k * .165f), low = -.62f - .1f * m.Roll(), high = .60f - .22f * m.Roll();
                                Plank(m, s, near - lean * low, y + low - .1f * k * Abs(lean), near - lean * high, y + high - .1f * k * Abs(lean), .13f, .155f, .03f, Dye(0x6f7468, 0x574a3a, m.Roll()));
                            }
                            foreach (float k in new[] { -.36f, .32f }) Plank(m, s, hinge + e * .02f - lean * k, y + k, hinge + e * .5f - lean * k, y + k - .5f * Abs(lean), .16f, .11f, .03f, 0x5f5140);
                        }
                    }
                    // The ends of two joists, sawn or rotted off near the wall.
                    foreach (int e in Sides) if (!full[e < 0 ? 0 : 1]) { float far = .35f + .45f * m.Roll(); f.Board(s, e * 3.4f, 5.1f, far / 2, .17f, .21f, far, 0x4b3f34, Wood, .015f); }
                    break;
                case AreaKind.Garden:
                    for (int i = 0; i <= 12; i++) f.Board(s, (i / 12f - .5f) * 9.6f, 2.2f, .05f, .05f, 3.9f, .05f, 0x7d6a4c);
                    for (int i = 0; i < 5; i++) f.Board(s, 0, .6f + i * .85f, .07f, 9.7f, .05f, .04f, 0x7d6a4c);
                    break;
                case AreaKind.Flood:
                    FloodWall(m, s, d);
                    if (pick < .5f) { f.Lamp(s.At(0, 2.5f, .22f), 1.1f); f.Board(s, 0, 2.9f, .12f, .05f, .05f, .24f, Iron, Metal); m.Glow(s.At(0, 2.6f, .22f), GlowKind.Green); }
                    break;
            }
        }

        // The roar precedes the water. Long before that, the salt edge
        // below the outlets shows how far up a refuge must stand.
        static void FloodWall(Mason m, Side s, int d)
        {
            var f = m.F;
            uint stone = MazeStone.Fresh(m.Rock);
            uint wet = Dye(stone, 0x193732, .74f), salt = Dye(stone, 0xc6c09a, .6f);
            float Crest(float x)
            {
                Vector3 p = s.At(x, 0) + m.Origin;
                return m.Ground(new Point(p.X, p.Z)) + RunRules.SurgeDeep - p.Y;
            }
            float left = -5.2f, low = Crest(left);
            for (int i = 1; i <= 12; i++)
            {
                float right = i == 12 ? 5.2f : i - 6, high = Crest(right);
                Vector3 a = s.At(left, low, .012f), b = s.At(right, high, .012f);
                f.Laid(s.At(left, -.12f, .012f), s.At(right, -.12f, .012f), b - Y * .04f, a - Y * .04f, s.Out, wet);
                f.Laid(a - Y * .04f, b - Y * .04f, b, a, s.Out, salt);
                left = right;
                low = high;
            }
            f.Board(s, 0, 3.0f, .08f, 10.4f, .24f, .18f, 0x6e5348, Matte, .04f);
            Point current = SurgeWay(m.Island, m.Bay.At, m.Index);
            float feed = current.Dot(Maze.Ways[(d + 2) & 3]);
            foreach (int e in Sides)
            {
                float x = e * 3.1f, y = 2.1f, r = .56f + .06f * feed;
                m.Keep(s, d, x, y, 1.6f, 1.6f);
                // Radial stones bedded into the wall, with an oversize key.
                // The inlet faces downstream, the smaller drain faces back.
                const int count = 15;
                Vector3 At(float a, float radius) => s.At(x + Sin(a) * radius, y + Cos(a) * radius, .026f);
                for (int i = 0; i < count; i++)
                {
                    float a = (2 * i - 1) * PI / count, b = (2 * i + 1) * PI / count;
                    float outer = r + (i == 0 ? .19f : .13f);
                    uint tint = i == 0 ? salt : Dye(stone, wet, .28f * (1 - Cos(a)));
                    Wedge(m, At(a, r), At(b, r), At(b, outer), At(a, outer),
                          s.Out * (i == 0 ? .13f : .087f), s.Out * .035f, tint, Matte, i == 0, i == 0);
                    Vector3 p = s.At(x, y, .025f), q = At(a, r), u = At(b, r);
                    if (Vector3.Dot(Vector3.Cross(q - p, u - p), s.Out) >= 0) f.Face(p, q, u, 0x0d1212, Matte);
                    else f.Face(q, p, u, 0x0d1212, Matte);
                }
                for (int i = -2; i <= 2; i++)
                {
                    float dx = i * r / 3, span = Sqrt(r * r - dx * dx);
                    f.Rod(s.At(x + dx, y - span, .07f), s.At(x + dx, y + span, .07f), .022f, .022f, Iron, Metal, 5, false, false);
                }
                float line = Crest(x);
                for (int i = 0; i < 6; i++)
                {
                    float dx = (m.Roll() - .5f) * r * 1.3f, damp = m.Roll();
                    float lip = y - Sqrt(r * r - dx * dx);
                    float foot = Min(lip - .1f, line + damp * .32f);
                    f.Panel(s, x + dx - .043f, foot, x + dx + .043f, lip, .016f + .001f * i, Dye(wet, stone, damp * .46f), Matte);
                }
            }
        }

        static void Brazier(Mason m, Side s, float x, float y)
        {
            // A bracket out of the wall, a scroll under it and a basket of iron.
            m.F.Bent(Wrought, Metal, 6, .034f, .030f, s.At(x, y - .5f, .03f), s.At(x, y - .42f, .18f), s.At(x, y - .26f, .36f), s.At(x, y - .02f, .5f));
            m.F.Rod(s.At(x, y - .03f, .03f), s.At(x, y - .01f, .5f), .018f, .018f, Wrought, Metal, 6, false, false);
            m.F.Grate(s.At(x, 0, .5f), y, y + .24f, .17f, .3f, 10);
            m.Glow(s.At(x, y + .2f, .5f), GlowKind.Fire);
        }

        // A cross let into the wall, with a rim of dressed stone that slopes
        // down into it, so that one side of every arm catches the light.
        static void Cross(Fittings f, Side s, float x, float y)
        {
            const float half = .13f, arm = .50f, foot = .90f, head = .90f, low = .10f, high = .36f;
            var at = new (float X, float Y)[]
            {
                (-half, -foot), (half, -foot), (half, low), (arm, low), (arm, high), (half, high), (half, head), (-half, head), (-half, high), (-arm, high), (-arm, low), (-half, low)
            };
            int n = at.Length;
            // The outline moved out by so much, and so far in front of the wall.
            Vector3 On(int i, float wider, float z)
            {
                var p = at[i]; var last = at[(i + n - 1) % n]; var next = at[(i + 1) % n];
                float right = Sign(p.Y - last.Y) + Sign(next.Y - p.Y), up = -Sign(p.X - last.X) - Sign(next.X - p.X);
                return s.At(x + p.X + wider * right, y + p.Y + wider * up, z);
            }
            const uint stone = 0xa8a290, dark = 0x1b1a1d;
            f.Panel(s, x - half, y - foot, x + half, y + head, .014f, dark, Matte);
            foreach (int e in Sides) f.Panel(s, x + (e < 0 ? -arm : half), y + low, x + (e < 0 ? -half : arm), y + high, .014f, dark, Matte);
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                Band(On(i, .13f, .0f), On(k, .13f, .0f), On(k, .10f, .07f), On(i, .10f, .07f), stone);
                Band(On(i, .10f, .07f), On(k, .10f, .07f), On(k, .065f, .07f), On(i, .065f, .07f), stone);
                Band(On(i, .065f, .07f), On(k, .065f, .07f), On(k, 0, .013f), On(i, 0, .013f), Dye(stone, dark, .25f));
            }
            void Band(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint tone)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), s.Out) >= 0) f.Face(a, b, c, tone, Matte, d); else f.Face(b, a, d, tone, Matte, c);
            }
        }

        // Shelves far too high to reach, with the ladder long gone.
        static void Books(Mason m, Side s, float from, float to)
        {
            var f = m.F;
            const float shelf = .52f;
            f.Panel(s, -5.1f, from, 5.1f, to, .02f, 0x3a281c, Wood, DistrictPanels.CrossGrain);
            for (int i = 0; i <= 5; i++) f.Board(s, (i / 5f - .5f) * 10.1f, (from + to) / 2, .12f, .12f, to - from, .24f, 0x5f422c);
            f.Board(s, 0, to, .15f, 10.4f, .18f, .34f, 0x6a4a30);
            for (float y = from + .04f; y + shelf < to; y += shelf)
            {
                f.Board(s, 0, y, .1f, 10.1f, .04f, .2f, 0x6a4a30);
                for (float x = -5; x < 4.9f;)
                {
                    float w = .16f + .4f * m.Roll(), tall = .3f + .14f * m.Roll();
                    if (m.Roll() > .14f) f.Panel(s, x, y + .02f, x + w - .02f, y + tall, .13f + .05f * m.Roll(), Dye(Spines[(int)(m.Roll() * 8.99f)], 0x1c1814, .35f * m.Roll()), Weave, DistrictPanels.Books);
                    x += w;
                }
            }
        }
    }
}
