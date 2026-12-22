using System.Numerics;

namespace Labyrinth.Scanning
{
    static class Catalogue
    {
        static readonly int[] Rock = { 3000, 800, 200 }, Prop = { 800, 200 }, Plant = { 400, 80 }, Whole = { 7500, 1800, 420 }, Bush = { 1500, 420, 120 };

        internal static readonly Recipe[] All =
        {
            new("boulder-a", "Boulder", "rock_moss_set_01", Way.Solid, Rock, 512, 512) { Node = "rock01" },
            new("boulder-b", "Boulder", "rock_moss_set_01", Way.Solid, Rock, 512, 512) { Node = "rock04" },
            new("boulder-c", "Boulder", "rock_moss_set_02", Way.Solid, Rock, 512, 512) { Node = "rock12" },
            new("boulder-d", "Boulder", "rock_moss_set_02", Way.Solid, Rock, 512, 512) { Node = "rock11" },
            new("log-a", "Log", "dead_tree_trunk_02", Way.Solid, Rock, 512, 512) { Sink = .2f },
            new("stump-a", "Stump", "tree_stump_01", Way.Solid, Rock, 512, 512) { Sink = .42f, Trim = .3f },
            new("fern-a", "Fern", "fern_02", Way.Plant, Plant, 512, 512) { Node = "02_b", Sink = .07f, Wind = .8f },
            new("fern-b", "Fern", "fern_02", Way.Plant, Plant, 512, 512) { Node = "02_d", Sink = .07f, Wind = .8f },
            new("tree-a", "Tree", "tree_small_02", Way.Crown, Whole, 512, 512) { Sink = .02f, Wind = .5f },
            new("tree-b", "Tree", "island_tree_01", Way.Crown, Whole, 512, 512) { Sink = .03f, Wind = .4f },
            new("tree-c", "Tree", "island_tree_02", Way.Crown, Whole, 512, 512) { Sink = .03f, Wind = .4f },
            new("fir-a", "Tree", "fir_sapling_medium", Way.Crown, Whole, 512, 512) { Node = "_a_LOD0", Sink = .01f, Wind = .6f },
            new("shrub-a", "Shrub", "searsia_lucida", Way.Crown, Bush, 256, 256) { Node = "_a_LOD0", Sink = .01f, Wind = .6f },
            new("shrub-b", "Shrub", "searsia_lucida", Way.Crown, Bush, 256, 256) { Node = "_d_LOD0", Sink = .01f, Wind = .6f },
        };
    }
}
