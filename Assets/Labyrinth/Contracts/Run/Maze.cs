using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    public enum Ring : byte { None, Hedge, Stone, Heart }

    // One twelve-metre bay of the raised maze. Gaps follow the walls that were
    // actually built. Links are the gaps that can be walked through.
    public readonly struct MazeBay
    {
        public readonly Point At;
        public readonly float Y;
        public readonly Ring Ring;
        public readonly byte Links, Gates, Gaps; // four compass bits, +X +Z -X -Z
        public readonly short Depth;       // bays walked from the entrance
        public MazeBay(Point at, float y, Ring ring, byte links, byte gates, byte gaps, short depth)
        {
            At = at; Y = y; Ring = ring; Links = links; Gates = gates; Gaps = gaps; Depth = depth;
        }
        public int Exits => (Links & 1) + (Links >> 1 & 1) + (Links >> 2 & 1) + (Links >> 3 & 1);
    }

    // A read-only index of the recorded courts. The survey writes no solution
    // into the chart. This reads the same stone the crew has to walk round.
    public sealed class Maze
    {
        public const float Pitch = Stonework.Bay;
        // Saved twelve-metre crossings, from the sluice to the entrance.
        public const int MinimumSaving = 8;
        // Metres of rise per metre of approach. Keep a little margin
        // below WalkingRise's instantaneous 0.65 on the sampled grid.
        public const float LaneGrade = .61f;
        // The keeper's cistern lies across its own court. A sailor can swim
        // it. Nothing else can, and no way in or out may depend on it.
        public const float Wade = .4f;
        public static readonly Point[] Ways = { new Point(1, 0), new Point(0, 1), new Point(-1, 0), new Point(0, -1) };
        static readonly ConditionalWeakTable<IIsland, Maze> charts = new ConditionalWeakTable<IIsland, Maze>();
        static readonly ConditionalWeakTable<IIsland, Maze>.CreateValueCallback mount = island => new Maze(island);
        readonly Dictionary<long, int> index = new Dictionary<long, int>();
        readonly MazeBay[] bays;

        public IReadOnlyList<MazeBay> Bays { get; }
        public GateLanding Landing { get; }
        public int Entry { get; }  // first bay inside the entrance
        public int Gate { get; }   // inner bay past the weight lock
        public int Heart { get; }  // the bay holding the chest
        public static bool Raised(IIsland island) => island is ILayeredIsland { Atlas: { Ancients: { } } };
        public static Maze For(IIsland island) => Raised(island) ? charts.GetValue(island, mount) : null;

        static long Key(Point p) => ((long)(int)MathF.Round(p.X / Pitch) << 32) ^ (uint)(int)MathF.Round(p.Z / Pitch);
        public int Find(Point p) => index.TryGetValue(Key(p), out int i) ? i : -1;
        public int Beside(int bay, int way) => Find(bays[bay].At + Ways[way] * Pitch);
        public bool Open(int bay, int way) => (bays[bay].Links & 1 << way) != 0;
        public bool Contains(Point p) => Find(p) >= 0;

        Maze(IIsland island)
        {
            var layered = (ILayeredIsland)island;
            var places = new List<(Point At, Ring Ring)>();
            foreach (var site in layered.Atlas.Ancients.Sites)
            {
                if (site.Kind != Feature.Court && site.Kind != Feature.Gallery && site.Kind != Feature.Terrace) continue;
                if (site.Subtype < 1 || site.Subtype > 3) continue;
                Point p = layered.Frame.ToWorld(site.At);
                p = new Point(MathF.Round(p.X / Pitch), MathF.Round(p.Z / Pitch)) * Pitch;
                if (index.ContainsKey(Key(p))) continue;
                index.Add(Key(p), places.Count);
                places.Add((p, (Ring)site.Subtype));
            }
            int n = places.Count;
            var links = new byte[n];
            var gates = new byte[n];
            var gaps = new byte[n];
            var flooded = new bool[n];
            for (int i = 0; i < n; i++) flooded[i] = island.Sample(places[i].At).Depth > Wade;
            Landing = island.EntranceLanding();
            var works = island.Works;
            var doors = new[] { works.Entrance, works.Lock, works.Shortcut, works.Sluice };
            var walls = new Dictionary<long, bool>();
            foreach (var wall in island.Walls)
                for (int i = 0; i < n; i++)
                for (int d = 0; d < 4; d++)
                {
                    // A solid course crossing the middle of the shared edge.
                    Point edge = places[i].At + Ways[d] * (Pitch * .5f);
                    if (wall.Contains(edge, .05f)) links[i] |= (byte)(1 << d);
                }
            for (int i = 0; i < n; i++)
            {
                byte open = 0;
                for (int d = 0; d < 4; d++)
                {
                    Point edge = places[i].At + Ways[d] * (Pitch * .5f);
                    foreach (var door in doors)
                        if (door.Center.Distance(edge) < 1) gates[i] |= (byte)(1 << d);
                    bool blocked = (links[i] & 1 << d) != 0;
                    int next = Find(places[i].At + Ways[d] * Pitch);
                    if (blocked || next < 0) continue;
                    gaps[i] |= (byte)(1 << d);
                    if (!flooded[i] && !flooded[next]) open |= (byte)(1 << d);
                }
                links[i] = open;
            }
            var depth = new short[n];
            Array.Fill(depth, (short)-1);
            Entry = Inside(works.Entrance, places);
            Gate = Inside(works.Lock, places);
            Heart = Find(works.Chest);
            var queue = new Queue<int>();
            if (Entry >= 0) { depth[Entry] = 0; queue.Enqueue(Entry); }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    if ((links[i] & 1 << d) == 0) continue;
                    int to = Find(places[i].At + Ways[d] * Pitch);
                    if (depth[to] >= 0) continue;
                    depth[to] = (short)(depth[i] + 1);
                    queue.Enqueue(to);
                }
            }
            bays = new MazeBay[n];
            for (int i = 0; i < n; i++)
                bays[i] = new MazeBay(places[i].At, island.Sample(places[i].At).Y, places[i].Ring, links[i], gates[i], gaps[i], depth[i]);
            Bays = Array.AsReadOnly(bays);
        }

        int Inside(Portal door, List<(Point At, Ring Ring)> places)
        {
            int a = Find(door.Center + door.Outward * (Pitch * .5f));
            int b = Find(door.Center - door.Outward * (Pitch * .5f));
            return a < 0 ? b : b < 0 ? a : places[a].Ring >= places[b].Ring ? a : b;
        }
    }
}
