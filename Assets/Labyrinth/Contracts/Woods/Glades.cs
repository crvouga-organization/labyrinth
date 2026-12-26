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
        // a trunk. Surveyed stems are part of the chart and stay, except where
        // they would stand in a door.
        internal static Woods Cleared(IIsland island, RunPlan plan, bool cold)
        {
            var whole = For(island);
            var left = Thin(island, whole, plan);
            // A cold spell changes the snow on a crown. It cannot turn the
            // alder on the riverbank into a pine between two expeditions.
            return new Woods(!whole.RegionalFlora && cold ? AtHome(island, left, true) : left,
                             whole.RegionalFlora, whole.StandHistory);
        }

        // How far somebody steps out of a door, and half the room that takes.
        public const float DoorStep = 2.5f, DoorRoom = .9f;

        // Every door of the port and the way it opens. The survey keeps its stems
        // off the walls of a house, but has no such rule for the lighthouse. That
        // one is where Daymark.cs builds it, on the west side of the tower.
        public static IEnumerable<(Point Sill, Point Outward)> Doors(IIsland island)
        {
            foreach (var plot in island.Plots) yield return (plot.Door, (plot.Door - plot.Walls.Center).Unit);
            yield return (island.Port.Beacon - new Point(1.85f, 0), new Point(-1, 0));
        }

        // Whether a bole reaches into a strip that is so wide to either side.
        internal static bool Reaches(in Trunk t, Point from, Point to, float room)
        {
            Point way = to - from;
            float run = MathF.Max(1e-6f, way.Squared);
            float u = Rules.Clamp((t.At - from).Dot(way) / run, 0, 1);
            return (from + way * u).Distance(t.At) < room + t.Radius;
        }

        // Indices in this stand. The close, terrain-fitted roots have
        // to leave the very same opening as the trunk and crown.
        public IReadOnlyList<int> AtDoors(IIsland island)
        {
            List<int> found = null;
            foreach (var (sill,outward) in Doors(island))
            {
                Point end = sill+outward*DoorStep;
                foreach (int i in Along(sill,end,DoorRoom+Stoutest))
                    if (Reaches(this[i],sill,end,DoorRoom)) (found ??= new List<int>()).Add(i);
            }
            return found == null ? Array.Empty<int>() : found;
        }

        static Trunk[] Thin(IIsland island, Woods whole, RunPlan plan)
        {
            var gone = new bool[whole.Count];
            void Fell(Point from, Point to, float room)
            {
                foreach (int i in whole.Along(from, to, room + Stoutest))
                    if (!whole[i].Surveyed && Reaches(whole[i], from, to, room)) gone[i] = true;
            }
            foreach (int i in whole.AtDoors(island)) gone[i] = true;
            foreach (var s in plan.Spots)
            {
                if (s.Kind == SpotKind.Hut && plan.Hut is WoodlandHut hut)
                {
                    Fell(hut.Center, hut.Center, WoodlandHut.Pad + .65f);
                    Fell(hut.Center, hut.Foot, WoodlandHut.Reach + .4f);
                    continue;
                }
                if (s.AtCounter && s.Arg == (byte)Person.Sedge) continue;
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
