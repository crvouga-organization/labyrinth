namespace Labyrinth.Contracts
{
    // The tiling materials in the order of the texture arrays. Append only.
    public enum Ground : byte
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
        public static float Relief(Ground ground) => ground switch
        {
            Ground.Stones => 1.2f, Ground.Cliff => 1.4f, Ground.Mossrock => 1.3f, Ground.Strata => 1.3f, _ => 1
        };

        public const int Count = (int)Ground.Count;
        public static float Metres(Ground ground) => Repeat[(int)ground];
        // The name of the slice in the packaged family.
        public static string Name(Ground ground) => ground.ToString().ToLowerInvariant();
    }
}
