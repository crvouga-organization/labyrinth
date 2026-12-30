using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Draw the next sky over about a second and a half of island time.
    // The sun, moon and wind-driven shift still advance every frame. Rate
    // changes only between maps, so two strips always meet at the same
    // column, even at an awkward rate such as 47 frames per second.
    internal sealed class SkyRefresh
    {
        int strip = -1, strips;
        double started;
        Point painted, painting;

        public bool Whole => strips == 0;
        public int Left { get; private set; }
        public int Right { get; private set; }
        public bool Complete => strip == 0;

        public void Reset() => strip = -1;

        // The camera samples the new map on the frame that draws its
        // last column. Use that map's wind origin on the same frame.
        public Point Advance(int width, Point drift, double seconds)
        {
            if (strip < 0)
            {
                strip = strips = 0;
                Left = 0;
                Right = width;
                painted = drift;
            }
            else
            {
                if (strip == 0)
                {
                    strips = Strips(strips, seconds - started);
                    started = seconds;
                    painting = drift;
                }
                Left = Edge(width, strip, strips);
                Right = Edge(width, ++strip, strips);
                if (strip == strips)
                {
                    strip = 0;
                    painted = painting;
                }
            }
            return FrameFacts.Travel(painted, drift);
        }

        public static int Strips(int frames, double seconds)
        {
            if (frames == 0 || !(seconds > 0)) return 64;
            return (int)System.Math.Clamp(System.Math.Round(1.5 * frames / seconds), 32, 96);
        }

        public static int Edge(int width, int strip, int strips) => width * strip / strips;

        // The sky map puts the horizon at 1/8 and concentrates sampling
        // just above it. Row 19 is the lower limit of the clear-air ray
        // to within one pixel of the larger sky. The scissor may cut a
        // cell, so draw its two original triangles on both sides.
        public const int AirColumns = 192, AirRows = 112;

        // A strip starts at its own first column and uses a prefix of
        // these triangles. Share the costly air integral at each corner.
        public static ushort[] AirGrid()
        {
            var indices = new ushort[6 * AirColumns * AirRows];
            int at = 0;
            for (int x = 0; x < AirColumns; x++)
            for (int y = 0; y < AirRows; y++)
            {
                int left = x * (AirRows + 1) + y, right = left + AirRows + 1;
                indices[at++] = (ushort)left;
                indices[at++] = (ushort)right;
                indices[at++] = (ushort)(left + 1);
                indices[at++] = (ushort)(left + 1);
                indices[at++] = (ushort)right;
                indices[at++] = (ushort)(right + 1);
            }
            return indices;
        }

        public static int AirIndices(int width, int left, int right, out int first)
        {
            first = left * AirColumns / width;
            int end = (right * AirColumns + width - 1) / width;
            return 6 * AirRows * (end - first);
        }
    }

    // Fixed grades. Auto keeps the reviewed High assets, lights and shadows,
    // and may spend fewer of its scene pixels. No grade changes the world.
    public readonly struct SceneQuality
    {
        public static readonly string[] Names = { "Low", "Medium", "High", "Ultra" };
        public const int Default = 2;

        // Most pixels the scene may draw before it is scaled up to the window.
        public readonly int Pixels;
        // Metres from the camera the sun's shadows reach, and the map's side.
        public readonly float ShadowMetres;
        public readonly int ShadowMap;
        // Points of a pixel that an edge is tested at. Laid side by side in motion
        // at the reference Mac's own size, 2 hold planks and leaves about as still
        // as 4 do, for 2.6 ms less in the wood, and cords too since they widen
        // with distance. Shingles, and a tree that changes its level, are coarser.
        public readonly int Samples;
        // Memory: texels along a scanned material, and round the drawn sky.
        public readonly int Scan, Sky;

        // The map's side under a light this high, as the sine of its height.
        // A low sun looks through the whole wood, so every texel is painted
        // many times over, while its long shadows are too soft to need them.
        // Measured on the reference Mac at a height of .14: 4 to 6 ms less and
        // one pixel in 400 more than 8 steps of 255 away. At .2 it shows.
        public int ShadowSide(float height, int now)
        {
            const int low = 2048;
            if (ShadowMap <= low) return ShadowMap;
            return height < (now == low ? .165f : .15f) ? low : ShadowMap;
        }

        SceneQuality(int pixels, float shadowMetres, int shadowMap, int samples = 4, int scan = 1024, int sky = 2048)
        {
            Pixels = pixels;
            ShadowMetres = shadowMetres;
            ShadowMap = shadowMap;
            Samples = samples;
            Scan = scan;
            Sky = sky;
        }

        public static SceneQuality At(int level) => level switch
        {
            0 => new SceneQuality(1600 * 900, 90, 2048, 2, 512, 1024),
            1 => new SceneQuality(2240 * 1260, 120, 2048, 2, 512, 1024),
            3 => new SceneQuality(3840 * 2160, 220, 4096),
            _ => new SceneQuality(SceneResolution.PixelBudget, 170, 2048, 2)
        };
    }
}
