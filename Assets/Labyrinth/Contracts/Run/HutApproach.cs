using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        public const float TrailReach = 3.2f;    // a hand can still pick up the trail from this far away
        volatile IReadOnlyList<Point[]> walks;

        // Fit once while preparing this island, after the animal paths
        // have been installed. Preserve the original reserved strips for
        // tree and boulder clearances and for all previously issued plans.
        public IReadOnlyList<Point[]> Walks => walks ?? MountWalks();

        IReadOnlyList<Point[]> MountWalks()
        {
            lock (trails)
                return walks ??= Edition >= 3 && WorkingPort && Hut != null
                    ? HutApproach.Fit(island, this, WildlifeRoutes.For(island).Ranges) : Trails;
        }
    }

    // The survey cleared a way through the wood before it knew which
    // beds the neighbouring animals could still use. A regular visitor
    // can skirt their resting places without felling any more trees.
    internal static class HutApproach
    {
        const float Shoulder = .5f;   // the same half-width as Pitches.Walk
        const float Step = .25f;      // no coarser than half a shoulder
        const float Reach = RunPlan.TrailReach - Shoulder;  // keep the entire old tread within reach

        internal static IReadOnlyList<Point[]> Fit(IIsland island, RunPlan plan, IReadOnlyList<WildRange> ranges)
        {
            for (int i = 0; i < plan.Trails.Count; i++)
            {
                var path = plan.Trails[i];
                if (path[path.Length - 1].Distance(plan.Hut.Foot) >= .02f) continue;
                List<Point> walked = null;
                for (int j = path.Length - 1; j > 0; j--)
                {
                    Point a = path[j - 1], b = path[j];
                    if (!Bend(a, b, ranges, island, plan, out var turn)) continue;
                    walked ??= new List<Point>(path);
                    walked.Insert(j, turn);
                }
                if (walked == null) break;
                var walks = new List<Point[]>(plan.Trails);
                walks[i] = walked.ToArray();
                return walks.AsReadOnly();
            }
            return plan.Trails;
        }

        static float Gap(Point p, Point a, Point b)
        {
            Point d = b - a, off = p - a;
            return (off - d * Rules.Clamp(off.Dot(d) / Max(.0001f, d.Squared), 0, 1)).Length;
        }

        static bool Bend(Point a, Point b, IReadOnlyList<WildRange> ranges,
                         IIsland island, RunPlan plan, out Point turn)
        {
            turn = default;
            Point leg = b - a, side = leg.Unit.Right;
            float limit = Min(Reach, leg.Length * .18f);
            List<(Point At, float Room)> beds = null;
            bool crosses = false;
            for (int r = 0; r < ranges.Count; r++)
            {
                var group = ranges[r];
                if (!group.Walking || group.BedCount == 0) continue;
                // Allow a head to turn at the lair and a tail to stretch
                // out in a bed. Protect every place, whatever the time.
                var s = group.Species;
                float tail = s.Form == Creature.Cat ? 1.17f : WildTrail.Hip + WildTrail.CanineBrush(s.Form);
                float room = Max(.70f, tail + .06f) * s.Length + Shoulder;
                if (group.Minimum.X > Max(a.X, b.X) + limit + room || group.Maximum.X < Min(a.X, b.X) - limit - room ||
                    group.Minimum.Z > Max(a.Z, b.Z) + limit + room || group.Maximum.Z < Min(a.Z, b.Z) - limit - room) continue;
                for (int i = -1; i < group.BedCount; i++)
                {
                    var bed = i < 0 ? group.Food : group.Bed(i);
                    Point p = bed[i < 0 ? 0 : bed.Count - 1].At;
                    float gap = Gap(p, a, b);
                    if (gap >= room + limit) continue;
                    beds ??= new List<(Point, float)>();
                    beds.Add((p, room));
                    if (gap < room) crosses = true;
                }
            }
            if (!crosses || island.Sample(a).Depth > .02f) return false;

            // Only one small deviation, retaining both old ends. Prefer
            // short, dry, easy walking. A cut, a planting or a steep bank
            // can rule out every alternative, leaving the old track in use.
            var land = new Pitches(island);
            var stones = Stones.For(island, plan);
            var relief = IslandRelief.For(island);
            var solids = new List<Spot>();
            foreach (var site in plan.Spots)
                if (site.Ring == Ring.None && site.Solid > 0 && Gap(site.At, a, b) < site.Solid + Shoulder + limit)
                    solids.Add(site);
            for (float off = Step; off <= limit; off += Step)
            {
                float best = float.MaxValue;
                for (int sign = -1; sign <= 1; sign += 2)
                for (int k = 2; k <= 18; k++)
                {
                    Point corner = a + leg * (k * .05f) + side * (sign * off);
                    if (!Clear(corner) || !Support(a, corner, out float head) ||
                        !Support(corner, b, out float tail) || head + tail >= best) continue;
                    best = head + tail;
                    turn = corner;
                }
                if (best < float.MaxValue) return true;
            }
            return false;

            bool Clear(Point p)
            {
                foreach (var bed in beds)
                    if (Gap(bed.At, a, p) < bed.Room || Gap(bed.At, p, b) < bed.Room) return false;
                return true;
            }

            bool Support(Point from, Point to, out float cost)
            {
                cost = from.Distance(to);
                if (!land.Walk(from, to) || plan.Woods.Meets(from, to, Shoulder, out _)) return false;
                int n = (int)Ceiling(cost / Step);
                float step = cost / n, y = island.Sample(from).Y;
                for (int i = 1; i <= n; i++)
                {
                    Point p = from + (to - from) * (i / (float)n);
                    var s = island.Sample(p);
                    float rise = Abs(s.Y - y);
                    if (s.Depth > .02f || rise > .42f * step + .02f || relief.Cut(p, out _) ||
                        stones.Blocked(p, s.Y, Shoulder) || Farmstead.Cultivated(island.Farm, p, Shoulder)) return false;
                    foreach (var site in solids)
                        if (site.At.Distance(p) < site.Solid + Shoulder) return false;
                    foreach (int index in plan.Built.Near(p))
                    {
                        var part = plan.Built.All[index];
                        var d = p - part.At;
                        if (Abs(d.X) < part.Half.X + Shoulder && Abs(d.Z) < part.Half.Z + Shoulder &&
                            part.Bottom < s.Y + WoodlandHut.Lintel && part.TopAt(d) > s.Y + .06f) return false;
                    }
                    cost += 3 * rise + .16f * step * Max(0, s.Moisture - .65f);
                    y = s.Y;
                }
                return true;
            }
        }
    }
}
