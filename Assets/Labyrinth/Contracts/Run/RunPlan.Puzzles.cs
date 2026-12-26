using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Bars across a passage. They sink when the puzzle they answer to is
    // solved, and for good. When the maze wakes they sink in any case.
    public readonly struct PuzzleBar
    {
        public readonly Fall Wall;
        public readonly short Puzzle;
        public PuzzleBar(Fall wall, int puzzle) { Wall = wall; Puzzle = (short)puzzle; }
    }

    // Which puzzles a seed sets, where they stand and what they are good for.
    // Each ring has one that bars the way in and a few that only pay.
    public sealed partial class RunPlan
    {
        const int Optional = 3;    // in each ring, besides the one that bars the way
        public const byte Decor = 64; // a piece that is only in the way

        readonly List<Puzzle> puzzles = new List<Puzzle>();
        readonly List<PuzzleBar> bars = new List<PuzzleBar>();
        int[] fires;
        public IReadOnlyList<Puzzle> Puzzles => puzzles;
        public IReadOnlyList<PuzzleBar> Bars => bars;

        // Spots where a fire burns, or will once its puzzle is solved.
        public int[] Fires
        {
            get
            {
                if (fires != null) return fires;
                var list = new List<int>();
                for (int i = 0; i < spots.Count; i++) if (spots[i].Kind is SpotKind.Hearth or SpotKind.Brazier) list.Add(i);
                return fires = list.ToArray();
            }
        }

        // Whether a puzzle has this court to itself.
        bool Puzzling(int bay)
        {
            foreach (var p in puzzles) if (p.Bay == bay) return true;
            return false;
        }

        // The bar between two courts, or -1.
        public int Bar(int a, int b)
        {
            for (int i = 0; i < bars.Count; i++)
                if (bars[i].Wall.From == a && bars[i].Wall.To == b || bars[i].Wall.From == b && bars[i].Wall.To == a) return i;
            return -1;
        }

        partial void GrowPuzzles(Pitches land, Dice dice)
        {
            if (Way.Count < 6) return;
            var taken = Occupied();
            // Nothing to climb on where the flood comes through.
            var wet = new List<int>();
            for (int i = 0; i < Maze.Bays.Count; i++) if (AreaOf(i) == AreaKind.Flood && taken.Add(i)) wet.Add(i);
            var used = new HashSet<PuzzleKind>();
            var gifts = new List<PuzzleGift> { PuzzleGift.Ladder, PuzzleGift.Fire, PuzzleGift.Lights, PuzzleGift.Coffer, PuzzleGift.Coffer, PuzzleGift.Coffer };
            dice.Shuffle(gifts);
            foreach (var ring in new[] { Ring.Hedge, Ring.Stone })
            {
                var pool = new List<PuzzleKind>();
                for (var kind = PuzzleKind.Lamps; kind < PuzzleKind.Count; kind++)
                    if (ring == Ring.Hedge ? kind < PuzzleKind.Mirrors : kind >= PuzzleKind.Mirrors) pool.Add(kind);
                dice.Shuffle(pool);
                // Two equally small cuts can leave very different courts open.
                // If no controls fit on the entrance side, fill from the goal
                // to find the cut with the larger approach. Try dry ground first.
                for (int side = 0; side < (Edition >= 3 ? 2 : 1); side++)
                {
                    if (BarTheWay(land, dice, ring, pool, taken, used, side == 1)) break;
                    taken.ExceptWith(wet);
                    bool barred = BarTheWay(land, dice, ring, pool, taken, used, side == 1);
                    taken.UnionWith(wet);
                    if (barred) break;
                }
                int set = 0;
                void Trials(int count, bool flood)
                {
                    foreach (var kind in pool)
                    {
                        if (set == count) break;
                        var gift = flood ? PuzzleGift.Lights : gifts[(set + (ring == Ring.Stone ? Optional : 0)) % gifts.Count];
                        if (used.Contains(kind) || !Settle(land, dice, kind, ring, gift, taken, null)) continue;
                        used.Add(kind);
                        set++;
                    }
                }
                Trials(Optional, false);
                // Keep two side trials even where the dry courts are full of
                // rubble. Flood chambers can take light, but no ladder or fire.
                if (Edition >= 3 && set < 2)
                {
                    wet.RemoveAll(Puzzling);
                    taken.ExceptWith(wet);
                    Trials(2, true);
                    taken.UnionWith(wet);
                }
            }
            // The picture beside the bars is read from either side, so nothing
            // is put down in front of it.
            foreach (var bar in bars)
                for (int k = 0; k < 4; k++)
                    land.Keep(bar.Wall.At + bar.Wall.Normal.Right * ((k & 1) == 0 ? Fall.Half - .5f : .5f - Fall.Half) + bar.Wall.Normal * (k < 2 ? 1.9f : -1.9f), 1.1f);
        }

        // Courts with something in them already, and those nobody may block.
        HashSet<int> Occupied()
        {
            var taken = new HashSet<int> { Maze.Entry, Maze.Gate, Maze.Heart };
            foreach (var s in spots) taken.Add(Maze.Find(s.At));
            foreach (var l in lairs) if (!l.Woken) taken.Add(l.Bay);
            foreach (var home in Guardians.For(island)) taken.Add(Maze.Find(home.At));
            var w = island.Works;
            foreach (var p in new[] { w.Pan, w.Ballast, w.Plate, w.Barrel, w.Pen, w.Den, w.Latch, w.Fruit, w.Chest }) taken.Add(Maze.Find(p));
            for (int i = 0; i < Maze.Bays.Count; i++) if (Maze.Bays[i].Gates != 0 || Maze.Bays[i].Depth < 2) taken.Add(i);
            foreach (int bay in Way) taken.Add(bay);
            return taken;
        }

        // ------------------------------------------------- what bars the way

        bool Passage(int a, int b, Ring ring, out int way)
        {
            for (way = 0; way < 4; way++) if (Maze.Beside(a, way) == b) break;
            var bays = Maze.Bays;
            if (way == 4 || bays[a].Ring != ring || bays[b].Ring != ring || (bays[a].Gates & 1 << way) != 0 || Fallen(a, b) || Rises(a, b)) return false;
            Point edge = (bays[a].At + bays[b].At) * .5f, side = Maze.Ways[way].Right;
            foreach (var s in spikes) if (s.At.Distance(edge) < 6) return false;
            // Each bar stands on its own ground, but not over a ledge.
            float y = island.Sample(edge - side * 5).Y;
            for (float x = -4; x <= 5; x++)
            {
                var at = island.Sample(edge + side * x);
                if (at.Depth > .2f || MathF.Abs(at.Y - y) > .8f) return false;
                y = at.Y;
            }
            return true;
        }

        // The fewest passages that part the way in from the way on, no more
        // than four. All that lies near the entrance counts as the way in, or
        // all that lies near the end as the way on, so there is a choice of
        // places to bar.
        bool BarTheWay(Pitches land, Dice dice, Ring ring, List<PuzzleKind> pool, HashSet<int> taken, HashSet<PuzzleKind> used, bool fromGoal)
        {
            var bays = Maze.Bays;
            int count = bays.Count, goal = ring == Ring.Hedge ? Maze.Gate : Maze.Heart;
            bool deep = ring == Ring.Stone; // the short way home is open by then
            var room = new byte[count * 4]; // how many bars it takes: one, or it cannot be barred
            for (int i = 0; i < count; i++)
            {
                for (int d = 0; d < 4; d++)
                    if (Maze.Open(i, d) && (deep || !Shortcut(i, d))) room[i * 4 + d] = (byte)(Passage(i, Maze.Beside(i, d), ring, out _) ? 1 : 9);
            }
            var cuts = new List<(int Off, List<int> Edges, bool[] Near)>();
            int[] into = Steps(room, Maze.Entry), onward = Steps(room, goal);
            int distance = into[goal];
            if (fromGoal) (into, onward) = (onward, into);
            for (int k = 0; k < 2 * distance; k++)
            {
                bool even = k % 2 == 0;
                var edges = Part(room, into, even ? k / 2 : 0, onward, even ? 0 : k / 2, fromGoal, out var near);
                if (edges == null) continue;
                int inside = 0, all = 0;
                for (int i = 0; i < count; i++) if (bays[i].Ring == ring && bays[i].Depth >= 0) { all++; if (near[i]) inside++; }
                int share = inside * 100 / all;
                // Not on the doorstep, and as a rule with something left behind it.
                if (share < 15) continue;
                bool known = false;
                foreach (var cut in cuts) known |= cut.Edges.Count == edges.Count && cut.Edges[0] == edges[0] && cut.Edges[edges.Count - 1] == edges[edges.Count - 1];
                if (!known) cuts.Add((Math.Abs(share - 55) + 20 * edges.Count, edges, near));
            }
            if (cuts.Count == 0) return false;
            cuts.Sort((x, y) => x.Off != y.Off ? x.Off.CompareTo(y.Off) : x.Edges[0].CompareTo(y.Edges[0]));
            int start = dice.Below(Math.Min(3, cuts.Count));
            for (int n = 0; n < Math.Min(24, cuts.Count); n++)
            {
                var cut = cuts[(start + n) % cuts.Count];
                foreach (var kind in pool)
                {
                    // Skill and nerve are for those who ask for them.
                    if (used.Contains(kind) || kind is PuzzleKind.Drum or PuzzleKind.Watchers) continue;
                    if (!Settle(land, dice, kind, ring, PuzzleGift.Gate, taken, cut.Near)) continue;
                    used.Add(kind);
                    foreach (int edge in cut.Edges)
                    {
                        int a = edge >> 2, way = edge & 3, b = Maze.Beside(a, way);
                        Point at = (bays[a].At + bays[b].At) * .5f;
                        bars.Add(new PuzzleBar(new Fall(at, Maze.Ways[way], island.Sample(at).Y, a, b), puzzles.Count - 1));
                        land.Keep(at, 1.2f);
                    }
                    return true;
                }
            }
            return false;
        }

        // Smallest cut by filling the passages until no way is left. Each edge
        // is a court and a way out of it, seen from the near side.
        List<int> Part(byte[] room, int[] into, int first, int[] onward, int last, bool fromGoal, out bool[] near)
        {
            int count = Maze.Bays.Count;
            var flow = new sbyte[count * 4];
            var back = new int[count];
            var queue = new int[count];
            near = null;
            for (int filled = 0; ; filled++)
            {
                Array.Fill(back, -1);
                int tail = 0, goal = -1;
                for (int i = 0; i < count; i++)
                {
                    if (into[i] < 0 || into[i] > first) continue;
                    if (onward[i] <= last) return null;
                    back[i] = -2;
                    queue[tail++] = i;
                }
                for (int head = 0; head < tail && goal < 0; head++)
                {
                    int i = queue[head];
                    for (int d = 0; d < 4; d++)
                    {
                        int edge = i * 4 + d;
                        if (room[edge] - flow[edge] <= 0) continue;
                        int n = Maze.Beside(i, d);
                        if (back[n] != -1) continue;
                        back[n] = edge;
                        queue[tail++] = n;
                        if (onward[n] <= last) goal = n;
                    }
                }
                if (goal < 0) break;
                if (filled == 4) return null;
                for (int i = goal; back[i] != -2; i = back[i] >> 2)
                {
                    flow[back[i]]++;
                    flow[i * 4 + ((back[i] & 3) ^ 2)]--;
                }
            }
            near = new bool[count];
            // Always describe the bars from the entrance, including their
            // normals. Ignore any disconnected court on the far side.
            for (int i = 0; i < count; i++) near[i] = fromGoal ? back[i] == -1 && onward[i] >= 0 : back[i] != -1;
            var edges = new List<int>();
            for (int i = 0; i < count; i++)
                for (int d = 0; near[i] && d < 4; d++)
                    if (room[i * 4 + d] > 0 && !near[Maze.Beside(i, d)]) edges.Add(i * 4 + d);
            return edges.Count == 0 ? null : edges;
        }

        int[] Steps(byte[] room, int from)
        {
            var steps = new int[Maze.Bays.Count];
            Array.Fill(steps, -1);
            var queue = new int[steps.Length];
            int tail = 1;
            steps[queue[0] = from] = 0;
            for (int head = 0; head < tail; head++)
                for (int d = 0; d < 4; d++)
                {
                    if (room[queue[head] * 4 + d] == 0) continue;
                    int n = Maze.Beside(queue[head], d);
                    if (steps[n] >= 0) continue;
                    steps[n] = steps[queue[head]] + 1;
                    queue[tail++] = n;
                }
            return steps;
        }

        // ---------------------------------------------------- where it stands

        readonly struct Piece
        {
            internal readonly float X, Z, Solid;
            internal readonly byte Arg;
            internal readonly SpotKind Kind;
            internal Piece(float x, float z, float solid, int arg, SpotKind kind = SpotKind.Part)
            {
                X = x; Z = z; Solid = solid; Arg = (byte)arg; Kind = kind;
            }
        }

        bool Settle(Pitches land, Dice dice, PuzzleKind kind, Ring ring, PuzzleGift gift, HashSet<int> taken, bool[] near)
        {
            var bays = Maze.Bays;
            var open = new List<int>();
            for (int i = 0; i < bays.Count; i++)
                if (bays[i].Ring == ring && !taken.Contains(i) && (near == null || near[i])) open.Add(i);
            dice.Shuffle(open);
            // Blind courts first. They are where a crew goes looking.
            for (int pass = 0; pass < 2; pass++)
                foreach (int bay in open)
                {
                    if (bays[bay].Exits == 1 != (pass == 0) || near == null && pass == 0 && dice.Chance(20)) continue;
                    if (!Lay(land, dice, kind, bay, gift, near)) continue;
                    taken.Add(bay);
                    return true;
                }
            return false;
        }

        bool Lay(Pitches land, Dice dice, PuzzleKind kind, int bay, PuzzleGift gift, bool[] near)
        {
            var place = Maze.Bays[bay];
            int exit = -1;
            for (int d = 0; d < 4; d++)
                if (Maze.Open(bay, d) && (exit < 0 || Maze.Bays[Maze.Beside(bay, d)].Depth < Maze.Bays[Maze.Beside(bay, exit)].Depth)) exit = d;
            var p = new Puzzle { Kind = kind, Ring = place.Ring, Bay = bay, At = place.At, Ahead = Maze.Ways[exit], Gift = gift };
            // Level enough to stand things on, before anything is worked out.
            foreach (var at in new[] { (0f, 0f), (-2.6f, -2.6f), (2.6f, -2.6f), (-2.6f, 2.6f), (2.6f, 2.6f), (0f, -3.4f), (0f, 3.4f) })
                if (!land.Clear(p.Place(at.Item1, at.Item2), .45f, false)) return false;
            if (!Deal(p, dice)) return false;
            var pieces = new List<Piece>();
            Pieces(p, pieces);
            foreach (var piece in pieces) if (!Room(land, p, piece.X, piece.Z, piece.Solid)) return false;
            for (int i = 0; kind == PuzzleKind.Path && i < 16; i++) { Point t = Puzzles_Tile(i); if (!land.Clear(p.Place(t.X, t.Z), .4f, false)) return false; }
            for (int i = 0; kind == PuzzleKind.Model && i < 25; i++) if (!land.Clear(p.At + Contracts.Puzzles.ModelTile(i), .4f, false)) return false;
            for (int i = 0; kind == PuzzleKind.Drum && i < Contracts.Puzzles.Pads; i++) { Point t = Contracts.Puzzles.Pad(i); if (!land.Clear(p.Place(t.X, t.Z), .45f, false)) return false; }

            bool Free(float x, float z, float solid)
            {
                foreach (var piece in pieces)
                    if (MathF.Sqrt((piece.X - x) * (piece.X - x) + (piece.Z - z) * (piece.Z - z)) < piece.Solid + solid + .12f) return false;
                if (kind == PuzzleKind.Path && MathF.Abs(x) < 2.9f + solid && z < 2.7f + solid) return false;
                if (kind == PuzzleKind.Model && MathF.Abs(x) < 3.05f + solid && MathF.Abs(z) < 3.05f + solid) return false;
                if (kind == PuzzleKind.Channels && MathF.Abs(x) < 2.9f + solid && MathF.Abs(z) < 2.9f + solid) return false;
                return Room(land, p, x, z, solid);
            }
            (float, float)? Corner(float solid, params (float X, float Z)[] wanted)
            {
                foreach (var at in wanted) if (Free(at.X, at.Z, solid)) return at;
                return null;
            }
            var slab = Corner(.42f, (-3.95f, 3.95f), (3.95f, 3.95f), (-4.05f, 2.9f), (4.05f, 2.9f), (-2.2f, 4.1f), (2.2f, 4.1f), (-4.05f, 0), (4.05f, 0));
            if (slab == null) return false;
            pieces.Add(new Piece(slab.Value.Item1, slab.Value.Item2, .42f, 0, SpotKind.Riddle));
            var corners = new[] { (3.95f, -3.95f), (-3.95f, -3.95f), (3.95f, -2.9f), (-3.95f, -2.9f), (0f, -4.05f), (3.95f, 0f), (-3.95f, 0f), (2f, -3.95f), (-2f, -3.95f), (3.95f, 2.6f) };
            if (gift is PuzzleGift.Coffer or PuzzleGift.Fire)
            {
                float solid = gift == PuzzleGift.Fire ? .75f : .7f;
                var at = Corner(solid, corners);
                if (at == null) return false;
                pieces.Add(new Piece(at.Value.Item1, at.Value.Item2, solid, 0, gift == PuzzleGift.Fire ? SpotKind.Brazier : SpotKind.Prize));
            }

            // Three of them want to be told something that stands elsewhere.
            int told = -1;
            Point tale = default, look = default;
            if (Remote(kind))
            {
                // On the way in, a little before it, and never past its own bars.
                for (int k = Way.Count - 2; k > 1 && told < 0; k--)
                {
                    int b = Way[k];
                    if (Maze.Bays[b].Depth >= place.Depth || Maze.Bays[b].Ring == Ring.Heart || near != null && !near[b] || Maze.Bays[b].Gates != 0 || Told(b)) continue;
                    if (Stand(land, b, .42f, out tale, out look, corner: true)) told = b;
                }
                if (told < 0) return false;
            }

            int index = puzzles.Count, ladder = -1, wall = 0;
            if (gift == PuzzleGift.Ladder && !Rungs(land, p, pieces, out ladder, out wall)) { gift = p.Gift = PuzzleGift.Lights; }
            foreach (var piece in pieces)
            {
                Point at = p.Place(piece.X, piece.Z);
                Lot a = default, b = default, c = default;
                int coins = piece.Kind == SpotKind.Prize ? Prize(dice, p, out a, out b, out c) : 0;
                // The slab is read by whoever comes in, from beside the way.
                Point face = piece.Kind is SpotKind.Prize or SpotKind.Brazier ? Turned(piece.X, piece.Z, p) :
                    piece.Kind == SpotKind.Riddle && piece.Arg == 0 ? (p.Ahead.Right * -piece.X + p.Ahead * 2.2f).Unit : p.Ahead;
                int spot = Put(piece.Kind, place.Ring, at, face, piece.Solid, piece.Arg, index, coins, a, b, c);
                if (piece.Kind == SpotKind.Part && p.First < 0 && piece.Arg == 0) p.First = spot;
                if (piece.Kind == SpotKind.Riddle && piece.Arg == 0) p.Clue = spot;
                land.Keep(at, MathF.Max(piece.Solid, .3f) + .8f);
            }
            if (told >= 0)
            {
                p.Clue = Put(SpotKind.Riddle, Maze.Bays[told].Ring, tale, look, .42f, 1, index);
                p.Told = Ashore(land, dice, index);
            }
            if (gift == PuzzleGift.Ladder)
            {
                Point way = Maze.Ways[wall], edge = place.At + way * (Maze.Pitch * .5f);
                int first = p.Ladder = spots.Count;
                Put(SpotKind.Hold, place.Ring, edge - way * 1.7f, way, 0, 1, first + 1);
                Put(SpotKind.Hold, Maze.Bays[ladder].Ring, edge + way * 1.7f, way * -1f, 0, 1, first);
                land.Keep(edge - way * 1.7f, 1.2f); land.Keep(edge + way * 1.7f, 1.2f);
            }
            if (gift == PuzzleGift.Lights) p.Lamps = Shining(bay);
            land.Keep(place.At, 2.4f);
            puzzles.Add(p);
            return true;
        }

        static Point Puzzles_Tile(int i) => Contracts.Puzzles.PathTile(i);

        bool Room(Pitches land, Puzzle p, float x, float z, float solid)
        {
            Point at = p.Place(x, z), front = p.Place(0, 3.3f);
            return land.Clear(at, MathF.Max(.3f, solid + .1f), false) && land.Walk(front, at, .3f);
        }

        // Furniture against a wall looks into the court.
        static Point Turned(float x, float z, Puzzle p) =>
            z < -3 ? p.Ahead : MathF.Abs(x) < 3 ? p.Ahead * (z > 0 ? -1f : 1f) : p.Ahead.Right * (x > 0 ? -1f : 1f);

        bool Told(int bay)
        {
            foreach (var s in spots) if (Maze.Find(s.At) == bay && s.Kind == SpotKind.Riddle) return true;
            return false;
        }

        public static bool Remote(PuzzleKind kind) => kind is PuzzleKind.Stars or PuzzleKind.Clock or PuzzleKind.Echo;

        // The same thing told a second time, beside the road from the harbour.
        int Ashore(Pitches land, Dice dice, int puzzle)
        {
            if (island.Road.Count < 2) return -1;
            for (int n = 0; n < 40; n++)
            {
                Point road = Along(.22f + .55f * ((n * 7 + dice.Below(40)) % 40) / 40, out Point ahead);
                Point at = road + ahead.Right * ((n % 2 == 0 ? 1 : -1) * (3.1f + .4f * (n % 5)));
                if (Maze.Contains(at) || !land.Clear(at, .7f) || !land.Walk(Nearest(at), at, .4f)) continue;
                land.Keep(at, 1.4f);
                return Put(SpotKind.Riddle, Ring.None, at, (Nearest(at) - at).Unit, .42f, 1, puzzle);
            }
            return -1;
        }

        // A wall of its own court with a long walk between the two sides.
        bool Rungs(Pitches land, Puzzle p, List<Piece> pieces, out int beyond, out int way)
        {
            beyond = -1; way = 0;
            int most = 5;
            var here = Maze.Bays[p.Bay];
            for (int d = 0; d < 4; d++)
            {
                int n = Maze.Beside(p.Bay, d);
                if (n < 0 || Maze.Open(p.Bay, d) || Maze.Bays[n].Depth < 0 || (Maze.Bays[n].Gaps & 1 << (d ^ 2)) != 0 || Maze.Bays[n].Ring == Ring.Heart || lofty.Contains(n) ||
                    MathF.Abs(here.Y - Maze.Bays[n].Y) > 5) continue;
                Point edge = here.At + Maze.Ways[d] * (Maze.Pitch * .5f), near = edge - Maze.Ways[d] * 1.7f, far = edge + Maze.Ways[d] * 1.7f;
                if (!land.Clear(near, .45f, false) || !land.Clear(far, .45f, false)) continue;
                Point local = p.Local(near);
                bool free = true;
                foreach (var piece in pieces) free &= new Point(piece.X, piece.Z).Distance(local) > piece.Solid + .8f;
                int gain = Route(p.Bay, n).Length;
                if (!free || gain <= most) continue;
                most = gain; beyond = n; way = d;
            }
            return beyond >= 0;
        }

        // From here to the next lock, one stone at each opening.
        Point[] Shining(int bay)
        {
            var w = island.Works;
            var route = Route(bay, Maze.Find(Maze.Bays[bay].Ring == Ring.Hedge ? w.Pan : w.Plate), shortcut: false);
            var stones = new List<Point>();
            for (int k = 0; k + 1 < route.Length && stones.Count < 24; k++)
            {
                Point a = Maze.Bays[route[k]].At, b = Maze.Bays[route[k + 1]].At;
                foreach (float t in new[] { .25f, .75f })
                {
                    Point at = a + (b - a) * t + (b - a).Unit.Right * (k % 2 == 0 ? .5f : -.5f);
                    if (island.Sample(at).Depth < .05f) stones.Add(at);
                }
            }
            return stones.ToArray();
        }

        int Prize(Dice dice, Puzzle p, out Lot a, out Lot b, out Lot c)
        {
            var soft = new List<Lot> { new Lot(Ware.Bandage), new Lot(Ware.Flask), new Lot(Ware.Bread, 2), new Lot(Ware.Tonic), new Lot(Ware.Salt), new Lot(Ware.Firepot) };
            var hard = new List<Lot> { new Lot(Ware.Bandage, 2), new Lot(Ware.Tonic), new Lot(Ware.Firepot, 2), new Lot(Bane), new Lot(Ware.Rope), new Lot(Ware.Flask) };
            var from = p.Hard ? hard : soft;
            dice.Shuffle(from);
            a = from[0]; b = from[1]; c = default;
            if (p.Hard && dice.Chance(34)) c = new Lot(dice.Chance(50) ? Ware.Jerkin : Ware.Spear);
            return p.Hard ? 5 : 3;
        }

        void Pieces(Puzzle p, List<Piece> list)
        {
            void Part(float x, float z, float solid) => list.Add(new Piece(x, z, solid, p.Parts++));
            void Block(float x, float z, float solid) => list.Add(new Piece(x, z, solid, Decor));
            switch (p.Kind)
            {
                case PuzzleKind.Lamps: Part(-3, 2.2f, .38f); Part(3, 2.2f, .38f); Part(3, -2.4f, .38f); Part(-3, -2.4f, .38f); break;
                case PuzzleKind.Scales:
                    for (int i = 0; i < Contracts.Puzzles.ScaleStones; i++) Part(-3 + 1.5f * i, .7f, .3f);
                    Block(0, -2.3f, .6f); Block(-1.25f, -2.3f, .55f); Block(1.25f, -2.3f, .55f);
                    break;
                case PuzzleKind.Basin: Part(-2.5f, .9f, .3f); Part(0, 1.4f, .3f); Part(2.5f, .9f, .3f); Block(0, -1.8f, 1.3f); break;
                case PuzzleKind.Path: Part(3.2f, 3.55f, .28f); break;
                case PuzzleKind.Shadow:
                    Part(0, 2.4f, .3f);
                    if (p.Start.Length == 2) Part(0, -1.1f, .42f); else { Part(-1.25f, -1.1f, .42f); Part(1.25f, -1.1f, .42f); }
                    for (int i = -1; i <= 1; i++) Block(i * 1.3f, -4, .42f);
                    break;
                case PuzzleKind.Kings: for (int i = 0; i < 4; i++) Part(i is 0 or 3 ? -2.3f : 2.3f, i < 2 ? 1.3f : -2.1f, .46f); break;
                case PuzzleKind.Drum: Part(0, -.3f, .45f); break;
                case PuzzleKind.Mirrors:
                    for (int i = 3; i < p.Data.Length; i++) { Point at = Contracts.Puzzles.Cell(p.Data[i], Contracts.Puzzles.MirrorPitch); Part(at.X, at.Z, .32f); }
                    for (int i = 0; i < 3; i++) { Point at = Contracts.Puzzles.Slot(p.Data[i], Contracts.Puzzles.MirrorPitch, Contracts.Puzzles.SlotReach); Block(at.X, at.Z, .34f); }
                    break;
                case PuzzleKind.Channels:
                    for (int i = 0; i < 9; i++) { Point at = Contracts.Puzzles.Cell(i, Contracts.Puzzles.ChannelPitch); Part(at.X, at.Z, 0); }
                    for (int i = 0; i < 2; i++) { Point at = Contracts.Puzzles.Slot(p.Data[i], Contracts.Puzzles.ChannelPitch, Contracts.Puzzles.ChannelReach); Block(at.X, at.Z, .42f); }
                    break;
                case PuzzleKind.Organ:
                    for (int i = 0; i < Contracts.Puzzles.Pipes; i++) Part(2.7f - 1.8f * i, -2.3f, .34f); // the first on the left of whoever comes in
                    Part(-3.2f, 1.6f, .36f); Part(3.2f, 1.6f, .42f);
                    break;
                case PuzzleKind.Stars: for (int i = 0; i < Contracts.Puzzles.Sky; i++) { Point at = Contracts.Puzzles.Star(p, i); Part(at.X, at.Z, .26f); } break;
                case PuzzleKind.Clock: Part(-1.8f, -1.9f, .3f); Part(1.8f, -1.9f, .3f); Part(0, -.9f, .26f); Block(0, -3.6f, .75f); break;
                case PuzzleKind.Heads:
                    for (int i = 0; i < 3; i++) Part(-2.6f + 2.6f * i, -1.4f, .24f);
                    for (int i = 0; i < 3; i++) list.Add(new Piece(-2.6f + 2.6f * i, -3.6f, .5f, 2 + i, SpotKind.Riddle));
                    break;
                case PuzzleKind.Echo: Part(0, -2.4f, .62f); break;
                case PuzzleKind.Watchers:
                    Part(0, -3.6f, .5f);
                    for (int i = 0; i < 3; i++) { Point at = Contracts.Puzzles.Watcher(i); Block(at.X, at.Z, .4f); }
                    break;
            }
        }

        // ------------------------------------------------- what each one asks

        // Works out a question with an answer that can be found and reached
        // from wherever somebody leaves it. False asks for another court.
        bool Deal(Puzzle p, Dice dice)
        {
            bool hard = p.Hard;
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                {
                    var sizes = new List<byte> { 0, 1, 2, 3 };
                    dice.Shuffle(sizes);
                    p.Start = new byte[4]; p.Data = sizes.ToArray(); p.Key = p.Data;
                    return true;
                }
                case PuzzleKind.Scales:
                    for (int n = 0; n < 200; n++)
                    {
                        var weights = new List<byte> { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
                        dice.Shuffle(weights);
                        weights.RemoveRange(5, 4);
                        int target = weights[0] + weights[1] + weights[2], fits = 0;
                        for (int set = 1; set < 32; set++)
                        {
                            int sum = 0;
                            for (int i = 0; i < 5; i++) if ((set & 1 << i) != 0) sum += weights[i];
                            if (sum == target) fits++;
                        }
                        if (fits != 1 || target < 9) continue;
                        dice.Shuffle(weights);
                        weights.Add((byte)target);
                        p.Start = Array.Empty<byte>(); p.Data = weights.ToArray(); p.Key = p.Data;
                        return true;
                    }
                    return false;
                case PuzzleKind.Basin:
                    for (int n = 0; n < 200; n++)
                    {
                        int a = 3 + dice.Below(5), b = 2 + dice.Below(5), c = -1 - dice.Below(5), notch = 4 + dice.Below(8);
                        if (a == b || a == -c || b == -c) continue;
                        p.Data = new[] { (byte)(a + 16), (byte)(b + 16), (byte)(c + 16), (byte)notch };
                        int steps = Drain(p);
                        if (steps < 3 || steps > 4) continue;
                        p.Start = new byte[1]; p.Key = p.Data;
                        return true;
                    }
                    return false;
                case PuzzleKind.Path:
                    for (int n = 0; n < 200; n++)
                    {
                        var path = new List<byte> { (byte)dice.Below(4) };
                        while (path.Count < 9)
                        {
                            int at = path[path.Count - 1], way = dice.Below(4), side = Contracts.Puzzles.PathSide;
                            int x = at % side + (way == 0 ? 1 : way == 1 ? -1 : 0), row = at / side + (way >= 2 ? 1 : 0);
                            if (row == side) break;
                            if ((uint)x >= side || path.Contains((byte)(row * side + x))) { if (dice.Chance(30)) break; continue; }
                            path.Add((byte)(row * side + x));
                        }
                        if (path[path.Count - 1] / 4 != 3 || path.Count < 6 || path.Count > 7) continue;
                        p.Start = Array.Empty<byte>(); p.Key = path.ToArray(); p.Data = Array.Empty<byte>();
                        return true;
                    }
                    return false;
                case PuzzleKind.Shadow:
                {
                    int figures = 1 + dice.Below(2);
                    p.Key = new byte[1 + figures]; p.Start = new byte[1 + figures];
                    p.Key[0] = (byte)dice.Below(4);
                    p.Start[0] = (byte)((p.Key[0] + 1 + dice.Below(3)) % 4);
                    for (int i = 1; i <= figures; i++)
                    {
                        p.Key[i] = (byte)dice.Below(8);
                        p.Start[i] = (byte)((p.Key[i] + 2 + dice.Below(5)) % 8);
                    }
                    p.Data = (byte[])p.Key.Clone(); // painted on the screen
                    return true;
                }
                case PuzzleKind.Kings:
                {
                    var chain = new List<byte> { 0, 1, 2, 3 };
                    bool still = true;
                    while (still)
                    {
                        dice.Shuffle(chain);
                        still = false;
                        for (int i = 0; i < 4; i++) still |= chain[i] == i;
                    }
                    p.Data = chain.ToArray(); p.Key = new byte[4];
                    var far = Presses(p.Data);
                    int want = hard ? 5 : 3;
                    for (int n = 0; n < 400; n++)
                    {
                        int state = 1 + dice.Below(255);
                        if (far[state] < want || far[state] > want + 1) continue;
                        p.Start = new[] { (byte)(state & 3), (byte)(state >> 2 & 3), (byte)(state >> 4 & 3), (byte)(state >> 6) };
                        return true;
                    }
                    return false;
                }
                case PuzzleKind.Model: return DealModel(p, dice);
                case PuzzleKind.Drum:
                {
                    var beat = new byte[Contracts.Puzzles.DrumBeats];
                    int at = dice.Below(5);
                    for (int i = 0; i < beat.Length; i++) { beat[i] = (byte)at; at = (at + (dice.Chance(50) ? 1 : 4)) % 5; }
                    p.Start = new byte[2]; p.Data = beat; p.Key = beat;
                    return true;
                }
                case PuzzleKind.Mirrors: return DealMirrors(p, dice);
                case PuzzleKind.Channels: return DealChannels(p, dice);
                case PuzzleKind.Organ:
                    p.Key = new byte[4]; p.Start = new byte[4]; p.Data = Array.Empty<byte>();
                    for (int i = 0; i < 4; i++)
                    {
                        p.Key[i] = (byte)dice.Below(5);
                        if (i > 0 && p.Key[i] == p.Key[i - 1]) p.Key[i] = (byte)((p.Key[i] + 1) % 5);
                        p.Start[i] = (byte)((p.Key[i] + 1 + dice.Below(4)) % 5);
                    }
                    return true;
                case PuzzleKind.Stars:
                {
                    var figure = new List<byte> { (byte)dice.Below(9) };
                    for (int n = 0; figure.Count < 5 && n < 200; n++)
                    {
                        int at = figure[figure.Count - 1], x = at % 3 + dice.Below(3) - 1, z = at / 3 + dice.Below(3) - 1;
                        if ((uint)x < 3 && (uint)z < 3 && !figure.Contains((byte)(z * 3 + x))) figure.Add((byte)(z * 3 + x));
                        else if (dice.Chance(6)) figure.RemoveRange(1, figure.Count - 1);
                    }
                    if (figure.Count < 5) return false;
                    int mask = 0;
                    foreach (byte star in figure) mask |= 1 << star;
                    p.Data = new byte[16];
                    p.Data[0] = (byte)mask; p.Data[1] = (byte)(mask >> 8);
                    for (int i = 0; i < 9; i++) p.Data[2 + i] = (byte)dice.Below(64);
                    for (int i = 0; i < 5; i++) p.Data[11 + i] = figure[i];
                    p.Start = Array.Empty<byte>(); p.Key = p.Data;
                    return true;
                }
                case PuzzleKind.Clock:
                    p.Key = new[] { (byte)(1 + dice.Below(11)), (byte)dice.Below(4) };
                    p.Start = new byte[2]; p.Data = Array.Empty<byte>();
                    return true;
                case PuzzleKind.Heads:
                    p.Start = Array.Empty<byte>();
                    for (int n = 0; n < 400; n++)
                    {
                        p.Data = new byte[4];
                        int kinds = 0;
                        for (int i = 0; i < 3; i++)
                        {
                            int says = dice.Below(3), about = says == 2 ? (i + 1 + dice.Below(2)) % 3 : dice.Below(3);
                            p.Data[i] = (byte)(says << 4 | about);
                            kinds |= 1 << says;
                        }
                        p.Data[3] = (byte)(1 + dice.Below(2));
                        int under = -1, fits = 0;
                        for (int i = 0; i < 3; i++) if (Contracts.Puzzles.Fits(p, i) > 0) { fits++; under = i; }
                        if (fits != 1 || Contracts.Puzzles.Bits(kinds) < 2) continue;
                        p.Key = new[] { (byte)under };
                        return true;
                    }
                    return false;
                case PuzzleKind.Echo: p.Key = new[] { (byte)(2 + dice.Below(5)) }; p.Start = p.Data = Array.Empty<byte>(); return true;
                case PuzzleKind.Watchers:
                    p.Start = p.Key = Array.Empty<byte>();
                    for (int n = 0; n < 60; n++)
                    {
                        p.Data = new[] { (byte)dice.Below(32), (byte)dice.Below(32), (byte)dice.Below(32) };
                        if (Unseen(p, 3.2f) >= 3 && Unseen(p, 4) >= 3) return true;
                    }
                    return false;
                default: return false;
            }
        }

        // Fewest turns of a valve from empty to the notch, or 0 if some level
        // could be reached from which there is no way there at all.
        internal static int Drain(Puzzle p)
        {
            int depth = Contracts.Puzzles.BasinDepth, notch = Contracts.Puzzles.Notch(p), answer = 0;
            int After(int level, int valve)
            {
                level += Contracts.Puzzles.Pour(p, valve);
                return level > depth ? 0 : Math.Max(0, level);
            }
            for (int from = 0; from <= depth; from++)
            {
                var far = new int[depth + 1];
                Array.Fill(far, -1);
                var queue = new Queue<int>();
                queue.Enqueue(from);
                far[from] = 0;
                while (queue.Count > 0)
                {
                    int at = queue.Dequeue();
                    for (int v = 0; v < Contracts.Puzzles.Valves; v++) { int to = After(at, v); if (far[to] < 0) { far[to] = far[at] + 1; queue.Enqueue(to); } }
                }
                if (far[notch] < 0) return 0;
                if (from == 0) answer = far[notch];
            }
            return answer;
        }

        // How many pushes each arrangement of the four is from all alike.
        internal static int[] Presses(byte[] chain)
        {
            var far = new int[256];
            Array.Fill(far, -1);
            far[0] = 0;
            var queue = new Queue<int>();
            queue.Enqueue(0);
            Span<byte> kings = stackalloc byte[4];
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    for (int k = 0; k < 4; k++) kings[k] = (byte)(at >> 2 * k & 3);
                    for (int back = 0; back < 3; back++) Contracts.Puzzles.Push(kings, chain, i);
                    int to = kings[0] | kings[1] << 2 | kings[2] << 4 | kings[3] << 6;
                    if (far[to] >= 0) continue;
                    far[to] = far[at] + 1;
                    queue.Enqueue(to);
                }
            }
            return far;
        }

        // The courts round about, two each way, as they really are.
        bool DealModel(Puzzle p, Dice dice)
        {
            const int side = Contracts.Puzzles.ModelSide, here = Contracts.Puzzles.ModelHere;
            p.Data = new byte[1 + side * side];
            for (int i = 0; i < side * side; i++)
            {
                int bay = Maze.Find(p.At + new Point(i % side - 2, i / side - 2) * Maze.Pitch);
                if (bay < 0 || Maze.Bays[bay].Depth < 0) continue;
                byte seen = 16;
                for (int d = 0; d < 4; d++) if (Maze.Open(bay, d) && Contracts.Puzzles.ModelBeside(i, d) >= 0) seen |= (byte)(1 << d);
                p.Data[1 + i] = seen;
            }
            var far = new int[side * side];
            Array.Fill(far, -1);
            far[here] = 0;
            var queue = new Queue<int>();
            queue.Enqueue(here);
            var ends = new List<int>();
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                if (far[at] >= 4 && far[at] <= 8) ends.Add(at);
                for (int d = 0; d < 4; d++)
                {
                    if (!Contracts.Puzzles.ModelOpen(p, at, d)) continue;
                    int to = Contracts.Puzzles.ModelBeside(at, d);
                    if (far[to] >= 0) continue;
                    far[to] = far[at] + 1;
                    queue.Enqueue(to);
                }
            }
            if (ends.Count == 0) return false;
            p.Data[0] = (byte)ends[dice.Below(ends.Count)];
            p.Start = new byte[4]; p.Key = p.Data;
            return true;
        }

        static bool DealMirrors(Puzzle p, Dice dice)
        {
            for (int n = 0; n < 300; n++)
            {
                var cells = new List<byte> { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
                dice.Shuffle(cells);
                int count = 4 + dice.Below(2);
                p.Data = new byte[3 + count];
                for (int i = 0; i < count; i++) p.Data[3 + i] = cells[i];
                p.Data[0] = (byte)dice.Below(Contracts.Puzzles.Slots);
                byte[] Turns() { var t = new byte[count]; for (int i = 0; i < count; i++) t[i] = (byte)dice.Below(4); return t; }
                var key = Turns();
                var corners = new List<Point>();
                int slot = Contracts.Puzzles.Beam(p, key, corners);
                if (slot < 0 || slot == p.Data[0] || corners.Count < 5) continue;
                p.Data[1] = (byte)slot;
                p.Data[2] = 255;
                for (int k = 0; k < 60 && p.Data[2] == 255; k++)
                {
                    int other = Contracts.Puzzles.Beam(p, Turns());
                    if (other >= 0 && other != slot && other != p.Data[0]) p.Data[2] = (byte)other;
                }
                if (p.Data[2] == 255) continue;
                for (int k = 0; k < 60; k++)
                {
                    p.Start = Turns();
                    int at = Contracts.Puzzles.Beam(p, p.Start), off = 0;
                    for (int i = 0; i < count; i++) if (p.Start[i] != key[i]) off++;
                    if (at == slot || at == p.Data[2] || off < 3 || !Careful(p)) continue;
                    p.Key = key;
                    return true;
                }
            }
            return false;
        }

        // Whether somebody who thinks ahead can turn the mirrors one step at a
        // time from where they stand without ever waking the black eye.
        static bool Careful(Puzzle p)
        {
            int count = p.Data.Length - 3;
            var seen = new bool[1 << 2 * count];
            var next = new Queue<int>();
            var turns = new byte[count];
            int from = 0;
            for (int i = 0; i < count; i++) from |= p.Start[i] << 2 * i;
            next.Enqueue(from);
            seen[from] = true;
            while (next.Count > 0)
            {
                int at = next.Dequeue();
                for (int i = 0; i < count; i++) turns[i] = (byte)(at >> 2 * i & 3);
                int slot = Contracts.Puzzles.Beam(p, turns);
                if (slot == p.Data[1]) return true;
                if (slot == p.Data[2]) continue;
                for (int i = 0; i < count; i++)
                {
                    int to = at & ~(3 << 2 * i) | (turns[i] + 1 & 3) << 2 * i;
                    if (!seen[to]) { seen[to] = true; next.Enqueue(to); }
                }
            }
            return false;
        }

        static bool DealChannels(Puzzle p, Dice dice)
        {
            for (int n = 0; n < 400; n++)
            {
                // Let water find its own way across, then lift and turn the slabs.
                p.Data = new byte[2 + 9];
                p.Data[0] = (byte)dice.Below(Contracts.Puzzles.Slots);
                var key = new byte[9];
                for (int i = 0; i < 9; i++) { p.Data[2 + i] = (byte)(dice.Chance(38) ? 0 : 1); key[i] = (byte)dice.Below(4); }
                int slot = Contracts.Puzzles.Flow(p, key, out int wet);
                if (slot < 0 || slot == p.Data[0] || Contracts.Puzzles.Bits(wet) < 5) continue;
                p.Data[1] = (byte)slot;
                for (int k = 0; k < 40; k++)
                {
                    p.Start = new byte[9];
                    int off = 0;
                    for (int i = 0; i < 9; i++)
                    {
                        p.Start[i] = (byte)dice.Below(4);
                        if ((wet & 1 << i) != 0 && Contracts.Puzzles.Cut(p.Data[2 + i], p.Start[i]) != Contracts.Puzzles.Cut(p.Data[2 + i], key[i])) off++;
                    }
                    if (off < 3 || Contracts.Puzzles.Flow(p, p.Start, out _) == slot) continue;
                    p.Key = key;
                    return true;
                }
            }
            return false;
        }

        // How many starting moments in a round let somebody walk straight up
        // to the altar at this pace without being looked at.
        internal static int Unseen(Puzzle p, float pace)
        {
            int found = 0, period = Contracts.Puzzles.GazePeriod(p);
            for (int start = 0; start < period; start += 10)
            {
                bool seen = false;
                for (int t = 0; !seen; t += 3)
                {
                    float z = 3.5f - pace * t * Rules.Seconds;
                    if (z < Contracts.Puzzles.Lee) break;
                    seen = Contracts.Puzzles.Watched(p, new Point(0, z), start + t, .15f);
                }
                if (!seen) found++;
            }
            return found;
        }
    }
}
