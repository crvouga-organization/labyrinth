using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Materials
{
    // A tight outline of at most eight corners round each cutout. Empty texels
    // cost as much to draw as full ones, so a card should not carry them.
    internal static class Outline
    {
        const int Corners = 8;

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        static List<Vector2> Hull(List<Vector2> points)
        {
            points.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            var hull = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                foreach (var p in points)
                {
                    while (hull.Count >= start + 2 && Cross(hull[^1] - hull[^2], p - hull[^1]) <= 0) hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
                points.Reverse();
            }
            return hull;
        }

        // Drop the side whose neighbours close over it with the least new area,
        // as long as they meet inside the cell.
        static bool Drop(List<Vector2> hull)
        {
            int best = -1; float least = float.MaxValue; var corner = Vector2.Zero;
            for (int i = 0; i < hull.Count; i++)
            {
                Vector2 a = hull[(i + hull.Count - 1) % hull.Count], b = hull[i], c = hull[(i + 1) % hull.Count], d = hull[(i + 2) % hull.Count];
                Vector2 u = b - a, v = c - d;
                float turn = Cross(u, v);
                if (MathF.Abs(turn) < 1e-6f) continue;
                float t = Cross(d - a, v) / turn;
                var meet = a + u * t;
                if (t < 1 || meet.X < 0 || meet.Y < 0 || meet.X > 1 || meet.Y > 1 || Vector2.Dot(meet - d, v) < 0) continue;
                float area = MathF.Abs(Cross(b - meet, c - meet)) / 2;
                if (area < least) { least = area; best = i; corner = meet; }
            }
            if (best < 0) return false;
            int next = (best + 1) % hull.Count;
            hull[best] = corner;
            hull.RemoveAt(next);
            return true;
        }

        static float Area(List<Vector2> hull)
        {
            float sum = 0;
            for (int i = 0; i < hull.Count; i++) sum += Cross(hull[i], hull[(i + 1) % hull.Count]);
            return sum / 2;
        }

        internal static object Write(string foliage, string output)
        {
            var text = new StringBuilder();
            var report = new List<string>();
            var pages = Leaves.Pages.Select(name =>
            {
                var stream = new SurfaceStream(Coded.Load(Path.Combine(foliage, name + ".surface")).a, 0);
                foreach (bool _ in stream.Decode()) { }
                return stream.Texels;
            }).ToArray();
            foreach (var cell in Leaves.All)
            {
                var points = new List<Vector2>();
                int full = 0;
                for (int y = 0; y < cell.High; y++)
                {
                    int first = -1, last = -1;
                    for (int x = 0; x < cell.Wide; x++)
                    {
                        int alpha = pages[cell.Slice][4 * ((cell.Y + y) * LeafCell.Page + cell.X + x) + 3];
                        if (alpha >= 128) full++;
                        if (alpha < 96) continue;
                        if (first < 0) first = x;
                        last = x;
                    }
                    if (first < 0) continue;
                    // Two texels of room for the coarser mips.
                    foreach (int x in new[] { first - 2, last + 3 })
                        foreach (int v in new[] { y - 2, y + 3 })
                            points.Add(new Vector2(Math.Clamp(x / (float)cell.Wide, 0, 1), Math.Clamp(v / (float)cell.High, 0, 1)));
                }
                var hull = Hull(points);
                while (hull.Count > Corners && Drop(hull)) { }
                if (hull.Count > Corners) throw new InvalidDataException("No short outline for " + cell.Name);
                // Outward to the next of 255 steps.
                var middle = hull.Aggregate(Vector2.Zero, (a, b) => a + b) / hull.Count;
                byte Step(float v, float from) => (byte)Math.Clamp(v > from ? MathF.Ceiling(v * 255) : MathF.Floor(v * 255), 0, 255);
                text.Append("            new byte[] { ").Append(string.Join(", ", hull.Select(p => Step(p.X, middle.X) + ", " + Step(p.Y, middle.Y)))).Append(" }, // ").Append(cell.Name).Append('\n');
                report.Add($"{cell.Name} {hull.Count} corners, {Area(hull):0.00} of the card, {full / (float)(cell.Wide * cell.High):0.00} covered");
            }
            string source = File.ReadAllText(output), open = "            // <outlines>\n", close = "            // </outlines>\n";
            int from = source.IndexOf(open, StringComparison.Ordinal) + open.Length, to = source.IndexOf(close, StringComparison.Ordinal);
            File.WriteAllText(output, source.Substring(0, from) + text + source.Substring(to));
            return report;
        }
    }
}
