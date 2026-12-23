using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Whatever is left out behind the walls of the maze has to be out of
        // sight, and so has its shadow. Lines are drawn past every single wall
        // to boxes put down at random, from courts, doorways, ladders, upper
        // floors and the land round the maze.
        static string CheckWalls(IIsland island, RunPlan plan, WallSight sight, IReadOnlyList<Fittings.Bed> beds = null, MantleSight looks = null)
        {
            var bays = plan.Maze.Bays;
            var dice = new Random((int)(island.Seed % 1000003));
            float Any(float a, float b) => a + (b - a) * (float)dice.NextDouble();
            bool Moves(Block w) => plan.Falls.Any(f => w.Contains(f.At, 1)) ||
                bays.Any(b => Enumerable.Range(0, 4).Any(k => ((b.Gates | b.Gaps) & 1 << k) != 0 && w.Contains(b.At + Maze.Ways[k] * (Maze.Pitch / 2), 1)));
            var middle = new Point(bays.Average(b => b.At.X), bays.Average(b => b.At.Z));
            float around = bays.Max(b => b.At.Distance(middle)) + Maze.Pitch;
            var walls = island.Walls.Where(w => w.Center.Distance(middle) < around + 160 && !Moves(w)).ToArray();
            // Rims may be missing. One hair less than what the test itself allows.
            const float worn = .97f;
            // An eye in a wall sees out through the back of it, however long it is.
            Block[] solid = walls;
            bool Blocked(Vector3 a, Vector3 b)
            {
                Vector3 d = b - a;
                float ix = 1 / (MathF.Abs(d.X) < 1e-6f ? 1e-6f : d.X), iz = 1 / (MathF.Abs(d.Z) < 1e-6f ? 1e-6f : d.Z);
                foreach (var w in solid)
                {
                    float u = (w.Center.X - w.Half.X - a.X) * ix, v = (w.Center.X + w.Half.X - a.X) * ix, p = (w.Center.Z - w.Half.Z - a.Z) * iz, q = (w.Center.Z + w.Half.Z - a.Z) * iz;
                    float from = MathF.Max(0, MathF.Max(MathF.Min(u, v), MathF.Min(p, q))), to = MathF.Min(1, MathF.Min(MathF.Max(u, v), MathF.Max(p, q)));
                    if (from < to && MathF.Min(a.Y + d.Y * from, a.Y + d.Y * to) < w.Top - worn) return true;
                }
                return false;
            }
            var eyes = new List<Vector3>();
            void Eye(Point p, float y) => eyes.Add(new Vector3(p.X, y, p.Z));
            for (int i = 0; i < bays.Count; i += 5) Eye(bays[i].At + new Point(Any(-5, 5), Any(-5, 5)), bays[i].Y + 1.62f);
            for (int i = 2; i < bays.Count; i += 9) for (int way = 0; way < 4; way++)
                if ((bays[i].Links & 1 << way) != 0) { Eye(bays[i].At + Maze.Ways[way] * (Maze.Pitch / 2 + Any(-1, 1)), bays[i].Y + 1.62f); break; }
            foreach (var loft in plan.Lofts) foreach (var at in new[] { loft.Head, loft.Near, loft.Far }) Eye(at, loft.Deck + 1.62f);
            foreach (var spot in plan.Spots.Where(s => s.Kind == SpotKind.Ladder)) Eye(spot.At, spot.Y + Any(1.6f, 6));
            // Hard against a wall and in a corner, where a body can just be, and closer still.
            for (int i = 1; i < bays.Count; i += 4) for (int way = 0; way < 4; way++)
                if (((bays[i].Links | bays[i].Gates | bays[i].Gaps) & 1 << way) == 0)
                {
                    float off = (i / 4 % 5) switch { 0 => .6f, 1 => .2f, _ => Any(.82f, 1) }, half = Maze.Pitch / 2;
                    Eye(bays[i].At + Maze.Ways[way] * (half - off) + Maze.Ways[way].Right * (i % 8 == 1 ? half - Any(.82f, 1) : Any(-5, 5)), bays[i].Y + 1.62f);
                    break;
                }
            for (int k = 0; k < 16; k++) { var p = middle + new Point(MathF.Sin(k), MathF.Cos(k)) * (around + Any(-12, 60)); Eye(p, MathF.Max(0, island.Sample(p).Y) + 1.62f); }

            long left = 0, seen = 0, hidden = 0, dropped = 0, shown = 0, shadows = 0, dark = 0, stone = 0, mine = 0, cast = 0, tall = 0;
            int turns = 0;
            var faults = new List<string>();
            var boxes = new (Vector3 Low, Vector3 High)[260];
            foreach (var eye in eyes)
            {
                // From nearly noon to nearly dusk, and from every side.
                float up = Any(.06f, 1.2f), turn = Any(0, 6.28f);
                var sun = new Vector3(MathF.Cos(up) * MathF.Sin(turn), MathF.Sin(up), MathF.Cos(up) * MathF.Cos(turn));
                sight.Look(eye, sun, 170);
                var spot = new Point(eye.X, eye.Z);
                solid = walls.Where(w => eye.Y >= w.Top || !w.Contains(spot)).ToArray();
                for (int i = 0; i < boxes.Length; i++)
                {
                    Point p = i % 5 == 0 ? middle + new Point(Any(-1, 1), Any(-1, 1)) * (around + 90) : bays[dice.Next(bays.Count)].At + new Point(Any(-6, 6), Any(-6, 6));
                    float y = island.Sample(p).Y, x = Any(.1f, 1.5f), z = Any(.1f, 1.5f), tallest = i % 7 == 0 ? 14 : 4;
                    boxes[i] = (new Vector3(p.X - x, y, p.Z - z), new Vector3(p.X + x, y + Any(.3f, tallest), p.Z + z));
                }
                foreach (var (low, grown) in boxes)
                {
                    // Every other one is as tall as it may just be without being drawn, every
                    // fourth without a shadow. That is where a mistake would show first.
                    var high = grown;
                    int kind = turns++ % 4;
                    if (kind != 0)
                    {
                        bool Out(float y) { var to = new Vector3(grown.X, y, grown.Z); return sight.Hides(low, to) && (kind != 1 || !sight.Shades(low, to)); }
                        float good = low.Y + .1f, bad = low.Y + 40;
                        if (Out(good)) { for (int k = 0; k < 14; k++) { float y = (good + bad) / 2; if (Out(y)) good = y; else bad = y; } high.Y = good; }
                    }
                    bool gone = sight.Hides(low, high);
                    Vector3 At(int k) => new Vector3(k % 3 == 0 ? low.X : k % 3 == 1 ? high.X : (low.X + high.X) / 2, k / 9 == 0 ? high.Y : k / 9 == 1 ? low.Y + .1f : (low.Y + high.Y) / 2, k / 3 % 3 == 0 ? low.Z : k / 3 % 3 == 1 ? high.Z : (low.Z + high.Z) / 2);
                    bool open = false;
                    for (int k = 0; k < (gone ? 27 : 9) && !open; k++) if (!Blocked(eye, At(k))) { open = true; if (gone) faults.Add($"{At(k)} seen from {eye}"); }
                    if (gone) { left++; if (open) seen++; } else if (!open) hidden++; else shown++;
                    if (!gone) continue;
                    bool drops = !sight.Shades(low, high), falls = false;
                    // Down with the light until a wall takes it or the ground does.
                    for (int k = 0; k < 9 && !falls; k++)
                    {
                        Vector3 from = At(k), last = from;
                        for (float far = .5f; far < 240 && !falls; far += .5f)
                        {
                            var to = from - sun * far;
                            if (to.Y < island.Sample(new Point(to.X, to.Z)).Y || Blocked(last, to)) break;
                            falls = Vector3.Distance(eye, to) < 168 && !Blocked(eye, to);
                            if (falls && drops) faults.Add($"the shadow at {to} of {from} seen from {eye}, sun {sun}");
                            last = to;
                        }
                    }
                    if (drops) { dropped++; if (falls) shadows++; } else if (!falls) dark++;
                }
                for (int b = 0; beds != null && b < beds.Count; b++)
                {
                    if (beds[b].Core.Vertices.Count == 0) continue;
                    int faces = (beds[b].Core.Indices.Count + beds[b].Fine.Indices.Count) / 3;
                    var (low, high) = Box(beds[b]);
                    if (looks.Stands(b, eye)) stone += faces; else if (looks.Throws(b)) tall += faces;
                    if (!sight.Hides(low, high)) mine += faces; else if (sight.Shades(low, high)) cast += faces;
                }
            }
            // What a picture costs once all of it is warm: somebody walks, and everything is asked.
            var clock = new Stopwatch(); var asking = new Stopwatch(); int asked = 0; const int pictures = 600;
            for (int k = -200; k < pictures; k++)
            {
                if (k == 0) { clock.Reset(); asking.Reset(); }
                var at = eyes[(k + 200) / 40 % (bays.Count / 5)] + new Vector3(k % 40 * .02f, 0, 0);
                clock.Start(); sight.Look(at, new Vector3(.5f, .6f, .62f), 170); clock.Stop();
                asking.Start(); foreach (var (low, high) in boxes) if (sight.Hides(low, high) && !sight.Shades(low, high)) asked++; asking.Stop();
            }
            string line = $"seed {island.Seed}: {eyes.Count} eyes, {left} boxes left out, {seen} of them wrongly, {hidden} more could be; {dropped} shadows left out, {shadows} wrongly, {dark} more could be; {shown} seen; {clock.Elapsed.TotalMilliseconds * 1000 / pictures:F0} us a look, {asking.Elapsed.TotalMilliseconds * 1e6 / ((long)pictures * boxes.Length):F0} ns a box ({asked / pictures} gone)";
            if (beds != null) line += $"\n  courts: {stone / eyes.Count} triangles stand by looks and {mine / eyes.Count} by walls, {tall / eyes.Count} and {cast / eyes.Count} more throw a shadow";
            Require(seen == 0 && shadows == 0, line + "\n  " + string.Join("\n  ", faults.Take(6)));
            return line;
        }

        internal static (Vector3 Low, Vector3 High) Box(Fittings.Bed bed)
        {
            Vector3 low = new Vector3(float.MaxValue), high = new Vector3(float.MinValue);
            foreach (var v in bed.Core.Vertices) { low = Vector3.Min(low, bed.Origin + v.Position); high = Vector3.Max(high, bed.Origin + v.Position); }
            return (low, high);
        }
    }
}
