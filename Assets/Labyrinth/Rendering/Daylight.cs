using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // The authority has already stretched the night for local daylight hours.
    // The sun crosses the skyline during the warning window, with dawn spanning
    // the day wrap. The same direction lights the scene and casts cloud shade.
    internal readonly struct Daylight
    {
        public readonly Vector3 Sun, Key;
        public readonly float Day, Amber, Rain, Haze, Strength, Clouds;
        public readonly bool Rising;    // from the middle of the night to noon

        // A directional light dim enough to be culled drops the shadow
        // pass for a few frames while the sun and moon exchange places.
        // Keep its render pass in use. DistrictSun removes this reserve
        // and fades the projected shade away with the last direct light.
        const float Reserve = 1f / 64;
        public float KeyIntensity => MathF.Max(Reserve, Strength);
        public float HorizonFade => Strength < Reserve ? 1 - Strength / Reserve : 0;

        public Daylight(float clock, Point north, Climate climate, float rain)
        {
            if (!Rules.Finite(clock) || !Rules.Finite(rain)) throw new ArgumentException("Invalid weather");
            clock %= Rules.Day;
            if (clock < 0) clock += Rules.Day;
            const float offset = 0.19f;
            const float sunset = (Rules.Dusk + Rules.Night) * 0.5f;
            float angle = clock <= sunset
                ? offset + (MathF.PI - offset) * clock / sunset
                : MathF.PI + (MathF.PI + offset) * (clock - sunset) / (Rules.Day - sunset);
            // The voyages are made late in the year. Even the tropics see
            // the noon sun well down the sky, so land and walls keep a shape.
            const float season = 0.44f, lowest = 0.86f;
            float latitude = MathF.Min(lowest, season + climate.Latitude * 0.82f);
            float high = MathF.Sin(angle);
            Rising = MathF.Cos(angle) > 0;
            Point along = north.Right * MathF.Cos(angle) - north * (MathF.Sin(latitude) * high);
            Sun = new Vector3(along.X, MathF.Cos(latitude) * high, along.Z);
            Day = Rules.Ease((Sun.Y + 0.095f) / 0.28f);
            Amber = 1 - Rules.Ease(MathF.Abs(Sun.Y) / 0.39f);
            Rain = Rules.Clamp(rain, 0, 1);
            Key = Sun.Y >= 0 ? Sun : -Sun;
            float direct = Sun.Y >= 0 ? 1.62f : 0.235f;
            Strength = direct * (1 - 0.68f * Rain) * Rules.Ease(MathF.Abs(Sun.Y) / 0.20f);
            // Clear air keeps the landing readable across the anchorage.
            // Humidity thickens distant cuts. Rain brings that veil ashore.
            Haze = 0.00079f + climate.Humidity * 0.00092f + Rain * 0.0055f;
            Clouds = 0.23f + 0.32f * climate.Humidity + Rain * 0.4f;
        }
    }

    // Clouds ride the steady wind aloft, not the gusts at the ground. Where
    // they stand follows from the island and the voyage's own clock, so whoever
    // joins late or comes back looks up at the same sky as the rest of the crew.
    internal static class CloudDrift
    {
        // The tile spans 1.96 km.
        public const float TilesPerMetre = 0.0051f / 10;
        // As fast as the deck went under the mean of the wind below it.
        const float Speed = 3.4f * .71f;
        static readonly Point aloft = new Point(.78f, -.38f).Unit;

        public static Point At(ulong seed, double seconds)
        {
            if (!(seconds >= 0 && seconds < double.PositiveInfinity)) throw new ArgumentException("Invalid cloud motion");
            double gone = seconds * Speed * TilesPerMetre;
            ulong sky = Rules.Stream(seed, 0x536b79);
            double u = Rules.Unit(sky, 0) + aloft.X * gone, v = Rules.Unit(sky, 1) + aloft.Z * gone;
            return new Point((float)(u - Math.Floor(u)), (float)(v - Math.Floor(v)));
        }
    }

    internal static class MeshPolicy
    {
        // Index 0xffff can be a primitive restart sentinel on some targets.
        public static bool Wide(int vertices) => vertices > 65535;

        // Use the closest point on the wind-expanded world box. The
        // shader finishes fading flexible shoots by 74 m, leaving a
        // metre of margin at the outer edge. No per-frame scene queries.
        public static bool NearPlants(float dx, float dy, float dz, float halfX, float halfY, float halfZ)
        {
            const float reach = 75;
            float x = MathF.Abs(dx) - halfX, z = MathF.Abs(dz) - halfZ;
            if (x > reach || z > reach) return false;
            x = MathF.Max(0, x);
            z = MathF.Max(0, z);
            float y = MathF.Max(0, MathF.Abs(dy) - halfY);
            return x*x + y*y + z*z <= reach*reach;
        }

        public static byte Channel(float value) => (byte)(Rules.Clamp(value, 0, 1) * 255 + 0.5f);
    }

    internal static class SceneResolution
    {
        // Leave ordinary windows at native resolution. On a dense display
        // keep the same field of view, projection and full-resolution UI.
        public const int PixelBudget = 3200 * 1800;

        public static float Scale(int width, int height, int budget = PixelBudget)
        {
            if (width < 1 || height < 1) return 1;
            long pixels = (long)width * height;
            if (pixels <= budget) return 1;
            // URP ignores scales strictly within five percent of unity.
            return Math.Min(.95f, (float)Math.Sqrt((double)budget / pixels));
        }
    }
}
