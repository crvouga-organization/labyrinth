using Labyrinth.Contracts;

namespace Labyrinth.Persistence
{
    // SourceSha256 names the independently verified survey. The archive has its own integrity hash.
    public interface IArchivedSurvey : IIsland, IIslandLevels
    {
        uint SurveyRevision { get; }
        string SourceSha256 { get; }
        SurveyField Field { get; }
    }
}
