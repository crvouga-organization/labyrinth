namespace Labyrinth.Contracts
{
    // Membership can identify a prior display even when this room currently
    // has geometry for only two landfalls. It cannot load or select an island.
    public interface IIslandCatalogue
    {
        bool Contains(ulong seed);
    }

    public static class IslandCatalogue
    {
        public static bool Contains(IIsland first, IIsland second, ulong seed) =>
            first.Seed == seed || second.Seed == seed ||
            first is IIslandCatalogue catalogue && catalogue.Contains(seed);
    }
}
