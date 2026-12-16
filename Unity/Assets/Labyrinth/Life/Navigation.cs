using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    // Only local observations enter avoidance. All actors read the preceding
    // frame, including when two of them enter a narrow gap from opposite ends.
    internal readonly struct Neighbour
    {
        public readonly Point At;
        public readonly float Space;
        public readonly bool Moving;
        public Neighbour(Point at, float space, bool moving) { At = at; Space = space; Moving = moving; }

        public static bool Clear(ReadOnlySpan<Neighbour> crowd, Point from, Point to, float extra)
        {
            Point edge = to - from;
            float divisor = MathF.Max(edge.Squared, 0.000001f);
            foreach (var other in crowd)
            {
                Point relative = other.At - from;
                float u = Rules.Clamp(relative.Dot(edge) / divisor, 0, 1);
                float margin = other.Space + extra;
                // A sailor may already be too close. Always permit separating.
                if ((relative - edge * u).Squared < MathF.Min(relative.Squared, margin * margin) - 0.00001f)
                    return false;
            }
            return true;
        }

        public static Point Room(ReadOnlySpan<Neighbour> crowd, Point at, Point step)
        {
            float scale = 1;
            foreach (var other in crowd)
            {
                Point delta = other.At - at;
                float closing = step.Dot(delta);
                if (closing <= 0) continue;
                float distance = delta.Length;
                scale = MathF.Min(scale, 0.5f * distance * MathF.Max(0, distance - other.Space) / closing);
            }
            return step * scale;
        }
    }

    // Save the chosen bends. Replanning from a different side of a corner on
    // reload changes shoulder clearance and can reorder a contested delivery.
    internal sealed class Footpath
    {
        public readonly Point[] Points = new Point[96];
        public Point Goal;
        public float Gait;
        public int Count, Index, Retry, Stalled, Replan;
        public bool Waiting => Index == Count;
        public void Reset()
        {
            Count = Index = Retry = Stalled = Replan = 0;
        }
    }

    // A bounded grid search, reused across the whole village. Prefer a
    // worn tread on a similar grade. Sweep each compressed edge again, with
    // the actual shoulders of the animal or loaded person.
    internal sealed class PedestrianSearch
    {
        const int Limit = 12288;
        const float Extra = 0.105f;
        const float ReachFraction = 0.72f;
        readonly Ground ground;
        readonly IIsland island;
        readonly Dictionary<long, int> byCell = new Dictionary<long, int>(Limit);
        readonly Footpath forecast = new Footpath();
        readonly Node[] nodes = new Node[Limit];
        readonly int[] heap = new int[Limit];
        int size, count;

        struct Node
        {
            public Point At;
            public int X, Z, Parent, Slot;
            public float Cost, Priority, Y, Wear;
        }

        public PedestrianSearch(Ground ground, IIsland map)
        {
            this.ground = ground;
            island = map;
        }

        bool Before(int a, int b)
        {
            ref Node first = ref nodes[a];
            ref Node second = ref nodes[b];
            return first.Priority < second.Priority || (first.Priority == second.Priority && a < b);
        }

        void Place(int slot, int node)
        {
            heap[slot] = node;
            nodes[node].Slot = slot;
        }

        void Promote(int slot, int node)
        {
            while (slot > 0)
            {
                int up = (slot - 1) / 2;
                if (!Before(node, heap[up])) break;
                Place(slot, heap[up]);
                slot = up;
            }
            Place(slot, node);
        }

        int Pop()
        {
            int result = heap[0];
            nodes[result].Slot = -1;
            if (--size == 0) return result;
            int moved = heap[size], slot = 0;
            while (slot * 2 + 1 < size)
            {
                int child = slot * 2 + 1;
                if (child + 1 < size && Before(heap[child + 1], heap[child])) child++;
                if (!Before(heap[child], moved)) break;
                Place(slot, heap[child]);
                slot = child;
            }
            Place(slot, moved);
            return result;
        }

        int Add(int x, int z, Point p)
        {
            long key = ((long)x << 32) | (uint)z;
            if (byCell.TryGetValue(key, out int found)) return found;
            if (count == Limit) return -1;
            int index = count++;
            byCell.Add(key, index);
            Surface s = island.Sample(p);
            nodes[index] = new Node { At = p, X = x, Z = z, Slot = -2, Parent = -1,
                Y = ground.Support(p, s, out _), Wear = Rules.Clamp(s.Wear, 0, 1), Cost = float.PositiveInfinity };
            return index;
        }

        bool Open(Point from, Point to, float radius, ReadOnlySpan<Neighbour> crowd)
        {
            if (!Neighbour.Clear(crowd, from, to, Extra) || !ground.Clear(from, to, radius)) return false;
            // At the waterline a wet sliver can fit inside the first grid
            // sample. Test the first loaded foot displacement as well.
            Point d = to - from;
            return d.Squared < 0.06f || island.Sample(from).Depth < 0.02f ||
                   ground.Clear(from, from + d.Unit * 0.035f, radius);
        }

        static Point Approach(Point from, Point to, float reach)
        {
            Point d = to - from;
            return d.Length <= reach ? from : to - d.Unit * (reach * ReachFraction);
        }

        public float Metres(Point from, Point goal, float reach, float radius)
        {
            if (!Plan(forecast, from, goal, reach, radius, default)) return float.PositiveInfinity;
            return Length(forecast, from);
        }

        static float Length(Footpath path, Point from)
        {
            float metres = 0;
            for (int i = 0; i < path.Count; i++)
            {
                Point to = path.Points[i];
                metres += from.Distance(to);
                from = to;
            }
            return metres;
        }

        public bool Plan(Footpath path, Point from, Point goal, float reach, float radius, ReadOnlySpan<Neighbour> crowd)
        {
            path.Index = path.Count = 0;
            path.Goal = goal;
            Point end = Approach(from, goal, reach);
            if (Open(from, end, radius, crowd))
            {
                path.Points[path.Count++] = end;
                return true;
            }
            // Use the same final stance as Approach. If a neighbour occupies
            // its entire radius, wait here until there is space. Searching
            // farther away cannot reveal a clear approach to that stance.
            foreach (var other in crowd)
                if (goal.Distance(other.At) + reach * ReachFraction < other.Space + Extra) return false;
            if (!ground.Clear(goal, goal, radius) && reach < 0.15f) return false;

            // A long detour around a creek must leave room in the frontier
            // for the other bank. Sweep the entire coarse edge at the same
            // quarter-metre resolution, then retry narrow lanes at 50 cm.
            float distance = from.Distance(goal);
            bool routed = distance > 48 && Search(path, from, goal, reach, radius, crowd, distance > 60 ? 1.5f : 1)
                          || Search(path, from, goal, reach, radius, crowd, 0.5f);
            if (!routed || crowd.Length == 0 || path.Stalled >= Rules.Hz * 3) return routed;
            // Give passing traffic a chance to clear a bottleneck. A queue
            // on the span should not send a porter all the way upriver.
            float walk = Length(path, from);
            if (walk <= distance + 7 || walk <= Metres(from, goal, reach, radius) + 7) return true;
            path.Index = path.Count = 0;
            return false;
        }

        bool Search(Footpath path, Point from, Point goal, float reach, float radius, ReadOnlySpan<Neighbour> crowd,
                    float spacing)
        {
            byCell.Clear();
            size = count = 0;
            int start = Add(0, 0, from);
            nodes[start].Cost = 0;
            Promote(size++, start);
            while (size != 0)
            {
                int here = Pop();
                ref Node at = ref nodes[here];
                float remaining = at.At.Distance(goal);
                if (remaining < 1.3f + reach)
                {
                    Point end = Approach(at.At, goal, reach);
                    if (Open(at.At, end, radius, crowd))
                        return Compress(path, here, end, radius, crowd);
                }
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int x = at.X + dx, z = at.Z + dz;
                    int id = Add(x, z, from + new Point(x * spacing, z * spacing));
                    if (id < 0) return false;
                    ref Node next = ref nodes[id];
                    if (next.Slot == -1) continue;
                    float distance = dx * dz == 0 ? spacing : spacing * 1.414214f;
                    float cost = at.Cost + distance * (1.09f - 0.09f * next.Wear) + 0.38f * MathF.Abs(next.Y - at.Y);
                    if (cost >= next.Cost || !Open(at.At, next.At, radius, crowd)) continue;
                    next.Cost = cost;
                    next.Parent = here;
                    // Slightly weighted A* limits exploration along long rural
                    // routes. Equal priorities use insertion order on every host.
                    next.Priority = cost + 1.23f * next.At.Distance(goal);
                    Promote(next.Slot == -2 ? size++ : next.Slot, id);
                }
            }
            return false;
        }

        bool Compress(Footpath path, int last, Point end, float radius, ReadOnlySpan<Neighbour> crowd)
        {
            int n = 0;
            // The frontier is dead. Reuse its buffer for the reverse chain.
            for (int i = last; i >= 0; i = nodes[i].Parent) heap[n++] = i;
            int index = n - 1;
            while (index >= 0)
            {
                if (path.Count == path.Points.Length) { path.Count = 0; return false; }
                Point a = nodes[heap[index]].At;
                if (Open(a, end, radius, crowd))
                {
                    path.Points[path.Count++] = end;
                    break;
                }
                int next = index - 1;
                if (next < 0) { path.Count = 0; return false; }
                while (next > 0 && Open(a, nodes[heap[next - 1]].At, radius, crowd)) next--;
                path.Points[path.Count++] = nodes[heap[next]].At;
                index = next;
            }
            return true;
        }
    }
}
