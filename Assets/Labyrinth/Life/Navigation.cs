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
            if (crowd.IsEmpty) return step;
            // Each walker may spend half the gap. Reserve two single-precision
            // rounding units at this coordinate scale before either adds its
            // step to the world position. Both results can round inward.
            float magnitude = MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Z));
            float rounding = (1 + magnitude) * (2f / 8388608f);
            float scale = 1;
            foreach (var other in crowd)
            {
                Point delta = other.At - at;
                float closing = step.Dot(delta);
                if (closing <= 0) continue;
                float distance = delta.Length;
                float available = MathF.Max(0, distance - other.Space - rounding);
                scale = MathF.Min(scale, 0.5f * distance * available / closing);
            }
            return step * scale;
        }
    }

    // Save the chosen bends. Replanning from a different side of a corner on
    // reload changes shoulder clearance and can reorder a contested delivery.
    internal sealed class Footpath
    {
        public const float Acceleration = 2.35f; // m/s² from a standing start
        public readonly Point[] Points = new Point[96];
        public Point Goal;
        public float Gait;
        public int Count, Index, Retry, Stalled, Replan;
        public bool Waiting => Index == Count;
        public void Reset()
        {
            Count = Index = Retry = Stalled = Replan = 0;
            blocked = default;
        }

        // Walkers waiting at the same entrance should not evict one
        // another's failed search. This scratch belongs to one path,
        // never to a checkpoint or the next island.
        readonly Neighbour[] bystanders = new Neighbour[Rules.Crew];
        (PedestrianSearch On, Point From, Point Goal, float Reach, float Radius,
            float Walk, float FirstSkipped, int Count) blocked;

        public bool StillBlocked(PedestrianSearch on, Point from, Point goal, float reach, float radius,
                                 float walk, ReadOnlySpan<Neighbour> crowd)
        {
            if (blocked.On != on || blocked.Count != crowd.Length || !blocked.From.Equals(from) ||
                !blocked.Goal.Equals(goal) || blocked.Reach != reach || blocked.Radius != radius ||
                !(walk == blocked.Walk || walk > blocked.Walk && walk + reach < blocked.FirstSkipped))
                return false;
            for (int i = 0; i < crowd.Length; i++)
                if (!bystanders[i].At.Equals(crowd[i].At) || bystanders[i].Space != crowd[i].Space)
                    return false;
            return true;
        }

        public void WaitAt(PedestrianSearch on, Point from, Point goal, float reach, float radius,
                           float walk, float firstSkipped, ReadOnlySpan<Neighbour> crowd)
        {
            crowd.CopyTo(bystanders);
            blocked = (on, from, goal, reach, radius, walk, firstSkipped, crowd.Length);
        }
    }

    // A bounded grid search, reused across the whole village. Prefer a
    // worn tread on a similar grade. Sweep each compressed edge again, with
    // the actual shoulders of the animal or loaded person.
    internal sealed class PedestrianSearch
    {
        const int Limit = 12288;
        const float Near = 6;
        internal const float Extra = 0.105f;
        const float ReachFraction = 0.72f;
        readonly Ground ground;
        readonly IIsland island;
        readonly Dictionary<int, int> byCell = new Dictionary<int, int>(Limit);
        readonly Footpath forecast = new Footpath(), crossing = new Footpath();
        // A carrier deciding whether there is still time to draw water
        // prices the same loaded leg and walk home on successive ticks.
        // Only an empty-street estimate is stable on this mounted ground.
        // A person's actual route still sees every shoulder in its way.
        const int Estimates = 128;
        readonly Dictionary<(Point From, Point To, float Reach, float Radius), (float Metres, int First, int Count)> distances =
            new Dictionary<(Point, Point, float, float), (float, int, int)>(Estimates);
        readonly Point[] bends = new Point[4 * Estimates];
        int used;
        readonly Node[] nodes = new Node[Limit];
        readonly int[] heap = new int[Limit];
        int size, count;
        (Point From, Point Goal, float Reach, float Radius)? lastMiss;
        float firstSkipped;

        struct Node
        {
            public Ground.Stance Stance;
            public Point At => Stance.At;
            public int X, Z, Parent, Slot;
            public float Cost, Priority, Wear;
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
            // Each move changes an offset by at most one, starting at zero.
            // Pack that bounded range without folding the two axes together.
            int key = x * (2 * Limit + 1) + z;
            if (byCell.TryGetValue(key, out int found)) return found;
            if (count == Limit) return -1;
            int index = count++;
            byCell.Add(key, index);
            Surface s = island.Sample(p);
            nodes[index] = new Node { X = x, Z = z, Slot = -2, Parent = -1,
                Stance = new Ground.Stance(ground, p, s), Wear = Rules.Clamp(s.Wear, 0, 1),
                Cost = float.PositiveInfinity };
            return index;
        }

        bool Open(in Ground.Stance from, in Ground.Stance to, float radius, ReadOnlySpan<Neighbour> crowd) =>
            Neighbour.Clear(crowd, from.At, to.At, Extra) && ground.Clear(from, to, radius) &&
            FirstStep(from.At, to.At, radius, from.Depth);

        bool Open(Point from, Point to, float radius, ReadOnlySpan<Neighbour> crowd) =>
            Neighbour.Clear(crowd, from, to, Extra) && ground.Clear(from, to, radius) &&
            FirstStep(from, to, radius);

        // A long edge can rise onto a fallen trunk while the first few
        // millimetres still meet its side, even on a completely dry bank.
        bool NearTimber(Point from, float radius)
        {
            var logs = IslandRelief.For(island).Timber;
            for (int i = 0; i < logs.Count; i++)
                if (logs[i].Covers(from, radius + .035f)) return true;
            return false;
        }

        bool FirstStep(Point from, Point to, float radius, float? depth = null)
        {
            // From rest the first step is only 2.6 mm. A bank can be too
            // deep there and already clear at a cruising step of 35 mm.
            // Recheck both before compressing a route across that sliver.
            Point d = to - from;
            const float start = Footpath.Acceleration * Rules.Seconds * Rules.Seconds;
            if (d.Squared <= start * start ||
                (depth ?? island.Sample(from).Depth) < 0.02f && !NearTimber(from, radius)) return true;
            Point direction = d.Unit;
            Point step = from + direction * start;
            if (ground.Clear(from, step, radius) &&
                (d.Squared <= .035f * .035f || ground.Clear(from, from + direction * .035f, radius))) return true;
            // If a neighbour interrupts a stride over a wet seam, let the
            // next route finish that same stride. From dry ground, keep
            // requiring a clear start at both speeds.
            return !ground.Clear(from, from, radius) &&
                   ground.Stride(from, step, direction, d.Length, radius, -1, default);
        }

        static Point Approach(Point from, Point to, float reach)
        {
            Point d = to - from;
            return d.Length <= reach ? from : to - d.Unit * (reach * ReachFraction);
        }

        // A queue can occupy the approach but leave room to work from a
        // different side of the table. Test the short walk before searching
        // the street grid. The last step must still be within arm's reach.
        bool SideStep(Footpath path, Point from, Point goal, float reach, float radius, ReadOnlySpan<Neighbour> crowd)
        {
            float yaw = (from - goal).Yaw;
            for (int i = 0; i < 16; i++)
            {
                float turn = (i % 2 == 0 ? -i : i + 1) * MathF.PI / 16;
                Point p = goal + Point.Forward(yaw + turn) * (reach * 0.94f);
                if (!Open(from, p, radius, crowd) ||
                    !ground.Visible(p, ground.Height(p) + 0.70f, goal, ground.Height(goal) + 0.70f)) continue;
                path.Points[path.Count++] = p;
                return true;
            }
            return false;
        }

        // Two shoulders can close every eighth turn of the grid and leave
        // a clear step between them. Without it a pair at a busy door holds
        // everyone behind them for the rest of the day. Take the roomiest
        // of the finer headings and plan the walk again from there.
        bool StepBetween(Footpath path, Point from, float radius, ReadOnlySpan<Neighbour> crowd)
        {
            // Someone waiting at a distance costs no ground samples here.
            bool touching = false;
            foreach (var other in crowd) touching |= from.Distance(other.At) < other.Space + Extra;
            if (!touching) return false;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if ((dx != 0 || dz != 0) && Open(from, from + new Point(dx * .25f, dz * .25f), radius, crowd))
                    return false;
            float best = float.NegativeInfinity;
            Point step = default;
            for (int i = 0; i < 32; i++)
            {
                if (i % 4 == 0) continue;
                Point p = from + Point.Forward(i * MathF.PI / 16) * .5f;
                if (!Open(from, p, radius, crowd)) continue;
                float room = float.PositiveInfinity;
                foreach (var other in crowd) room = MathF.Min(room, p.Distance(other.At) - other.Space);
                if (room <= best) continue;
                best = room;
                step = p;
            }
            if (best == float.NegativeInfinity) return false;
            path.Points[path.Count++] = step;
            return true;
        }

        public float Metres(Point from, Point goal, float reach, float radius)
        {
            var key = (from, goal, reach, radius);
            if (distances.TryGetValue(key, out var known)) return known.Metres;
            float metres = Plan(forecast, from, goal, reach, radius, default, 0)
                ? Length(forecast, from) : float.PositiveInfinity;
            // Save bends only when the estimated walk needs them. A direct
            // step is cheap to test and the estimate still fits if we run
            // out of room. Reclaim both together.
            if (distances.Count >= Estimates) { distances.Clear(); used = 0; }
            int n = forecast.Count;
            if (n < 2 || n > bends.Length - used) n = 0;
            else Array.Copy(forecast.Points, 0, bends, used, n);
            distances.Add(key, (metres, used, n));
            used += n;
            return metres;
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

        // Rejoin the existing walk beyond the people in sight. A crowd at
        // the bridge should affect the next few metres, not cause a search
        // of both river banks every time somebody takes a step.
        bool Pass(Footpath path, Point from, float radius, ReadOnlySpan<Neighbour> crowd)
        {
            if (Neighbour.Clear(crowd, from, path.Points[path.Index], Extra)) return true;
            float length = 5;
            Point at = from;
            int tail = path.Index;
            while (tail < path.Count)
            {
                Point step = path.Points[tail] - at;
                float metres = step.Length;
                if (metres > length)
                {
                    at += step * (length / metres);
                    break;
                }
                at = path.Points[tail++];
                length -= metres;
            }
            forecast.Reset();
            if (!Search(forecast, from, at, 0, radius, crowd, 0.5f, 256) &&
                !RefinePass(forecast, from, at, 0, radius, crowd, path.Stalled))
                return false;
            int keep = path.Count - tail;
            if (forecast.Count + keep > path.Points.Length) return false;
            Array.Copy(path.Points, tail, path.Points, forecast.Count, keep);
            Array.Copy(forecast.Points, path.Points, forecast.Count);
            path.Index = 0;
            path.Count = forecast.Count + keep;
            return true;
        }

        // There can be space between the half-metre grid lines for two
        // people to pass. Keep the same clearance and detour budget on
        // the last few metres to a shelf as on a short bypass en route.
        bool RefinePass(Footpath path, Point from, Point goal, float reach, float radius,
                        ReadOnlySpan<Neighbour> crowd, int stalled, float maxWalk = float.PositiveInfinity) =>
            stalled >= Rules.Hz / 2 && Search(path, from, goal, reach, radius, crowd, 0.25f, LocalCells, maxWalk);

        // Before crossing open country to a distant goal, try the road the
        // walker is already standing on. Recheck every bend and the approach.
        bool AlongRoad(Footpath path, Point from, Point goal, float reach, float radius)
        {
            var road = island.Road;
            int join = -1;
            float closest = 1;
            for (int i = 0; i < road.Count; i++)
            {
                float gap = (road[i] - from).Squared;
                if (gap < closest) { closest = gap; join = i; }
            }
            if (join < 0) return false;
            int direction = join + 1 < road.Count && (join == 0 ||
                (road[join + 1] - road[join - 1]).Dot(goal - from) >= 0) ? 1 : -1;
            Point at = from;
            for (int i = join + direction; (uint)i < road.Count; i += direction)
            {
                Point next = road[i];
                if (path.Count + 1 >= path.Points.Length || !Open(at, next, radius, default)) break;
                path.Points[path.Count++] = next;
                Point end = Approach(next, goal, reach);
                if (Open(next, end, radius, default))
                {
                    path.Points[path.Count++] = end;
                    return true;
                }
                at = next;
            }
            path.Count = 0;
            return false;
        }

        public bool Plan(Footpath path, Point from, Point goal, float reach, float radius,
                         ReadOnlySpan<Neighbour> crowd, float pace)
        {
            float distance = from.Distance(goal);
            if (crowd.Length > 0 && distance > Near && path.Stalled < 3 * Rules.Hz)
            {
                if ((path.Waiting || !path.Goal.Equals(goal) || !ground.Clear(from, path.Points[path.Index], radius)) &&
                    !Plan(path, from, goal, reach, radius, default, 0)) return false;
                return Pass(path, from, radius, crowd);
            }
            path.Index = path.Count = 0;
            path.Goal = goal;
            // The mounted ground is fixed. With nobody nearby, neither pace
            // nor waiting time changes the route budget or the tested edges.
            if (crowd.IsEmpty && lastMiss is { } miss && miss.From.Equals(from) &&
                miss.Goal.Equals(goal) && miss.Reach == reach && miss.Radius == radius) return false;
            // A worker may have just measured this walk. Copy its turns
            // so passing a neighbour can change them on this path alone.
            if (crowd.IsEmpty && path != forecast &&
                distances.TryGetValue((from, goal, reach, radius), out var estimate))
            {
                if (estimate.Metres == float.PositiveInfinity) return false;
                if (estimate.Count > 0)
                {
                    Array.Copy(bends, estimate.First, path.Points, 0, estimate.Count);
                    path.Count = estimate.Count;
                    return true;
                }
            }
            Point end = Approach(from, goal, reach);
            if (Open(from, end, radius, crowd))
            {
                path.Points[path.Count++] = end;
                return true;
            }
            bool queue = false;
            foreach (var other in crowd)
            {
                float gap = goal.Distance(other.At);
                if (gap + reach < other.Space + Extra) return false;
                if (gap < reach + other.Space + Extra) queue = true;
            }
            if (queue && reach > 0.5f && SideStep(path, from, goal, reach, radius, crowd)) return true;
            if (reach < 0.15f && !ground.Clear(goal, goal, radius)) return false;
            if (path.Stalled >= 4 * Rules.Hz && StepBetween(path, from, radius, crowd)) return true;

            // Allow a short bypass immediately. For a longer diversion, compare
            // the extra walk with the distance lost waiting at this pace.
            float maxWalk = float.PositiveInfinity;
            if (crowd.Length > 0)
            {
                float clear = Metres(from, goal, reach, radius);
                maxWalk = MathF.Max(clear, distance) + MathF.Max(7, path.Stalled * Rules.Seconds * pace);
            }

            // A near neighbour can occupy the only opening for a few steps.
            // Exhaust the immediate approaches first and give traffic a
            // chance to clear before considering a much longer street detour.
            int budget = queue ? 192 : crowd.Length > 0 && path.Stalled < 2 * Rules.Hz ? 384 : Limit;
            // A visitor can stand beside this worker for several retries.
            // Recheck quick approaches and the detour allowance first. Only
            // remember a full search with the same stationary obstacles.
            bool stationary = budget == Limit && !crowd.IsEmpty && crowd.Length <= Rules.Crew;
            if (stationary)
            {
                foreach (var other in crowd)
                    if (other.Moving) { stationary = false; break; }
                if (stationary && path.StillBlocked(this, from, goal, reach, radius, maxWalk, crowd)) return false;
            }
            // A larger detour allowance changes a failed search only
            // when it admits a cell we skipped. Keep the nearest such
            // bound from every spacing tested for this approach.
            firstSkipped = float.PositiveInfinity;
            // A long detour around a creek must leave room in the frontier
            // for the other bank. Sweep the entire coarse edge at the same
            // quarter-metre resolution, then retry narrow lanes at 50 cm.
            int localBudget = 720 + (int)(36 * distance);
            int coarse = distance > 48 ? budget : Math.Min(budget, localBudget);
            float spacing = distance > 60 ? 1.5f : 1;
            bool routed = distance > 18 && Search(path, from, goal, reach, radius, crowd, spacing, coarse, maxWalk,
                                                 roadAfter: crowd.IsEmpty && distance > 48 ? localBudget : Limit)
                          || Search(path, from, goal, reach, radius, crowd, 0.5f, budget, maxWalk)
                          || coarse < budget && Search(path, from, goal, reach, radius, crowd, spacing, budget, maxWalk);
            // A ford can lie entirely between two half-metre rows. Before
            // taking a long way round on a short walk, try a bounded finer
            // search. Keep the original crossing if the ford is inundated.
            if (routed && crowd.IsEmpty && distance <= 18 && Length(path, from) > distance + 7)
            {
                crossing.Reset();
                if (Search(crossing, from, goal, reach, radius, default, .125f, 640, distance + 7) &&
                    Length(crossing, from) <= distance + 7)
                {
                    path.Count = crossing.Count;
                    Array.Copy(crossing.Points, path.Points, path.Count);
                }
            }
            if (!routed && distance <= Near && !crowd.IsEmpty)
                routed = RefinePass(path, from, goal, reach, radius, crowd, path.Stalled, maxWalk);
            if (!routed && crowd.IsEmpty) lastMiss = (from, goal, reach, radius);
            if (!routed && stationary)
                path.WaitAt(this, from, goal, reach, radius, maxWalk, firstSkipped, crowd);
            if (!routed || crowd.Length == 0 || Length(path, from) <= maxWalk) return routed;
            path.Index = path.Count = 0;
            return false;
        }

        const float LastStep = 1.3f;
        const int LocalCells = 640;

        // A queue can seal a small court while the bank outside is wide
        // open. Start at every possible last step of this same grid and
        // follow incoming edges. A worker can step out of an overlap even
        // when the opposite step would be blocked. Ignore cost and detour
        // limits here. Only an exhausted search can rule out the walk.
        bool CutOff(Point from, Point goal, float reach, float radius, ReadOnlySpan<Neighbour> crowd, float spacing)
        {
            byCell.Clear();
            size = count = 0;
            int cx = (int)((goal.X - from.X) / spacing), cz = (int)((goal.Z - from.Z) / spacing);
            // Include a cell on either side for the rounding of the centre.
            int half = 1 + (int)MathF.Ceiling((LastStep + reach) / spacing);
            for (int z = cz - half; z <= cz + half; z++)
            for (int x = cx - half; x <= cx + half; x++)
            {
                Point at = from + new Point(x * spacing, z * spacing);
                if (at.Distance(goal) >= LastStep + reach ||
                    !Open(at, Approach(at, goal, reach), radius, crowd)) continue;
                if (x == 0 && z == 0) return false;
                int id = Add(x, z, at);
                nodes[id].Slot = -1;
                heap[size++] = id;
            }
            // Reuse the frontier as a queue. For a larger area, leave
            // route choice and ordering entirely to the forward search.
            for (int head = 0; head < size; head++)
            {
                if (count >= LocalCells) return false;
                ref readonly Node here = ref nodes[heap[head]];
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int x = here.X + dx, z = here.Z + dz;
                    int id = Add(x, z, from + new Point(x * spacing, z * spacing));
                    ref Node prior = ref nodes[id];
                    if (prior.Slot == -1 || !Open(prior.Stance, here.Stance, radius, crowd)) continue;
                    if (x == 0 && z == 0) return false;
                    prior.Slot = -1;
                    heap[size++] = id;
                }
            }
            return true;
        }

        bool Search(Footpath path, Point from, Point goal, float reach, float radius, ReadOnlySpan<Neighbour> crowd,
                    float spacing, int budget, float maxWalk = float.PositiveInfinity, int roadAfter = Limit)
        {
            if (!crowd.IsEmpty && budget >= LocalCells && spacing >= .25f && reach <= 1 && from.Distance(goal) <= 18 &&
                CutOff(from, goal, reach, radius, crowd, spacing)) return false;
            byCell.Clear();
            size = count = 0;
            int start = Add(0, 0, from);
            nodes[start].Cost = 0;
            Promote(size++, start);
            while (size != 0 && count < budget)
            {
                // Let ordinary paths and short bypasses win. Once the local
                // street budget is exhausted, try the surveyed road once.
                // On failure keep searching from this same frontier.
                if (count >= roadAfter)
                {
                    roadAfter = Limit;
                    if (AlongRoad(path, from, goal, reach, radius)) return true;
                }
                int here = Pop();
                ref Node at = ref nodes[here];
                float remaining = at.At.Distance(goal);
                // Even a straight walk via this point would exceed the detour budget.
                if (maxWalk < float.PositiveInfinity)
                {
                    float bound = from.Distance(at.At) + remaining;
                    if (bound > maxWalk + reach)
                    {
                        firstSkipped = MathF.Min(firstSkipped, bound);
                        continue;
                    }
                }
                if (remaining < LastStep + reach)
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
                    float cost = at.Cost + distance * (1.09f - 0.09f * next.Wear)
                                 + 0.38f * MathF.Abs(next.Stance.Y - at.Stance.Y);
                    if (cost >= next.Cost || !Open(at.Stance, next.Stance, radius, crowd)) continue;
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
