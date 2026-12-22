using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The highest face over the middle of every cell of a grid.
        static Dictionary<(int, int), float> Rastered(Chunk ground, float step, Func<Point, bool> wanted, out int faces)
        {
            (int, int) Cell(Point p) => ((int)MathF.Floor(p.X / step), (int)MathF.Floor(p.Z / step));
            var drawn = new Dictionary<(int, int), float>();
            faces = 0;
            for (int f = 0; f < ground.Indices.Length; f += 3)
            {
                var a = ground.Vertices[ground.Indices[f]]; var b = ground.Vertices[ground.Indices[f + 1]]; var c = ground.Vertices[ground.Indices[f + 2]];
                float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                if (MathF.Abs(area) < 1e-6f || !wanted(new Point((a.X + b.X + c.X) / 3, (a.Z + b.Z + c.Z) / 3))) continue;
                faces++;
                var low = Cell(new Point(MathF.Min(a.X, MathF.Min(b.X, c.X)), MathF.Min(a.Z, MathF.Min(b.Z, c.Z))));
                var high = Cell(new Point(MathF.Max(a.X, MathF.Max(b.X, c.X)), MathF.Max(a.Z, MathF.Max(b.Z, c.Z))));
                for (int i = low.Item1; i <= high.Item1; i++)
                for (int j = low.Item2; j <= high.Item2; j++)
                {
                    float x = (i + .5f) * step - a.X, z = (j + .5f) * step - a.Z;
                    float v = (x * (c.Z - a.Z) - (c.X - a.X) * z) / area, w = ((b.X - a.X) * z - x * (b.Z - a.Z)) / area;
                    if (v < -1e-4f || w < -1e-4f || v + w > 1.0001f) continue;
                    float y = a.Y + v * (b.Y - a.Y) + w * (c.Y - a.Y);
                    drawn[(i, j)] = drawn.TryGetValue((i, j), out float old) ? MathF.Max(old, y) : y;
                }
            }
            return drawn;
        }

        // Cropped grass is as high as the drawn ground may stand over the
        // survey. Where it roots has to be the drawn ground, read as the
        // shader reads it: between the points of the map.
        static void CheckRoots(IIsland island, RunPlan plan, Chunk ground)
        {
            const float step = .25f, reach = 44;
            var eyes = new[] { island.Port.Landing, island.Port.Bridge.Center, island.Road[island.Road.Count / 2] };
            var drawn = Rastered(ground, step, p => eyes.Any(e => e.Distance(p) < reach + 24), out _);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var land = DrawnGround.Of(new[] { ground });
            long spent = clock.ElapsedMilliseconds;
            // Share of the turf more than two centimetres under the ground, and over it.
            (float Under, float Over, int All) Measure(CoverSurvey survey)
            {
                int under = 0, over = 0, all = 0;
                foreach (var eye in eyes)
                {
                    var map = new CoverMap(survey); map.Fill(eye);
                    static int At(int i, int j) => ((j % CoverMap.Side + CoverMap.Side) % CoverMap.Side) * CoverMap.Side + (i % CoverMap.Side + CoverMap.Side) % CoverMap.Side;
                    for (float x = -reach; x < reach; x += .5f)
                    for (float z = -reach; z < reach; z += .5f)
                    {
                        var cell = ((int)MathF.Floor((eye.X + x) / step), (int)MathF.Floor((eye.Z + z) / step));
                        if (!drawn.TryGetValue(cell, out float y)) continue;
                        float u = (cell.Item1 + .5f) * step / CoverMap.Texel - .5f, w = (cell.Item2 + .5f) * step / CoverMap.Texel - .5f, lies = 0, turf = 1;
                        int i = (int)MathF.Floor(u), j = (int)MathF.Floor(w); u -= i; w -= j;
                        for (int k = 0; k < 4; k++)
                        {
                            int at = 4 * At(i + (k & 1), j + (k >> 1));
                            lies += ((k & 1) == 0 ? 1 - u : u) * ((k & 2) == 0 ? 1 - w : w) * (CoverMap.Open(map.Lay[at]) + CoverMap.Open(map.Lay[at + 1]));
                            turf = MathF.Min(turf, MathF.Min(map.Facts[at], map.Sward[at]) / 255f);
                        }
                        if (turf < .5f) continue;
                        all++;
                        if (lies < y - .02f) under++;
                        if (lies > y + .02f) over++;
                    }
                }
                return (100f * under / Math.Max(1, all), 100f * over / Math.Max(1, all), all);
            }
            var before = Measure(new CoverSurvey(island, plan));
            var after = Measure(new CoverSurvey(island, plan) { Drawn = land });
            Console.WriteLine($"Turf rooted 2 cm under the drawn ground: {before.Under:F1}% on the survey, {after.Under:F2}% on what is drawn; 2 cm over it: {before.Over:F1}%, {after.Over:F2}% of {after.All} places ({land.Pages} pages in {spent} ms)");
            Require(after.All > 2000 && after.Under < 1 && after.Over < 1, $"grass roots off the drawn ground on {island.Seed}: {after.Under:F1}% under, {after.Over:F1}% over");
        }

        // A run lays slabs and boards over the surveyed ground, and the ground
        // is drawn from triangles that only follow it so closely. Where the
        // two disagree, turf and rock come up through a floor.
        static void CheckFloors(IIsland island, RunPlan plan)
        {
            const float step = .25f;
            var maze = plan.Maze;
            static (int, int) Cell(Point p) => ((int)MathF.Floor(p.X / step), (int)MathF.Floor(p.Z / step));
            var ground = new Workshop(island).Landscape().First();
            CheckRoots(island, plan, ground);
            var drawn = Rastered(ground, step, maze.Contains, out int faces);
            var told = new List<string>();
            for (var kind = AreaKind.Hedges; kind < AreaKind.Heart; kind++)
            {
                int laid = 0, under = 0;
                float most = -9, fit = 0;
                Point worst = default;
                for (int bay = 0; bay < maze.Bays.Count; bay++)
                {
                    if (plan.AreaOf(bay) != kind) continue;
                    for (float x = -5.4f; x < 5.5f; x += step)
                    for (float z = -5.4f; z < 5.5f; z += step)
                    {
                        var cell = Cell(maze.Bays[bay].At + new Point(x, z));
                        var p = new Point((cell.Item1 + .5f) * step, (cell.Item2 + .5f) * step);
                        float slab = Fittings.PavedAt(plan, island, bay, p);
                        if (float.IsNaN(slab) || !drawn.TryGetValue(cell, out float y)) continue;
                        laid++;
                        if (y > slab) under++;
                        if (y - slab > most) { most = y - slab; worst = p; fit = y - island.Sample(p).Y; }
                    }
                }
                if (laid == 0) continue;
                told.Add($"{kind} {100f * under / laid:F2}% by {100 * MathF.Max(0, most):F1} cm");
                // Between the slabs of an open court there is soil anyway.
                bool open = kind is AreaKind.Hedges or AreaKind.Garden or AreaKind.Ruins;
                Require(under < .005f * laid && (open || most < .06f),
                        $"the ground comes up through {100f * under / laid:F1}% of the floors of {kind} on {island.Seed}, by {100 * most:F1} cm at {worst.X:F1},{worst.Z:F1}, where it is drawn {100 * fit:F1} cm over the survey");
            }
            Console.WriteLine($"Floors under the drawn ground, {faces} faces in the maze: {string.Join(", ", told)}");
        }
    }
}
