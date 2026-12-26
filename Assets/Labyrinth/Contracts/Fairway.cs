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
            var h = new Harbor(default, Harbor.WorkingBays, davits:true);
            // Sample the entire stroke, including the outward shove,
            // in bands across the channel. A trailed blade at the stern
            // must not force a six metre berth at the head of the pier.
            const float band = 2;
            int n = 2+(int)MathF.Ceiling((h.Toe.Z-h.Ship.Z+Tender.HalfLength)/band);
            var left = new float[n]; var right = new float[n];
            for (int i = 0; i < n; ++i) { left[i] = float.MaxValue; right[i] = float.MinValue; }
            float tail = 0;
            void Cover(Point a, Point b, float r)
            {
                float far = MathF.Min(a.Z,b.Z)-r, near = MathF.Max(a.Z,b.Z)+r;
                tail = MathF.Min(far,tail);
                for (int k = Math.Max(0,(int)(-near/band)); k <= (int)(-far/band); k++)
                {
                    left[k] = MathF.Min(left[k],MathF.Min(a.X,b.X)-r);
                    right[k] = MathF.Max(right[k],MathF.Max(a.X,b.X)+r);
                }
            }
            for (int tick = 0; tick <= 4*h.Crossing; ++tick)
            {
                var pose = h.Passage(tick*.5f);
                var d = pose.Center-h.Toe;
                float x = MathF.Abs(pose.Forward.X), z = MathF.Abs(pose.Forward.Z);
                var extents = new Point(Tender.HalfLength*x+Tender.HalfBeam*z, Tender.HalfLength*z+Tender.HalfBeam*x);
                Cover(d-extents,d+extents,0);
                for (int side = -1; side <= 1; side += 2)
                {
                    var oar = Tender.Oar(pose,side);
                    var pin = pose.World(oar.Pin)-h.Toe;
                    Cover(pin,pose.World(oar.Handle)-h.Toe,.05f);
                    Cover(pin,pose.World(oar.Blade)-h.Toe,.142f);
                }
            }
            for (int i = n-1; i >= 0; --i)
                if (right[i] >= left[i])
                    strips.Add((-i*band,(right[i]+left[i])*.5f,MathF.Min(band,-tail-i*band),
                        (right[i]-left[i])*.5f+.02f));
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
