using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Unbuilt land, in 8 m survey bays. Band 1 is the most distant. This
    // capacity inventory never controls a live lock or implies five puzzles.
    public readonly struct Bay
    {
        internal readonly int Index;
        public readonly byte Band, Clearance;
        public readonly ushort Distance;
        public Point Geographic => Reservation.Center(Index);
        internal Bay(int index, byte band, byte clearance, ushort distance)
        {
            Index = index; Band = band; Clearance = clearance; Distance = distance;
        }
    }

    public readonly struct Capacity
    {
        public readonly int Count, Connected, Courts, Branches, Depth;
        public readonly float Relief, Crossing;
        internal Capacity(int count, int connected, int courts, int branches, int depth, float relief, float crossing)
        {
            Count = count; Connected = connected; Courts = courts; Branches = branches;
            Depth = depth; Relief = relief; Crossing = crossing;
        }
    }

    internal sealed class Reservation
    {
        internal const int Side = Terrain.Half, Pitch = Terrain.Step * 2, Total = Side * Side;
        internal const int Required = 1200, Limit = 1800;
        static readonly int[] Around = { 1, Side, -1, -Side };
        internal readonly Point Origin;
        internal readonly Bay[] Bays;
        internal readonly Capacity[] Bands;
        internal readonly int Depth;
        internal readonly float Join;
        readonly byte[] mask = new byte[Total];

        internal static Point Center(int i) => new Point((i % Side) * Pitch - Terrain.Extent + 4,
                                                         (i / Side) * Pitch - Terrain.Extent + 4);
        internal bool Contains(Point p)
        {
            if (!Terrain.Inside(p)) return false;
            return mask[(int)((p.Z + Terrain.Extent) / Pitch) * Side + (int)((p.X + Terrain.Extent) / Pitch)] != 0;
        }

        internal Reservation(Terrain land, Point origin, Bay[] bays)
        {
            Origin = origin;
            Bays = bays;
            foreach (Bay bay in bays)
            {
                mask[bay.Index] = bay.Band;
                Depth = Scalar.Max(Depth, bay.Distance);
            }
            Bands = Measure(land, out Join);
        }

        // Measure how much dry ground can follow two separate loaded
        // crossings of every band. A narrow fringe only limits a journey
        // that has to pass through it. Room outside the allocation is excluded.
        byte[] Access()
        {
            var clear = new byte[Total];
            var queue = new int[Bays.Length];
            int tail = 0;
            foreach (Bay bay in Bays)
            {
                int at = bay.Index;
                bool edge = false;
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                    edge |= mask[at + z * Side + x] == 0;
                if (edge) queue[tail++] = at;
                clear[at] = edge ? (byte)1 : byte.MaxValue;
            }
            for (int j = 0; j < tail; j++)
            {
                int at = queue[j];
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    int n = at + z * Side + x;
                    if (clear[n] != byte.MaxValue) continue;
                    clear[n] = (byte)(clear[at] + 1);
                    queue[tail++] = n;
                }
            }

            // Greatest minimum clearance from the heart, in eight-metre bays.
            int heart = Bays[0].Index;
            var reach = new byte[Total];
            reach[heart] = clear[heart];
            var fronts = new Queue<int>[reach[heart] + 1];
            for (int k = 1; k < fronts.Length; k++) fronts[k] = new Queue<int>();
            fronts[reach[heart]].Enqueue(heart);
            for (int width = reach[heart]; width > 0; width--)
            while (fronts[width].Count > 0)
            {
                int at = fronts[width].Dequeue();
                foreach (int step in Around)
                {
                    int n = at + step;
                    if (clear[n] == 0 || reach[n] != 0) continue;
                    reach[n] = Math.Min(reach[at], clear[n]);
                    fronts[reach[n]].Enqueue(n);
                }
            }
            return reach;
        }

        internal static Reservation Find(Terrain land, CancellationToken token)
        {
            // Distance to a failed footprint in the eight-neighbour metric.
            // Expand only from full 3 x 3 interiors. Their usable shoulders
            // count, but a line of single bays can never connect two lobes.
            var clear = new byte[Total];
            var queue = new int[Total];
            int tail = 0;
            for (int i = 0; i < Total; i++)
            {
                if (Usable(land, i)) clear[i] = 255;
                else queue[tail++] = i;
            }
            for (int j = 0; j < tail; j++)
            {
                int at = queue[j];
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    int n = at + z * Side + x;
                    if ((uint)n >= Total || clear[n] != 255) continue;
                    clear[n] = (byte)(clear[at] + 1);
                    queue[tail++] = n;
                }
            }
            // Keep the old order of the twenty separated candidates. Use
            // the bay index to break equal scores on all runtimes.
            var sites = new List<(int Rank, int Index)>();
            for (int i = 0; i < Total; ++i)
            {
                if (clear[i] < 6) continue;
                int score = clear[i] * 900 + land.Cells[Terrain.Index(Center(i))].Bed;
                sites.Add((-score, i));
            }
            token.ThrowIfCancellationRequested();
            if (sites.Count == 0) return null;
            sites.Sort();
            var nearby = new bool[Total];
            var search = new Search(queue);
            var tried = new HashSet<int>();
            foreach (var site in sites)
            {
                int at = site.Index;
                if (nearby[at]) continue;
                token.ThrowIfCancellationRequested();
                var result = Grow(land, at, clear, search);
                if (result != null) return result;
                tried.Add(at);
                if (tried.Count == 20) break;
                for (int z = -5; z <= 5; z++)
                for (int x = -5; x <= 5; x++) nearby[at + z * Side + x] = true;
            }

            // A nearby heart can still reach two separate crossings when
            // its neighbour could not. Only revisit these origins after the
            // final resurvey failed, leaving all previous successes intact.
            if (land.Scale != Surveyor.LastScale) return null;
            foreach (var site in sites)
            {
                if (tried.Contains(site.Index)) continue;
                token.ThrowIfCancellationRequested();
                var result = Grow(land, site.Index, clear, search);
                if (result != null) return result;
            }
            return null;
        }

        // Every candidate starts from a fresh frontier. Reuse the distance
        // transform's queue and the route arrays across rejected candidates.
        sealed class Search
        {
            internal readonly int[] Travel;
            internal readonly ushort[] Metres = new ushort[Total];
            internal readonly int[] Picked = new int[Limit];
            internal readonly Frontier Open = new Frontier(Total);

            internal Search(int[] queue) => Travel = queue;
        }

        internal static bool Usable(Terrain land, int index)
        {
            int start = Terrain.Index(Center(index)) - Terrain.Size - 1;
            for (int z = 0; z <= 2; z++)
            for (int x = 0; x <= 2; x++)
            {
                int i = start + z * Terrain.Size + x;
                var v = land.Cells[i];
                if (v.Bed < Terrain.Tide + 35 || v.Wet ||
                    (x != 0 && Scalar.Abs(v.Bed - land.Cells[i - 1].Bed) > 192) ||
                    (z != 0 && Scalar.Abs(v.Bed - land.Cells[i - Terrain.Size].Bed) > 192)) return false;
            }
            return true;
        }

        static Reservation Grow(Terrain land, int origin, byte[] clearance, Search search)
        {
            var travel = search.Travel;
            var metres = search.Metres;
            var picked = search.Picked;
            var open = search.Open;
            open.Clear();
            metres[origin] = 0;
            Array.Fill(travel, int.MaxValue);
            travel[origin] = 0;
            open.Offer(origin, 0);
            int count = 0;
            Point heart = Center(origin);
            while (open.Count != 0 && count < Limit)
            {
                int i = open.Take();
                picked[count++] = i;
                if (clearance[i] < 2) continue;
                var height = land.Cells[Terrain.Index(Center(i))].Bed;
                foreach (int step in Around)
                {
                    int n = i + step;
                    if (clearance[n] == 0 || (Center(n) - heart).Squared > 230 * 230) continue;
                    int rise = Scalar.Abs(height - land.Cells[Terrain.Index(Center(n))].Bed);
                    int cost = travel[i] + Pitch * 100 + rise + rise * rise / 210;
                    if (cost >= travel[n]) continue;
                    travel[n] = cost;
                    metres[n] = (ushort)(metres[i] + Pitch);
                    open.Offer(n, cost);
                }
            }
            if (count < Required) return null;
            var bays = new Bay[count];
            for (int j = 0; j < count; j++)
            {
                int at = picked[j];
                // Slightly deeper outer bands accommodate two adjacent courts.
                int fraction = j * 100 / count;
                byte band = (byte)(fraction < 13 ? 5 : fraction < 30 ? 4 :
                                   fraction < 50 ? 3 : fraction < 74 ? 2 : 1);
                bays[j] = new Bay(at, band, clearance[at], metres[at]);
            }
            var region = new Reservation(land, heart, bays);
            foreach (var band in region.Bands)
                if (band.Connected < 60 || band.Courts < 2 || band.Depth < 80 ||
                    band.Branches < 12 || band.Crossing < 24) return null;
            return region;
        }

        // A court consumes a whole 3 x 3 footprint. Count only the largest
        // connected part of each band and cuts to its actual neighbour.
        Capacity[] Measure(Terrain land, out float join)
        {
            var largest = new int[5];
            var counts = new int[5];
            var part = new int[Total];
            var queue = new int[Bays.Length];
            var sizes = new int[Bays.Length + 1];
            int next = 0;
            foreach (Bay bay in Bays)
            {
                int band = bay.Band - 1;
                counts[band]++;
                if (part[bay.Index] != 0) continue;
                part[bay.Index] = ++next;
                queue[0] = bay.Index;
                int tail = 1;
                for (int j = 0; j < tail; j++)
                foreach (int d in Around)
                {
                    int n = queue[j] + d;
                    if (mask[n] != bay.Band || part[n] != 0) continue;
                    part[n] = next;
                    queue[tail++] = n;
                }
                sizes[next] = tail;
                if (tail > sizes[largest[band]]) largest[band] = next;
            }

            var result = new Capacity[5];
            var access = Access();
            int narrowest = access[Bays[0].Index];
            var taken = new bool[Total];
            var walked = new int[Total];
            for (int b = 0; b < 5; b++)
            {
                int courts = 0, branches = 0, high = int.MinValue, low = int.MaxValue;
                var crossings = new List<(Point At, int Room)>();
                int pair = 0;
                float separation = 0;
                int start = -1;
                for (int i = Side + 1; i < Total - Side - 1; i++)
                {
                    if (part[i] != largest[b]) continue;
                    int neighbors = 0;
                    start = i;
                    int y = land.Cells[Terrain.Index(Center(i))].Bed;
                    high = Scalar.Max(high, y);
                    low = Scalar.Min(low, y);
                    foreach (int d in Around)
                    {
                        if (part[i + d] == largest[b]) neighbors++;
                        if (part[i + d] != largest[b == 4 ? 3 : b + 1]) continue;
                        Point p = (Center(i) + Center(i + d)) * 0.5f;
                        int room = Scalar.Min(access[i], access[i + d]);
                        foreach (var other in crossings)
                        {
                            float apart = (other.At - p).Squared;
                            separation = Scalar.Max(separation, apart);
                            if (apart >= 24 * 24) pair = Scalar.Max(pair, Scalar.Min(room, other.Room));
                        }
                        crossings.Add((p, room));
                    }
                    if (neighbors >= 3) branches++;
                    if (neighbors < 4) continue;
                    bool free = true;
                    for (int z = -1; z <= 1; z++)
                    for (int x = -1; x <= 1; x++)
                    {
                        int n = i + z * Side + x;
                        free &= part[n] == largest[b] && !taken[n];
                    }
                    if (!free) continue;
                    courts++;
                    for (int z = -1; z <= 1; z++)
                    for (int x = -1; x <= 1; x++) taken[i + z * Side + x] = true;
                }
                int depth = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    Array.Fill(walked, -1);
                    queue[0] = start;
                    int tail = 1;
                    walked[start] = 0;
                    for (int j = 0; j < tail; j++)
                    foreach (int d in Around)
                    {
                        int n = queue[j] + d;
                        if (part[n] != largest[b] || walked[n] != -1) continue;
                        walked[n] = walked[queue[j]] + Pitch;
                        queue[tail++] = n;
                    }
                    start = queue[tail - 1];
                    depth = walked[start];
                }
                narrowest = Scalar.Min(narrowest, pair);
                result[b] = new Capacity(counts[b], sizes[largest[b]], courts, branches, depth,
                                         (high - low) / 100f, MathF.Sqrt(separation));
            }
            join = Scalar.Max(0, (2 * narrowest - 1) * Pitch - 1.6f);
            return result;
        }
    }
}
