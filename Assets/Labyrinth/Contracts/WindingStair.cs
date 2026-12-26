using System;

namespace Labyrinth.Contracts
{
    // One winding flight starts one sixth of a turn round from the door.
    // The bearing is continuous across the wedges. The walking surface,
    // the cut treads and the occlusion tests share the same radial edges.
    public readonly struct WindingStair
    {
        public const int PerTurn = 18, Landing = 4;
        public const float Core = .397f, Rim = 1.23f, Pace = .803f;
        public const float StepArc = 2 * MathF.PI / PerTurn, Start = 3 * StepArc;
        public const float LandingArc = StepArc * Landing;
        public readonly Point Door;
        public readonly int Steps;
        public readonly float Floor, Rise, Slab;
        public int End => Steps + Landing;
        public float Pitch => PerTurn * Rise;
        public float Watch => Floor + Rise * Steps;

        public WindingStair(Point door, int steps, float floor, float rise, float slab)
        {
            Door = door;
            Steps = steps;
            Floor = floor;
            Rise = rise;
            Slab = slab;
        }

        public Point Radial(float step)
        {
            float a = Start + StepArc * (step % PerTurn);
            return Door * MathF.Cos(a) - Door.Right * MathF.Sin(a);
        }

        // Select the nearest revolution from the feet. A landing above
        // the observer must never pick up a sailor still on the first turn.
        public float Bearing(Point offset, float feet)
        {
            float r = offset.Squared;
            if (r > Rim * Rim) return float.NegativeInfinity;
            if (r <= Core * Core) return Floor;
            float arc = MathF.Atan2(-offset.Dot(Door.Right), offset.Dot(Door)) - Start;
            if (arc < 0) arc += MathF.PI * 2;
            float level = arc - StepArc * (Steps % PerTurn);
            if (level < 0) level += MathF.PI * 2;
            if (level <= LandingArc && feet > Watch - .27f) return Watch;
            float h = Floor + arc * (Rise / StepArc);
            h += Pitch * MathF.Round((feet - h) / Pitch);
            if (h >= Floor && h <= Watch && h - feet <= .28f && feet - h < 1.25f) return h;
            return Floor;
        }

        public float Nosing(int step) => Floor + Math.Min(step + 1, Steps) * Rise;

        // Clip a sight or sound ray against the two radial edges, heel,
        // toe and thickness of each tread it passes in elevation.
        internal bool Screens(Point a, float from, Point b, float to, float pad)
        {
            float low = MathF.Min(from, to) - pad, high = MathF.Max(from, to) + pad;
            if (low > Watch || high < Floor - Slab) return false;
            if (QuayFitting.Crosses(default, Rim, Floor - Slab, Floor, a, from - pad, b, to - pad, pad, 2 * pad)) return true;
            Point delta = b - a;
            for (int i = 0; i < End; ++i)
            {
                float y = Nosing(i);
                if (low > y || high < y - Slab) continue;
                float first = 0, last = 1;
                bool Inside(float d, float rate)
                {
                    if (rate > 0) first = MathF.Max(first, -d / rate);
                    else if (rate < 0) last = MathF.Min(last, -d / rate);
                    else return d >= 0;
                    return first <= last;
                }
                bool Edge(Point n, float intercept) => Inside(a.Dot(n) - intercept + pad, delta.Dot(n));
                Point mid = Radial(i + .5f);
                float k = MathF.Cos(StepArc * .5f);
                if (Inside(y - from + pad, from - to) && Inside(from - y + Slab + pad, to - from) &&
                    Edge(mid, Core * k) && Edge(-mid, -Rim * k) &&
                    Edge(-Radial(i).Right, -.0001f) && Edge(Radial(i+1).Right, -.0001f))
                    return true;
            }
            return false;
        }

    }
}
