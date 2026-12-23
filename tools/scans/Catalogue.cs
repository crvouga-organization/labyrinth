using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    // The published set. Models come from Poly Haven (CC0 1.0) unless they are
    // made here. Parts of one kind stay together, in the order of ScanKind.
    // Gains bring very different light and stone into one coastal palette.
    static class Catalogue
    {
        static readonly int[] Rock = { 3000, 800, 200 }, Low = { 2000, 600, 160 }, Prop = { 800, 200 }, Rich = { 1500, 400, 120 }, Small = { 400, 100 },
            Plant = { 400, 80 }, Lush = { 700, 90 }, Whole = { 7500, 1800, 420 }, Bush = { 2400, 700, 180 };

        static Recipe Solid(string name, string kind, string asset, int[] triangles, int w, int h) => new(name, kind, asset, Way.Solid, triangles, w, h);
        static Recipe Leaf(string name, string kind, string asset, string node, int[] triangles, int side) =>
            new(name, kind, asset, Way.Plant, triangles, side, side) { Node = node, Sink = .02f, Wind = .7f };
        static Recipe Crown(string name, string kind, string asset, int[] triangles, int h) => new(name, kind, asset, Way.Crown, triangles, h, h);

        static readonly Vector3 Cool = new(.86f, .94f, 1.06f), Grey = new(.92f, .97f, 1.02f), Bleached = new(2.1f, 2.1f, 2.05f);

        internal static readonly Recipe[] All =
        {
            Solid("boulder-a", "Boulder", "rock_moss_set_01", Rock, 512, 512) with { Node = "rock01", Saturation = .6f, Gain = Cool * 1.3f },
            Solid("boulder-b", "Boulder", "rock_moss_set_01", Rock, 512, 512) with { Node = "rock04", Saturation = .6f, Gain = Cool * 1.3f },
            Solid("boulder-c", "Boulder", "rock_moss_set_02", Rock, 512, 512) with { Node = "rock12", Saturation = .9f },
            Solid("boulder-d", "Boulder", "rock_moss_set_02", Rock, 512, 512) with { Node = "rock11", Saturation = .9f },
            Solid("boulder-e", "Boulder", "namaqualand_boulder_05", Low, 512, 256) with { Saturation = .42f, Gain = Cool * .66f, Scale = 1.4f, Sink = .1f },
            Solid("coast-rocks-a", "CoastRock", "coast_rocks_05", Rock, 512, 512) with { Sink = .38f, Trim = .3f, Saturation = .7f, Gain = Grey * 1.15f },
            Solid("coast-rocks-b", "CoastRock", "coast_land_rocks_02", Rock, 1024, 512) with { Sink = .3f, Trim = .3f, Saturation = .7f, Gain = Grey * 1.3f },
            Solid("coast-rocks-c", "CoastRock", "coast_land_rocks_03", Rock, 1024, 512) with { Sink = .3f, Trim = .3f, Saturation = .7f, Gain = Grey * 1.3f },
            Solid("cliff-a", "Cliff", "rock_face_01", Rock, 512, 512) with { Sink = .03f, Saturation = .7f, Gain = Grey * .85f },
            Solid("cliff-b", "Cliff", "rock_face_02", Rock, 512, 512) with { Sink = .03f, Saturation = .7f, Gain = Grey * .85f },
            Solid("cliff-c", "Cliff", "namaqualand_cliff_02", new[] { 4000, 1000, 250 }, 1024, 512) with { Sink = .04f, Saturation = .45f, Gain = Cool * .85f },
            Solid("stone-a", "Stone", "made:stone-1", Small, 128, 128) with { Sink = .15f },
            Solid("stone-b", "Stone", "made:stone-2", Small, 128, 128) with { Sink = .15f, Scale = .8f },
            Solid("stone-c", "Stone", "made:stone-3", Small, 128, 128) with { Sink = .15f, Scale = .7f },
            Solid("shingle-a", "Stone", "sand_rocks_small_01", Rock, 512, 512) with { Sink = .24f, Trim = .3f, Saturation = .6f, Gain = Grey * .8f },
            Solid("log-a", "Log", "dead_tree_trunk_02", Rock, 512, 512) with { Rest = true, Sink = .1f },
            Solid("log-b", "Log", "dead_tree_trunk", Low, 512, 256) with { Rest = true, Sink = .1f },
            Solid("stump-a", "Stump", "tree_stump_01", Rock, 512, 512) with { Sink = .42f, Trim = .3f },
            Solid("stump-b", "Stump", "tree_stump_02", Rock, 512, 512) with { Sink = .5f, Trim = .2f },
            Solid("driftwood-a", "Driftwood", "dry_branches_medium_01", Prop, 256, 256) with { Node = "_a", Rest = true, Sink = .06f, Scale = 1.5f, Saturation = .4f, Gain = Bleached },
            Solid("driftwood-b", "Driftwood", "dry_branches_medium_01", Prop, 256, 256) with { Node = "_b", Rest = true, Sink = .06f, Scale = 1.7f, Saturation = .4f, Gain = Bleached },
            Solid("driftwood-c", "Driftwood", "dry_branches_medium_01", Prop, 256, 256) with { Node = "_c", Rest = true, Sink = .08f, Scale = 2, Saturation = .4f, Gain = Bleached },
            Solid("roots-a", "Root", "root_cluster_01", Rock, 512, 512) with { Sink = .12f, Saturation = .5f, Gain = new(.72f, .78f, .8f) },
            Solid("bark-a", "Bark", "bark_debris_01", Small, 256, 128) with { Node = "_a", Rest = true, Sink = .1f, Saturation = .7f },
            Solid("bark-b", "Bark", "bark_debris_01", Small, 256, 128) with { Node = "_c", Rest = true, Sink = .1f, Saturation = .7f },
            Leaf("fern-a", "Fern", "fern_02", "02_b", Lush, 512) with { Sink = .07f, Wind = .8f },
            Leaf("fern-b", "Fern", "fern_02", "02_d", Lush, 512) with { Sink = .07f, Wind = .8f },
            Leaf("fern-c", "Fern", "fern_02", "02_a", Lush, 512) with { Sink = .07f, Wind = .8f },
            Crown("shrub-a", "Shrub", "searsia_lucida", Bush, 512) with { Node = "_a_LOD0", Sink = .01f, Wind = .6f, Saturation = .85f },
            Crown("shrub-b", "Shrub", "searsia_lucida", Bush, 512) with { Node = "_d_LOD0", Sink = .01f, Wind = .6f, Saturation = .85f },
            Leaf("nettle-a", "Shrub", "nettle_plant", "tall_a_LOD0", Lush, 512) with { Wind = .9f },
            Leaf("nettle-b", "Shrub", "nettle_plant", "medium_a_LOD0", Lush, 512) with { Wind = .9f },
            Leaf("dock-a", "Shrub", "weed_plant_02", "02_a_LOD0", Lush, 256),
            Leaf("dock-b", "Shrub", "weed_plant_02", "02_b_LOD0", Lush, 256),
            Leaf("anthurium-a", "Shrub", "anthurium_botany_01", "01_a", Lush, 512) with { Wind = .5f },
            Leaf("anthurium-b", "Shrub", "anthurium_botany_01", "04_d", Lush, 512) with { Wind = .5f },
            Leaf("calathea-a", "Shrub", "calathea_orbifolia_01", "01_a", new[] { 700, 220 }, 256) with { Wind = .5f },
            Leaf("grass-a", "Grass", "grass_medium_02", "02_b", Lush, 256) with { Wind = 1 },
            Leaf("grass-b", "Grass", "grass_medium_02", "02_d", Lush, 256) with { Wind = 1 },
            Leaf("grass-c", "Grass", "grass_medium_01", "tall_c_LOD0", Plant, 512) with { Wind = 1 },
            Leaf("grass-d", "Grass", "grass_medium_01", "mid_b_LOD0", Lush, 512) with { Wind = 1 },
            Leaf("celandine-a", "Flower", "celandine_01", "01_c_LOD0", new[] { 700, 200 }, 256),
            Leaf("celandine-b", "Flower", "celandine_01", "01_a_LOD0", Plant, 256),
            Leaf("dandelion-a", "Flower", "dandelion_01", "01_d_LOD0", Lush, 256),
            Crown("tree-a", "Tree", "tree_small_02", Whole, 512) with { Sink = .02f, Wind = .5f, Scale = 1.5f, Saturation = .85f },
            Crown("tree-b", "Tree", "island_tree_01", Whole, 512) with { Sink = .03f, Wind = .4f, Scale = 1.4f, Saturation = .8f },
            Crown("tree-c", "Tree", "island_tree_02", Whole, 512) with { Sink = .03f, Wind = .4f, Scale = 1.4f, Saturation = .8f },
            Crown("fir-a", "Tree", "fir_sapling_medium", Whole, 512) with { Node = "_a_LOD0", Sink = .01f, Wind = .6f },
            Crown("fir-b", "Tree", "fir_sapling_medium", Whole, 512) with { Node = "_c_LOD0", Sink = .01f, Wind = .6f },
            Solid("conch-a", "Shell", "lambis_shell", Small, 128, 128) with { Saturation = .7f },
            Solid("cockles-a", "Shell", "made:cockles", Prop, 256, 256) with { Skin = 72, Sink = .02f },
            Leaf("kelp-a", "Seaweed", "grass_bermuda_01", "flattened_a", Plant, 256) with { Scale = 9, Saturation = .55f, Gain = new(.62f, .54f, .34f), Wind = .5f },
            Leaf("kelp-b", "Seaweed", "grass_bermuda_01", "medium_e", Plant, 256) with { Scale = 9, Saturation = .55f, Gain = new(.62f, .54f, .34f), Wind = 1 },
            Leaf("wrack-a", "Seaweed", "moss_01", "tall_a_LOD0", Plant, 256) with { Scale = 6, Saturation = .6f, Gain = new(1.3f, 1.05f, .62f), Wind = 1 },
            Leaf("wrack-b", "Seaweed", "moss_01", "tall_b_LOD0", Plant, 256) with { Scale = 6, Saturation = .6f, Gain = new(1.3f, 1.05f, .62f), Wind = 1 },
            Solid("mushrooms-a", "Mushroom", "made:mushrooms-brown", Prop, 256, 256) with { Saturation = .8f, Sink = .04f },
            Solid("mushrooms-b", "Mushroom", "made:mushrooms-pale", Prop, 256, 256) with { Sink = .04f },
            Solid("barrel-a", "Barrel", "wine_barrel_01", Prop, 512, 256) with { Rim = .015f, Skin = 64, Sink = 0, Saturation = .75f, Gain = Grey * .85f },
            Solid("barrel-b", "Barrel", "wooden_barrels_01", Prop, 512, 256) with { Rim = .015f, Wrap = 44, Node = "_barrel01", Turned = 16, Sink = 0, Saturation = .75f, Gain = Grey * .85f },
            Solid("crate-a", "Crate", "wooden_crate_02", Prop, 512, 256) with { Wrap = 44, Sink = 0, Saturation = .75f, Gain = Grey * .85f },
            Solid("crate-b", "Crate", "wooden_crate_01", Prop, 512, 256) with { Wrap = 44, Sink = 0, Saturation = .75f, Gain = Grey * .85f },
            Solid("pot-a", "Pot", "planter_pot_clay", Small, 256, 256) with { Sink = 0, Saturation = .85f },
            Solid("pot-b", "Pot", "ceramic_pot", Prop, 256, 256) with { Sink = 0, Scale = .7f },
            Solid("pot-c", "Pot", "brass_pot_02", Prop, 256, 256) with { Sink = 0 },
            Solid("net-a", "Net", "made:net", new[] { 1000, 300, 100 }, 512, 512) with { Sink = .06f, Shade = .2f },
            Solid("basket-a", "Basket", "wicker_basket_01", new[] { 1200, 200 }, 512, 256) with { Skin = 72, Wrap = 40, Sink = 0 },
            Solid("basket-b", "Basket", "wicker_basket_02", Prop, 256, 256) with { Wrap = 44, Node = "_base", Sink = 0, Saturation = .8f, Scale = 1.8f },
            Solid("lantern-a", "Lantern", "wooden_lantern_01", Prop, 256, 256) with { Wrap = 44, Sink = 0, Saturation = .8f },
            Solid("bucket-a", "Bucket", "wooden_bucket_01", Prop, 256, 256) with { Rim = .015f, Wrap = 44, Turned = 16, Loose = "_handle", Sink = 0, Saturation = .75f, Gain = Grey * .85f },
            Solid("bucket-b", "Bucket", "wooden_bucket_02", Prop, 256, 256) with { Rim = .015f, Wrap = 44, Turned = 18, Loose = "_handle_01+_handle_02", Sink = 0, Saturation = .75f, Gain = Grey * .85f },
            Solid("chest-a", "Chest", "treasure_chest", new[] { 2000, 300 }, 512, 512) with { Wrap = 56, Sink = 0 },
            Solid("rope-a", "Fitting", "made:rope", new[] { 880, 160 }, 256, 256) with { Wrap = 36, Sink = 0 },
            Solid("oar-a", "Fitting", "made:oar", new[] { 360, 90 }, 512, 64) with { Sink = 0 },
            Solid("grapnel-a", "Fitting", "made:grapnel", Prop, 256, 128) with { Sink = .04f },
            Solid("bread-a", "Fitting", "hamburger_buns", new[] { 600, 150 }, 256, 256) with { Node = "_01", Scale = 2.5f, Sink = 0, Saturation = .82f, Gain = new(.74f, .60f, .50f) },
        };

        // Nobody draws these yet, so they stay out of the pack and out of
        // everybody's download. Take a name off the list and bake to ship it.
        static readonly string[] Idle =
        {
            "coast-rocks-b", "cliff-a", "cliff-b", "cliff-c", "roots-a", "fern-a", "fern-b", "fern-c", "shrub-a", "shrub-b", "nettle-a", "nettle-b", "dock-a", "dock-b",
            "anthurium-a", "anthurium-b", "calathea-a", "grass-a", "grass-b", "grass-c", "grass-d", "celandine-a", "celandine-b", "dandelion-a",
            "tree-a", "tree-b", "tree-c", "fir-a", "fir-b", "kelp-a", "kelp-b", "wrack-a", "wrack-b", "chest-a"
        };
        internal static readonly Recipe[] Shipped = All.Where(r => !Idle.Contains(r.Name)).ToArray();
    }
}
