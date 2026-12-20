using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Contract fixture. This stage is under development.
    internal static class Landfall
    {
        internal static LayerMap<TownCell> Occupy(Plan plan, LayerMap<LandCell> land,
            LayerMap<PlantCell> regrowth, AnimalMap wildlife, LayerMap<AncientCell> ancients,
            LayerMap<RuinCell> ruins, CancellationToken token)
        {
            Settlement.Found(plan, token);
            plan.Drive = Millrace.Fit(plan);
            Holding.Graze(plan);
            Travel.Connect(plan, token);
            Woodland.Plant(plan, regrowth, token);
            return new LayerMap<TownCell>(new TownCell[SurveyGrid.Count]);
        }
    }
}
