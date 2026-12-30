using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // How a tree is built. Several species of the survey can share a build.
    public enum Timber : byte { Oak, Beech, Alder, Pine, Fir, Holm, Palm, Snag, Count }

    // One tree. The bole is what a person bumps into, the crown is only seen.
    public readonly struct Trunk
    {
        public readonly Point At;
        public readonly float Height, Radius, Crown;   // metres
        public readonly Timber Kind;
        public readonly byte Species;                  // page of the field guide
        public readonly byte Turn, Draw, Closed;       // bearing, a free draw, how tightly others stand around
        public readonly bool Young, Surveyed;
        public Trunk(Point at, float height, float radius, float crown, Timber kind, byte species,
                     byte turn, byte draw, byte closed, bool young, bool surveyed)
        {
            At = at; Height = height; Radius = radius; Crown = crown; Kind = kind; Species = species;
            Turn = turn; Draw = draw; Closed = closed; Young = young; Surveyed = surveyed;
        }
        internal Trunk Among(byte closed) =>
            new Trunk(At, Height, Radius, Crown, Kind, Species, Turn, Draw, closed, Young, Surveyed);
    }

    // Every tree of an island. The surveyed stems stand where they always
    // did. The rest are worked out from the same soil, water, wind and slope
    // on every host, so nothing about them is sent or saved. What decides
    // whether a tree stands is whole numbers only: centimetres on the survey
    // grid and bytes of the chart.
    public sealed partial class Woods
    {
        const int Side = SurveyGrid.Side, Span = SurveyGrid.Span, Bin = 8;
        static readonly ConditionalWeakTable<IIsland, Woods> charts = new ConditionalWeakTable<IIsland, Woods>();
        static readonly ConditionalWeakTable<IIsland, Woods>.CreateValueCallback mount = island =>
        {
            foreach (var woods in Grow(island))
                if (woods != null) return woods;
            throw new InvalidOperationException("Incomplete stand");
        };
        public static Woods For(IIsland island) => charts.GetValue(island, mount);

        // The first patch of terrain needs the full canopy. Let a browser
        // fit it in parts. A cancelled survey leaves no partial stand behind,
        // and a synchronous visitor can finish its own survey in the meantime.
        public static IEnumerable<object> Steps(IIsland island)
        {
            if (charts.TryGetValue(island, out _)) yield break;
            foreach (var woods in Grow(island))
            {
                if (woods == null) yield return null;
                else Publish(island, woods);
            }
        }

        static void Publish(IIsland island, Woods woods) => charts.GetValue(island, _ => woods);

        // Only the stems the chart lists, as runs of the first edition had them.
        public static Woods Old(IIsland island) => For(island).Without(t => !t.Surveyed);

        readonly Trunk[] trunks;
        // Trunks by eight metre square, in one list.
        readonly int[] first, listed;
        readonly int left, low, wide, deep;
        public IReadOnlyList<Trunk> Trunks { get; }
        // Regional surveys record the crown separately from the height.
        // The first charts used a single scale for the whole tree.
        public bool RegionalFlora { get; }
        public bool StandHistory { get; }
        public int Count => trunks.Length;
        public ref readonly Trunk this[int i] => ref trunks[i];

        Woods(Trunk[] all, bool regionalFlora, bool standHistory)
        {
            RegionalFlora = regionalFlora;
            StandHistory = standHistory;
            trunks = all;
            Trunks = Array.AsReadOnly(all);
            float x0 = 0, z0 = 0, x1 = 0, z1 = 0;
            for (int i = 0; i < all.Length; i++)
            {
                Point p = all[i].At;
                if (i == 0) { x0 = x1 = p.X; z0 = z1 = p.Z; }
                x0 = MathF.Min(x0, p.X); z0 = MathF.Min(z0, p.Z);
                x1 = MathF.Max(x1, p.X); z1 = MathF.Max(z1, p.Z);
            }
            left = Square(x0); low = Square(z0);
            wide = Square(x1) - left + 1; deep = Square(z1) - low + 1;
            first = new int[wide * deep + 1];
            foreach (var t in all) first[Slot(t.At) + 1]++;
            for (int i = 1; i < first.Length; i++) first[i] += first[i - 1];
            listed = new int[all.Length];
            var filled = new int[first.Length];
            for (int i = 0; i < all.Length; i++)
            {
                int slot = Slot(all[i].At);
                listed[first[slot] + filled[slot]++] = i;
            }
        }

        static int Square(float v) => (int)MathF.Floor(v / Bin);
        int Slot(Point p) => (Square(p.Z) - low) * wide + Square(p.X) - left;

        // Visit the trunks whose root lies in the box. Stops when told to.
        public ref struct Walk
        {
            readonly Woods woods;
            readonly int x0, x1, z1;
            int z, at, end;
            internal Walk(Woods woods, Point a, Point b, float reach)
            {
                this.woods = woods;
                x0 = Math.Max(0, Square(MathF.Min(a.X, b.X) - reach) - woods.left);
                x1 = Math.Min(woods.wide - 1, Square(MathF.Max(a.X, b.X) + reach) - woods.left);
                z = Math.Max(0, Square(MathF.Min(a.Z, b.Z) - reach) - woods.low);
                z1 = Math.Min(woods.deep - 1, Square(MathF.Max(a.Z, b.Z) + reach) - woods.low);
                at = end = 0;
                if (x0 > x1) z = z1 + 1;
            }

            // Neighbouring bins occupy one uninterrupted slice of listed,
            // even where a clearing leaves several squares empty.
            internal bool Row(out int start, out int limit)
            {
                if (z > z1) { start = limit = 0; return false; }
                int row = z++ * woods.wide;
                start = woods.first[row + x0];
                limit = woods.first[row + x1 + 1];
                return true;
            }

            public int Current => woods.listed[at - 1];
            public bool MoveNext()
            {
                while (at >= end)
                    if (!Row(out at, out end)) return false;
                at++;
                return true;
            }
            public Walk GetEnumerator() => this;
        }
        public Walk Around(Point p, float reach) => new Walk(this, p, p, reach);
        public Walk Along(Point a, Point b, float reach) => new Walk(this, a, b, reach);

        public const float Stoutest = 1.1f, Widest = 9.5f;

        // Whether a disc swept over the ground meets a bole.
        public bool Meets(Point a, Point b, float pad, out int trunk)
        {
            Point d = b - a;
            float run = MathF.Max(1e-6f, d.Squared);
            foreach (int i in Along(a, b, pad + Stoutest))
            {
                ref readonly var t = ref trunks[i];
                float u = Rules.Clamp((t.At - a).Dot(d) / run, 0, 1), room = t.Radius + pad;
                if ((a + d * u - t.At).Squared >= room * room) continue;
                trunk = i;
                return true;
            }
            trunk = -1;
            return false;
        }

        public float Interception(in Trunk tree)
        {
            if (tree.Kind == Timber.Snag) return .2f;
            if (!StandHistory) return tree.Young ? .45f : .86f;
            return Niches[tree.Species].Shade * (tree.Young ? .62f : 1);
        }

        // The share of the sky that crowns take from a point on the ground.
        public float Canopy(Point p)
        {
            float open = 1;
            var walk = Around(p, Widest);
            while (walk.Row(out int at, out int limit))
            for (int j = at; j < limit; j++)
            {
                ref readonly var t = ref trunks[listed[j]];
                float r = t.Crown * 1.12f, d = (t.At - p).Squared;
                if (!(d < r * r)) continue;
                float far = d / (r * r);
                open *= 1 - Interception(t) * (1 - far * far);
            }
            return 1 - open;
        }

        // The same woods without the trees that something else needs the room of.
        internal Woods Without(Func<Trunk, bool> gone)
        {
            var kept = new List<Trunk>(trunks.Length);
            foreach (var t in trunks) if (!gone(t)) kept.Add(t);
            return kept.Count == trunks.Length ? this : new Woods(kept.ToArray(), RegionalFlora, StandHistory);
        }
    }
}
