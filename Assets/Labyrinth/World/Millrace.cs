using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static class Millrace
    {
        const int Paddles = 16;
        internal static MillDrive Fit(Plan plan) => Fit(plan.Port.Wheel, plan.Port.Landing, plan.Sample);

        // An undershot wheel turns around the world X axis. Flow is already
        // rotated by the survey. Cross-current travels with the water and
        // contributes no work to the shaft.
        internal static MillDrive Fit(Point center, Point landing, Func<Point, Surface> sample)
        {
            Surface channel = sample(center);
            float downstream = channel.Flow.Z;
            SiteRejected.Unless(channel.Depth > 0.14f && Scalar.Abs(downstream) > 0.025f,
                                "No useful current across the paddles");
            int sign = Math.Sign(downstream);
            foreach (float radius in new[] { 2.145f, 1.8f, 1.45f, 1.1f })
            {
                float span = Scalar.Min(0.6365f, radius * 0.36f);
                float dip = 0.18f * radius;
                // Sample the whole curved underside. Reserve 45 mm of clear
                // bed plus 7 mm for interpolation between soundings.
                for (int j = -96; j <= 96 && dip > 0; j++)
                {
                    float z = radius * j / 96;
                    float lift = radius - MathF.Sqrt(Scalar.Max(0, radius * radius - z * z));
                    for (int i = -24; i <= 24; i++)
                    {
                        Point p = center + new Point(span * i / 24, z);
                        dip = Scalar.Min(dip, channel.Water + lift - sample(p).Y - 0.052f);
                    }
                }
                if (dip < 0.04f) continue;
                float axle = channel.Water + radius - dip;
                float Crossing(int side)
                {
                    float lo = 0, hi = MathF.PI * 0.5f;
                    for (int i = 0; i < 18; i++)
                    {
                        float angle = (lo + hi) * 0.5f;
                        Point p = center + North * (side * radius * MathF.Sin(angle));
                        if (axle - radius * MathF.Cos(angle) < sample(p).Water) lo = angle;
                        else hi = angle;
                    }
                    float a = (lo + hi) * 0.5f;
                    Surface at = sample(center + North * (side * radius * MathF.Sin(a)));
                    return at.Depth > 0 && Scalar.Abs(axle - radius * MathF.Cos(a) - at.Water) < 0.001f ? a : 0;
                }
                float entry = Crossing(-sign), exit = Crossing(sign);
                if (entry <= 0 || exit <= 0) continue;
                float slip = 0.64f * MathF.Sqrt(dip / (0.18f * radius));
                float steps = center.Distance(landing) * slip * Paddles / (radius * 2 * MathF.PI);
                return new MillDrive(center, axle, radius, span, channel.Flow, downstream * slip / radius,
                                     entry, exit, steps - MathF.Floor(steps), Paddles);
            }
            throw new SiteRejected("Paddle sweep intersects the bank or misses the water");
        }
    }
}
