using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Both the authority and offline surveys execute this sequence. Each
    // failed landing discards its own earthworks. A different survey scale
    // is allowed only after exhaustion on the same faults and climate.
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
            var scratch = new Travel.Workspace();
            for (int scale = 0; scale <= Surveyor.LastScale; scale++)
            {
                Phase(scale == 0 ? "Surveying the basement" : "Resurveying the same faults at a wider scale");
                Terrain terrain = Watershed.Build(seed, scale, rainScale, Phase, token);
                var land = Geology.Measure(terrain, token);
                // These are terrain measurements. A scale with no connected
                // land or navigable shore cannot support the expedition.
                // Choose neither the ancient approach nor a later port here.
                Phase("Measuring connected uplands");
                var reserve = Reservation.Find(terrain, token);
                if (reserve == null)
                {
                    failures.Add("Insufficient connected dry bays");
                    continue;
                }
                var offers = Coast.Rank(terrain, reserve, token);
                if (offers.Count == 0)
                {
                    failures.Add("No landing passed (0 physical fits of 0 shores)");
                    continue;
                }
                Phase("Growing the first plant communities");
                var plants = Succession.Grow(seed, land, null, null, token);
                Phase("Following forage, water and prey");
                var fauna = new FoodWeb.Workspace();
                var animals = FoodWeb.Settle(seed, land, plants, null, token, fauna);
                Phase("Comparing ancient access to fresh water");
                var routes = Approach.Find(offers, land, plants, animals);
                int attempts = 0;
                const int fitLimit = 96;
                for (int index = 0; index < routes.Count && attempts < fitLimit; index++)
                {
                    var route = routes[index];
                    int stop = attempts + Approach.Allowance(routes, index, fitLimit - attempts);
                    try
                    {
                        var early = new Plan(terrain, reserve, route.Inlet, offers.Count, failures);
                        Phase("Raising the ancient works");
                        var ancients = BeforeTime.Raise(early, land, plants, animals, token);
                        Phase("Weathering the works");
                        var ruins = AfterTime.Age(early, land, plants, animals, ancients, token);
                        var regrowth = Succession.Grow(seed, land, plants, ruins, token);
                        var wildlife = FoodWeb.Settle(seed, land, regrowth, ruins, token, fauna);
                        Phase("Growing the settlement");
                        foreach (var shore in route.ForSettlement(land, regrowth, wildlife, ruins))
                        {
                            if (attempts == stop) break;
                            token.ThrowIfCancellationRequested();
                            attempts++;
                            var plan = early.Settle(shore);
                            try
                            {
                                var town = Landfall.Occupy(plan, land, regrowth, wildlife, ancients, ruins,
                                                           token, scratch);
                                SiteRejected.Unless(AfterTime.CrossingsHold(plan, ruins, plants),
                                    "Later earthwork undermined a fallen trunk");
                                SettledIsland Mount(LayerMap<TownCell> occupied)
                                {
                                    plan.Atlas = new IslandAtlas(land, plants, animals, ancients, ruins, regrowth,
                                                                 wildlife, occupied, beddedRock: true, regionalFlora: true,
                                                                 standHistory: true);
                                    return new SettledIsland(plan);
                                }

                                var occupied = Quarry.Open(plan, land, ancients, town);
                                var island = Mount(occupied);
                                var shelters = Shelter.Survey(island, token);
                                if (shelters.Count > 0)
                                {
                                    // Retain the quarry ledger last. It describes the
                                    // measured rock faces used for this very survey.
                                    for (int i = town.Sites.Count; i < occupied.Sites.Count; ++i)
                                        shelters.Add(occupied.Sites[i]);
                                    island = Mount(town.AppendSites(shelters));
                                }
                                Phase("Checking doors, loads and waterways");
                                Stands.Require(island);
                                Proof.Verify(island, token);
                                return island;
                            }
                            catch (SiteRejected e)
                            {
                                failures.Add(FormattableString.Invariant(
                                    $"Scale {scale}, bank {shore.Id} at {shore.Landing} · {e.Message}"));
                            }
                        }
                    }
                    catch (SiteRejected e)
                    {
                        failures.Add(FormattableString.Invariant(
                            $"Scale {scale}, inlet {route.Inlet.Id} · {e.Message}"));
                        attempts++;
                    }
                }
                failures.Add($"No landing passed ({attempts} physical fits of {offers.Count} shores)");
            }
            throw new InvalidDataException($"Island {seed} could not be occupied. " + string.Join(Environment.NewLine, failures));
        }
    }
}
