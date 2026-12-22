using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Pieces for old stone, for anything built in the maze. Each takes a dye
    // and a key and works in metres about the place it is given. The dye is
    // only how light and how warm the stone is: LabyrinthBuilt.hlsl adds the
    // bed, the joints, the damp and the moss from where the piece stands.
    // A dye with more green than red or blue in it asks for more moss.
    internal sealed partial class Fittings
    {
        // Materials with a scan of their own, for any Face, Rod or Lump.
        internal const byte ShakeClad = Finishes.ShakeClad, ReedClad = Finishes.ReedClad,
            SlateClad = Finishes.SlateClad, RubbleClad = Finishes.RubbleClad;
        internal const uint Limestone = 0xa89f88, Sandstone = 0xa58b68, Basalt = 0x64645f, Lichened = 0x97997f;

        // A block that has stood long enough to lose its corners. The bed is
        // level, the face leans back a little and one shoulder has broken off.
        // 44 triangles. Lay it on `at`, facing +Z after `yaw`.
        internal void OldBlock(Vector3 at, float width, float height, float depth, uint dye, ulong key, float yaw = 0)
        {
            float turn = yaw + .05f * (Rules.Unit(key, 1) - .5f);
            Vector3 u = new Vector3(Cos(turn), 0, -Sin(turn)), n = new Vector3(Sin(turn), 0, Cos(turn));
            float cut = Min(.09f, .14f * Min(width, Min(height, depth)));
            float w = width / 2, d = depth / 2;
            Vector3 On(int side, int face, float y, float inset) => at + Y * y + u * (side * (w - inset)) + n * (face * (d - inset));
            dye = Dye(dye, Rules.Unit(key, 2) > .5f ? 0xb7a98cu : 0x6d6a60u, .25f * Rules.Unit(key, 3));
            byte panel = (byte)(DistrictPanels.Stone | (int)(key % 4) << 2);
            float Lost(int side, int face) => cut * (.6f + 2.6f * Pow(Rules.Unit(key, (ulong)(9 + side * 2 + face)), 4));
            for (int k = 0; k < 4; k++)
            {
                // Corners run round the plan, two to a face.
                (int s, int f) a = k switch { 0 => (-1, 1), 1 => (1, 1), 2 => (1, -1), _ => (-1, -1) };
                (int s, int f) b = k switch { 0 => (1, 1), 1 => (1, -1), 2 => (-1, -1), _ => (-1, 1) };
                float la = Lost(a.s, a.f), lb = Lost(b.s, b.f);
                Vector3 p = On(a.s, a.f, 0, cut * .3f), q = On(b.s, b.f, 0, cut * .3f);
                Vector3 along = Vector3.Normalize(q - p);
                Vector3 e = On(a.s, a.f, height - la, 0) + along * cut, g = On(b.s, b.f, height - lb, 0) - along * cut;
                Vector3 h = On(a.s, a.f, height, cut + la * .5f), i = On(b.s, b.f, height, cut + lb * .5f);
                Face(p + along * cut, q - along * cut, g, dye, Matte, e, panel);
                Face(e, g, i, Dye(dye, 0xcbbf9fu, .22f), Matte, h);
                // The arris between this face and the next.
                var next = k switch { 0 => (1, -1), 1 => (-1, -1), 2 => (-1, 1), _ => (1, 1) };
                Vector3 far = Vector3.Normalize(On(next.Item1, next.Item2, 0, cut * .3f) - q);
                Vector3 r = q + far * cut, t = On(b.s, b.f, height - lb, 0) + far * cut;
                Face(q - along * cut, r, t, Dye(dye, 0xcbbf9fu, .12f), Matte, g);
                Face(g, t, i, Dye(dye, 0xcbbf9fu, .22f), Matte);
            }
            Face(On(-1, 1, height, cut + Lost(-1, 1) * .5f), On(1, 1, height, cut + Lost(1, 1) * .5f), On(1, -1, height, cut + Lost(1, -1) * .5f),
                Dye(dye, 0xcbbf9fu, .3f), Matte, On(-1, -1, height, cut + Lost(-1, -1) * .5f), panel);
        }

        // The broken line along a wall that has lost its coping: single stones
        // left standing between gaps. Runs from a to b, both on the wall top.
        internal void BrokenTop(Vector3 a, Vector3 b, float thick, float most, uint dye, ulong key)
        {
            Vector3 way = b - a;
            float length = way.Length(), at = 0;
            float yaw = Atan2(-way.Z, way.X);
            for (int i = 0; at < length - .2f && i < 64; i++)
            {
                ulong id = Rules.Stream(key, (ulong)i);
                float run = Min(length - at, .55f + .9f * Rules.Unit(id, 1));
                float stand = most * Pow(Rules.Unit(id, 2), 1.7f);
                if (stand > .12f)
                    OldBlock(a + way * ((at + run / 2) / length) - Y * .02f, run - .03f, stand, thick * (.72f + .24f * Rules.Unit(id, 3)), dye, id, yaw);
                at += run;
            }
        }

        // Part of a face laid in courses, whatever its own size. The courses and
        // joints run on from one piece to the next and round a corner.
        internal void Laid(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 toward, uint color, byte kind = Matte)
        {
            var n = Vector3.Normalize(Vector3.Cross(b - a, d - a));
            if (Vector3.Dot(n, toward) < 0) { (b, d) = (d, b); n = -n; }
            int first = Vertices.Count;
            Vertex At(Vector3 p, int i) => new Vertex(p, n, color, kind, (byte)(DistrictPanels.Stone | i), Coursed);
            Vertices.Add(At(a, 0)); Vertices.Add(At(b, 1)); Vertices.Add(At(c, 2)); Vertices.Add(At(d, 3));
            Indices.Add(first); Indices.Add(first + 1); Indices.Add(first + 2);
            Indices.Add(first); Indices.Add(first + 2); Indices.Add(first + 3);
        }
        const byte Coursed = 64;

        // The stone at a place on a laid face, as LabyrinthBuilt.hlsl finds it.
        // X runs along cross(up, out) and Y up, both from the fitting's origin.
        internal static (float Left, float Right, float Low, float High) StoneAt(float x, float y)
        {
            const float deep = .92f;
            static float Part(float v) => v - Floor(v);
            static float Hash(float a, float b)
            {
                float p = Part(a * .1031f), q = Part(b * .1031f), r = p;
                float add = p * (q + 33.33f) + q * (r + 33.33f) + r * (p + 33.33f);
                return Part((p + add + q + add) * (r + add));
            }
            float pair = Floor(y / deep), split = .40f + .20f * Hash(pair, 3.7f);
            bool over = y / deep - pair > split;
            float row = 2 * pair + (over ? 1 : 0), laying = Hash(row, 11.3f), wide = .62f + .52f * laying, shift = 9.1f * Part(laying * 57.31f), run = x / wide + shift;
            float Post(float s) => s + .44f * (Hash(s, row) - .5f);
            float stone = Floor(run);
            if (run < Post(stone)) stone--; else if (run >= Post(stone + 1)) stone++;
            return ((Post(stone) - shift) * wide, (Post(stone + 1) - shift) * wide, (pair + (over ? split : 0)) * deep, (pair + (over ? 1 : split)) * deep);
        }

        // Stones at the foot of the wall they came from.
        internal void FallenStones(Vector3 foot, float reach, int count, uint dye, ulong key, Func<Point, float> ground = null)
        {
            for (int i = 0; i < count; i++)
            {
                ulong id = Rules.Stream(key, (ulong)i);
                float away = reach * Sqrt(Rules.Unit(id, 1)), turn = 2 * PI * Rules.Unit(id, 2), size = .22f + .5f * Rules.Unit(id, 3) * (1 - .5f * away / reach);
                Vector3 at = foot + new Vector3(Sin(turn), 0, Cos(turn)) * away;
                if (ground != null) at.Y = ground(new Point(at.X, at.Z));
                var stone = new Fittings();
                stone.OldBlock(default, size * 1.3f, size * .8f, size, dye, id);
                Add(stone, at - Y * (size * .16f), 2 * PI * Rules.Unit(id, 4), .5f * (Rules.Unit(id, 5) - .5f), .6f * (Rules.Unit(id, 6) - .5f));
            }
        }

        // A root that found the joint and followed it down. Bark, tapering, and
        // pressed against the face. `into` points at the stone. Side roots are
        // plainer: at most 208 triangles for the lot.
        internal void Root(Vector3 from, Vector3 to, Vector3 into, float radius, ulong key, int forks = 2)
        {
            int steps = 2 + 2 * forks, sides = 4 + System.Math.Min(forks, 2);
            Vector3 way = to - from, across = Vector3.Normalize(Vector3.Cross(way, into));
            float length = way.Length();
            Vector3 On(float t)
            {
                float wander = length * .09f * Sin(t * 7 + 6 * Rules.Unit(key, 1)) * t + .05f * length * (Rules.Unit(key, 2) - .5f) * Sin(t * 13);
                return from + way * t + across * wander - into * (radius * (1 - t) * .4f);
            }
            for (int i = 0; i < steps; i++)
            {
                float t = (float)i / steps, next = (i + 1f) / steps;
                Rod(On(t), On(next), radius * (1 - .82f * t), radius * (1 - .82f * next), Dye(0x6a5a45, 0x8a7a60, t), Wood, sides, false, i + 1 == steps);
                if (forks > 0 && i % 2 == 1 && i + 1 < steps && Rules.Unit(key, (ulong)(20 + i)) > .25f)
                    Root(On(t), On(t) + way * (.42f * (1 - t)) + across * ((Rules.Unit(key, (ulong)(30 + i)) - .5f) * length * .6f),
                        into, radius * (.62f - .4f * t), Rules.Stream(key, (ulong)(40 + i)), forks - 1);
            }
        }

        // Leaves hanging down a face from `top`. Cards from the shared page, so
        // put them in a set that is drawn with the leaves, like Bed.Leaves.
        internal void Creeper(Vector3 top, Vector3 along, Vector3 outward, float width, float drop, uint leaf, uint tip, ulong key)
        {
            int count = (int)Rules.Clamp(width * drop * 9, 6, 160);
            for (int i = 0; i < count; i++)
            {
                ulong id = Rules.Stream(key, (ulong)i);
                float x = Rules.Unit(id, 1) - .5f, strand = .45f + .55f * Rules.Unit(key, (ulong)(500 + (int)((x + .5f) * 7)));
                float fall = drop * strand * Pow(Rules.Unit(id, 2), .8f), size = .42f + .3f * Rules.Unit(id, 3);
                Vector3 at = top + along * (x * width) - Y * fall + outward * (.03f + .07f * Rules.Unit(id, 4));
                Vector3 up = Vector3.Normalize(-Y + along * (.9f * (Rules.Unit(id, 5) - .5f)) + outward * (.12f + .3f * Rules.Unit(id, 6)));
                Vector3 side = Vector3.Normalize(Vector3.Cross(up, outward));
                Spray(at, side * size, up * size, Vector3.Normalize(outward + Y * .3f), Dye(leaf, tip, .5f * fall / drop + .3f * Rules.Unit(id, 7)), LeafCards.Ivy);
            }
        }
    }
}
