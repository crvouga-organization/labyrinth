namespace Labyrinth.Contracts
{
    // The tiling materials in the order of the texture arrays. Append only.
    public enum Skin : byte
    {
        Sand, Ripples, Shingle, Stones, Leaves, Cliff, Oak, Turf, Gravel, Mud, Moss, Soil, Path, Hay, Strata,
        Mossrock, Granite, Masonry, Cobbles, Plaster, Planks, Paint, Thatch, Shakes, Pine, Beech, Cloth, Iron, Count
    }

    public static class Surfaces
    {
        // Metres across one repeat. The workshop checks these against the scans.
        static readonly float[] Repeat =
        {
            3.5f, 1.5f, 1.5f, 2.16f, 2, 2.4f, .8f, 1.4f, 2.9f, 1.3f, 3, 1.3f, 1.8f, 2, 2.4f,
            2, 2, 2.5f, 2, 2.78f, 2, 1, 2, 3, 2, 1.8f, .3f, 1
        };

        // How far the scanned relief is pushed for the look of the thing.
        public static float Relief(Skin skin) => skin switch
        {
            Skin.Stones => 1.2f, Skin.Cliff => 1.4f, Skin.Mossrock => 1.3f, Skin.Strata => 1.3f, _ => 1
        };

        public const int Count = (int)Skin.Count;
        public static float Metres(Skin skin) => Repeat[(int)skin];
        // The name of the slice in the packaged family.
        public static string Name(Skin skin) => skin.ToString().ToLowerInvariant();
    }
}
