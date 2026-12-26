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
        // Decode the byte and bit the cover shader addresses at an
        // individual root. Ignore the coarse meadow's interpolation here.
        static bool OnFlag(CourtPaving field, Point p)
        {
            var local = p - field.Low;
            int x = (int)MathF.Floor(local.X * 16), z = (int)MathF.Floor(local.Z * 16);
            if (x < 0 || z < 0 || x >= field.Width * 8 || z >= field.Height * 4) return false;
            int row = ((z / 4) * field.Width + x / 8) * 4 + z % 4;
            return (field.Stones[row] & 1 << (x % 8)) != 0;
        }

        static void CheckPaving(RunPlan plan, MazeDrawing maze)
        {
            if (plan.Edition < 2) return;
            var field = new CourtPaving(maze.Paving, Array.Empty<Chunk>());
            var landing = plan.Maze.Landing;
            int tested = 0;
            foreach (var (near, far) in maze.Paving)
            {
                if (landing.Road != 0)
                {
                    var gate = landing.Gate;
                    Point d = (near + far) * .5f - gate.Center, half = (far - near) * .5f;
                    float across = MathF.Abs(d.Dot(gate.Outward.Right)) - MathF.Abs(half.Dot(gate.Outward.Right));
                    float through = MathF.Abs(d.Dot(gate.Outward)) - MathF.Abs(half.Dot(gate.Outward));
                    Require(across >= gate.HalfWidth || through >= PlantSupport.ShutterBed - .001f,
                            $"seed {plan.Seed} gate at {gate.Center} intersects paving {near} to {far}");
                }
                if (MathF.Min(far.X - near.X, far.Z - near.Z) < 1f / 16) continue;
                Require(OnFlag(field, (near + far) * .5f), "grass through a fitted flag or board");
                tested++;
            }
            Require(tested > 0, "no surviving courtyard floors");
            // Only count the later work. Earlier roads can legitimately
            // cover a break in it. Look inside the sills, at cell centres.
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                if (plan.AreaOf(i) is not (AreaKind.Hedges or AreaKind.Ruins or AreaKind.Garden or AreaKind.Alleys)) continue;
                for (int x = -87; x < 88; x += 17)
                for (int z = -87; z < 88; z += 17)
                {
                    var p = plan.Maze.Bays[i].At + new Point((x + .5f) / 16, (z + .5f) / 16);
                    if (OnFlag(field, p)) Require(Fittings.Laid(plan, i, p), "turf lost in an open court");
                }
            }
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
            var drawn = new Dictionary<(int, int), float>();
            int faces = 0;
            for (int f = 0; f < ground.Indices.Length; f += 3)
            {
                var a = ground.Vertices[ground.Indices[f]]; var b = ground.Vertices[ground.Indices[f + 1]]; var c = ground.Vertices[ground.Indices[f + 2]];
                float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                if (MathF.Abs(area) < 1e-6f || !maze.Contains(new Point((a.X + b.X + c.X) / 3, (a.Z + b.Z + c.Z) / 3))) continue;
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
