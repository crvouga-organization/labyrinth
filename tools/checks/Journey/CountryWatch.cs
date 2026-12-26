using System;
using System.Security.Cryptography;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // This is the ordinary walk to the first gate, with the hunt live.
        // The observer follows the occupants of roadside hides. It cannot
        // tell either the sailor or an occupant when to move.
        internal static void WatchBlinds(Chart chart)
        {
            var digest = SHA256.HashData(chart.Encode());
            var last = new Point[RunState.MostFoes];
            var chased = new bool[last.Length];
            int total = 0;
            byte[] pursuit = null;
            Expedition replay = null;
            float furthest = 0, step = 0;
            void Watch(JourneyOperation op, int _, ReadOnlySpan<Command> input,
                       Expedition now, VillageLife life, string stage)
            {
                if (op != JourneyOperation.Step) return;
                replay?.Step(input);
                var run = now.Hunt;
                for (int i = 0; i < run.FoeCount; i++)
                {
                    ref readonly Foe f = ref run.Foes[i];
                    if (f.Home != RunPlan.BlindHome || !f.Alive) continue;
                    if (chased[i]) step = MathF.Max(step, f.At.Distance(last[i]));
                    last[i] = f.At;
                    if (f.State == FoeState.Chase)
                    {
                        if (!chased[i]) total++;
                        chased[i] = true;
                        if (pursuit == null && f.At.Distance(f.Anchor) > 1 && f.At.Distance(now[0].Position) < 6)
                        {
                            pursuit = now.Checkpoint();
                            replay = Restore();
                        }
                    }
                    if (chased[i]) furthest = MathF.Max(furthest, f.At.Distance(f.Anchor));
                }
            }
            Expedition Restore() => Expedition.Restore(pursuit, chart.First, chart.Second,
                new SurveyContacts(), new VillageLife(), chartDigest: digest);

            using var walk = new JourneyDriver(chart, digest, _ => new SurveyContacts(), Watch, hunt: true);
            try
            {
                walk.Join(0);
                walk.Join(1);
                walk.Wait(5);
                walk.SailAshore();
                walk.stage = "Leave port";
                walk.Route(walk.Site.Port.Exit, map: Passages.Port(walk.Site));
                walk.stage = "Pass the roadside hides";
                walk.Road(true);
                walk.stage = "Listen at the gate";
                walk.Wait(8 * Rules.Hz);
                walk.Check(pursuit != null && total > 0, "nobody left cover to give chase");
                walk.Check(replay.Checkpoint().AsSpan().SequenceEqual(walk.game.Checkpoint()),
                    "an input replay diverged after restoring a chase");
                walk.Check(step < 1, $"someone jumped {step:F2} m in a tick");
                var run = walk.game.Hunt;
                int home = 0;
                for (int i = 0; i < run.FoeCount; i++)
                {
                    if (!chased[i]) continue;
                    ref readonly var f = ref run.Foes[i];
                    if (f.Alive && f.State == FoeState.Rest && f.At.Distance(f.Anchor) <= 1.5f) home++;
                }
                // Keep the same spot and the same time of day. What if
                // the sailor had stopped here instead of going on?
                using var wait = Restore();
                int before = wait.Hunt.Crew[0].Health;
                var still = new Command[2];
                for (int i = 0; i < 6 * Rules.Hz && wait.Hunt.Crew[0].Health == before; i++) wait.Step(still);
                int injury = before - wait.Hunt.Crew[0].Health;
                Console.WriteLine($"island {walk.Site.Seed}, {walk.report.CountryMetres:F1} m to the first gate, " +
                    $"{home}/{total} home, furthest {furthest:F1} m, longest step {step:F2} m, waiting cost {injury} health");
                walk.Check(injury > 0, "waiting in the open went unanswered");
                walk.Check(home == total, "a pursuit outlasted the walk to the gate");
            }
            finally { replay?.Dispose(); }
        }
    }
}
