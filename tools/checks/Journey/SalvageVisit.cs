using System;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Come from the ship with the same pockets a buyer would have.
        internal static void VisitSalvage(Chart chart)
        {
            var digest = SHA256.HashData(chart.Encode());
            using var walk = new JourneyDriver(chart, digest, _ => new SurveyContacts(), null, hunt: true);
            walk.Join(0);
            walk.Join(1);
            walk.SailAshore();
            walk.SearchLoss();
        }

        void SearchLoss()
        {
            var plan = game.HuntPlan;
            int index = Enumerable.Range(0, plan.Spots.Count).Single(i => plan.Spots[i].Kind == SpotKind.Wreck);
            var site = plan.Spots[index];
            var trail = plan.Trails[plan.SalvageTrail];
            stage = "Approach " + plan.Called(index);
            var map = Passages.Country(Site, plan, Mechanics.SailorRadius + .1f, false);
            Route(trail[0], map: map);
            for (int i = 1; i < trail.Length; i++) Go(trail[i], face: site.At);
            Face(site.At, -.39f);
            var run = game.Hunt;
            var crew = run.Crew[0];
            Check(crew.HintArg == index && crew.Hint == RunHint.Search && !run.Has(index, RunState.Opened),
                  $"no search offered at {Here.Distance(site.At):F2} m, got {crew.Hint}");
            int before = run.Coins, lots = run.Taken;
            var action = Input(0, verb: Verb.Use);
            using (var fork = Fork())
            {
                Step(action);
                fork.Step(action);
                Check(game.Checkpoint().SequenceEqual(fork.game.Checkpoint()), "the first search diverged after reload");
            }
            Check(run.Has(index, RunState.Opened) && run.Has(index, RunState.CoinsTaken) &&
                  run.Coins == before + site.Coins && run.Taken == lots, "wrong first search");
            byte state = run.Spots[index];
            Wait(20);
            Reload();
            Step(action);
            Check(game.Hunt.Spots[index] == state && game.Hunt.Coins == before + site.Coins &&
                  game.Hunt.Taken == lots, "reused the first search");
            Face(site.At, -.39f);
            Step(Input(0, verb: Verb.Use));
            Check(game.Hunt.Taken == lots + 1 && game.Hunt.Has(index, 1) &&
                  game.Hunt.Coins == before + site.Coins, "the first article was not separate from the coins");
            for (int i = trail.Length - 2; i >= 0; i--) Go(trail[i]);
            Console.WriteLine($"seed {Site.Seed} searched {plan.Called(index)} and returned to the road by tick {game.Tick}");
        }
    }
}
