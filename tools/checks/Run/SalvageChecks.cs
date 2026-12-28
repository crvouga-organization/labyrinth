using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckSalvage(IIsland island, RunPlan plan)
        {
            // Scan every bank the fit skipped. Measure the actual distance
            // in the boat's frame, independently of the survey bounds.
            if (island is ILayeredIsland chart && chart.Atlas?.Land != null)
            {
                var land = new Pitches(island);
                var (left, right, first, last) = plan.ShoreBounds(chart.Frame);
                const int n = SurveyGrid.Side;
                for (int row = 1; row < n - 1; row++)
                for (int x = 1; x < n - 1; x++)
                {
                    if (row >= first && row <= last && x >= left && x <= right) continue;
                    int cell = row * n + x;
                    var bank = chart.Atlas.Land[cell];
                    if ((bank.Form & Landform.Sea) != 0 || bank.BedCm < Harbor.Sea * 100 ||
                        bank.BedCm > (Harbor.Sea + 1.85f) * 100) continue;
                    Require(land.RoadGap(chart.Frame.ToWorld(SurveyGrid.At(cell))) > 120,
                        "stranding missed a bank within 120 m of the road");
                }
            }
            var lost = plan.Spots.Single(s => s.Kind == SpotKind.Wreck);
            var kind = (Wreckage)lost.Arg;
            string why = $"seed {island.Seed} {kind}";
            var trail = plan.Trails[plan.SalvageTrail];
            Require(trail.Length > 1 && trail[^1].Distance(lost.At) > lost.Solid &&
                    trail[^1].Distance(lost.At) < lost.Solid + 1.75f, why + " search is out of reach");
            Require(island.Sample(trail[^1]).Depth == 0, why + " no dry place to stand");
            if (kind == Wreckage.Hull)
            {
                bool wet = false;
                for (int m = 1; m <= 15; ++m)
                {
                    Point sample = lost.At - lost.Facing * m;
                    var water = island.Sample(sample);
                    if (water.Depth > .12f) wet = true;
                    Require(water.Water <= Harbor.Sea + .05f && !PlantSupport.OnTimber(island.Port.Harbor, sample, .9f) &&
                        (water.Depth > .12f || !wet && m < 10), why + " obstructed approach from the sea");
                }
            }
            if (kind == Wreckage.Cart)
                Require(trail[0].Distance(lost.At) <= 6.1f, why + " could not have come off the road");

            var tilt = Fittings.WreckTilt(plan, kind);
            var bed = Matrix4x4.CreateFromYawPitchRoll(0, tilt.X, tilt.Z);
            var box = Fittings.Prop(SpotKind.Wreck, lost.Arg, plan);
            var lid = Fittings.WreckCover();
            float port = float.MaxValue, starboard = port;
            var hinge = Matrix4x4.CreateTranslation(Fittings.WreckHinge(kind));
            foreach (var v in box.Vertices)
            {
                Vector3 p = Vector3.Transform(v.Position, bed);
                Require(p.X * p.X + p.Z * p.Z <= lost.Solid * lost.Solid, why + " extends beyond its contact");
                float gap = lost.Y + p.Y - island.Sample(lost.At + lost.Facing.Right * p.X + lost.Facing * p.Z).Y;
                if (p.X < -.56f) port = Math.Min(port, gap);
                if (p.X > .56f) starboard = Math.Min(starboard, gap);
            }
            if (kind == Wreckage.Cart)
                Require(Math.Max(port, starboard) <= .02f && Math.Min(port, starboard) >= -.08f,
                    $"{why} wheel or hub off the ground {port:F3} {starboard:F3}");
            for (int degrees = 0; degrees <= 108; degrees += 9)
            {
                var frame = Matrix4x4.CreateRotationX(-degrees * MathF.PI / 180) * hinge * bed;
                foreach (var v in lid.Vertices)
                {
                    Vector3 p = Vector3.Transform(v.Position, frame);
                    Require(p.X * p.X + p.Z * p.Z <= lost.Solid * lost.Solid && p.Y > 0,
                        why + " lid swings through the player or the ground");
                }
            }
        }

        // Suppress wind exposure only in the original section of coast.
        // Everything outside the affected reach keeps its original value.
        static void CheckStranding()
        {
            var chart = Surveyor.Create(14, null, CancellationToken.None);
            int changes = 0;
            foreach (var island in new[] { chart.First, chart.Second })
            {
                var plan = RunPlan.For(island);
                var lost = plan.Spots.Single(s => s.Kind == SpotKind.Wreck);
                var a = ((ILayeredIsland)island).Atlas;
                var cells = a.Land.Cells.ToArray();
                for (int i = 0; i < cells.Length; i++)
                    if (island.Frame.ToWorld(SurveyGrid.At(i)).Distance(lost.At) <= 24) cells[i].Wind = 0;
                var calm = new IslandAtlas(new LayerMap<LandCell>(cells, a.Land.Sites.ToArray()), a.Plants, a.Animals,
                    a.Ancients, a.Ruins, a.Regrowth, a.Wildlife, a.Town, a.JointedRock, a.BeddedRock, a.RegionalFlora, a.StandHistory);
                var shelter = new SurveyChange(island, atlas: calm);
                var next = RunPlan.For(shelter);
                var other = next.Spots.Single(s => s.Kind == SpotKind.Wreck);
                if (other.At.Distance(lost.At) > 1) changes++;
                Require(next.Theme == plan.Theme && next.Curse == plan.Curse && next.Way.SequenceEqual(plan.Way) &&
                    next.Boss == plan.Boss && other.A.Equals(lost.A) && other.B.Equals(lost.B) && other.C.Equals(lost.C),
                    "the wind moved an unrelated draw or changed the cargo");
                Console.WriteLine($"seed {island.Seed} shelter changed {(Wreckage)lost.Arg} at {lost.At} to {(Wreckage)other.Arg} at {other.At}");
                CheckSalvage(shelter, next);
            }
            Require(changes > 0, "sheltering a windward reach did not move any stranded cargo");
        }
    }
}
