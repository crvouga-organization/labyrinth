using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    // Barrels and buckets are published stave by stave, and staves simplified
    // one by one fall apart. Measure the profile the whole vessel turns about
    // its axis instead, outside and inside, and bake staves and hoops onto it.
    static class Turned
    {
        internal static Shape Body(Model m, Source s, int sides)
        {
            var (lo, hi) = m.Box();
            float tall = hi.Y - lo.Y, away = (hi - lo).Length();
            float Median(Func<Vector3, float> ray)
            {
                var v = new float[32];
                for (int i = 0; i < v.Length; i++) { float a = (i + .37f) * 2 * MathF.PI / v.Length; v[i] = ray(new Vector3(MathF.Cos(a), 0, MathF.Sin(a))); }
                Array.Sort(v);
                return v[v.Length / 2];
            }
            float Outside(float y) => Median(d => s.Tree.Cast(new Vector3(0, y, 0) + d * away, -d, away, out var hit) ? away - hit.Distance : 0);
            float Inside(float y) => Median(d => s.Tree.Cast(new Vector3(0, y, 0), d, away, out var hit) ? hit.Distance : 0);
            const int steps = 96;
            var outer = Enumerable.Range(0, steps).Select(i => lo.Y + tall * (i + .5f) / steps).Select(y => new Vector2(Outside(y), y)).Where(p => p.X > away * .02f).ToList();
            // A lid's grip or a bucket's ear is no part of the wall.
            float broad = outer.Max(p => p.X);
            while (outer.Count > 8 && outer[^1].X < broad * .6f) outer.RemoveAt(outer.Count - 1);
            float top = outer[^1].Y + tall * .5f / steps;
            outer.Insert(0, new Vector2(outer[0].X, lo.Y)); outer.Add(new Vector2(outer[^1].X, top));
            float floor = Median(d => s.Tree.Cast(d * broad * .3f + Vector3.UnitY * (top + tall), -Vector3.UnitY, tall * 3, out var hit) ? top + tall - hit.Distance : lo.Y);
            var line = new List<Vector2> { new(0, lo.Y) };
            line.AddRange(Few(outer, away * .005f));
            if (floor < top - tall * .012f)
            {
                var inner = Enumerable.Range(0, steps).Select(i => top - (top - floor) * (i + .5f) / steps).Select(y => new Vector2(Inside(y), y)).Where(p => p.X > broad * .3f && p.X < broad).ToList();
                inner.Insert(0, new Vector2(inner[0].X, top)); inner.Add(new Vector2(inner[^1].X, floor));
                line.AddRange(Few(inner, away * .007f));
            }
            line.Add(new Vector2(0, MathF.Min(floor, top)));

            var p = new List<Vector3> { new(0, line[0].Y, 0) }; var index = new List<int>();
            // Halfway between a polygon inside the circle and one around it.
            float grow = 1 + (1 / MathF.Cos(MathF.PI / sides) - 1) * .5f;
            for (int k = 1; k < line.Count - 1; k++)
                for (int i = 0; i < sides; i++)
                {
                    float a = i * 2 * MathF.PI / sides;
                    p.Add(new Vector3(MathF.Cos(a) * line[k].X * grow, line[k].Y, MathF.Sin(a) * line[k].X * grow));
                }
            p.Add(new Vector3(0, line[^1].Y, 0));
            int Ring(int k, int i) => 1 + (k - 1) * sides + i % sides;
            for (int i = 0; i < sides; i++)
            {
                index.AddRange(new[] { 0, Ring(1, i), Ring(1, i + 1) });
                for (int k = 1; k < line.Count - 2; k++)
                    index.AddRange(new[] { Ring(k, i), Ring(k + 1, i), Ring(k, i + 1), Ring(k, i + 1), Ring(k + 1, i), Ring(k + 1, i + 1) });
                index.AddRange(new[] { p.Count - 1, Ring(line.Count - 2, i + 1), Ring(line.Count - 2, i) });
            }
            return new Shape { P = p.ToArray(), I = index.ToArray() };
        }

        // Douglas and Peucker's line simplification.
        static List<Vector2> Few(List<Vector2> line, float near)
        {
            var keep = new bool[line.Count]; keep[0] = keep[^1] = true;
            void Split(int a, int b)
            {
                float most = near; int at = -1; var d = line[b] - line[a]; float length = MathF.Max(1e-9f, d.Length());
                for (int i = a + 1; i < b; i++) { var e = line[i] - line[a]; float gap = MathF.Abs(d.X * e.Y - d.Y * e.X) / length; if (gap > most) { most = gap; at = i; } }
                if (at < 0) return;
                keep[at] = true; Split(a, at); Split(at, b);
            }
            Split(0, line.Count - 1);
            return line.Where((_, i) => keep[i]).ToList();
        }

        internal static Shape Add(Shape a, Shape b) => new() { P = a.P.Concat(b.P).ToArray(), I = a.I.Concat(b.I.Select(i => i + a.P.Length)).ToArray() };
    }
}
