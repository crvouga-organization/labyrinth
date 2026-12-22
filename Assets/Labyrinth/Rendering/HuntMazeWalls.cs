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
            for (int d = 0; d < 4; d++)
            {
                Point way = Maze.Ways[d], foot = m.Bay.At + way * 5.34f;
                bool open = (m.Bay.Links & 1 << d) != 0;
                if (!open)
                {
                    // Looking at the wall from the court, so out of it is back.
                    int back = (d + 2) & 3;
                    float low = Min(m.Ground(foot), Min(m.Ground(foot + way.Right * 4), m.Ground(foot - way.Right * 4)));
                    float top = Min(9.5f, m.Plan.Crest(foot + way * .6f, way.Right) - low - .4f);
                    if (top < 3.5f) continue;
                    Lightly(m, () => Hang(m, new Side(m.Put(foot, low), back, 10.4f, top, true), d));
                    continue;
                }
                int next = m.Plan.Maze.Beside(index, d);
                bool border = next >= 0 && m.Plan.AreaOf(next) != m.Area;
                if (next < 0 || next < index && !border) continue;
                Over(m, m.Bay.At + way * (border ? 5.5f : 6), way.Right, ground, d);
            }
        }

        // A pointed or a round arch, from wall to wall across an opening.
        static void Arch(Mason m, Point at, Point along, float spring, float crown, float power, float thick, float deep, uint color, byte kind, float broken = 0)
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
                if (broken > 0 && t0 > .5f - broken && t1 < .5f + broken + .05f) continue;
                Vector3 a = On(t0, 0), b = On(t1, 0), c = On(t1, thick), e = On(t0, thick);
                uint shade = Dye(color, 0x3a3a38, .25f * m.Roll());
                byte panel = kind == Matte ? Courses(i) : (byte)0;
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), side) >= 0) { m.F.Face(a + side, b + side, c + side, shade, kind, e + side, panel); m.F.Face(b - side, a - side, e - side, shade, kind, c - side, panel); }
                else { m.F.Face(b + side, a + side, e + side, shade, kind, c + side, panel); m.F.Face(a - side, b - side, c - side, shade, kind, e - side, panel); }
                Vector3 down = a - side, across = b - side;
                if (Vector3.Cross(b - a, side).Y <= 0) { m.F.Face(down, across, b + side, Dye(shade, 0x1c1c1c, .3f), kind, a + side); m.F.Face(c - side, e - side, e + side, shade, kind, c + side); }
                else { m.F.Face(across, down, a + side, Dye(shade, 0x1c1c1c, .3f), kind, b + side); m.F.Face(e - side, c - side, c + side, shade, kind, e + side); }
            }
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
            const int across = 5, down = 2;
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
        static void Hanging(Mason m, Side s, float x, float top, float drop, float w, uint cloth)
        {
            const int across = 14, down = 4;
            float turn = 6.28f * m.Roll();
            var worn = new float[across + 1];
            for (int i = 0; i <= across; i++) worn[i] = (i % 5 == 2 ? .75f : .3f) * m.Roll();
            Vector3 At(int i, float v)
            {
                float u = (float)i / across;
                return s.At(x + w * (u - .5f) * (1 - .06f * v), top - v * (drop - worn[i < 0 ? 0 : i > across ? across : i] * v), .1f + (.012f + .026f * v) * Sin(turn + 15 * u + 1.1f * Sin(turn + 4 * u)));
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
                case AreaKind.Halls: Arch(m, at, along, ground + 4.6f, ground + 8.2f, 1.25f, .55f, .8f, 0x8d897du, Matte); break;
                case AreaKind.Crypt:
                    Arch(m, at, along, ground + 3.4f, ground + 5.4f, 2.1f, .7f, 1.1f, 0x6a686eu, Matte);
                    for (int i = 0; i < 3; i++)
                    {
                        float x = (i - 1) * 2.6f + m.Roll();
                        Line(m, On(x, 5.2f), On(x + .05f, 3.6f), 0, .018f, Iron, Metal, 1);
                        if (i != 1) continue;
                        m.F.Lamp(On(x + .05f, 3.24f), 1.1f);
                        m.Glow(On(x + .05f, 3.34f), GlowKind.Cold);
                    }
                    break;
                case AreaKind.Flood: Arch(m, at, along, ground + 3.2f, ground + 6.2f, 2, .6f, .9f, 0x6e5348u, Matte); break;
                case AreaKind.Library:
                    Arch(m, at, along, ground + 5.2f, ground + 7.4f, 1.6f, .4f, .5f, 0x5b3f2b, Wood);
                    Line(m, On(0, 7.3f), On(0, 4.3f), 0, .02f, Bronze, Metal, 1);
                    for (int i = 0; i < 8; i++) { float a = i * PI / 4; m.F.Rod(On(0, 4.3f), On(0, 4.2f) + new Vector3(Sin(a), .06f, Cos(a)) * .72f, .018f, .018f, Bronze, Metal, 4); m.Candle(On(0, 4.23f) + new Vector3(Sin(a), .04f, Cos(a)) * .72f, .12f); }
                    break;
                case AreaKind.Clock:
                    for (int e = -1; e <= 1; e += 2)
                        m.F.Block(On(0, 6.2f + e * .32f), Abs(along.X) > .5f ? 10.8f : .3f, .09f, Abs(along.X) > .5f ? .3f : 10.8f, 0x4c4a46, Metal, .01f);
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
                    Line(m, a, b, .5f, .012f, Rope, Weave);
                    for (int i = 0; i < 7; i++)
                    {
                        if (m.Roll() < .3f) continue;
                        float t = (i + 1.2f) / 9, w = .55f + .4f * m.Roll(), drop = .7f + .7f * m.Roll(), blow = .16f * (m.Roll() - .2f);
                        var p = Vector3.Lerp(a, b, t) - Y * (.5f * 4 * t * (1 - t));
                        var x = new Vector3(along.X, 0, along.Z) * w;
                        var o = new Vector3(-along.Z, 0, along.X) * blow;
                        uint cloth = new[] { 0xb8ae98u, 0x7d5a4eu, 0x66717au, 0x9c8f6cu }[(int)(m.Roll() * 3.99f)];
                        m.F.Sheet(p, x, drop, o, cloth, i * 1.7f + drop * 9);
                    }
                    break;
                }
                case AreaKind.Ruins:
                    if (m.Roll() < .75f) Arch(m, at, along, ground + 4.2f, ground + 6.4f, 2, .5f, .6f, 0x857866, Matte, .12f + .2f * m.Roll());
                    else m.F.Rod(On(-5.4f, 5.6f), On(2.6f, 4.1f), .15f, .1f, 0x2e2823, Wood, 6);
                    break;
                case AreaKind.Garden:
                    for (int e = -1; e <= 1; e += 2) m.F.Block(On(0, 4.2f) + new Vector3(-along.Z, 0, along.X) * (e * .5f), Abs(along.X) > .5f ? 10.8f : .12f, .16f, Abs(along.X) > .5f ? .12f : 10.8f, 0x7d6a4c, Wood);
                    for (int i = -7; i <= 7; i++)
                    {
                        m.F.Block(On(i * .72f, 4.33f), Abs(along.X) > .5f ? .09f : 1.7f, .1f, Abs(along.X) > .5f ? 1.7f : .09f, 0x74624a, Wood);
                        for (int k = 0; k < 3; k++)
                        {
                            float a = m.Roll() * 6.28f, size = .7f + .5f * m.Roll();
                            var up = Vector3.Normalize(new Vector3(Sin(a), .25f - 1.1f * m.Roll(), Cos(a)));
                            m.Leaves.Spray(On(i * .72f + m.Roll() * .5f, 4.42f), Vector3.Normalize(Vector3.Cross(up, Y)) * size, up * size, Vector3.Normalize(Y + up * .4f), Dye(0x456a30, 0x9cb45c, m.Roll()), LeafCards.Ivy);
                            if (m.Roll() < .35f) m.F.Lump(On(i * .72f + m.Roll() * .5f, 4.2f - .4f * m.Roll()) + new Vector3(m.Roll() - .5f, 0, m.Roll() - .5f), new Vector3(.07f, .06f, .07f), Dye(0xc05a72, 0xf0e2d8, m.Roll()), Weave, 6, 4);
                        }
                    }
                    break;
            }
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
                    foreach (int e in Sides)
                    {
                        if (m.Roll() < .35f) continue;
                        // The same device on each: his crown, over the water.
                        float x = e * 2.45f, top = h * .84f, drop = Min(4.6f, top - 2.4f), w = 1.5f;
                        uint cloth = m.Plan.Theme == Theme.Haunted ? 0x33495cu : m.Plan.Theme == Theme.Plague ? 0x5c5a2cu : 0x6c2a28u;
                        Hanging(m, s, x, top, drop, w, cloth);
                        f.Rod(s.At(x - w * .56f, top, .12f), s.At(x + w * .56f, top, .12f), .035f, .035f, Bronze, Metal, 6);
                        f.Symbol(1, s.At(x, top - drop * .36f, .16f), s.Reading, .4f, 0xb08a3c);
                    }
                    if (pick < .6f) Brazier(m, s, 0, 2.9f);
                    break;
                case AreaKind.Crypt:
                    f.Board(s, 0, Min(h, 4.9f), .1f, 10.4f, .3f, .24f, 0x6f6d74, Matte, .05f);
                    for (int i = 0; i < 4; i++)
                    {
                        // Skulls on a ledge, all looking the same way.
                        float x = (i - 1.5f) * 2.5f;
                        for (int k = 0; k < 4; k++) if (m.Roll() < .7f) f.Lump(s.At(x + (k - 1.5f) * .3f, Min(h, 4.9f) + .27f, .12f), new Vector3(.1f, .12f, .11f), Dye(Bone, 0x6a6350, .4f * m.Roll()), Matte, 7, 5, .06f);
                    }
                    if (h > 6.8f)
                        foreach (int e in Sides) { f.Panel(s, e * 2.6f - .14f, 5.6f, e * 2.6f + .14f, 7.4f, .02f, 0x101114, Matte); f.Panel(s, e * 2.6f - .5f, 6.6f, e * 2.6f + .5f, 6.86f, .025f, 0x101114, Matte); }
                    break;
                case AreaKind.Library:
                    if (pick < .62f) Books(m, s, 3.4f, Min(h, 7.6f));
                    else
                    {
                        // A tall window with the night behind it, and heavy curtains.
                        foreach (int e in Sides)
                        {
                            float x = e * 2.5f, top = Min(h, 7.8f);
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
                        float r = 1.1f + .6f * m.Roll(), x = 3 * (m.Roll() - .5f), y = Min(h - r - .3f, 5.2f);
                        f.Gear(s, x, y, .08f, r, 18, 0x8f6a36, m.Roll());
                        f.Gear(s, x + r * 1.34f, y + r * .7f, .12f, r * .55f, 10, 0x767c7e, m.Roll());
                        f.Gear(s, x - r * 1.2f, y - r * .72f, .12f, r * .45f, 9, 0xa87e42, m.Roll());
                    }
                    for (int i = 0; i < 3; i++) f.Rod(s.At(-5.2f, 2.9f + i * .22f, .12f), s.At(5.2f, 2.9f + i * .22f, .12f), .06f, .06f, i == 1 ? 0x8a5a34u : 0x6f6a62u, Metal, 6, false, false);
                    break;
                case AreaKind.Alleys:
                {
                    // More of the town, up and up, with nobody at the windows.
                    uint plaster = Plasters[(int)(pick * 5.99f)], paint = Paints[(int)(m.Roll() * 4.99f)];
                    float top = Min(h, 8.6f);
                    f.Panel(s, -5.2f, 2.6f, 5.2f, top, .04f, plaster, Matte, DistrictPanels.Plaster);
                    for (float y = 2.7f; y < top; y += 2.45f) f.Board(s, 0, y, .1f, 10.4f, .2f, .16f, Oak);
                    for (int i = 0; i <= 5; i++) f.Board(s, (i - 2.5f) * 2.05f, (top + 2.7f) / 2, .08f, .16f, top - 2.7f, .12f, Oak);
                    for (float y = 4.0f; y + .6f < top; y += 2.45f)
                        for (int i = 0; i < 5; i++) if (m.Roll() < .6f) Window(m, s, (i - 2) * 2.05f, y, .7f, 1, paint, m.Roll() < .16f);
                    f.Board(s, 0, top, .22f, 10.6f, .16f, .5f, 0x3b332b);
                    break;
                }
                case AreaKind.Ruins:
                    for (int i = 0; i < 3; i++)
                    {
                        float x = (i - 1) * 3.1f + m.Roll(), y = 3.3f + 1.6f * m.Roll(), luck = m.Roll();
                        if (y + 1.2f > h) continue;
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
                    for (int i = 0; i < 70; i++)
                    {
                        float x = (m.Roll() - .5f) * 10, y = h * (1 - m.Roll() * m.Roll() * .9f), size = .5f + .5f * m.Roll();
                        if (Sin(x * 1.3f + d) * .5f + .5f < 1 - y / h) continue;
                        m.Leaves.Spray(s.At(x, y, .05f), s.Along * size, (-Y + s.Along * (m.Roll() - .5f)) * size, Vector3.Normalize(s.Out + Y * .3f), Dye(0x3a5a2c, 0x86a04c, m.Roll()), LeafCards.Ivy);
                    }
                    foreach (int e in Sides) f.Rod(s.At(e * 3.4f, 5.2f, 0), s.At(e * 3.4f + .3f, 5.0f, 1.3f + m.Roll()), .12f, .1f, 0x2a2521, Wood, 5);
                    break;
                case AreaKind.Garden:
                    for (int i = 0; i <= 12; i++) f.Board(s, (i / 12f - .5f) * 9.6f, 2.2f, .05f, .05f, 3.9f, .05f, 0x7d6a4c);
                    for (int i = 0; i < 5; i++) f.Board(s, 0, .6f + i * .85f, .07f, 9.7f, .05f, .04f, 0x7d6a4c);
                    break;
                case AreaKind.Flood:
                    f.Panel(s, -5.2f, 0, 5.2f, 1.5f, .012f, 0x2f3f38, Matte, Courses(d));
                    f.Board(s, 0, 3.0f, .08f, 10.4f, .24f, .18f, 0x6e5348, Matte, .04f);
                    foreach (int e in Sides)
                    {
                        // The mouths it comes out of.
                        float x = e * 3.1f, y = 2.1f, r = .62f;
                        for (int i = 0; i < 12; i++)
                        {
                            float a = 2 * PI * i / 12, b = 2 * PI * (i + 1) / 12;
                            f.Rod(s.At(x + Sin(a) * r, y + Cos(a) * r, .08f), s.At(x + Sin(b) * r, y + Cos(b) * r, .08f), .09f, .09f, 0x7a6052, Matte, 5, false, false);
                            Vector3 p = s.At(x, y, .03f), q = s.At(x + Sin(a) * r, y + Cos(a) * r, .03f), u = s.At(x + Sin(b) * r, y + Cos(b) * r, .03f);
                            if (Vector3.Dot(Vector3.Cross(q - p, u - p), s.Out) >= 0) f.Face(p, q, u, 0x0d1212, Matte); else f.Face(q, p, u, 0x0d1212, Matte);
                        }
                        for (int i = -2; i <= 2; i++) f.Rod(s.At(x + i * .22f, y - Sqrt(Max(0, r * r - i * i * .0484f)), .07f), s.At(x + i * .22f, y + Sqrt(Max(0, r * r - i * i * .0484f)), .07f), .022f, .022f, Iron, Metal, 5, false, false);
                        f.Panel(s, x - .3f, .1f, x + .34f, y - r, .016f, 0x263a30, Metal);
                        for (int i = 0; i < 6; i++) f.Lump(s.At(x + (m.Roll() - .5f) * .9f, .4f + 1.2f * m.Roll(), .03f), new Vector3(.12f, .07f, .05f), 0x3f5a38, Weave, 6, 4, .3f, (ulong)i);
                    }
                    if (pick < .5f) { f.Lamp(s.At(0, 2.5f, .22f), 1.1f); f.Board(s, 0, 2.9f, .12f, .05f, .05f, .24f, Iron, Metal); m.Glow(s.At(0, 2.6f, .22f), GlowKind.Green); }
                    break;
            }
        }

        static void Brazier(Mason m, Side s, float x, float y)
        {
            m.F.Rod(s.At(x, y - .5f, .05f), s.At(x, y, .5f), .035f, .035f, Iron, Metal, 6);
            m.F.Rod(s.At(x, y, .5f), s.At(x, y + .22f, .5f), .12f, .3f, Iron, Metal, 9);
            m.Glow(s.At(x, y + .2f, .5f), GlowKind.Fire);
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
