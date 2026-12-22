using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // The survey spaces the departures. A visitor stopped halfway
        // along a lane can now be overtaken by its successor. Keep the
        // same oriented half-length and width as the reserved walk.
        static float Room(in WildPose a, in WildPose b, float length)
        {
            Point d = a.At - b.At;
            float dot = Abs(a.Forward.Dot(b.Forward)), cross = Abs(a.Forward.Dot(b.Forward.Right));
            float end = (.6f * (1 + dot) + .236f * cross) * length;
            float side = (.236f * (1 + dot) + .6f * cross) * length;
            return Max(Max(Abs(d.Dot(a.Forward)), Abs(d.Dot(b.Forward))) - end,
                       Max(Abs(d.Dot(a.Forward.Right)), Abs(d.Dot(b.Forward.Right))) - side);
        }

        static bool EnRoute(WildAction action) => action == WildAction.Outward || action == WildAction.Return;

        bool InView(in WildPose a, in WildPose b, float length) =>
            contacts.Clear(a.At, a.Y + .46f * length, b.At, b.Y + .46f * length);

        // The vacancy at a shared entrance moves with its late
        // occupant. A sleeper may take up the same displacement while
        // standing still, if that earlier slot was also fully at rest.
        int Entrance(in Visit v, int delay)
        {
            int late = 0;
            foreach (var o in visits)
                if (o.Route == v.Route && o.Old.Slot != v.Old.Slot && o.Old.Delay > late && o.Outside &&
                    o.Pose.Action != WildAction.Rest)
                    late = o.Old.Delay;
            if (late > 0 && Settled(v, delay, late)) return late;
            return Settled(v, delay, 0) ? 0 : delay;
        }

        // Who gives way when two walkers are in each other's path: the one
        // leaving yields to the one going home, otherwise the later slot.
        static bool Yields(in Visit v, in Visit o) => v.Pose.Action != o.Pose.Action ?
            v.Pose.Action == WildAction.Outward : v.Old.Slot > o.Old.Slot;

        void YieldLane(in Visit v, float time, ref Pressure pressure)
        {
            if (!EnRoute(v.Pose.Action)) return;
            var p = v.Pose;
            float length = v.Route.Species.Length;
            float watch = 3.8f * length;
            for (int oi = 0; oi < visits.Count; ++oi)
            {
                var o = visits[oi];
                if (o.Route != v.Route || o.Old.Slot == v.Old.Slot || !o.Outside ||
                    o.Old.Delay == v.Old.Delay) continue;
                Point d = o.Pose.At - p.At;
                if (d.Squared > watch * watch || d.Dot(p.Forward) <= 0) continue;
                bool arriving = p.Action == WildAction.Outward;
                bool waiting = !EnRoute(o.Pose.Action);
                if (o.Pose.Action == WildAction.Rest) continue;
                bool passing = arriving && o.Pose.Action == WildAction.Return;
                // Stop short of the shared end. Leave space for the
                // one already feeding to turn and take the other bank.
                bool give = arriving && waiting && o.Pose.Action != WildAction.Rest;
                float look = (v.Old.Rate < 32 ? .75f : .47f) * Rules.Hz;
                if (!give)
                {
                    // A leader backing out of a crossing needs room. Its
                    // followers on the same bank give back with it,
                    // otherwise the whole queue pins the first one in place.
                    if (o.Pose.Action == p.Action && o.Old.Rate < 0)
                    {
                        if (Room(p, o.Pose, length) < .85f * length && InView(p, o.Pose, length))
                            pressure.Wait = pressure.Back = true;
                        continue;
                    }
                    if (o.Pose.Action != p.Action && o.Old.Rate > 0) continue;
                    if (!v.Route.ObserveSlot((time + look) % Rules.Day, v.Old.Slot, out _, out var next)) continue;
                    float gap = Room(p, o.Pose, length);
                    float ahead = Room(next, o.Pose, length);
                    if (ahead > .06f * length && gap > .14f * length || ahead > gap) continue;
                    if (!passing && p.Action == WildAction.Return && o.Pose.Action == WildAction.Outward &&
                        p.Forward.Dot(o.Pose.Forward) < -.3f) continue;
                }
                if (!InView(p, o.Pose, length)) continue;
                // Courtesy waiting follows one strict order, so a ring of
                // walkers can never all wait on the next. Contact is still
                // refused by ClearLane for anyone who does not wait.
                if (!give && EnRoute(o.Pose.Action) && !Yields(v, o)) continue;
                pressure.Wait = true;
                if (passing && Room(p, o.Pose, length) < .85f * length &&
                    p.Forward.Dot(o.Pose.Forward) < -.3f)
                    pressure.Back = true;
            }
        }

        bool ClearLane(in Visit v, in WildPose next, int advance) => Blocker(v, next, advance) < 0;

        // The animal whose body the next step would run into, if any.
        // Moving further in is refused unless it no longer worsens the gap.
        int Blocker(in Visit v, in WildPose next, int advance)
        {
            float length = v.Route.Species.Length;
            // Coming out of the den takes a body length of clear ground, so
            // that a herd held up inside leaves one at a time.
            float margin = v.Outside ? 0 : length;
            float near = length * 1.32f + margin;
            for (int i = 0; i < visits.Count; ++i)
            {
                var o = visits[i];
                if (!o.Outside || o.Route != v.Route || o.Old.Slot == v.Old.Slot ||
                    o.Old.Delay == 0 && v.Old.Delay == 0 && advance == NormalPace && !o.Old.Aside && !v.Old.Aside) continue;
                if ((o.Pose.At - next.At).Squared > near * near) continue;
                float gap = Room(next, o.Pose, length);
                if (gap >= margin || v.Outside && gap >= Room(v.Pose, o.Pose, length)) continue;
                if (InView(next, o.Pose, length)) return i;
            }
            return -1;
        }

        // Two walkers whose lanes cross can each be refused by the other.
        // A returning animal is going to its bed, so the one leaving gives
        // way. Otherwise the lower slot goes first. Look half a second on,
        // so the one giving way waits until the other is clear.
        bool GiveWay(in Visit v, float start) =>
            v.Outside && EnRoute(v.Pose.Action) &&
            (Refused(v, start, 1) || Refused(v, start, Rules.Hz / 2 * NormalPace));

        // The next sub-tick catches a body already touching this walker's
        // path. Half a second on lets the one giving way wait until the
        // other is clear.
        bool Refused(in Visit v, float start, int advance)
        {
            if (!v.Route.ObserveSlot(WildEncounter.Clock(start, -advance), v.Old.Slot, out _, out var next) ||
                next.Action != v.Pose.Action) return false;
            int other = Blocker(v, next, advance);
            return other >= 0 && Yields(v, visits[other]);
        }
    }
}
