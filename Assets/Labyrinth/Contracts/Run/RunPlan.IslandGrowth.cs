using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Standing water across the road. Planks laid over it stay.
    public readonly struct Mire
    {
        public readonly Point At;
        public readonly float Y, Radius;
        public Mire(Point at, float y, float radius) { At = at; Y = y; Radius = radius; }
    }

    // A place beside the road where somebody means to wait for the treasure.
    public readonly struct Ambush
    {
        public readonly Point At, Road;
        public readonly FoeKind Kind;
        public readonly byte Count;
        public readonly short Spot;      // the blind, which can be pulled apart
        public Ambush(Point at, Point road, FoeKind kind, int count, int spot)
        {
            At = at; Road = road; Kind = kind; Count = (byte)count; Spot = (short)spot;
        }
    }

    // An errand as one run has it: where to go and what is in the way.
    public sealed class QuestPlan
    {
        public Quest Quest;
        public QuestCard Card;
        public readonly List<int> Spots = new List<int>();
        public int FirstFoe = -1, Foes;  // in the state of the run
        public Point Goal;               // where a child is brought to
        public int Seconds;
    }

    public sealed partial class RunPlan
    {
        readonly List<Mire> pools = new List<Mire>();
        readonly List<Ambush> ambushes = new List<Ambush>();
        readonly List<QuestPlan> jobs = new List<QuestPlan>();
        readonly List<FoeDen> walkers = new List<FoeDen>();
        readonly List<Dawn> dawns = new List<Dawn>();
        readonly HashSet<int> bramble = new HashSet<int>();
        readonly Dictionary<int, PlaceKind> places = new Dictionary<int, PlaceKind>();
        readonly Sign[] signs = new Sign[3];

        public IReadOnlyList<Mire> Pools => pools;
        public IReadOnlyList<Ambush> Ambushes => ambushes;
        public IReadOnlyList<QuestPlan> Jobs => jobs;
        public IReadOnlyList<FoeDen> Walkers => walkers;  // out after dusk
        public IReadOnlyList<Dawn> Dawns => dawns;        // what each night changes, in order
        public ThemeCard Card { get; private set; }
        public bool Shut(int spot) => bramble.Contains(spot); // behind brambles
        public Point Gate { get; private set; }           // where a toll is asked
        public Point GateAhead { get; private set; }      // away from the town
        public bool Tolled { get; private set; }
        public Person Impostor { get; private set; } = Person.Count;
        public MateKind FalseMate { get; private set; }
        public Sign Signs(MateKind who) => signs[(int)who - (int)MateKind.Issa];
        public int Looted { get; private set; } = -1;     // the find somebody else gets to
        public Point Quay { get; private set; }           // where friends wait
        public TimberLookout Lookout { get; private set; }
        public PlaceKind Place(int spot) => places.TryGetValue(spot, out var kind) ? kind : PlaceKind.None;

        // Finds a clear spot off the road for each thing, once, in an order
        // that the dice cannot change. A trail is looked for only when a spot
        // has been chosen, since most never are.
        sealed class Country2
        {
            internal readonly List<(Point At, float T, float Y, int Stems)> Free = new List<(Point, float, float, int)>();
            internal readonly List<Point> Taken = new List<Point>();
        }

        Point Face(Point p) => (Nearest(p) - p).Unit;

        IEnumerable<object> GrowIsland(Pitches land, Dice dice)
        {
            Card = Themes.Card(Theme);
            if (roadLine.Length < 2) yield break;
            bool harbourFirst = island.Road[0].Distance(island.Port.Landing) <
                                island.Road[island.Road.Count - 1].Distance(island.Port.Landing);
            Point From(float t, out Point ahead)
            {
                Point p = Along(harbourFirst ? t : 1 - t, out ahead);
                if (!harbourFirst) ahead = -ahead;
                return p;
            }
            var country = new Country2();
            foreach (var s in spots)
            {
                if (s.Ring != Ring.None) continue;
                land.Keep(s.At, s.Solid + 1.3f);
                country.Taken.Add(s.At);
            }
            foreach (var den in lairs) if (den.Bay < 0 && !den.Woken) { country.Taken.Add(den.At); land.Keep(den.At, 2.2f); }

            Troubles(land, country, From, roadLength);
            yield return null;
            var distances = new[] { 9, 13, 18, 24, 31, 40 };
            int steps = Math.Max(24, (int)(roadLength / 8));
            for (int k = 0; k <= steps; k++)
            {
                if (k != 0 && k % 16 == 0) yield return null;
                float t = .04f + .9f * k / steps;
                Point road = From(t, out Point ahead);
                for (int side = -1; side <= 1; side += 2)
                foreach (int far in distances)
                {
                    Point p = road + ahead.Right * (side * far);
                    p = new Point(MathF.Round(p.X), MathF.Round(p.Z));
                    if (Maze.Contains(p) || p.Distance(island.Port.Center) < 24 || !Apart(p, 2.4f) || !land.Clear(p, 1.9f)) continue;
                    country.Free.Add((p, t, land.Level(p, out _), land.Stems(p, 11)));
                }
            }

            Company(land, dice);
            yield return null;
            Work(land, country, dice, roadLength);
            yield return null;
            Landmarks(land, country, dice);
            for (int i = 0; i < 2; i++)
                if (Take(land, country, dice, Lie.Any, 8, .6f, out var stone, out var trail))
                {
                    Put(SpotKind.Lore, Ring.None, stone, Face(stone), .45f, dice.Below(5) + 5 * dice.Below(Lore.Threads));
                    trails.Add(trail);
                }
            Dangers(land, country, dice, From);
            yield return null;
            Hides(land, dice, From);
            Nights(dice);
            Overgrow(dice);
            yield return null;
            foreach (var _ in FitCreel(land)) yield return null;
            WriteBook(dice);
            book[(int)Talk.Quint] = RunStory.Stall;
        }

        // Clear of the faint paths that lead to everything else.
        bool Apart(Point p, float room)
        {
            foreach (var way in trails)
                for (int i = 1; i < way.Length; i++)
                {
                    Point a = way[i - 1], edge = way[i] - a;
                    Point q = a + edge * Rules.Clamp((p - a).Dot(edge) / MathF.Max(.0001f, edge.Squared), 0, 1);
                    if (q.Distance(p) < room) return false;
                }
            return true;
        }

        bool Take(Pitches land, Country2 country, Dice dice, Lie lie, float space, float solid, out Point at, out Point[] trail)
        {
            var order = new List<(float Merit, int Index)>(country.Free.Count);
            for (int i = 0; i < country.Free.Count; i++)
            {
                var p = country.Free[i];
                float merit = dice.Below(100) * .012f;
                if ((lie & Lie.High) != 0) merit += p.Y * .07f;
                if ((lie & Lie.Low) != 0) merit -= p.Y * .1f;
                if ((lie & Lie.Trees) != 0) merit += p.Stems * .16f;
                if ((lie & Lie.Near) != 0) merit -= p.T * 3;
                if ((lie & Lie.Far) != 0) merit += p.T * 3;
                order.Add((merit, i));
            }
            order.Sort((a, b) => a.Merit != b.Merit ? b.Merit.CompareTo(a.Merit) : a.Index.CompareTo(b.Index));
            foreach (float room in new[] { space, space * .7f, space * .5f })
                foreach (var (_, i) in order)
                {
                    at = country.Free[i].At;
                    bool close = false;
                    foreach (var c in country.Taken) close |= c.Distance(at) < room;
                    if (close || !land.Clear(at, solid + .3f) || !Apart(at, solid + .9f)) continue;
                    Point near = Nearest(at);
                    trail = land.Trail(near, at + (near - at).Unit * (solid + .7f));
                    if (trail == null) continue;
                    country.Taken.Add(at);
                    land.Keep(at, solid + 1.3f);
                    return true;
                }
            at = default; trail = null;
            return false;
        }

        // A lair of the second edition, while there is room for one.
        bool Den(FoeKind kind, Point at, int threat = 1)
        {
            int asleep = 0;
            foreach (var l in lairs) if (!l.Woken) asleep++;
            if (asleep + 3 > RunState.MostFoes - 8) return false;
            lairs.Add(new FoeDen(kind, at, -1, threat));
            return true;
        }

        int NextFoe() { int n = 2; foreach (var l in lairs) if (!l.Woken) n++; return n; }

        delegate Point RoadAt(float t, out Point ahead);

        // Water on the road, and whoever has put a rope across it.
        void Troubles(Pitches land, Country2 country, RoadAt from, float length)
        {
            // Where the road lies level first. On a steep island the water
            // stands in smaller hollows, and more of them.
            for (int pass = 0; pass < 5; pass++)
            for (float t = .08f + pass % 3 * 2.3f / length; t < .92f && pools.Count < Card.Pools; t += 7 / length)
            {
                Point p = from(t, out _);
                float radius = MathF.Max(1.7f, 3.1f - .5f * pass), fall = .55f + .1f * pass;
                var middle = island.Sample(p);
                if (middle.Depth > 0 || p.Distance(island.Port.Center) < 18 || p.Distance(island.Works.Entrance.Center) < 14 ||
                    island.Port.Bridge.Contains(p, radius + 2)) continue;
                bool level = true;
                float low = middle.Y, high = middle.Y;
                for (int i = 0; i < 8 && level; i++)
                {
                    var edge = island.Sample(p + Point.Forward(i * MathF.PI / 4) * radius);
                    low = MathF.Min(low, edge.Y); high = MathF.Max(high, edge.Y);
                    level = edge.Depth <= 0 && high - low < fall;
                }
                foreach (var other in pools) level &= other.At.Distance(p) > Math.Max(11, 26 - 5 * pass);
                foreach (var s in spots) level &= s.At.Distance(p) > radius + s.Solid + .6f;
                if (!level) continue;
                pools.Add(new Mire(p, low + .16f, radius));
                Put(SpotKind.Pool, Ring.None, p, new Point(0, 1), 0, pools.Count - 1);
                country.Taken.Add(p);
            }
            if (!Card.Toll) return;
            for (float t = .05f; t < .6f; t += 3 / length)
            {
                Point p = from(t, out Point ahead);
                if (p.Distance(island.Port.Center) < 27 || island.Sample(p).Depth > 0) continue;
                foreach (int side in new[] { 1, -1 })
                {
                    Point stand = p + ahead.Right * (side * 2.7f);
                    if (!land.Clear(stand, .7f, road: false) || !land.Walk(p, stand, .4f)) continue;
                    Gate = p; GateAhead = ahead; Tolled = true;
                    Put(SpotKind.Person, Ring.None, stand, -(ahead.Right * side), .5f, (int)Person.Captain);
                    land.Keep(stand, 1.8f);
                    country.Taken.Add(stand);
                    for (int i = 0; i < Card.Days; i++)
                        Den(FoeKind.Rival, p + ahead * (2.2f + 1.3f * i) + ahead.Right * (side * (i % 2 == 0 ? -1.6f : 1.5f)));
                    return;
                }
            }
        }

        // Three people look for work by the inn. One of them already has some.
        void Company(Pitches land, Dice dice)
        {
            int liar = dice.Below(3);
            FalseMate = (MateKind)((int)MateKind.Issa + liar);
            for (int i = 0; i < 3; i++)
            {
                int which = dice.Below(3);
                // The liar gives two things away. Anybody else may give one.
                signs[i] = i == liar ? Sign.All & ~(Sign)(1 << which) : dice.Chance(45) ? (Sign)(1 << which) : Sign.None;
            }
            Point inn = island.Port.Center;
            foreach (var s in spots)
                if (s.Kind == SpotKind.Person && s.Arg == (byte)Person.Keeper)
                    inn = s.InShop && ServiceBay.TryGet(island, s.Link, out var bay) ? bay.Approach : s.At;
            for (int i = 0; i < 3; i++)
            {
                // Wait where returning sailors can walk over from the inn
                // or the quay without needing to find the inland highway.
                if (WorkingPort && island is ISettlement town &&
                    Frontage(land, town, (Person)((int)Person.Issa + i), inn, .75f, hiring: true)) continue;
                float best = float.MaxValue;
                Point at = default;
                for (int z = -16; z <= 16; z++)
                for (int x = -16; x <= 16; x++)
                {
                    Point p = inn + new Point(x, z) * 1.25f;
                    float gap = p.Distance(inn), cost = MathF.Abs(gap - 5) + .4f * p.Distance(Nearest(p));
                    if (cost >= best || gap < 3 || !Apart(p, 1) || !land.Clear(p, .75f)) continue;
                    Point near = Nearest(p);
                    if (!land.Walk(near, p + (near - p).Unit * .9f, .4f)) continue;
                    best = cost; at = p;
                }
                if (best == float.MaxValue) return;
                Put(SpotKind.Person, Ring.None, at, Face(at), .42f, (int)Person.Issa + i);
                land.Keep(at, 1.5f);
            }
        }

        bool Lives(Person who)
        {
            foreach (var s in spots) if (s.Kind == SpotKind.Person && s.Arg == (byte)who) return true;
            return false;
        }

        // Four of the five people who might want something want something.
        void Work(Pitches land, Country2 country, Dice dice, float length)
        {
            var givers = new List<Person> { Person.Smith, Person.Healer, Person.Builder, Person.Keeper, Person.Sedge };
            dice.Shuffle(givers);
            var quay = island.Port.Landing;
            Quay = quay;
            foreach (var giver in givers)
            {
                if (jobs.Count == IslandRules.MostErrands - 1) break;
                if (!Lives(giver)) continue;
                var bag = new List<Quest>();
                for (var e = (Quest)0; e < Quest.Count; e++)
                {
                    var c = Quests.Card(e);
                    if (c.Giver != giver || c.Only >= 0 && c.Only != (sbyte)Theme) continue;
                    // What only this island could ask for comes up most.
                    for (int k = 0; k < (c.Only >= 0 ? 5 : 1); k++) bag.Add(e);
                }
                if (bag.Count == 0) continue;
                var errand = bag[dice.Below(bag.Count)];
                var card = Quests.Card(errand);
                var job = new QuestPlan { Quest = errand, Card = card, Seconds = card.Seconds };
                int slot = jobs.Count, before = spots.Count, dens = lairs.Count, ways = trails.Count;
                bool ok = true;
                if (card.Kind != QuestKind.Riddle)
                {
                    int want = card.Kind == QuestKind.Visit ? card.Count : 1;
                    if (card.Place != PlaceKind.None)
                    {
                        int at = Site(land, country, dice, card.Place);
                        Point by = default;
                        ok = at >= 0 && Beside(land, spots[at], out by);
                        if (ok)
                        {
                            if (card.Kind == QuestKind.Lead)
                                Put(SpotKind.Person, Ring.None, by, Face(by), .32f, (int)Person.Perrin);
                            else if (card.Kind != QuestKind.Clear)
                                Put(SpotKind.Errand, Ring.None, by, Face(by), .34f, slot);
                            if (card.Kind != QuestKind.Clear) { job.Spots.Add(spots.Count - 1); land.Keep(by, 1.4f); }
                            want--;
                            if (card.Kind is QuestKind.Clear || card.Foes > 0 && card.Kind == QuestKind.Visit)
                            {
                                job.FirstFoe = NextFoe();
                                Point f = Face(spots[at].At);
                                for (int i = 0; i < card.Foes; i++)
                                    if (Den(card.Foe, spots[at].At + f * (spots[at].Solid + 1.5f + .4f * i) + f.Right * (1.3f * (i - 1)))) job.Foes++;
                                ok = job.Foes == card.Foes;
                            }
                        }
                    }
                    for (; ok && want > 0; want--)
                    {
                        ok = Take(land, country, dice, card.Place == PlaceKind.None ? Lie.Any : Lie.Near, 26, .5f, out Point by, out _);
                        if (!ok) break;
                        Put(SpotKind.Errand, Ring.None, by, Face(by), .34f, slot);
                        job.Spots.Add(spots.Count - 1);
                    }
                }
                if (!ok)
                {
                    // Nowhere to put it. Nobody will ask for it.
                    spots.RemoveRange(before, spots.Count - before);
                    lairs.RemoveRange(dens, lairs.Count - dens);
                    trails.RemoveRange(ways, trails.Count - ways);
                    for (int i = before; i < before + 8; i++) places.Remove(i);
                    continue;
                }
                foreach (var s in spots) if (s.Kind == SpotKind.Person && s.Arg == (byte)giver) job.Goal = s.At + s.Facing * 1.6f;
                if (card.Kind == QuestKind.Race)
                {
                    // Time enough at a steady run, and not enough to stop.
                    Point a = Nearest(job.Goal), b = Nearest(spots[job.Spots[0]].At);
                    float way = MathF.Max(a.Distance(b), RoadBetween(a, b)) + b.Distance(spots[job.Spots[0]].At) + job.Goal.Distance(a);
                    job.Seconds = (int)(way / 4.1f) + 9;
                }
                jobs.Add(job);
            }
        }

        float RoadBetween(Point a, Point b)
        {
            float at = 0, from = -1, to = -1, near = float.MaxValue, far = float.MaxValue;
            for (int i = 1; i < island.Road.Count; i++)
            {
                Point p = island.Road[i];
                at += p.Distance(island.Road[i - 1]);
                if (p.Distance(a) < near) { near = p.Distance(a); from = at; }
                if (p.Distance(b) < far) { far = p.Distance(b); to = at; }
            }
            return MathF.Abs(to - from);
        }

        // Somewhere to stand right next to a landmark.
        bool Beside(Pitches land, in Spot by, out Point at)
        {
            foreach (float turn in new[] { .75f, -.75f, 1.2f, -1.2f, 0f, 1.6f, -1.6f })
            {
                Point way = Point.Forward(by.Facing.Yaw + turn);
                at = by.At + way * (by.Solid + 1.15f);
                var here = island.Sample(at);
                if (here.Depth > 0 || MathF.Abs(here.Y - by.Y) > .7f || !land.Walk(by.At + way * (by.Solid + .5f), at, .3f)) continue;
                bool free = true;
                foreach (var s in spots) free &= s.At.Distance(at) > s.Solid + .5f;
                if (free && land.RoadGap(at) > 1.2f) return true;
            }
            at = default;
            return false;
        }

        // The landmark an errand needs, new or already standing.
        int Site(Pitches land, Country2 country, Dice dice, PlaceKind kind)
        {
            foreach (var p in places) if (p.Value == kind) return p.Key;
            var card = Places.Card(kind);
            if (!Take(land, country, dice, card.Lie, 24, card.Solid, out Point at, out var trail)) return -1;
            // Whatever is scarce on this island is scarce here too.
            Ware first = card.First == Card.Scarce ? Card.Plenty : card.First, second = card.Second;
            if (second == Ware.None || dice.Chance(40)) second = dice.Chance(55) ? Card.Also : Card.Plenty;
            var b = dice.Chance(62) || card.Second == Ware.None ? new Lot(second) : default;
            int i = Put(SpotKind.Place, Ring.None, at, Face(at), card.Solid, (int)kind, -1, card.Coins,
                        new Lot(first, (byte)Math.Min((int)card.Count, Wares.Card(first).Stack)), b);
            places.Add(i, kind);
            if (kind == PlaceKind.Tower) Lookout = new TimberLookout(island, i, spots[i]);
            trails.Add(trail);
            for (int k = 0; k < card.Guards; k++) Den(card.Guard, at + Face(at) * (card.Solid + 1.4f) + Face(at).Right * (k * 1.6f - .8f));
            return i;
        }

        // Fill the country out until there is something round every corner.
        void Landmarks(Pitches land, Country2 country, Dice dice)
        {
            var bag = new List<PlaceKind>();
            for (var k = PlaceKind.Beacon; k < PlaceKind.Count; k++) if (!places.ContainsValue(k)) bag.Add(k);
            dice.Shuffle(bag);
            foreach (var kind in bag)
            {
                if (places.Count >= IslandRules.MostPlaces) break;
                Site(land, country, dice, kind);
            }
        }

        // What the theme has let loose between the town and the maze.
        void Dangers(Pitches land, Country2 country, Dice dice, RoadAt from)
        {
            if (!Card.Toll)
                for (int i = 0; i < Card.Days; i++)
                {
                    // Close to the road for things that wait, further off for things that hunt.
                    if (Card.Day == FoeKind.Briar)
                    {
                        for (int tries = 0; tries < 12; tries++)
                        {
                            Point road = from(.14f + .74f * (i + dice.Below(100) * .01f) / Card.Days, out Point ahead);
                            Point p = road + ahead.Right * ((dice.Below(2) * 2 - 1) * (3.6f + .02f * dice.Below(100)));
                            if (Maze.Contains(p) || !land.Clear(p, .9f, road: false) || p.Distance(island.Port.Center) < 30) continue;
                            Den(FoeKind.Briar, p);
                            land.Keep(p, 1.4f);
                            break;
                        }
                        continue;
                    }
                    if (Take(land, country, dice, Card.Day == FoeKind.Hound ? Lie.Trees : Lie.Any, 22, .8f, out Point at, out _)) Den(Card.Day, at);
                }
            for (int i = 0; i < Card.Nights + 2; i++)
            {
                // The last two are there for the night the graves open.
                Point p = from(.2f + .68f * i / MathF.Max(1, Card.Nights + 1), out _);
                walkers.Add(new FoeDen(i < Card.Nights ? Card.Night : FoeKind.Acolyte, p, -1));
            }
        }

        // Cover beside the road, with a view of it. Broken twigs and boot
        // prints give each one away to whoever looks on the way in.
        void Hides(Pitches land, Dice dice, RoadAt from)
        {
            var kinds = new[]
            {
                FoeKind.Rat, FoeKind.Acolyte, FoeKind.Briar, FoeKind.Rival, FoeKind.Rival, FoeKind.Hound, FoeKind.Rival, FoeKind.Acolyte
            };
            for (int band = 0; band < IslandRules.Hides; band++)
            {
                float best = float.MinValue;
                Point at = default, road = default;
                for (int k = 0; k < 9; k++)
                for (int side = -1; side <= 1; side += 2)
                foreach (float far in new[] { 5.5f, 7.5f })
                {
                    Point r = from(.12f + .76f * (band + (k + .5f) / 9) / IslandRules.Hides, out Point ahead);
                    Point p = r + ahead.Right * (side * far);
                    if (r.Distance(island.Port.Center) < 26 || Maze.Contains(p) || !Apart(p, 1.3f)) continue;
                    float merit = land.Stems(p, 9) + dice.Below(100) * .01f;
                    if (merit <= best || !land.Clear(p, .8f) || !land.Walk(Nearest(p), p, .4f)) continue;
                    best = merit; at = p; road = r;
                }
                if (best == float.MinValue) continue;
                land.Keep(at, 1.5f);
                int spot = Put(SpotKind.Blind, Ring.None, at, Face(at), .5f, band);
                var kind = band == 0 ? FoeKind.Rival : kinds[(int)Theme];
                ambushes.Add(new Ambush(at + Face(at) * 1.1f, road, kind, kind is FoeKind.Rat ? 3 : 2, spot));
            }
        }

        void Nights(Dice dice)
        {
            for (var d = (Dawn)0; d < Dawn.Count; d++)
                if (!(d == Dawn.Hounds && Card.Cold || d == Dawn.Fog && Theme == Theme.Ashen)) dawns.Add(d);
            dice.Shuffle(dawns);
            var finds = new List<int>();
            for (int i = 0; i < spots.Count; i++) if (spots[i].Kind is SpotKind.Place or SpotKind.Cairn or SpotKind.Wreck) finds.Add(i);
            if (finds.Count > 0) Looted = finds[dice.Below(finds.Count)];
            else dawns.Remove(Dawn.Thief);
            if (Card.Masked) Impostor = (Person)dice.Below(4);
        }

        void Overgrow(Dice dice)
        {
            if (!Card.Overgrown) return;
            var finds = new List<int>();
            for (int i = 0; i < spots.Count; i++)
                if (spots[i].Kind is SpotKind.Place or SpotKind.Cairn or SpotKind.Wreck or SpotKind.HollowTree) finds.Add(i);
            dice.Shuffle(finds);
            for (int i = 0; i < finds.Count * 2 / 3; i++) bramble.Add(finds[i]);
        }

        // How the island stands on a given morning.
        public bool Since(Dawn dawn, int day)
        {
            int at = dawns.IndexOf(dawn);
            return at >= 0 && at < day - 1;
        }
        public string Overnight(string text) => text.Replace("{looted}", Looted < 0 ? "" : Called(Looted));

        public string Called(int spot)
        {
            var s = spots[spot];
            if (Edition >= 3 && Place(spot) == PlaceKind.Trap)
                return Creel == null ? "the basket maker's bench" : "the eel baskets";
            return s.Kind switch
            {
                SpotKind.Place => Places.Card((PlaceKind)s.Arg).Name, SpotKind.Cairn => "the cairn",
                SpotKind.Wreck when (Wreckage)s.Arg == Wreckage.Cart => "the broken cart",
                SpotKind.Wreck when (Wreckage)s.Arg == Wreckage.Packs => "the lost packs",
                SpotKind.Wreck => "the wreck",
                SpotKind.HollowTree => "the hollow tree", _ => "it"
            };
        }
    }
}
