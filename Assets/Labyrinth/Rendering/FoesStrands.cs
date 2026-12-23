using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Long things that bend over several joints: tails, vines, chains, the
    // legs of whatever has too many. Also anything taken over from a fitting.
    internal sealed partial class Sculptor
    {
        // A smooth way through a row of joints, and who holds each part of it.
        public Vector3 Along(int[] row, float t)
        {
            float at = Rules.Clamp(t, 0, 1) * (row.Length - 1);
            int i = Math.Min(row.Length - 2, (int)at);
            float u = at - i;
            Vector3 b = joints[row[i]], c = joints[row[i + 1]], a = i > 0 ? joints[row[i - 1]] : b * 2 - c, d = i + 2 < row.Length ? joints[row[i + 2]] : c * 2 - b;
            return .5f * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u * u * u);
        }

        public static (int One, int Two, float Share) Held(int[] row, float t)
        {
            float at = Rules.Clamp(t, 0, 1) * (row.Length - 1);
            int i = Math.Min(row.Length - 2, (int)at);
            float u = at - i;
            if (u < .5f) return (row[i], row[Math.Max(0, i - 1)], i == 0 ? 0 : .5f - u);
            return (row[i], row[i + 1], i + 2 == row.Length ? 0 : u - .5f);
        }

        // A tube whose every ring may belong to other joints. Dye by the way
        // along it and the way round it.
        public void Tube(Func<float, Vector3> path, Func<float, (int One, int Two, float Share)> held, Func<float, float> radius, int rings, int sides,
                         Func<float, float, uint> dye, float flat = 1, Vector3? across = null)
        {
            int first = corners.Count, row = sides + 1;
            Vector3 side = across ?? Vector3.Zero, last = default;
            float along = 0;
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings, e = .5f / rings;
                Vector3 at = path(t), way = Vector3.Normalize(path(Min(1, t + e)) - path(Max(0, t - e)));
                if (i == 0 && across == null) side = Vector3.Cross(way, Abs(way.Y) > .9f ? Vector3.UnitZ : Vector3.UnitY);
                side = Vector3.Normalize(side - way * Vector3.Dot(side, way));
                if (i > 0) along += (at - last).Length();
                last = at;
                Vector3 up = Vector3.Cross(way, side);
                float r = radius(t), slope = (radius(Max(0, t - e)) - radius(Min(1, t + e))) / Max(.001f, (path(Min(1, t + e)) - path(Max(0, t - e))).Length());
                var (one, two, share) = held(t);
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * 2 * PI / sides;
                    Vector3 n = Vector3.Normalize(side * Cos(a) + up * (Sin(a) / flat));
                    Add(at + side * (Cos(a) * r) + up * (Sin(a) * r * flat), Vector3.Normalize(n + way * slope), new Vector2(k * r * 6 / sides, along), dye(t, a), one, two, share);
                }
            }
            for (int i = 0; i < rings; i++) for (int k = 0; k < sides; k++)
            {
                int a = first + i * row + k;
                Quad(a, a + 1, a + row + 1, a + row);
            }
            for (int end = 0; end <= rings; end += rings)
            {
                float t = end / (float)rings, r = radius(t);
                if (r < .004f) continue;
                Vector3 way = Vector3.Normalize(path(Min(1, t + .02f)) - path(Max(0, t - .02f))) * (end == 0 ? -1 : 1);
                var (one, two, share) = held(t);
                int hub = Add(path(t) + way * r * .5f, way, default, dye(t, 0), one, two, share), rim = first + end * row;
                for (int k = 0; k < sides; k++) Tri(hub, rim + k, rim + k + 1);
            }
        }

        // Along a row of joints, from the root to the tip.
        public void Vine(int[] row, float root, float tip, int rings, int sides, uint dye, uint end = 0, float belly = 0, float flat = 1) =>
            Tube(t => Along(row, t), t => Held(row, t), t => root + (tip - root) * t + belly * Sin(PI * Min(1, t * 1.3f)), rings, sides, (t, a) => Mix(dye, end == 0 ? dye : end, t), flat);

        public void Ring(int joint, Vector3 at, float r, float thick, Quaternion turn, uint dye, int around = 12, int sides = 5, float share = 1) =>
            Tube(t => at + Vector3.Transform(new Vector3(Sin(t * 2 * PI * share), 0, Cos(t * 2 * PI * share)) * r, turn), t => (joint, joint, 0), t => thick, around, sides, (t, a) => dye);

        // Links from one place to another, each turned across the last.
        public void Links(int joint, Vector3 from, Vector3 to, int count, float size, uint dye)
        {
            var was = Hide;
            Hide = Hide.Metal;
            Vector3 way = Vector3.Normalize(to - from), side = Vector3.Normalize(Vector3.Cross(way, Abs(way.X) < .8f ? Vector3.UnitX : Vector3.UnitZ)), over = Vector3.Cross(way, side);
            for (int i = 0; i < count; i++)
            {
                Vector3 at = Vector3.Lerp(from, to, (i + .5f) / count), wide = i % 2 == 0 ? side : over;
                float half = (to - from).Length() / count * .72f;
                Tube(t => at + way * (Cos(t * 2 * PI) * half) + wide * (Sin(t * 2 * PI) * size), t => (joint, joint, 0), t => size * .34f, 7, 3, (t, a) => dye);
            }
            Hide = was;
        }

        // Where a line from inside comes out of the flesh laid so far. Ask
        // before Grow, which clears it away.
        public Vector3 Out(Vector3 from, Vector3 way)
        {
            way = Vector3.Normalize(way);
            float far = 0;
            for (int i = 0; i < 90; i++)
            {
                float gap = 9;
                foreach (var s in shapes) if (!s.Cut) gap = Min(gap, Distance(s, from + way * far));
                if (gap > -.002f) break;
                far += Max(.004f, -gap * .7f);
            }
            return from + way * far;
        }

        // Whose flesh it is there, so that what sits on it goes with it.
        public int Whose(Vector3 at)
        {
            int joint = 0; float least = float.MaxValue;
            foreach (var s in shapes) { if (s.Cut) continue; float gap = Distance(s, at); if (gap < least) { least = gap; joint = s.Joint; } }
            return joint;
        }

        // The very same boards as the real thing. Given its finish as well they
        // are clad like any other fitting, which only holds for what stands still.
        public void Graft(int joint, Fittings piece, Vector3 at, bool finish = false)
        {
            var was = Hide;
            int first = corners.Count;
            foreach (var v in piece.Vertices)
            {
                Hide = (Hide)(v.Material | (finish ? 0 : 4 << 3));
                Vector3 m = Vector3.Abs(v.Normal), p = v.Position;
                Add(p + at, v.Normal, m.X > m.Y && m.X > m.Z ? new Vector2(p.Y, p.Z) : m.Y > m.Z ? new Vector2(p.Z, p.X) : new Vector2(p.Y, p.X), v.Color, joint);
            }
            foreach (int i in piece.Indices) indices.Add(first + i);
            Hide = was;
        }
    }

    // Boards and iron for whatever a foe carries.
    internal sealed partial class Fittings
    {
        internal void Plank(Vector3 at, float width, float height, float depth, uint color) => Block(at, width, height, depth, color, Wood);
        internal void Strip(Vector3 at, float width, float height, float depth, uint color) => Block(at, width, height, depth, color, Metal, .005f);
        internal void Stud(Vector3 at, float r, uint color) => Rod(at - Z * .012f, at + Z * .014f, r, r * .6f, color, Metal, 6);
    }
}
