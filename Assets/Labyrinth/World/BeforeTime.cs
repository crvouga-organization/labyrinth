using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Contract fixture. This stage is under development.
    internal static class BeforeTime
    {
        internal static LayerMap<AncientCell> Raise(Plan plan, LayerMap<LandCell> land,
            LayerMap<PlantCell> plants, AnimalMap animals, CancellationToken token)
        {
            Masonry.Build(plan, token, plan.Site.Landing);
            return new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]);
        }
    }
}
