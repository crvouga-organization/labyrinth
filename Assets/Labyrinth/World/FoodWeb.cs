using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Contract fixture. This stage is under development.
    internal static class FoodWeb
    {
        internal static AnimalMap Settle(ulong seed, LayerMap<LandCell> land,
            LayerMap<PlantCell> plants, LayerMap<RuinCell> ruins, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return new AnimalMap(new LayerMap<AnimalCell>(new AnimalCell[SurveyGrid.Count]),
                                 System.Array.Empty<Colony>());
        }
    }
}
