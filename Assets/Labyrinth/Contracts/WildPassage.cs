using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // Borrow the same two immutable records as the crew view. No
    // previous rendering or contact history is needed at a late join.
    public readonly struct WildPassage
    {
        readonly IReadOnlyList<WildEncounter> before, after;
        readonly float alpha;

        public WildPassage(IReadOnlyList<WildEncounter> previous, IReadOnlyList<WildEncounter> current, float alpha)
        {
            this.alpha = alpha;
            before = alpha < 1 && previous.Count != 0 ? previous : null;
            after = alpha > 0 && current.Count != 0 ? current : null;
        }

        static bool Find(IReadOnlyList<WildEncounter> list, int range, int slot, out WildEncounter value)
        {
            int key = (range << 16) | slot;
            int a = 0, b = list?.Count ?? 0;
            while (a < b)
            {
                int mid = (a + b) / 2;
                value = list[mid];
                if (key == value.Key) return true;
                if (key < value.Key) b = mid;
                else a = mid + 1;
            }
            value = new WildEncounter(range, slot);
            return false;
        }

        public bool Observe(WildRange range, int slot, float clock, out int member, out WildPose pose)
        {
            if (before == null && after == null)
                return range.ObserveSlot(clock, slot, out member, out pose);

            bool had = Find(before, range.Index, slot, out var a);
            bool has = Find(after, range.Index, slot, out var b);
            if (!had && !has) return range.ObserveSlot(clock, slot, out member, out pose);

            // Take the short arc over midnight. A long delay can be
            // released at a common rest. Never scrub a missed trip in
            // reverse while interpolating that final settled interval.
            int delta = b.Delay - a.Delay;
            if (delta > WildEncounter.Day / 2) delta -= WildEncounter.Day;
            if (delta < -WildEncounter.Day / 2) delta += WildEncounter.Day;
            if (b.Delay == 0 && Abs(delta) > 8 * WildEncounter.Unit) delta = 0;
            float offset = alpha == 1 ? b.Delay : a.Delay + delta * alpha;
            if (!range.ObserveSlot(WildEncounter.Clock(clock, offset), slot, out member, out pose)) return false;
            if (alpha >= 1) pose = b.Adjust(pose);
            else if (alpha <= 0) pose = a.Adjust(pose);
            else
            {
                float speed = Max(pose.Speed * (Abs(a.Rate + (b.Rate - a.Rate) * alpha) / WildEncounter.Unit),
                                  (a.Step + (b.Step - a.Step) * alpha) * (1f / WildEncounter.Pace));
                if (a.Push != 0 || b.Push != 0 || a.Aside || b.Aside)
                    pose = pose.Beside(a.Shift + (b.Shift - a.Shift) * alpha,
                        (a.Rise + (b.Rise - a.Rise) * alpha) * (1f / WildEncounter.Metre),
                        WildEncounter.Up(a.Push + (b.Push - a.Push) * alpha));
                pose = pose.WithAttention((a.Lift + (b.Lift - a.Lift) * alpha) / 31,
                    (a.Turn + (b.Turn - a.Turn) * alpha) * (WildPose.LookLimit / 31), speed);
            }
            return true;
        }
    }
}
