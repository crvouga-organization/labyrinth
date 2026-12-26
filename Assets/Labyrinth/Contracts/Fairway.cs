using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Rectangles covering the tender, in metres along and across from
    // the pier toe. Along is the forward end. Lowering is stationary
    // and the homeward journey retraces the same turn. Every pier
    // length translates this shape without changing its course.
    public static class Fairway
    {
        public static readonly IReadOnlyList<(float Along, float Across, float Length, float Half)> Strips = Trace();

        static IReadOnlyList<(float, float, float, float)> Trace()
        {
            var strips = new List<(float, float, float, float)>();
            var h = new Harbor(default, Harbor.WorkingBays, davits: true);
            float head = float.MinValue, foot = float.MaxValue;
            float left = float.MaxValue, right = float.MinValue;
            for (int tick = Tender.Clear; tick <= h.Crossing; tick++)
            {
                var pose = h.Passage(tick);
                var d = pose.Center - h.Toe;
                float x = MathF.Abs(pose.Forward.X), z = MathF.Abs(pose.Forward.Z);
                float along = Tender.HalfLength * z + Tender.HalfBeam * x;
                float across = Tender.HalfLength * x + Tender.HalfBeam * z;
                head = MathF.Max(head, d.Z + along);
                foot = MathF.Min(foot, d.Z - along);
                left = MathF.Min(left, d.X - across);
                right = MathF.Max(right, d.X + across);
                if (tick < h.Crossing && head - foot < 2 * Tender.HalfLength + 4) continue;
                strips.Add((head, (right + left) * .5f, head - foot, (right - left) * .5f + .02f));
                head = float.MinValue; foot = float.MaxValue;
                left = float.MaxValue; right = float.MinValue;
            }
            return strips.AsReadOnly();
        }

        public static bool Swept(in Harbor harbor, Point at, float margin)
        {
            if (!harbor.Davits)
                return MathF.Abs(at.X - harbor.Landing.X) <= Harbor.BoatHalfWidth + margin &&
                       at.Z <= harbor.Berth.Z + Harbor.BoatHalfLength + margin &&
                       at.Z >= harbor.Boat(0).Z - Harbor.BoatHalfLength - margin;

            var d = at - harbor.Toe;
            // A millimetre allows for translating the chart into the
            // harbour frame and back at opposite ends of the survey.
            float pad = margin + .001f;
            if (d.Z > pad || d.Z < Strips[0].Along - Strips[0].Length - pad) return false;
            for (int i = 0; i < Strips.Count; i++)
            {
                var s = Strips[i];
                if (d.Z + pad >= s.Along - s.Length && d.Z - pad <= s.Along &&
                    MathF.Abs(d.X - s.Across) <= s.Half + pad) return true;
            }
            return false;
        }
    }
}
