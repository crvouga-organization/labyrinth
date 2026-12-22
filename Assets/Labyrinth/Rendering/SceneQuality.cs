namespace Labyrinth.Rendering
{
    // What a player may trade for speed. High is the reviewed look and the
    // default. Nothing here chooses a level from the machine, the route or the
    // frame rate, and no level leaves anything out of the world.
    public readonly struct SceneQuality
    {
        public static readonly string[] Names = { "Low", "Medium", "High", "Ultra" };
        public const int Default = 2;

        // Most pixels the scene may draw before it is scaled up to the window.
        public readonly int Pixels;
        // Metres from the camera the sun's shadows reach, and the map's side.
        public readonly float ShadowMetres;
        public readonly int ShadowMap;

        SceneQuality(int pixels, float shadowMetres, int shadowMap)
        {
            Pixels = pixels;
            ShadowMetres = shadowMetres;
            ShadowMap = shadowMap;
        }

        public static SceneQuality At(int level) => level switch
        {
            0 => new SceneQuality(1600 * 900, 90, 2048),
            1 => new SceneQuality(2240 * 1260, 120, 2048),
            3 => new SceneQuality(3840 * 2160, 220, 4096),
            _ => new SceneQuality(SceneResolution.PixelBudget, 170, 4096)
        };
    }
}
