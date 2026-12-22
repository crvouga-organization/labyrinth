using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    public sealed partial class Woods
    {
        static readonly ConditionalWeakTable<RunPlan, Woods> thinned = new ConditionalWeakTable<RunPlan, Woods>();

        // The same woods less what was felled for whatever a run has standing
        // in them. Nobody burns charcoal under a crown or hangs a sign behind
        // a trunk. Surveyed stems are part of the chart and stay.
        public static Woods For(IIsland island, RunPlan plan) => plan == null ? For(island) :
            thinned.GetValue(plan, p => new Woods(Thin(For(island), p)));

        static Trunk[] Thin(Woods whole, RunPlan plan)
        {
            var gone = new bool[whole.Count];
            void Fell(Point from, Point to, float room)
            {
                Point way = to - from;
                float run = MathF.Max(1e-6f, way.Squared);
                foreach (int i in whole.Along(from, to, room + Stoutest))
                {
                    ref readonly var t = ref whole[i];
                    float u = Rules.Clamp((t.At - from).Dot(way) / run, 0, 1);
                    if (!t.Surveyed && (from + way * u).Distance(t.At) < room + t.Radius) gone[i] = true;
                }
            }
            foreach (var s in plan.Spots)
            {
                if (s.Ring != Ring.None) continue;
                // Room to stand round it, and a way to see it from the front.
                bool house = s.Kind is SpotKind.Place or SpotKind.Person;
                Fell(s.At, s.At, s.Solid + (house ? 2.4f : 1.2f));
                Fell(s.At, s.At + s.Facing * (house ? 7 : 2.5f), house ? 2 : 1);
            }
            foreach (var pool in plan.Pools) Fell(pool.At, pool.At, pool.Radius + .4f);
            foreach (var hide in plan.Ambushes) Fell(hide.At, hide.Road, 1.1f);
            foreach (var den in plan.Lairs) if (den.Bay < 0) Fell(den.At, den.At, 1.2f);
            foreach (var trail in plan.Trails)
                for (int i = 1; i < trail.Length; i++) Fell(trail[i - 1], trail[i], .9f);
            if (plan.Tolled) Fell(plan.Gate, plan.Gate, 4);

            var left = new List<Trunk>(whole.Count);
            for (int i = 0; i < whole.Count; i++) if (!gone[i]) left.Add(whole[i]);
            return left.ToArray();
        }
    }
}
