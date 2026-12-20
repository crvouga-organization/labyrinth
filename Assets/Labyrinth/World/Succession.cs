using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Contract fixture. This stage is under development.
    internal static class Succession
    {
        internal static LayerMap<PlantCell> Grow(ulong seed, LayerMap<LandCell> land,
            LayerMap<PlantCell> previous, LayerMap<RuinCell> ruins, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return new LayerMap<PlantCell>(new PlantCell[SurveyGrid.Count]);
        }
    }
}
