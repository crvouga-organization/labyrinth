using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    // Temperature in degrees C, surface air velocity in m/s, other intensities
    // normalised. The same advected gust reaches a roof, coat and nearby ewe.
    public readonly struct Conditions
    {
        public readonly float Rain, Wind, Cloud, Humidity, HeatC;
        public readonly Point WindVelocity;
        readonly float time;

        internal Conditions(ulong seed, Climate season, float relief, ulong tick)
        {
            float low = Fronts.Low(seed, tick, out float front, out float gust);
            float lift = Rules.Clamp(relief / 80, 0, 1);
            Wind = Rules.Clamp(0.27f + 0.44f * MathF.Abs(front) + 0.20f * gust + 0.10f * lift, 0, 1);
            Humidity = Rules.Clamp(season.Humidity + low * 0.12f + Wind * lift * 0.06f, 0, 1);
            // Estimate seasonal cloud cover from monthly rain and humidity.
            float cover = 0.08f + 0.52f * season.Humidity + 0.26f * MathF.Min(1, season.RainMm / 185);
            Cloud = Rules.Clamp(cover + low * 0.34f + (Humidity - season.Humidity) * 0.52f, 0, 1);
            Rain = Rules.Ease((Cloud - 0.63f) / 0.34f) * Rules.Ease((Humidity - 0.70f) / 0.25f)
                   * MathF.Min(1, season.RainMm / 145);
            HeatC = season.HeatC;
            WindVelocity = new Point(0.78f, -0.38f).Unit * (Wind * 8);
            time = (float)(tick / (double)Rules.Hz);
        }

        public float GustAt(Point q)
        {
            float phase = q.X * 0.78f - time * 3.2f - 0.38f * q.Z;
            return MathF.Sin(phase + 0.9f * MathF.Sin(-0.52f * q.Z + time * 0.71f));
        }

        public Point WindAt(Point q) => WindVelocity * (1 + 0.33f * GustAt(q));

        public float Wetness(Surface ground, Footing surface)
        {
            if (surface == Footing.Indoors) return 0;
            float exposure = 1 - 0.65f * Rules.Clamp(ground.Cover, 0, 1);
            float damp = surface == Footing.Planks ? 0.06f : 0.50f * ground.Moisture + ground.Depth;
            return Rules.Clamp(damp + Rain * exposure * 0.74f, 0, 1);
        }
    }
}
