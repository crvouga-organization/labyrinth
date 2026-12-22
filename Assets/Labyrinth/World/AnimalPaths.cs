using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.World
{
    internal static partial class FoodWeb
    {
        // One link back towards the resource. Length is a conservative
        // horizontal distance in centimetres, including the final bank step.
        struct Leg
        {
            internal int Next, Cm;
        }

        const int AxialCm = 100 * Step;
        static readonly int DiagonalCm = (int)MathF.Ceiling(AxialCm * MathF.Sqrt(2));
        static readonly int[] Steps = { 1, Side, -1, -Side, Side + 1, Side - 1, -Side - 1, 1 - Side };

        // Crabs keep their feet on the bed even when the tide is in.
        static int Level(in Patch ground, Passage mode) =>
            mode == Passage.Crawl ? ground.Bed : ground.Bed + ground.Depth;

        sealed class Network
        {
            internal readonly byte[] Links = new byte[Count];
            internal readonly Leg[] Drink = new Leg[Count];
        }

        // A graph belongs to one measured surface. All territories share it.
        // Between surfaces only unchanged links can survive. A new spring
        // can change the shortest drink even on the far side of the island.
        sealed class Paths
        {
            Patch[] ground;
            CancellationToken token;
            Dictionary<Passage, Network> networks = new Dictionary<Passage, Network>();
            Dictionary<Passage, Network> previous = new Dictionary<Passage, Network>();
            readonly bool[] changed = new bool[Count];
            // Every sample can wait more than once. The ring grows on demand
            // and keeps the arrival order of the nodes.
            int[] open = new int[4096];
            int first, waiting;
            readonly byte[] onward = new byte[Count];
            internal readonly Leg[] Feed = new Leg[Count];
            readonly int[] range = new int[Count];
            int visited;
            internal ReadOnlySpan<int> Range => range.AsSpan(0, visited);

            internal void Prepare(Patch[] next, CancellationToken token)
            {
                (previous, networks) = (networks, previous);
                networks.Clear();
                waiting = 0;
                this.token = token;
                if (previous.Count != 0)
                {
                    // An axial step reads two endpoints. A diagonal also
                    // needs the other corners of its square. These are
                    // all within one step. The outer ring never opens.
                    Array.Clear(changed, 0, Count);
                    for (int i = Side + 1; i < Count - Side - 1; i++)
                    {
                        if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                        ref readonly Patch a = ref ground[i];
                        ref readonly Patch b = ref next[i];
                        if (a.Pass == b.Pass && a.Bed == b.Bed && a.Depth == b.Depth) continue;
                        changed[i] = true;
                        foreach (int step in Steps) changed[i + step] = true;
                    }
                }
                ground = next;
            }

            static bool StepAllowed(in Patch a, in Patch b, Passage mode)
            {
                if ((b.Pass & mode) == 0) return false;
                if (mode == Passage.Wing) return true;
                int rise = Level(b, mode) - Level(a, mode);
                return Scalar.Abs(rise) <= (mode == Passage.Sea || mode == Passage.Stream ? 80 : 240);
            }

            internal Network Access(Passage mode)
            {
                if (networks.TryGetValue(mode, out var net)) return net;
                bool reuse = previous.TryGetValue(mode, out net);
                if (reuse) Array.Clear(net.Drink, 0, Count);
                else net = new Network();

                for (int i = 0; i < Count; i++)
                {
                    if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                    ref readonly Patch a = ref ground[i];
                    if ((a.Pass & mode) == 0)
                    {
                        net.Links[i] = 0;
                        continue;
                    }
                    if (!reuse || changed[i])
                    {
                        int links = 0;
                        for (int d = 0; d < 4; d++)
                            if (StepAllowed(a, ground[i + Steps[d]], mode)) links |= 1 << d;
                        net.Links[i] = (byte)links;
                    }

                    // Sea fish live in the sea. Every other movement graph
                    // needs an actual inland source or an accessible bank.
                    if (a.Fresh || mode == Passage.Sea)
                    {
                        net.Drink[i].Next = i;
                        // Every swimming node already has water.
                        if (mode != Passage.Sea && mode != Passage.Stream) Start(i);
                    }
                    else if (mode == Passage.Foot)
                    {
                        for (int d = 0; d < 4; d++)
                        {
                            int j = i + Steps[d];
                            ref readonly Patch b = ref ground[j];
                            if (!b.Fresh || b.Depth == 0 || Scalar.Abs(a.Bed - b.Bed) > 240) continue;
                            net.Drink[i] = new Leg { Next = j, Cm = AxialCm };
                            Start(i);
                            break;
                        }
                    }
                }
                // All four sides of the square must be usable. The diagonal
                // cannot squeeze through touching wall corners or cut a pool.
                for (int i = Side + 1; i < Count - Side; i++)
                {
                    int links = net.Links[i];
                    if (links == 0 || (reuse && !changed[i])) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int e = (d + 1) & 3;
                        if ((links & (1 << d)) == 0 || (links & (1 << e)) == 0 ||
                            (net.Links[i + Steps[d]] & (1 << e)) == 0 ||
                            (net.Links[i + Steps[e]] & (1 << d)) == 0) continue;
                        if (mode != Passage.Wing)
                        {
                            ref readonly Patch a = ref ground[i];
                            ref readonly Patch b = ref ground[i + Steps[d + 4]];
                            int rise = Level(b, mode) - Level(a, mode);
                            if (Scalar.Abs(rise) > (mode == Passage.Sea || mode == Passage.Stream ? 113 : 339))
                                continue;
                        }
                        links |= 1 << (d + 4);
                    }
                    net.Links[i] = (byte)links;
                }
                Expand(net.Links, net.Drink, int.MaxValue);
                networks.Add(mode, net);
                return net;
            }

            // Stop at the first sample that already rules this station out.
            // Travel is symmetric, so a stronger station found in range also
            // finds every weaker one. Returns false for such a station.
            internal bool Forage(Network net, int source, int metres, int[] value, byte[] claimed, byte species)
            {
                foreach (int cell in Range) Feed[cell] = default;
                visited = 0;
                Feed[source].Next = source;
                range[visited++] = source;
                if (claimed[source] == species) return false;
                Start(source);
                return Expand(net.Links, Feed, metres * 100, value, claimed, species, source);
            }

            void Start(int source)
            {
                onward[source] = byte.MaxValue;
                if (waiting == open.Length) Grow();
                open[(first + waiting++) & (open.Length - 1)] = source;
            }

            void Grow()
            {
                var wider = new int[open.Length * 2];
                int head = open.Length - first;
                Array.Copy(open, first, wider, 0, head);
                Array.Copy(open, 0, wider, head, first);
                open = wider;
                first = 0;
            }

            // Even the longest direct step costs less than two axial
            // steps. The previous expansion already offered every such
            // destination, for both food and water. Keep turns around a
            // blocked diagonal and preserve order on equal-cost paths.
            static readonly byte[] Forward = ForwardLinks();
            static readonly byte[] Direction = FirstLink();

            // Index of the lowest set bit. Visiting only present edges
            // still gives the original order, axial before diagonal.
            static byte[] FirstLink()
            {
                var first = new byte[256];
                for (int mask = 2; mask < first.Length; mask += 2)
                    first[mask] = (byte)(1 + first[mask >> 1]);
                return first;
            }

            static byte[] ForwardLinks()
            {
                var next = new byte[256 * 8];
                for (int first = 0; first < 8; first++)
                for (int turn = 0; turn < 8; turn++)
                {
                    int offset = Steps[first] + Steps[turn];
                    if (offset == 0) continue;
                    int direct = Array.IndexOf(Steps, offset);
                    for (int links = 0; links < 256; links++)
                        if (direct < 0 || (links & (1 << direct)) == 0)
                            next[links * 8 + first] |= (byte)(1 << turn);
                }
                return next;
            }

            // A shorter arrival can reopen a node. No Euclidean shortcut
            // across an impassable edge, in either direction.
            bool Expand(byte[] links, Leg[] to, int limit, int[] value = null, byte[] claimed = null,
                        byte species = 0, int source = 0)
            {
                bool feeding = value != null;
                int strength = feeding ? value[source] : 0;
                int checkedCells = 0;
                byte[] onward = this.onward, forward = Forward, direction = Direction;
                int[] steps = Steps, open = this.open;
                int diagonal = DiagonalCm, wrap = open.Length - 1;
                while (waiting > 0)
                {
                    if ((++checkedCells & 4095) == 0) token.ThrowIfCancellationRequested();
                    int i = open[first];
                    first = (first + 1) & wrap;
                    waiting--;
                    int length = to[i].Cm;
                    if (length + AxialCm > limit) continue;
                    int all = links[i], mask = all & onward[i];
                    if (length + diagonal > limit) mask &= 15;
                    for (; mask != 0; mask &= mask - 1)
                    {
                        int d = direction[mask];
                        int j = i + steps[d];
                        int cost = length + (d < 4 ? AxialCm : diagonal);
                        ref Leg prior = ref to[j];
                        if (prior.Next != 0)
                        {
                            if (prior.Cm <= cost) continue;
                        }
                        else if (feeding)
                        {
                            range[visited++] = j;
                            int rival = value[j];
                            if (rival != 0 && (rival > strength || (rival == strength && j < source) ||
                                               claimed[j] == species))
                            {
                                // The next search clears every listed sample.
                                waiting = 0;
                                return false;
                            }
                        }
                        onward[j] = forward[all * 8 + d];
                        prior.Next = i;
                        prior.Cm = cost;
                        if (waiting > wrap)
                        {
                            Grow();
                            open = this.open;
                            wrap = open.Length - 1;
                        }
                        open[(first + waiting++) & wrap] = j;
                    }
                }
                return true;
            }
        }

        sealed partial class Communities
        {
            void Record(in AnimalSpecies animal, in Colony colony, Passage mode, Network net, int parent)
            {
                int home = colony.Cell;
                ref readonly Patch g = ref ground[home];
                int first = colony.Food != home ? paths.Feed[home].Next : net.Drink[home].Next;
                Point facing = first != home ? (At(first) - colony.Root).Unit : new Point(0, 1);
                var site = new SiteRecord
                {
                    Kind = Feature.Colony, Subtype = animal.Id, At = colony.Root,
                    Source = home, Parent = parent, From = parent == 0 ? origin : Epoch.Plants,
                    Why = colony.Home == Refuge.Nest || colony.Home == Refuge.Hive ? Cause.Nesting : Cause.Shelter,
                    Direction = facing, Y = parent == 0 ? g.Bed * .01f : plants.Sites[parent - 1].Y,
                    Radius = Scalar.Max(.04f, .65f * animal.Length),
                    Height = Scalar.Max(.04f, .45f * animal.Length)
                };
                sites.Add(site);
                int index = sites.Count; // one-based site, distinct from the colony number
                Cause food = colony.Prey != 0 ? Cause.Hunting :
                    animal.Activity == Behaviour.Pollinate ? Cause.Nectar : Cause.Forage;
                Trace(paths.Feed, index, colony, animal, mode, 1, colony.Food, food, facing);
                Trace(net.Drink, index, colony, animal, mode, 2, colony.Water, Cause.Water, facing);
            }

            // Keep every actual turn. Intervening collinear samples still
            // receive the wear of the outward trip and its return.
            void Trace(Leg[] route, int index, in Colony colony, in AnimalSpecies animal,
                Passage mode, byte kind, int source, Cause why, Point facing)
            {
                int traffic = mode == Passage.Foot || mode == Passage.Shore || mode == Passage.Crawl ?
                    (int)MathF.Round(2 * colony.Population * animal.Length * animal.Length) : 0;
                if (!colony.Root.Equals(At(colony.Cell)))
                {
                    sites.Add(new SiteRecord
                    {
                        Kind = Feature.Trail, Subtype = kind, Source = source, Why = why, From = origin,
                        Parent = index, At = colony.Root, Y = sites[index - 1].Y,
                        Direction = (At(colony.Cell) - colony.Root).Unit,
                        Radius = .5f * animal.Length, Height = animal.Length
                    });
                }
                int last = -1;
                for (int i = colony.Cell; ; )
                {
                    ref readonly Patch g = ref ground[i];
                    if (traffic > 0 && g.Depth == 0 && source != colony.Cell)
                        cells[i].Trail = (byte)Scalar.Min(255, cells[i].Trail + traffic);

                    bool end = i == source;
                    int next = end ? i : route[i].Next;
                    if (last < 0 || end || i - last != next - i)
                    {
                        Point at = At(i);
                        float y = .01f * Level(g, mode);
                        if (end && last >= 0 && mode == Passage.Foot && g.Depth > 0)
                        {
                            // Intersect the bed and water planes on this
                            // cardinal edge. The wet cell remains the source.
                            LandCell bank = land[last];
                            float dry = bank.BedCm - bank.WaterCm;
                            float t = dry / (dry + g.Depth);
                            at = At(last) + (at - At(last)) * t;
                            y = .01f * (bank.BedCm + t * (g.Bed - bank.BedCm));
                        }
                        if (!end) facing = (At(next) - at).Unit;
                        sites.Add(new SiteRecord
                        {
                            Kind = Feature.Trail, Subtype = kind, Source = source, Why = why, From = origin,
                            Parent = index, At = at, Y = y, Direction = facing, Radius = .5f * animal.Length,
                            Height = animal.Length
                        });
                    }
                    if (end) return;
                    last = i;
                    i = next;
                }
            }
        }
    }
}
