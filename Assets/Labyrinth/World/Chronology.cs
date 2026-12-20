using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // The public Chart path stays on its issued recipe until all banks have
    // readers and the sequential acceptance checks pass. The workshop can
    // run the complete candidate today, including rejected physical fits.
    internal static class Chronology
    {
        internal static SurveyedIsland Survey(ulong seed, Action<string> progress,
                                               CancellationToken token, float rainScale = 1)
        {
            void Phase(string message)
            {
                token.ThrowIfCancellationRequested();
                progress?.Invoke(message);
                token.ThrowIfCancellationRequested();
            }
            var failures = new List<string>();
            for (int scale = 0; scale <= Surveyor.LastScale; scale++)
            {
                Phase("Surveying the basement");
                Terrain terrain = Watershed.Build(seed, scale, rainScale, Phase, token);
                var land = Geology.Measure(terrain, token);
                Phase("Growing the first plant communities");
                var plants = Succession.Grow(seed, land, null, null, token);
                Phase("Following forage, water and prey");
                var animals = FoodWeb.Settle(seed, land, plants, null, token);
                Phase("Measuring connected uplands");
                var reserve = Reservation.Find(terrain, token);
                if (reserve == null)
                {
                    failures.Add("Insufficient connected dry bays");
                    continue;
                }
                // A sounding describes navigable water and a natural approach.
                // No resident, street, farm or municipal exit exists yet.
                var offers = Coast.Rank(terrain, reserve, token);
                int attempts = Math.Min(offers.Count, 96);
                for (int rank = 0; rank < attempts; rank++)
                {
                    var plan = new Plan(terrain, reserve, offers[rank], offers.Count, failures);
                    try
                    {
                        Phase("Raising the ancient works");
                        var ancients = BeforeTime.Raise(plan, land, plants, animals, token);
                        Phase("Weathering the works");
                        var ruins = AfterTime.Age(plan, land, plants, animals, ancients, token);
                        var regrowth = Succession.Grow(seed, land, plants, ruins, token);
                        var wildlife = FoodWeb.Settle(seed, land, regrowth, ruins, token);
                        Phase("Growing the settlement");
                        var town = Landfall.Occupy(plan, land, regrowth, wildlife, ancients, ruins, token);
                        plan.Atlas = new IslandAtlas(land, plants, animals, ancients, ruins, regrowth, wildlife, town);
                        var island = new SettledIsland(plan);
                        Phase("Checking doors, loads and waterways");
                        Stands.Require(island);
                        Proof.Verify(island, token);
                        return island;
                    }
                    catch (SiteRejected e)
                    {
                        failures.Add(FormattableString.Invariant(
                            $"Scale {scale}, site {rank + 1} at {offers[rank].Landing} · {e.Message}"));
                    }
                }
                failures.Add($"No landing passed ({attempts} detailed fits of {offers.Count} offers)");
            }
            throw new InvalidDataException($"Island {seed} could not be occupied. " + string.Join(Environment.NewLine, failures));
        }
    }
}
