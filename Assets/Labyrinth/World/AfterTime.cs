using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Contract fixture. This stage is under development.
    internal static class AfterTime
    {
        internal static LayerMap<RuinCell> Age(Plan plan, LayerMap<LandCell> land,
            LayerMap<PlantCell> plants, AnimalMap animals, LayerMap<AncientCell> ancients,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return new LayerMap<RuinCell>(new RuinCell[SurveyGrid.Count]);
        }
    }
}
