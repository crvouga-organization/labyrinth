using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    public enum SpotKind : byte
    {
        Person, Board, Tablet, Mural, Chest, Barrel, Fallen, Herb, Shrine, Hearth, Hold,
        Rune, RuneCoffer, KeyCoffer, Bell, Chime, BellCoffer, Camp, Hut, Wreck, HollowTree, Cairn,
        Ladder, Swing, TurnCoffer, Place, Errand, Lore, Pool, Blind,
        Part, Riddle, Prize, Brazier, // of a puzzle, which Link names
        Grave,
        Count
    }

    // One thing worth walking up to. Solid is the footprint that a person
    // cannot walk through. Index is its bit in the state of the run.
    public readonly struct Spot
    {
        public readonly SpotKind Kind;
        public readonly Ring Ring;
        public readonly Point At, Facing;
        public readonly float Y, Solid;
        public readonly byte Arg;
        public readonly short Link;    // far climb end, puzzle id or home serving a customer
        public readonly byte Coins;
        public readonly Lot A, B, C;
        public Spot(SpotKind kind, Ring ring, Point at, float y, Point facing, float solid, byte arg = 0,
                    short link = -1, byte coins = 0, Lot a = default, Lot b = default, Lot c = default)
        {
            Kind = kind; Ring = ring; At = at; Y = y; Facing = facing; Solid = solid; Arg = arg; Link = link;
            Coins = coins; A = a; B = b; C = c;
        }
        public bool InShop => Kind == SpotKind.Person && Ring == Ring.None && Arg <= (byte)Person.Keeper && Link >= 0;
        public bool AtCounter => InShop || Kind == SpotKind.Person && Arg == (byte)Person.Sedge && Link >= 0;
        public Point PersonAt => InShop ? At :
            At + Facing * (Arg <= (byte)Person.Keeper ? -.12f : 0) +
            Facing.Right * ((Person)Arg is Person.Peddler or Person.Quint ? -.25f : 0);
        public Lot Lot(int i) => i == 0 ? A : i == 1 ? B : C;
        public bool Holds => Kind is SpotKind.Chest or SpotKind.Barrel or SpotKind.Fallen or SpotKind.Herb or
            SpotKind.RuneCoffer or SpotKind.KeyCoffer or SpotKind.BellCoffer or SpotKind.Wreck or
            SpotKind.HollowTree or SpotKind.Cairn or SpotKind.Camp or SpotKind.TurnCoffer or SpotKind.Place or SpotKind.Prize or SpotKind.Grave;
    }

    public readonly struct FoeDen
    {
        public readonly FoeKind Kind;
        public readonly Point At;
        public readonly short Bay;       // -1 on the island
        public readonly byte Threat;     // asleep until the island is this dangerous
        public readonly bool Woken;      // rises with the treasure
        public readonly float Yaw;       // where it looks, or not a number when it does not matter
        public FoeDen(FoeKind kind, Point at, int bay, int threat = 1, bool woken = false, float yaw = float.NaN)
        {
            Kind = kind; At = at; Bay = (short)bay; Threat = (byte)threat; Woken = woken; Yaw = yaw;
        }
    }

    // A lane of iron spikes across a passage. It clicks, then rises.
    public readonly struct Spikes
    {
        public const int Period = 84, Warn = 26, Up = 16; // ticks
        public const float Half = 1.35f, Depth = .95f;    // metres
        public readonly Point At, Across;
        public readonly float Y;
        public readonly byte Phase;
        public Spikes(Point at, Point across, float y, int phase) { At = at; Across = across; Y = y; Phase = (byte)phase; }
        public int Beat(ulong tick) => (int)((tick + Phase) % Period);
        public bool Warning(ulong tick) => Beat(tick) >= Period - Up - Warn && !Raised(tick);
        public bool Raised(ulong tick) => Beat(tick) >= Period - Up;
        public bool Contains(Point p, float pad)
        {
            Point d = p - At;
            return MathF.Abs(d.Dot(Across)) < Half + pad && MathF.Abs(d.Dot(Across.Right)) < Depth + pad;
        }
    }

    // A wall that comes down when the maze wakes. There is always another way.
    public readonly struct Fall
    {
        public const float Half = 5.4f, Thick = .5f;
        public readonly Point At, Normal;
        public readonly float Y;
        public readonly short From, To;
        public Fall(Point at, Point normal, float y, int from, int to)
        {
            At = at; Normal = normal; Y = y; From = (short)from; To = (short)to;
        }
    }

    // Everything one seed decides about a run beyond the land itself. Every
    // host derives the same plan from the chart, so nothing is sent or saved.
    public sealed partial class RunPlan
    {
        // What a seed grows into. A run in progress keeps the edition it began
        // with, since its save points at spots and foes by number. Add new
        // content behind a check on Edition and leave older editions alone.
        public const byte First = 1, Latest = 3;

        sealed class Mounted { internal RunPlan Plan; internal uint Round; internal RunClimate Climate; }
        static readonly ConditionalWeakTable<IIsland, Mounted> charts = new ConditionalWeakTable<IIsland, Mounted>();

        // A room holds two islands and visits them in turn. Each return is a
        // new round, with its own theme, people, loot, puzzles and curse.
        public static RunPlan For(IIsland island, uint run = 0, byte edition = Latest)
        {
            if (edition < First || edition > Latest) throw new ArgumentOutOfRangeException(nameof(edition));
            if (!Maze.Raised(island)) return null;
            var mounted = charts.GetOrCreateValue(island);
            lock (mounted)
            {
                uint round = run >> 1;
                if (mounted.Plan == null || mounted.Round != round || mounted.Plan.Edition != edition)
                {
                    var plan = new RunPlan(island, round, edition, mounted, out var land);
                    foreach (var _ in plan.Fit(land)) { }
                    mounted.Plan = plan;
                    mounted.Round = round;
                }
                return mounted.Plan;
            }
        }

        // New voyages use the current edition. Keep the previous plan
        // available until the whole survey fits. Another visitor can mount
        // a saved edition or a different round while this one is paused.
        public static IEnumerable<object> Steps(IIsland island, uint run)
        {
            if (!Maze.Raised(island)) yield break;
            var mounted = charts.GetOrCreateValue(island);
            uint round = run >> 1;
            RunPlan previous, plan;
            Pitches land;
            lock (mounted)
            {
                previous = mounted.Plan;
                if (previous?.Edition == Latest && mounted.Round == round) yield break;
                plan = new RunPlan(island, round, Latest, mounted, out land);
            }
            yield return null;
            // The browser needs these reaches for the water anyway.
            // A single possible freshwater basket could otherwise make
            // the very first call to Rest fit the entire river at once.
            foreach (var _ in Brook.Steps(island)) yield return null;
            foreach (var _ in plan.Fit(land)) yield return null;
            lock (mounted)
            {
                if (mounted.Plan != previous) yield break;
                mounted.Plan = plan;
                mounted.Round = round;
            }
        }

        readonly IIsland island;
        readonly byte[] runes = new byte[3], chime = new byte[4];
        readonly List<Spot> spots = new List<Spot>();
        readonly List<FoeDen> lairs = new List<FoeDen>();
        readonly List<Spikes> spikes = new List<Spikes>();
        readonly List<Fall> falls = new List<Fall>();
        readonly List<Point[]> trails = new List<Point[]>();

        public byte Edition { get; }
        public Maze Maze { get; }
        public IReadOnlyList<VaultRib> Vaults { get; private set; } = Array.Empty<VaultRib>();
        public Theme Theme { get; }
        public Curse Curse { get; }
        public byte Weakness { get; }
        public byte Decoy { get; }
        public bool TrueFirst { get; }
        public Ware Bane => RunStory.Weaknesses[Weakness];
        public int Rune(int i) => runes[i];
        public int Chime(int i) => chime[i];
        public IReadOnlyList<Spot> Spots { get; }
        public IReadOnlyList<FoeDen> Lairs { get; }
        public IReadOnlyList<Spikes> Spikes { get; }
        public IReadOnlyList<Fall> Falls { get; }
        public IReadOnlyList<Point[]> Trails { get; }   // faint paths off the road
        public Point Arena { get; }                     // the court before the coffer
        public IReadOnlyList<int> Way { get; }          // bays from the entrance to the heart by the locks

        public ulong Seed { get; }                      // names this run

        // The specialist renting a counter belongs to this village. A
        // separate identity at the address leaves the householder free
        // to make deliveries. Travelling sellers keep their own clothes.
        public bool AtCounter(Person seller, out ResidentAppearance who)
        {
            if (seller <= Person.Keeper)
                foreach (var spot in spots)
                    if (spot.InShop && spot.Arg == (byte)seller &&
                        ServiceBay.TryGet(island, spot.Link, out var bay))
                    {
                        who = ResidentAppearance.Local(island.Seed, (1UL << 32) + (uint)spot.Link, bay.Work);
                        return true;
                    }
            who = default;
            return false;
        }

        RunPlan(IIsland island, uint round, byte edition, Mounted mounted, out Pitches land)
        {
            Edition = edition;
            this.island = island;
            Seed = round == 0 ? island.Seed : Rules.Stream(island.Seed, round);
            Maze = Maze.For(island);
            Spots = spots.AsReadOnly(); Lairs = lairs.AsReadOnly(); Spikes = spikes.AsReadOnly();
            Falls = falls.AsReadOnly(); Trails = trails.AsReadOnly();
            var dice = new Dice(Seed, 0x52554e);
            // The first edition knew three kinds of island and four curses.
            Theme = edition >= 2 && WorkingPort
                ? (mounted.Climate ??= new RunClimate(island)).Choose(island.Climate, dice.Below(RunClimate.Rolls))
                : (Theme)dice.Below(edition < 2 ? 3 : (int)Theme.Count);
            Curse = (Curse)dice.Below(edition < 2 ? 4 : (int)Curse.Count);
            Weakness = (byte)dice.Below(3);
            Decoy = (byte)((Weakness + 1 + dice.Below(2)) % 3);
            TrueFirst = dice.Below(2) == 0;
            for (int i = 0; i < runes.Length; i++) runes[i] = (byte)dice.Below(4);
            for (int i = 0; i < chime.Length; i++)
            {
                chime[i] = (byte)dice.Below(4);
                if (i > 0 && chime[i] == chime[i - 1]) chime[i] = (byte)((chime[i] + 1) % 4);
            }
            // A new pillar shows its first symbol. Never start already solved.
            if (runes[0] + runes[1] + runes[2] == 0) runes[1] = 2;

            Way = Route(Maze.Entry, Maze.Heart, shortcut: false);
            // He waits in the court before the coffer, past the first corner
            // where there is one. The corners between are places to breathe.
            Arena = island.Works.Chest;
            if (Way.Count > 0)
            {
                int last = Way.Count - 1, stand = last;
                if (last > 1 && Maze.Bays[Way[last - 2]].Ring == Ring.Heart) stand = last - 1;
                Arena = Maze.Bays[Way[stand]].At;
                // Never standing in the coffer itself.
                if (Arena.Distance(island.Works.Chest) < 3)
                    foreach (var bay in Maze.Bays)
                        if (bay.Ring == Ring.Heart && bay.At.Distance(island.Works.Sluice.Center) > 7 &&
                            bay.At.Distance(island.Works.Chest) > MathF.Max(3, Arena.Distance(island.Works.Chest))) Arena = bay.At;
            }

            land = new Pitches(island);
            // A plan tries thousands of approaches to this one road.
            // Keep its survey order, including ties at hairpin bends.
            roadLine = land.Road;
            for (int i = 1; i < roadLine.Length; i++) roadLength += roadLine[i].Distance(roadLine[i - 1]);
        }

        IEnumerable<object> Fit(Pitches land)
        {
            SettleMaze(land, new Dice(Seed, 0x4d415a));
            yield return null;
            foreach (var _ in SettleIsland(land, new Dice(Seed, 0x4c414e))) yield return null;
            if (Edition < 2) yield break;
            yield return null;
            foreach (var _ in GrowMaze(land, new Dice(Seed, 0x4d415a32))) yield return null;
            GrowFoes(land, new Dice(Seed, 0x464f4532));
            yield return null;
            foreach (var _ in GrowIsland(land, new Dice(Seed, 0x4c414e32))) yield return null;
            yield return null;
            FitLadders();
            Vaults = VaultRib.Fit(island, this, island.FittedWalls());
            Hut?.Frame(Built);
            if (Edition >= 3)
            {
                yield return null;
                FitAlleys(land);
                SetHearths();
                Carts = FitCarts(land);
                yield return null;
                Supply = Scavenger.Fit(island, this, land);
                yield return null;
                Dens = FitDens(land);
            }
        }

        // What the second edition adds, each part in its own file and from
        // its own dice, so a change to one leaves the others where they were.
        partial void GrowPuzzles(Pitches land, Dice dice);
        partial void GrowFoes(Pitches land, Dice dice);

        // A small, exact generator. The same on every host.
        internal sealed class Dice
        {
            readonly ulong seed;
            ulong n;
            internal Dice(ulong seed, ulong tag) => this.seed = Rules.Stream(seed, tag);
            internal int Below(int count) => (int)(Rules.Stream(seed, ++n) >> 33) % count;
            internal bool Chance(int percent) => Below(100) < percent;
            internal void Shuffle<T>(List<T> list)
            {
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = Below(i + 1);
                    (list[i], list[j]) = (list[j], list[i]);
                }
            }
        }

        const int StackBays = 512; // at most 4 KiB across the two search buffers

        // The bays walked from one to another. Fallen walls can be shut.
        public int[] Route(int from, int to, bool shortcut = true, bool fallen = false, int without = -1)
        {
            if (from < 0 || to < 0) return Array.Empty<int>();
            int count = Maze.Bays.Count;
            Span<int> back = count <= StackBays ? stackalloc int[count] : new int[count];
            RoutesTo(back, to, from, shortcut, fallen, without);
            if (back[from] < 0) return Array.Empty<int>();
            int length = 1;
            for (int i = from; i != to; i = back[i]) length++;
            var path = new int[length];
            path[0] = from;
            for (int i = 1; i < length; i++) path[i] = back[path[i - 1]];
            return path;
        }

        // Search from the destination. When checking a proposed wall,
        // keep going until every reachable bay has a way home.
        void RoutesTo(Span<int> back, int to, int from, bool shortcut, bool fallen, int without)
        {
            back.Fill(-1);
            if (to < 0) return;
            Span<int> queue = back.Length <= StackBays ? stackalloc int[back.Length] : new int[back.Length];
            int tail = 1;
            queue[0] = to;
            back[to] = to;
            for (int head = 0; head < tail && (from < 0 || back[from] < 0); head++)
            {
                int i = queue[head];
                for (int d = 0; d < 4; d++)
                {
                    if (!Maze.Open(i, d)) continue;
                    int n = Maze.Beside(i, d);
                    if (back[n] >= 0 || !shortcut && Shortcut(i, d) || fallen && (Fallen(i, n, without) || Rises(i, n))) continue;
                    back[n] = i;
                    queue[tail++] = n;
                }
            }
        }

        bool Shortcut(int bay, int way) =>
            (Maze.Bays[bay].At + Maze.Ways[way] * (Maze.Pitch * .5f)).Distance(island.Works.Shortcut.Center) < 1;

        public bool Fallen(int a, int b, int without = -1)
        {
            for (int i = 0; i < falls.Count; i++)
                if (i != without && (falls[i].From == a && falls[i].To == b || falls[i].From == b && falls[i].To == a)) return true;
            return false;
        }

        public Ware Held(int spot, int lot) => spots[spot].Lot(lot).Ware;
    }
}
