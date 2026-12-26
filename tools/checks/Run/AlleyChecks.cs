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
            foreach (var street in plan.Alleys.GroupBy(h => h.Lot.Bay))
            {
                int looms = street.Count(r => r.Use == AlleyUse.Loom), winders = street.Count(r => r.Use == AlleyUse.Winder);
                Require(looms <= 1 && winders <= looms && (winders > 0 || !street.Any(r => r.Use == AlleyUse.Cloth)) &&
                        street.Count(r => !r.Upstairs && r.Use == AlleyUse.Shelter) <= 1,
                        $"empty or duplicated household work in {street.Key} on {island.Seed}");
            }
            foreach (var h in plan.Alleys)
            {
                if (h.Window >= 0) CheckWindow(plan, h, run);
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
                if (h.Use is AlleyUse.Loom or AlleyUse.Winder or AlleyUse.Cloth)
                {
                    float y = h.Table.Top + .16f;
                    Require(MathF.Abs(h.Rack.Bottom - h.Table.Top) < .001f &&
                            !built.Crosses(h.Interior, y, h.Rack.At + h.Out * .45f, y, run, 0) &&
                            built.Crosses(h.Interior, y, h.Rack.At, y, run, 0),
                            $"{place} has no visible work or backing");
                }
                if (h.Gable)
                {
                    float y = h.Cheek.Top - .1f;
                    Require(h.King.Top < h.Lot.Top && h.King.Bottom <= h.Left.Top && h.Cheek.Bottom == h.Left.Top &&
                            built.Crosses(h.Approach, y, h.Cheek.At, y, run, 0) &&
                            built.Crosses(h.Approach, y, h.King.At, y, run, 0),
                            $"{place} truss disconnected from the gable");
                }
                if (!h.Upstairs) continue;
                float upper = Walk(h.Foot, h.Head, Ground(h.Foot));
                float far = Walk(h.Head, h.Balcony, upper);
                Require(MathF.Abs(upper - h.Gallery.Top) < .01f && MathF.Abs(far - upper) < .01f &&
                        built.Crosses(h.Balcony, inner + .6f, h.Balcony, upper + .6f, run, 0),
                        $"{place} lost the upper floor");
                if (h.Light != null) CheckRearLight(island, plan, run, h, upper);
                Walk(h.Balcony, h.Head, far);
                float lane = Walk(h.Head, h.Foot, upper);
                Require(MathF.Abs(lane - Ground(h.Foot)) < .01f, $"{place} cannot return to the street");
            }
            Require(plan.Hazards.Count(p => p.Kind == HazardKind.Window) == plan.Alleys.Count(h => h.Window >= 0),
                    $"missing upper window in the alleys of {island.Seed}");
        }

        // The window is an opening in the actual rear wall. There must
        // be air all the way to the next lane and stone beneath the view.
        static void CheckRearLight(IIsland island, RunPlan plan, RunState run, AlleyHouse h, float upper)
        {
            var built = plan.Built;
            var window = h.Light;
            var place = $"gallery in {island.Seed} at {h.Head}";
            float eye = upper + 1.55f;
            bool Stops(float x, float y) => built.Crosses(h.At(x, h.Depth - .30f), y,
                                                         h.At(x, h.Depth + .06f), y, run, 0);
            Require(window.Header.Bottom - h.Rear.Top < 1 && h.Rear.Top - h.Rail.Top > .10f &&
                    Stops(window.X, h.Rear.Top - .06f) && Stops(window.X, window.Header.Bottom + .05f) &&
                    Stops(window.X - window.Width * .5f - .05f, eye) && Stops(window.X + window.Width * .5f + .05f, eye) &&
                    !built.Crosses(h.Head, eye, window.View, window.Height, run, 0, .02f) &&
                    built.Crosses(h.Head, eye, window.View, window.Height, run, 0, .55f),
                    $"{place} lost its sill, view or jambs");
            foreach (var wall in island.Walls)
                Require(!new MillPart(wall, upper - 2).Crosses(h.Head, eye, window.View, window.Height, .02f, 0),
                        $"{place} faces solid masonry");
        }

        // The same place that hurts on the first impact tick must be
        // reached from a real upper sill, also on the faster return.
        static void CheckWindow(RunPlan plan, AlleyHouse room, RunState run)
        {
            Hazard h = plan.Hazards[room.Window];
            var built = plan.Built;
            string place = $"window on {plan.Seed} at {h.At}";
            Point lip = h.WindowFoot + h.Along * Hazard.SillLip;
            float y = h.Sill + .22f;
            Require(h.Kind == HazardKind.Window && room.Lot.Bay == h.Bay &&
                    room.Lot.Gap(h.WindowFoot) < .002f && MathF.Abs(h.Sill - room.Lintel.Top) < .002f,
                    $"unseated {place}");
            Require(!built.Crosses(h.At, y, lip, y, run, 0) &&
                    built.Crosses(h.At, y, h.WindowFoot, y, run, 0) &&
                    !built.Crosses(h.At, h.Y + .24f, h.At, y, run, 0, .21f),
                    $"missing opening or backing in {place}");
            for (int wake = 0; wake < 2; wake++)
            {
                bool awake = wake == 1;
                int period = Hazard.Period(h.Kind, awake);
                int impact = 4 * period - h.Phase - Hazard.Crash;
                var start = new FallingPot(h, impact - Hazard.Lean, awake, 1);
                var last = new FallingPot(h, impact - 1, awake, 1);
                var hit = new FallingPot(h, impact, awake, 1);
                Point held = h.At + h.Along * start.Out;
                Require(MathF.Abs(built.Footing(held, h.Sill, run, 0, out _) - h.Sill) < .002f &&
                        MathF.Abs(start.Height - h.Sill) < .002f && start.Falling && !hit.Falling &&
                        last.Height > hit.Height && MathF.Abs(hit.Height - h.Y - .21f) < .002f &&
                        MathF.Abs(hit.Out) < .002f && h.Warns(impact - Hazard.Lean, awake) &&
                        !h.Strikes(h.At, h.Y, 0, impact - 1, awake) && h.Strikes(h.At, h.Y, 0, impact, awake) &&
                        !h.Strikes(h.At + h.Along * (h.Reach + .05f), h.Y, 0, impact, awake),
                        $"wrong charge or landing at {place}");
            }
        }
    }
}
