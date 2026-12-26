using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // The field party's provisioner knows the way back to their own fire.
    // Side paths are terrain, not knowledge of a store or its contents.
    public sealed class Scavenger
    {
        public const short Camp = -6; // Foe.Home, not a court
        public const byte Seek = 0, Seen = 1, Home = 2, Rest = 3;
        public const int Search = 48, Lift = 19, Stow = 48, Release = 16;
        // Ticks. A distant noise alone buys a few strides and a turn
        // to listen. A flight with a reason to abandon the trip is Home.
        public const int Listen = Rules.Hz, Withdraw = 2 * Rules.Hz;
        public const int Patience = 2 * Rules.Hz;
        public static bool OnGuard(in Foe f, in Mind mind) =>
            mind.Phase == Seen && f.State == FoeState.Notice && !mind.Laden;
        public static float StandOff
        {
            get
            {
                var dog = Foes.Card(FoeKind.Hound);
                return MathF.Max(dog.Reach, dog.Lunge) + Radius;
            }
        }
        public static bool LookingBack(in Foe f, in Mind mind) =>
            mind.Phase == Seek && f.State == FoeState.Flee && !mind.Laden;

        public const float TableY = .82f, Drop = .46f;
        public static float Radius => Foes.Card(FoeKind.Rival).Radius;
        public static bool Is(in Foe f) => f.Kind == FoeKind.Rival && f.Home == Camp;
        public static bool Food(Ware ware) => ware is Ware.Bread or Ware.Honey or Ware.Broth;

        // Food is laid out at the lip of the table, the second lot
        // tucked on the shelf beneath. Leave room for the orchard ladder.
        public static bool Table(in Spot s) => s.Kind == SpotKind.Place &&
            (PlaceKind)s.Arg is PlaceKind.Hives or PlaceKind.Orchard or PlaceKind.Smokehouse;
        public static Point Tray(in Spot s) => new Point((PlaceKind)s.Arg == PlaceKind.Orchard ? -.13f : 0, s.Solid - .23f);
        public static Point Counter(in Spot s) => s.At + s.Facing.Right * Tray(s).X + s.Facing * Tray(s).Z;
        public static Point Stand(in Spot s) => Counter(s) + s.Facing * (.29f + Radius);
        public static float Shelf(int slot) => TableY - .29f * slot;

        // Only the upper lot can be lifted from this stance. A bramble
        // must actually be cut. Leave a closed purse to its owner.
        public static bool Exposed(RunPlan plan, RunState run, int site)
        {
            var s = plan.Spots[site];
            return Food(s.A.Ware) && !run.Has(site, 1) &&
                   (s.Coins == 0 || run.Has(site, RunState.CoinsTaken)) &&
                   (!plan.Shut(site) || run.Has(site, RunState.Cut));
        }

        // Each turn has two neighbours on the road or a branch. A branch
        // ends where the provisioner can get both hands on the store.
        public sealed class Turn
        {
            public readonly Point At;
            public readonly int Back;
            public int Next { get; internal set; } = -1;
            public int Store { get; internal set; } = -1;
            public Turn(Point at, int back) { At = at; Back = back; }
        }
        public readonly struct Path
        {
            public readonly int Turn, First, Index;
            public readonly Point At;
            internal Path(int turn, int first, int index, Point at)
            { Turn = turn; First = first; Index = index; At = at; }
        }

        readonly List<Turn> turns = new List<Turn>();
        readonly List<Path> paths = new List<Path>();
        public IReadOnlyList<Turn> Turns => turns;
        public IReadOnlyList<Path> Paths => paths;
        public readonly int Fire;
        Scavenger(int fire) => Fire = fire;

        // One byte names the next turn. Shorten a very long trip at a
        // previous turn, never across a bend or halfway down a spur.
        int Add(Point at, int previous, bool branch = false)
        {
            if (previous >= 0 && turns[previous].At.Distance(at) < .02f) return previous;
            if (turns.Count == 256) return -1;
            if (previous >= 0 && !branch) turns[previous].Next = turns.Count;
            turns.Add(new Turn(at, previous));
            return turns.Count - 1;
        }

        internal static Scavenger Fit(IIsland island, RunPlan plan, Pitches land)
        {
            var road = island.Road;
            if (road.Count < 2) return null;
            int fire = -1;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var hearth = plan.Spots[i];
                if (hearth.Kind != SpotKind.Hearth || hearth.Ring != Ring.None || hearth.Arg != 1) continue;
                foreach (var other in plan.Spots)
                    if (other.Kind == SpotKind.Camp && other.At.Distance(hearth.At) < 2.1f) fire = i;
            }
            if (fire < 0) return null;
            var trail = Spur(plan.Spots[fire]);
            if (trail == null) return null;
            var way = new Scavenger(fire);
            int turn = -1;
            for (int i = trail.Length - 1; i >= 0; --i)
            {
                turn = way.Add(trail[i], turn);
                if (turn < 0) return null;
            }

            // Project spurs onto their actual road segment. Its baking
            // may have removed dozens of vertices on a straight stretch.
            bool reverse = road[0].Distance(island.Port.Landing) < road[road.Count - 1].Distance(island.Port.Landing);
            Point Along(int i) => road[reverse ? road.Count - i - 1 : i];
            float Station(Point p)
            {
                float near = float.MaxValue, where = 0;
                for (int j = 1; j < road.Count; ++j)
                {
                    Point a = Along(j - 1), d = Along(j) - a;
                    float u = Rules.Clamp((p - a).Dot(d) / MathF.Max(.0001f, d.Squared), 0, 1);
                    float gap = (a + d * u - p).Squared;
                    if (gap < near) { near = gap; where = j - 1 + u; }
                }
                return where;
            }
            Point[] Spur(in Spot s)
            {
                float best = s.Solid + 1.6f;
                Point[] result = null;
                foreach (var path in plan.Trails)
                {
                    float gap = path[path.Length - 1].Distance(s.At);
                    if (gap < best) { best = gap; result = path; }
                }
                return result;
            }

            float start = Station(trail[0]);
            var spurs = new List<(float Along, int Index, Point[] Trail)>();
            for (int i = 0; i < plan.Spots.Count; ++i)
            {
                var s = plan.Spots[i];
                if (!Table(s)) continue;
                var path = Spur(s);
                if (path == null) continue;
                float at = Station(path[0]);
                if (at >= start) spurs.Add((at, i, path));
            }
            spurs.Sort((a, b) => a.Along != b.Along ? a.Along.CompareTo(b.Along) : a.Index.CompareTo(b.Index));
            int next = 0;
            for (int n = (int)start + 1; n < road.Count; ++n)
            {
                while (next < spurs.Count && spurs[next].Along <= n)
                {
                    var (_, index, path) = spurs[next++];
                    var s = plan.Spots[index];
                    if (way.turns.Count + path.Length > 256) continue;
                    Point stand = Stand(s);
                    if (!land.Walk(path[path.Length - 2], stand, Radius)) continue;
                    turn = way.Add(path[0], turn);
                    int back = turn, first = way.turns.Count;
                    for (int k = 1; k < path.Length; ++k)
                        back = way.Add(k == path.Length - 1 ? stand : path[k], back, back == turn);
                    if (back == turn) continue;
                    way.turns[back].Store = index;
                    way.paths.Add(new Path(turn, first, index, s.At));
                }
                if (Along(n).Distance(island.Port.Center) < 22) break;
                turn = way.Add(Along(n), turn);
                if (turn < 0) break;
            }
            return way.turns.Count >= 2 ? way : null;
        }
    }

    public sealed partial class RunPlan
    {
        public Scavenger Supply { get; private set; }
    }
}
