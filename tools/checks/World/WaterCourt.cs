using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckWaterCourt(SurveyedIsland island)
        {
            var w = island.Works;
            var frame = island.Frame;
            var works = island.Atlas.Ancients.Sites;
            var ground = new Ground(island, !island.Port.Abandoned);

            void Load(Portal gate, Point pan, Point at, byte control, float half)
            {
                var run = works.Single(s => s.Kind == Feature.Mechanism && s.Subtype == control);
                Point axis = (pan - at).Unit;
                Point facing = frame.ToWorld(run.At + run.Direction) - frame.ToWorld(run.At);
                float offset = MathF.Abs((at - gate.Center).Dot(gate.Outward.Right));
                Point stance = at - axis * 1.5f;
                Require(facing.Distance(axis) < .001f && axis.Dot(gate.Outward) >= 0 &&
                    offset - half >= Rules.FreightRadius && ground.Dry(stance, Mechanics.SailorRadius),
                    $"Unusable load berth {control} on {island.Seed}");
            }
            Load(w.Lock, w.Pan, w.Ballast, 2, Foundations.RunnerHalf);
            Load(w.Sluice, w.Plate, w.Barrel, 4, Foundations.CaskRadius);

            // The court grades its dry shoulder up against the neighbouring
            // wall by as much as 4.6 m. Wherever that made ground lies within
            // a body's reach of a surviving run, the run must still stand
            // clear above it, or the closed gate can be walked around.
            Point across = w.Sluice.Outward.Right;
            Point tankAt = frame.ToWorld(works.Single(s => s.Kind == Feature.Cistern).At);
            if ((tankAt - w.Sluice.Center).Dot(across) < 0) across = -across;
            const float Body = Mechanics.SailorRadius;
            foreach (var wall in island.Walls)
            {
                Point reach = wall.Half + new Point(Body, Body);
                Point low = (wall.Center - reach) * 2, high = (wall.Center + reach) * 2;
                for (int z = (int)MathF.Floor(low.Z); z <= MathF.Ceiling(high.Z); z++)
                for (int x = (int)MathF.Floor(low.X); x <= MathF.Ceiling(high.X); x++)
                {
                    Point p = new Point(x, z) * .5f, d = p - w.Sluice.Center;
                    float lateral = d.Dot(across), depth = d.Dot(w.Sluice.Outward);
                    if (lateral < -6 || lateral > 18 || depth < 0 || depth > 24) continue;
                    var seat = island.Sample(p);
                    if (seat.Y - island.Natural(p).Y <= .05f) continue;
                    Require(wall.Top > seat.Y + Body,
                        $"Fill {seat.Y - wall.Top + Body:F3} m too high against the wall at {wall.Center} on {island.Seed}");
                }
            }

            var landing = works.Single(s => s.Kind == Feature.Terrace && s.Why == Cause.Storage);
            var shade = island.Atlas.Ruins.Sites.SingleOrDefault(s =>
                s.Kind == Feature.Roof && s.At.Distance(landing.At) < s.Radius);
            var floor = island.Sample(w.Chest);
            Require(shade.Kind == Feature.Roof && frame.ToWorld(landing.At).Distance(w.Chest) < .001f && floor.Depth == 0 &&
                shade.Y >= floor.Y + 3 && shade.At.Distance(landing.At) + Rules.FreightRadius < shade.Radius,
                $"Unsupported keeper's landing on {island.Seed}");

            // Inspect the fitted survivors after weathering. A person can
            // look through the throat but the smallest provision cannot pass.
            Portal leaf = w.Sluice;
            Point forward = leaf.Outward, right = forward.Right;
            var lining = island.FittedWalls().Where(b =>
                MathF.Abs((b.Center - leaf.Center).Dot(forward)) < .01f &&
                MathF.Abs((b.Center - leaf.Center).Dot(right)) < Stonework.Bay / 2 &&
                MathF.Abs(b.Half.Dot(forward)) < Stonework.Thickness / 2).ToArray();
            Require(lining.Length == 2, $"Missing inlet screen on {island.Seed}");
            Point middle = (lining[0].Center + lining[1].Center) * .5f;
            float gap = lining[0].Center.Distance(lining[1].Center) -
                MathF.Abs((lining[0].Half + lining[1].Half).Dot(right));
            Require(gap > 0 && gap < Mechanics.FruitRadius * 2 &&
                lining.All(b => b.Top - island.Sample(middle).Y > 3) &&
                !ground.Clear(middle - forward, middle + forward, Mechanics.SailorRadius),
                $"Permeable water court screen on {island.Seed}");

            // Extend a line from wet ground through the aperture to a
            // dry stance outside. Neither the player's view nor a walk is
            // an input to generation. This check covers static geometry.
            Point tank = frame.ToWorld(works.Single(s => s.Kind == Feature.Cistern).At);
            Point canal = frame.ToWorld(works.Single(s => s.Kind == Feature.Canal).At);
            bool Sight(Point target)
            {
                Surface water = island.Sample(target);
                if (water.Depth < .01f) return false;
                Point line = (middle - target) * (1 / (target - middle).Dot(forward));
                for (float d = .8f; d <= 4; d += .4f)
                {
                    Point at = middle + line * d;
                    if (ground.Dry(at, Mechanics.SailorRadius) &&
                        ground.Visible(at, island.Sample(at).Y + 1.6f, target, water.Water + .01f)) return true;
                }
                return false;
            }
            if (Sight(canal)) return;
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                if (Sight(tank + new Point(x, z) * .5f)) return;
            Require(false, $"No glimpse of the water behind the shutter on {island.Seed}");
        }
    }
}
