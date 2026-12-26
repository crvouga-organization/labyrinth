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
        // Arrive by boat and take the normal road to the gate. Leave
        // the freight route on foot and return through the same entrance.
        internal static string VisitWatch(Chart chart, Func<VillageLife, IVoyageContacts> create)
        {
            using var sha = SHA256.Create();
            using var walk = new JourneyDriver(chart, sha.ComputeHash(chart.Encode()), create, null);
            walk.Join(0);
            walk.Join(1);
            walk.Wait(5);
            walk.SailAshore();
            walk.stage = "Patrol road";
            walk.Route(walk.Site.Port.Exit, map: Passages.Port(walk.Site));
            walk.Road(true);
            Point fork = walk.Here;
            var tower = IslandRelief.For(walk.Site).Watch;
            walk.Check(tower != null, "missing gate watch");
            var margin = new Point(45, 45);
            Point c = tower.Center;
            var patrol = new Passages(walk.Site,
                new Point(MathF.Min(c.X, fork.X), MathF.Min(c.Z, fork.Z)) - margin,
                new Point(MathF.Max(c.X, fork.X), MathF.Max(c.Z, fork.Z)) + margin,
                .36f, Mechanics.SailorRadius + .22f, true);
            walk.Route(tower.Entry, map: patrol);
            var flight = tower.Stair;
            int end = flight.Steps + 2;
            float previous = walk.game[0].Y, peak = 0, slip = 0;
            void CheckHeight()
            {
                float y = walk.game[0].Y;
                peak = MathF.Max(peak, MathF.Abs(y - previous));
                walk.Check(peak < .18f, $"lost a tread at {y:F3} m");
                previous = y;
            }
            for (int way = 0; way <= 1; way++)
            for (int n = -3; n <= end; n++)
            {
                int step = way == 0 ? n : end - 3 - n;
                walk.stage = $"Sentry stair {step}, way {way}";
                Point at = c + flight.Radial(step) * WindingStair.Pace;
                walk.Go(at, witness: CheckHeight);
                float y = flight.Nosing(Math.Max(-1, step - 1));
                walk.Check(MathF.Abs(previous - y) < .14f,
                    $"feet at {previous:F3} m instead of {y:F3} m, support {walk.game.Seat(0).Body.Support}");
                if (step == flight.Steps / 2 || step == end && way == 0)
                {
                    Point stop = walk.Here;
                    walk.Wait(Rules.Hz);
                    float first = stop.Distance(walk.Here);
                    Point saved = walk.Here;
                    walk.Reload();
                    float reset = saved.Distance(walk.Here);
                    walk.Wait(Rules.Hz);
                    CheckHeight();
                    float total = stop.Distance(walk.Here);
                    slip = MathF.Max(slip, MathF.Max(total, first));
                    walk.Check(slip < .08f && reset < .001f && MathF.Abs(previous - y) < .14f,
                        $"drift before reload {first:F4} m, restore {reset:F4} m, both pauses {total:F4} m, " +
                        $"feet {previous:F3} m, tread {y:F3} m");
                }
            }
            walk.Go(tower.Entry, witness: CheckHeight);
            walk.Route(fork, map: patrol);
            return $"Gate watch {walk.Site.Seed}, {flight.Steps} stone treads to {tower.Deck - tower.Floor:F2} m. " +
                $"Walked back to the gate. Peak step {peak:F3} m, stopped drift {slip:F4} m, {walk.report.Reloads} reloads.";
        }
    }
}
