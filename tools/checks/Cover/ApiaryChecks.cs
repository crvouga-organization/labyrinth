using System;
using Labyrinth.Art;
using Labyrinth.Checks.Journey;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckApiary(IIsland island, RunPlan plan)
        {
            var site = Apiary.For(island, plan);
            if (site == null)
            {
                if (island is ILayeredIsland { Atlas: { Regrowth: { } } })
                    for (int i = 0; i < plan.Spots.Count; ++i)
                        Require(plan.Place(i) != PlaceKind.Hives, "the fitted stand was lost");
                return;
            }
            Require(site == Apiary.For(island, plan) && plan.Place(site.Index) == PlaceKind.Hives &&
                    site.Stand.A.Ware == (plan.Card.Scarce == Ware.Honey ? plan.Card.Plenty : Ware.Honey), "the comb and the covered honey store disagree");
            if (site.Flights.Count == 0) return;

            var atlas = ((ILayeredIsland)island).Atlas;
            int used = 0;
            foreach (var trip in site.Flights)
            {
                int flag = 1 << trip.Skep;
                Require((used & flag) == 0 && trip.Length > 1, "a single landing board received two overlapping lanes");
                used |= flag;
                Require(PlantSupport.VisibleFlower(island, atlas, trip.Head.Source, out var flower),
                        "a hive relied on a buried flower");
                PlantSupport.Bloom(flower, out var bloom, out float height);
                var tip = island.Frame.ToWorld(bloom);
                Require(trip.Flower == new V(tip.X, height, tip.Z) &&
                        trip.Entrance == site.Local(Apiary.Side(trip.Skep), Apiary.Board, Apiary.Mouth - .025f),
                        "a worker misses its measured flower or the opening in the straw");
                int steps = 1 + (int)(trip.Length / .05f);
                for (int k = 0; k < steps; ++k)
                {
                    var at = trip.At(k * trip.Length / steps, out _);
                    var p = new Point(at.X, at.Z);
                    var ground = island.Sample(p);
                    Require(at.Y > ground.Y + ground.Depth, $"bee below its support at {p} on {island.Seed}");
                }
            }

            const int frequency = 20;
            var calm = new ApiaryFlight(site, 7);
            var wet = new ApiaryFlight(site, 7);
            var empty = new ApiaryFlight(site, 7);
            var news = new AnimalNews { Eye = site.Local(0, 1.60f, 1.42f) };
            var state = new RunState(plan);
            var covered = new ApiaryFlight(site, 7);
            V silent = site.Local(0, 1.6f, site.Reach + 60);
            bool heard = false, affected = false, visiting = false;
            double longest = 0;
            foreach (var trip in site.Flights) longest = Math.Max(longest, 8 + trip.Length * .83);
            // Keep the weather fixed until a bee is aloft. Close the
            // departures then, and require the same return under rain.
            int storm = -1, returned = 0;
            for (int tick = 0; tick < (longest * 2 + 2) * frequency; ++tick)
            {
                news.Seconds = (double)tick / frequency;
                news.Clear();
                calm.Observe(news);
                var eye = news.Eye;
                news.Eye = silent;
                covered.Observe(news);
                Require(covered.Wings == 0 && covered.Visitors.Count == 0, "workers drawn or audible outside their yard");
                news.Eye = eye;
                covered.Observe(news);
                Require(calm.Wings == covered.Wings && calm.Visitors.Count == covered.Visitors.Count,
                        "an approaching observer decided a departure");
                if (calm.Wings > 0)
                {
                    heard = true;
                    bool moving = false;
                    foreach (var bee in calm.Visitors)
                    {
                        if (bee.Pose.Support != WildSupport.Air) continue;
                        var p = bee.Pose;
                        moving |= new V(p.At.X, p.Y, p.At.Z) == calm.Loudest;
                    }
                    Require(moving, "hive sound separated from the moving body");
                }
                foreach (var bee in calm.Visitors)
                {
                    if (bee.Pose.Action == WildAction.Feed)
                    {
                        bool landed = false;
                        foreach (var trip in site.Flights)
                            landed |= trip.Flower == new V(bee.Pose.At.X, bee.Pose.Y, bee.Pose.At.Z);
                        Require(landed, "a worker fed between blooms");
                        visiting = true;
                    }
                    if (tick > frequency && storm < 0 && bee.Pose.Action == WildAction.Outward &&
                        bee.Pose.Support == WildSupport.Air) storm = tick + 1;
                }
                news.Rain = storm >= 0 && tick >= storm ? 1 : 0;
                wet.Observe(news);
                if (news.Rain > 0)
                {
                    if (tick == storm) Require(wet.Visitors.Count > 0, "rain removed a worker from midair");
                    if (tick >= storm + longest * frequency) Require(wet.Visitors.Count == 0 && wet.Wings == 0,
                                                                    "a bee left the skep in steady rain");
                    foreach (var bee in wet.Visitors) if (bee.Pose.Action == WildAction.Return) ++returned;
                }
                news.Rain = 0;

                // The same visitor remains at the counter. Only the upper
                // lot is lifted. The close response must follow the hand.
                news.Add(Presence.Crew, Scavenger.Stand(site.Stand), site.Stand.Y, .9f);
                state.Spots[site.Index] = 0;
                news.Add(state, null);
                empty.Observe(news);
                news.Clear();
                news.Add(Presence.Crew, Scavenger.Stand(site.Stand), site.Stand.Y, .9f);
                state.Spots[site.Index] = 1;
                news.Add(state, null);
                var first = empty.Visitors.Count;
                V sum = default;
                foreach (var bee in empty.Visitors) sum += new V(bee.Pose.At.X, bee.Pose.Y, bee.Pose.At.Z);
                empty.Observe(news);
                Require(first == empty.Visitors.Count, "lifting honey created or removed an animal");
                V changed = default;
                foreach (var bee in empty.Visitors) changed += new V(bee.Pose.At.X, bee.Pose.Y, bee.Pose.At.Z);
                affected |= V.Distance(sum, changed) > .005f;
            }
            if (site.Temperature >= 13)
                Require(heard && visiting && returned > 0 && affected == site.HoneyShelf,
                        $"apiary {island.Seed} heard {heard}, meal {visiting}, return {returned}, response {affected}");
            news.Clear();
            news.Night = 1;
            news.Seconds += longest + 1;
            calm.Observe(news);
            Require(calm.Visitors.Count == 0 && calm.Wings == 0, "departure after nightfall");
            news.Night = 0;
            news.Wind = new Point(14, 0);
            news.Seconds += longest + 1;
            calm.Observe(news);
            Require(calm.Visitors.Count == 0 && calm.Wings == 0, "departure in a gale");

            news.Wind = default;
            for (int k = 0; k < 100; ++k) { news.Seconds += .1; calm.Observe(news); }
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 480; ++k) { news.Seconds += .016; calm.Observe(news); }
            Require(GC.GetAllocatedBytesForCurrentThread() == bytes, "a warm visit allocated");
        }

        // The current edition puts the first lot on the upper shelf.
        // Lift it from the actual counter, then reload on each side.
        static void CheckHoneyShelf(Chart chart)
        {
            var island = chart.First;
            var yard = Apiary.For(island, RunPlan.For(island));
            if (yard?.HoneyShelf != true) return;
            using var game = new Expedition(island, chart.Second, new SurveyContacts(), new VillageLife(), hunt: true);
            game.Join(0);
            var input = new Command[1];
            void Tick(Expedition g, Verb action = Verb.None)
            {
                var p = g[0];
                input[0] = new Command(p.Ack + 1, default, p.Yaw, -.27f, action, p.Selected);
                g.Step(input);
            }
            Expedition Reload(byte[] bytes) =>
                Expedition.Restore(bytes, island, chart.Second, new SurveyContacts(), new VillageLife());
            var who = Scavenger.Stand(yard.Stand);
            Require(game.Stands(0, who, island.Sample(who).Y, yard.Stand.At), $"no hand at the honey shelf on {island.Seed}");
            Tick(game);
            var bag = game.Hunt.Crew[0];
            Require(bag.Hint == RunHint.Search && bag.HintArg == yard.Index, $"no Search at the hives on {island.Seed}");
            var prior = game.Checkpoint();
            using var replay = Reload(prior);
            using var quiet = Reload(prior);
            Tick(game, Verb.Use);
            Tick(replay, Verb.Use);
            Tick(quiet);
            var after = game.Checkpoint();
            using var recovered = Reload(after);
            Require(quiet.Hunt.Spots[yard.Index] == 0 && bag.Find(Ware.Honey) >= 0 &&
                    recovered.Hunt.Spots[yard.Index] == (RunState.Opened | 1) &&
                    after.SequenceEqual(replay.Checkpoint()) && after.SequenceEqual(recovered.Checkpoint()),
                    "the opened honey shelf, reserve or collected lot disagreed across restore");
        }
    }
}
