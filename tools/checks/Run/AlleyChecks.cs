using System;
using System.Linq;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // A shoulder has to pass the older buttresses as well as the new
        // joists. Check the walk at foot height, the look at eye height.
        static void CheckAlleys(IIsland island, RunPlan plan)
        {
            if (plan.Edition < 3) return;
            var built = plan.Built;
            Require(!built.All.Any(b => b.Kind == BuiltKind.House && b.Area == AreaKind.Alleys),
                    $"solid house in the alleys of {island.Seed}");
            var run = new RunState(plan);
            foreach (var h in plan.Alleys)
            {
                if (h.Use == AlleyUse.Broken) continue;
                string place = $"seed {island.Seed}, house {h.Lot.At} facing {h.Door}";
                float Ground(Point p) => island.Sample(p).Y;
                float Walk(Point a, Point b, float height)
                {
                    int steps = (int)MathF.Ceiling(a.Distance(b) / .12f);
                    for (int i = 0; i <= steps; i++)
                    {
                        var p = a + (b - a) * (i / (float)steps);
                        float y = MathF.Max(Ground(p), built.Footing(p, height, run, 0, out _));
                        if (MathF.Abs(y - height) > Buildings.Step || built.Inside(p, y, y + 1.90f, .55f, run, 0))
                            throw new InvalidOperationException($"{place} blocked at {p}, {height:F2} to {y:F2} m");
                        height = y;
                    }
                    return height;
                }
                foreach (var wall in island.Walls)
                    if (MathF.Abs(wall.Center.X - h.Lot.At.X) < wall.Half.X + h.Lot.Half.X - .002f &&
                        MathF.Abs(wall.Center.Z - h.Lot.At.Z) < wall.Half.Z + h.Lot.Half.Z - .002f)
                        throw new InvalidOperationException($"{place} under a buttress at {wall.Center}");
                float inner = Walk(h.Approach, h.Interior, Ground(h.Approach));
                Walk(h.Interior, h.Approach, inner);
                var at = h.At(0, h.Depth - .99f);
                Require(!built.Crosses(h.Approach, Ground(h.Approach) + 1.55f, h.Interior, inner + 1.55f, run, 0) &&
                    built.Crosses(h.Interior, inner + 1.55f, h.At(h.DoorX, h.Depth + .12f), inner + 1.55f, run, 0),
                    $"{place} lost its opening or rear wall");
                if (h.OpenRoof)
                    Require(!built.Crosses(at, h.High + 1.75f, at, h.Rear.Top + 1, run, 0) &&
                            built.Crosses(h.Interior, h.Rack.Top - .5f, h.Rack.At, h.Rack.Top - .5f, run, 0),
                            $"{place} has no light on its relief or no backing");
                if (!h.Upstairs) continue;
                float upper = Walk(h.Foot, h.Head, Ground(h.Foot));
                float far = Walk(h.Head, h.Balcony, upper);
                Require(MathF.Abs(upper - h.Gallery.Top) < .01f && MathF.Abs(far - upper) < .01f &&
                        built.Crosses(h.Balcony, inner + .6f, h.Balcony, upper + .6f, run, 0),
                        $"{place} lost the upper floor");
                Walk(h.Balcony, h.Head, far);
                float lane = Walk(h.Head, h.Foot, upper);
                Require(MathF.Abs(lane - Ground(h.Foot)) < .01f, $"{place} cannot return to the street");
            }
        }
    }
}
