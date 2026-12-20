using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // Loading-time exceptions where a surviving tread carries a home.
    // A reference to the mounted journey also identifies its island.
    // The live herd and the triangle picker use that same journey.
    public sealed class WildSupports
    {
        readonly struct Seat
        {
            readonly Point at;
            readonly float y, half, gain;
            internal readonly float Lift, Extent;

            internal Seat(Point at, float y, float half, float lift, float radius)
            {
                this.at = at;
                this.y = y;
                this.half = half;
                Lift = lift;
                // Continuous gain through take-off and landing. Keep
                // the steepest part of the rise at most one in four.
                float distance = Max(6 * lift, 1.5f * radius);
                Extent = half + distance;
                gain = 1 / distance;
            }

            internal float Rise(in WildPose pose)
            {
                float dy = pose.Y - y;
                float span = (pose.At - at).Squared + dy * dy;
                if (span >= Extent * Extent) return 0;
                return Lift * Rules.Ease(1 - (Sqrt(span) - half) * gain);
            }
        }

        // An ant can cross hundreds of cracks. Keep each local bearing in
        // the one-metre squares it actually touches, including the fade.
        readonly Dictionary<WildRange, Dictionary<(int, int), List<Seat>>> loaded =
            new Dictionary<WildRange, Dictionary<(int, int), List<Seat>>>();

        internal void Rest(WildRange route, TrailPoint root, float top, float radius) =>
            Span(route, root.At, root.Y, 0, top - root.Y, radius);

        internal bool Carries(WildRange route) => loaded.ContainsKey(route);

        internal void Span(WildRange route, Point at, float y, float half, float lift, float radius)
        {
            if (lift <= 0) return;
            if (!loaded.TryGetValue(route, out var bins))
                loaded.Add(route, bins = new Dictionary<(int, int), List<Seat>>());
            var seat = new Seat(at, y, half, lift, radius);
            int lastX = (int)Floor(at.X + seat.Extent), lastZ = (int)Floor(at.Z + seat.Extent);
            for (int z = (int)Floor(at.Z - seat.Extent); z <= lastZ; ++z)
            for (int x = (int)Floor(at.X - seat.Extent); x <= lastX; ++x)
            {
                if (!bins.TryGetValue((x, z), out var list)) bins.Add((x, z), list = new List<Seat>());
                list.Add(seat);
            }
        }

        public WildPose Place(WildRange route, in WildPose pose)
        {
            if (!loaded.TryGetValue(route, out var bins) ||
                !bins.TryGetValue(((int)Floor(pose.At.X), (int)Floor(pose.At.Z)), out var list)) return pose;
            float lift = 0;
            foreach (var seat in list)
                if (seat.Lift > lift) lift = Max(lift, seat.Rise(pose));
            return lift > 0 ? pose.WithHeight(pose.Y + lift) : pose;
        }
    }

    internal sealed partial class Workshop
    {
        // A burrow mouth can lie under a worn flag, or a bird can heap
        // its lining on top. Measure the highest paving relative to the
        // grade under the whole rim, including splayed twigs and clods.
        float StoneBed(WildRange r, ref V at, V up, float span, float mouth)
        {
            if (up.Y < .25f) return float.NaN;
            bool nest = r.Colony.Home == Refuge.Nest && r.Species.Form != Creature.Ant;
            float pad, foot;
            if (nest)
            {
                pad = 1.13f * span;
                foot = 0;
            }
            else if (r.Colony.Home == Refuge.ReedBed || r.Colony.Home == Refuge.Pool)
            {
                pad = 1.2f * span;
                foot = Max(.009f, .08f * span);
            }
            else
            {
                if (r.Colony.Home == Refuge.Lair) return float.NaN;
                pad = 2.4f * mouth;
                foot = .23f * mouth;
            }
            Point p = Horizontal(at);
            Point tilt = Horizontal(up) * (-1 / up.Y);
            if (!PavingSeat(p, p, pad, tilt, at.Y - .2f, at.Y + .21f, out float top)) return float.NaN;
            float stone = top + .002f;
            // Compress the skirt against stone. Only the central level
            // seat needs to clear the high side under the toes.
            float y = nest ? stone + (.44f * tilt.Length + .026f) * NestWidth * span :
                             stone + foot / up.Y;
            if (y <= at.Y) return float.NaN;
            at.Y = y;
            return stone;
        }

        // Continue over a tread wider than the entrance. Resolve short
        // intervals on each occupied path while the cut faces are still
        // available. A sampled pose needs only the height and extent.
        void CrossFlags(WildRange r)
        {
            if (supports == null || !supports.Carries(r)) return;
            float half = Min(.16f, .018f + .14f * r.Species.Length);
            float foot = Min(.04f, .056f * r.Species.Length);
            Both(r.Food);
            Both(r.Water);
            for (int i = 0; i < r.BedCount; ++i) Both(r.Bed(i));

            void Both(WildTrail trail)
            {
                Fit(trail);
                if (trail.Inbound != trail) Fit(trail.Inbound);
            }

            void Fit(WildTrail trail)
            {
                for (int j = 1; j < trail.Count; ++j)
                {
                    var a = trail[j - 1];
                    var b = trail[j];
                    if (a.Support == WildSupport.Air || b.Support == WildSupport.Air)
                    {
                        // Searching for a missing flower can end with a
                        // landing, even when the whole approach is in air.
                        var stop = a.Support == WildSupport.Air ? b : a;
                        if (stop.Support == WildSupport.Ground)
                            TouchDown(r, stop, foot);
                        continue;
                    }
                    if (a.Support != WildSupport.Ground || b.Support != WildSupport.Ground) continue;
                    Point d = b.At - a.At;
                    float h = b.Y - a.Y;
                    if (d.Squared < 1e-7f) continue;
                    Point tilt = d * (h / d.Squared);
                    if (!PavingSeat(a.At, b.At, foot, tilt, a.Y - .04f, a.Y + .085f, out _)) continue;
                    float length = Sqrt(d.Squared + h * h);
                    int count = (int)Ceiling(length / (2 * half));
                    float step = 1f / count;
                    for (int k = 0; k < count; ++k)
                    {
                        float t = k * step;
                        Point from = a.At + d * t;
                        float y = a.Y + h * t;
                        if (!PavingSeat(from, from + d * step, foot, tilt, y - .04f, y + .085f, out float top)) continue;
                        supports.Span(r, from + d * (.5f * step), y + h * (.5f * step),
                                      length * (.5f * step), top + .001f - y, foot);
                    }
                }
            }
        }

        void TouchDown(WildRange route, TrailPoint stop, float foot)
        {
            if (PavingSeat(stop.At, stop.At, foot, default, stop.Y - .04f, stop.Y + .085f, out float top))
                supports.Rest(route, stop, top + .001f, foot);
        }
    }
}
