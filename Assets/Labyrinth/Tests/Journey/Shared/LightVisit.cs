using System;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Nothing is placed in the store. Take a real seat, cross the
        // water and walk in at grade, then leave by the same opening.
        internal static string VisitLight(Chart chart, Func<VillageLife, IVoyageContacts> create)
        {
            using var sha = SHA256.Create();
            using var walk = new JourneyDriver(chart, sha.ComputeHash(chart.Encode()), create, null);
            walk.Join(0);
            walk.Join(1);
            walk.Wait(5);
            walk.SailAshore();
            walk.stage = "Oil store";
            var tower = QuayFitting.Light(walk.Site);
            walk.Check(tower.Winding, "missing stair on a newly surveyed island");
            Point c = tower.Center, west = new Point(-1, 0);
            Point approach = c + west * 3;
            Point reach = new Point(26, 26);
            var streets = new Passages(walk.Site, new Point(MathF.Min(walk.Here.X, c.X), MathF.Min(walk.Here.Z, c.Z)) - reach,
                new Point(MathF.Max(walk.Here.X, c.X), MathF.Max(walk.Here.Z, c.Z)) + reach,
                .25f, Mechanics.SailorRadius + .25f, true);
            walk.Route(approach, map: streets);
            walk.Go(c);
            float floor = tower.Datum + LightStation.Floor;
            walk.Check(MathF.Abs(walk.game[0].Y - floor) < .12f, "missing store floor");
            walk.stage = "Tower stair";
            float previous = walk.game[0].Y;
            float peak = 0;
            void StepHeight()
            {
                float y = walk.game[0].Y;
                peak = MathF.Max(peak, MathF.Abs(y - previous));
                walk.Check(peak < .18f, $"lost a tread at {y:F3} m");
                previous = y;
            }
            for (int way = 0; way < 2; ++way)
            for (int i = 0; i <= LightStation.Steps + 2; ++i)
            {
                int step = way == 0 ? i : LightStation.Steps + 2 - i;
                walk.stage = $"Stair {step}, pass {way}, feet {previous - floor:F3} m";
                Point target = c + LightStation.Radial(step) * LightStation.Pace;
                walk.Go(target, witness: StepHeight);
                float expect = floor + Math.Min(step, LightStation.Steps) * LightStation.Rise;
                walk.Check(MathF.Abs(previous - expect) < .14f,
                    $"step {step} of pass {way} at {previous - floor:F3} m, expected {expect - floor:F3} m, " +
                    $"vertical {walk.game.Seat(0).Body.Vertical:F3} m/s, support {walk.game.Seat(0).Body.Support}");
                if (i == LightStation.Steps + 2 || step == 29)
                {
                    var at = walk.Here;
                    walk.Wait(Rules.Hz);
                    walk.Reload();
                    walk.Wait(Rules.Hz);
                    StepHeight();
                    walk.Check(walk.Here.Distance(at) < .08f, "drifted after restoring the stair");
                }
            }
            walk.Go(c, witness: StepHeight);
            walk.Go(approach);
            walk.Route(walk.Harbor.Landing, map: streets);
            return $"Light {walk.Site.Seed} climbed {LightStation.Watch-LightStation.Floor:F2} m and back to landing. " +
                $"Largest vertical step {peak:F3} m. {walk.report.Reloads} reloads.";
        }
    }
}
