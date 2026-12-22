using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class Woods
    {
        // The trees of a run, or of the island when nobody is running. The
        // plan keeps them, so that whoever draws a tree, lays a stone beside
        // it or walks into it means the same one.
        public static Woods For(IIsland island, RunPlan plan) => plan == null ? For(island) : plan.Woods;

        // The same woods less what was felled for whatever a run has standing
        // in them. Nobody burns charcoal under a crown or hangs a sign behind
        // a trunk. Surveyed stems are part of the chart and stay.
        internal static Woods Cleared(IIsland island, RunPlan plan)
        {
            var left = Thin(For(island), plan);
            return new Woods(plan.Card.Cold ? AtHome(island, left, true) : left);
        }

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
                // Room to stand round it, and a way to see it from the front.
                bool house = s.Ring == Ring.None && (s.Kind == SpotKind.Place || s.Kind == SpotKind.Person);
                Fell(s.At, s.At, s.Solid + (house ? 2.4f : 1.7f));
                Fell(s.At, s.At + s.Facing * (house ? 7 : s.Solid + 1.6f), house ? 2 : 1.6f);
            }
            foreach (var pool in plan.Pools) Fell(pool.At, pool.At, pool.Radius + .4f);
            foreach (var hide in plan.Ambushes) Fell(hide.At, hide.Road, 1.1f);
            // Whoever rules the heart has long worn its own ground bare.
            foreach (var den in plan.Lairs) Fell(den.At, den.At, Foes.Boss(den.Kind) ? 8.5f : 2.6f);
            foreach (var trail in plan.Trails)
                for (int i = 1; i < trail.Length; i++) Fell(trail[i - 1], trail[i], 1.5f);
            if (plan.Tolled) Fell(plan.Gate, plan.Gate, 4);

            var left = new List<Trunk>(whole.Count);
            for (int i = 0; i < whole.Count; i++) if (!gone[i]) left.Add(whole[i]);
            return left.ToArray();
        }
    }
}
