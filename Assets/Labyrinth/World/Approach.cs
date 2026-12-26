using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // Soundings share a compass bearing. The builders need a reachable
    // foreshore and a source of running water. Their stone axes and original
    // inlet are fixed before a later household values timber, soil or game.
    internal sealed class Approach
    {
        internal readonly List<Offer> Shores = new List<Offer>();
        internal Offer Inlet { get; private set; }
        int merit = int.MinValue;

        // Guarantee the strongest remaining bank on each distinct bearing
        // a hearing. Beyond that, share fits among bearings in rank order,
        // skipping short coasts as soon as their soundings are exhausted.
        // All trials on one bearing reuse the same aged landscape.
        internal static int Allowance(List<Approach> routes, int index, int budget)
        {
            int limit = routes[index].Shores.Count;
            for (int rank = 0; rank < limit; rank++)
                for (int i = index; i < routes.Count; i++)
                {
                    if (routes[i].Shores.Count <= rank) continue;
                    if (--budget == 0) return rank + 1;
                }
            return limit;
        }

        internal static List<Approach> Find(List<Offer> offers, LayerMap<LandCell> land,
                                             LayerMap<PlantCell> plants, AnimalMap animals)
        {
            var sectors = new Approach[Bearings.Length];
            var crossings = new List<Approach>();
            foreach (var site in offers)
            {
                int index = site.Id % Bearings.Length;
                if (sectors[index] == null)
                {
                    sectors[index] = new Approach();
                    crossings.Add(sectors[index]);
                }
                Approach route = sectors[index];
                route.Shores.Add(site);
                // Compare the overland cost of the same 8 m transects for
                // every inlet, not a traced player or an eventual road.
                Point mouth = site.Frame.ToGeographic(site.Landing);
                Point climb = site.Frame.Origin - mouth;
                int samples = Math.Max(1, (int)MathF.Ceiling(climb.Length / 8));
                float cost = 0;
                for (int step = 1; step < samples; step++)
                {
                    int i = SurveyGrid.Index(mouth + climb * (step / (float)samples));
                    LandCell ground = land[i];
                    float cut = MathF.Min(4, ground.Depth * 2) + MathF.Min(3, ground.Slope * 2);
                    float clearing = plants[i].Canopy / 510f;
                    float track = animals.Map[i].Trail / 510f;
                    cost += 1 + cut + clearing - track;
                }
                int merit = Round(100 * (site.Shelter * 24 + MathF.Min(20, site.Power) - cost));
                if (merit > route.merit || (merit == route.merit && site.Id < route.Inlet.Id))
                {
                    route.merit = merit;
                    route.Inlet = site;
                }
            }
            crossings.Sort((a, b) => a.merit != b.merit ? b.merit.CompareTo(a.merit) :
                                                      a.Inlet.Id.CompareTo(b.Inlet.Id));
            return crossings;
        }

        internal List<Offer> ForSettlement(LayerMap<LandCell> land, LayerMap<PlantCell> regrowth,
                                          AnimalMap wildlife, LayerMap<RuinCell> ruins)
        {
            var choices = new List<Offer>(Shores.Count);
            foreach (var s in Shores)
            {
                int value = Landfall.Score(s, land, regrowth, wildlife, ruins);
                choices.Add(new Offer(s.Frame, s.Landing, s.Wheel, s.Bridge, s.Id, value,
                                      s.Fisheries, s.Shelter, s.Power, s.Gap, s.Harbor.Bays, s.Harbor.Davits));
            }
            return Coast.DistinctBanks(choices);
        }
    }
}
