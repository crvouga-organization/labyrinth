using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // How somebody gets across the hole in an upper floor.
    public enum GapKind : byte { Whole, Boards, Raft, Rope }

    // An upper floor in a blind court: stairs, a way over, something worth
    // the trouble, and a ladder down from it that stays down.
    public readonly struct Loft
    {
        public readonly short Bay, Chest, Ladder;    // spots. Ladder is its upper end
        public readonly GapKind Gap;
        public readonly AreaKind Area;
        public readonly Point Foot, Head, Near, Far; // where to stand, in walking order
        public readonly float Deck;
        public Loft(int bay, AreaKind area, GapKind gap, Point foot, Point head, Point near, Point far, float deck, int chest, int ladder)
        {
            Bay = (short)bay; Area = area; Gap = gap; Foot = foot; Head = head; Near = near; Far = far; Deck = deck;
            Chest = (short)chest; Ladder = (short)ladder;
        }
    }

    // A wall that rises out of the ground some time after the maze wakes.
    // It waits for whoever stands on it, and never cuts off a court.
    public readonly struct Riser
    {
        public const float Half = 5.4f, Thick = .45f, Height = 3.4f;
        public const int Rise = 60;
        public readonly Point At, Normal;
        public readonly float Y;
        public readonly short From, To;
        public readonly short Delay;   // seconds after waking
        public readonly AreaKind Area;
        public Riser(Point at, Point normal, float y, int from, int to, int delay, AreaKind area)
        {
            At = at; Normal = normal; Y = y; From = (short)from; To = (short)to; Delay = (short)delay; Area = area;
        }
        // Whether anything stands where the wall would come up.
        public bool Under(Point p, float pad)
        {
            Point d = p - At;
            return MathF.Abs(d.Dot(Normal)) < Thick + pad && MathF.Abs(d.Dot(Normal.Right)) < Half + pad;
        }
    }

    public sealed partial class RunPlan
    {
        readonly List<Area> areas = new List<Area>();
        readonly List<Hazard> hazards = new List<Hazard>();
        readonly List<Loft> lofts = new List<Loft>();
        readonly List<Riser> risers = new List<Riser>();
        byte[] areaOf = Array.Empty<byte>();

        public IReadOnlyList<Area> Areas => areas;
        public IReadOnlyList<Hazard> Hazards => hazards;
        public IReadOnlyList<Loft> Lofts => lofts;
        public IReadOnlyList<Riser> Risers => risers;
        public Buildings Built { get; } = new Buildings();

        // Radiant heat from the bowl to a resting sailor. The same wall
        // volumes stop a sight ray. Stairs and moving parts keep their
        // current heights, so standing over a flame is not standing by it.
        public bool ByHearth(in Spot fire, Point at, float? feet, RunState run)
        {
            float y = feet ?? island.Sample(at).Y;
            float bed = EmberY(fire);
            float rise = y - bed;
            if ((fire.At - at).Squared + rise * rise >= RunRules.FireReach * RunRules.FireReach) return false;
            return ClearEmbers(fire, at, bed + .8f, y + 1, RunRules.FireReach, run);
        }

        // The same stones that screen the heat screen the glass.
        // Measure from the actual coals, including a raised flood stand.
        public bool ReachesEmbers(in Spot fire, Point at, float y, float range, RunState run)
        {
            float from = EmberY(fire) + .8f;
            float rise = y - from;
            return (fire.At - at).Squared + rise * rise < range * range &&
                ClearEmbers(fire, at, from, y, range, run);
        }

        bool ClearEmbers(in Spot fire, Point at, float from, float to, float range, RunState run)
        {
            var walls = island.FittedWalls();
            for (int i = 0; i < walls.Count; i++)
            {
                Block b = walls[i];
                if (b.Contains(fire.At, range) &&
                    new MillPart(b, float.NegativeInfinity).Crosses(fire.At, from, at, to, 0, 0)) return false;
            }
            return !Built.Crosses(fire.At, from, at, to, run, run.Ticks);
        }

        public AreaKind AreaOf(int bay) => (uint)bay < (uint)areaOf.Length ? (AreaKind)areaOf[bay] : AreaKind.None;
        public AreaKind AreaAt(Point p) => areaOf.Length == 0 ? AreaKind.None : AreaOf(Maze.Find(p));

        IEnumerable<object> GrowMaze(Pitches land, Dice dice)
        {
            Divide(dice);
            var free = FreeCourts();
            RaiseLofts(land, dice, free);
            LeanLadders(land, free);
            PlanRisers(dice);
            if (Edition < 3) InstallRisers();
            SettleFolk(land, dice, free);
            yield return null;
            GrowPuzzles(land, new Dice(Seed, 0x50555a32));
            yield return null;
            LayDials(land, dice);
            RaiseStoreys(land, new Dice(Seed, 0x53544f52)); // its own, so that the other areas keep what they had
            yield return null;
            foreach (var _ in FillCourts(land, dice)) yield return null;
            yield return null;
            if (Edition >= 3)
            {
                ProtectReturn();
                InstallRisers();
            }
        }

        // Bays that hold nothing yet and that nobody has to cross.
        List<int> FreeCourts()
        {
            var bays = Maze.Bays;
            var taken = new HashSet<int>(Way);
            foreach (var s in spots) taken.Add(Maze.Find(s.At));
            foreach (var home in Guardians.For(island)) taken.Add(Maze.Find(home.At));
            var w = island.Works;
            foreach (var p in new[] { w.Pan, w.Ballast, w.Plate, w.Barrel, w.Pen, w.Den, w.Latch, w.Fruit, w.Chest }) taken.Add(Maze.Find(p));
            taken.Add(Maze.Entry); taken.Add(Maze.Gate); taken.Add(Maze.Heart);
            var free = new List<int>();
            for (int i = 0; i < bays.Count; i++)
                if (bays[i].Depth > 1 && bays[i].Gates == 0 && bays[i].Ring != Ring.Heart && !taken.Contains(i)) free.Add(i);
            return free;
        }

        // Each ring falls into a few districts of about the same size. They
        // spread from courts far apart until they meet.
        void Divide(Dice dice)
        {
            var bays = Maze.Bays;
            areaOf = new byte[bays.Count];
            for (Ring ring = Ring.Hedge; ring <= Ring.Heart; ring++)
            {
                var kinds = new List<AreaKind>();
                for (var k = AreaKind.None + 1; k < AreaKind.Count; k++) if (MazeAreas.Card(k).Ring == ring) kinds.Add(k);
                dice.Shuffle(kinds);
                var members = new List<int>();
                for (int i = 0; i < bays.Count; i++) if (bays[i].Ring == ring) members.Add(i);
                if (members.Count == 0) continue;
                int count = Math.Min(kinds.Count, Math.Max(1, (members.Count + 9) / 19));
                // The first starts where the ring is entered.
                int first = members[0];
                foreach (int i in members)
                    if (bays[i].Depth >= 0 && (bays[first].Depth < 0 || bays[i].Depth < bays[first].Depth)) first = i;
                var gap = new int[bays.Count];
                Array.Fill(gap, int.MaxValue);
                var fronts = new List<List<int>>();
                for (int a = 0; a < count; a++)
                {
                    int start = first;
                    if (a > 0)
                        foreach (int i in members)
                            if (gap[i] != int.MaxValue && (gap[start] == int.MaxValue || gap[i] > gap[start])) start = i;
                    if (areaOf[start] != 0) { count = a; break; }
                    areaOf[start] = (byte)kinds[a];
                    fronts.Add(new List<int> { start });
                    // Steps from the nearest start so far, within the ring.
                    var queue = new Queue<int>();
                    gap[start] = 0;
                    queue.Enqueue(start);
                    while (queue.Count > 0)
                    {
                        int i = queue.Dequeue();
                        for (int d = 0; d < 4; d++)
                        {
                            if (!Maze.Open(i, d)) continue;
                            int n = Maze.Beside(i, d);
                            if (bays[n].Ring != ring || gap[n] <= gap[i] + 1) continue;
                            gap[n] = gap[i] + 1;
                            queue.Enqueue(n);
                        }
                    }
                }
                // Turn about, one court at a time. Then whatever is cut off
                // takes after a neighbour through the wall.
                for (int pass = 0; pass < 2; pass++)
                for (bool grew = true; grew;)
                {
                    grew = false;
                    for (int a = 0; a < fronts.Count; a++)
                    {
                        bool found = false;
                        for (int k = 0; k < fronts[a].Count && !found; k++)
                        for (int d = 0; d < 4 && !found; d++)
                        {
                            int i = fronts[a][k], n = Maze.Beside(i, d);
                            if (n < 0 || areaOf[n] != 0 || bays[n].Ring != ring || pass == 0 && !Maze.Open(i, d)) continue;
                            areaOf[n] = (byte)kinds[a];
                            fronts[a].Add(n);
                            grew = found = true;
                        }
                    }
                }
                foreach (int i in members)
                    if (areaOf[i] == 0)
                    {
                        int near = -1;
                        foreach (int n in members)
                            if (areaOf[n] != 0 && (near < 0 || bays[n].At.Distance(bays[i].At) < bays[near].At.Distance(bays[i].At))) near = n;
                        fronts[kinds.IndexOf((AreaKind)areaOf[near])].Add(i);
                        areaOf[i] = areaOf[near];
                    }
                for (int a = 0; a < fronts.Count; a++)
                {
                    fronts[a].Sort();
                    areas.Add(new Area(kinds[a], ring, fronts[a], fronts[a][0]));
                }
            }
        }

        // Walls that come up on the way home. Together with those that fall
        // they still leave a way to every court.
        void PlanRisers(Dice dice)
        {
            var bays = Maze.Bays;
            int[] first = Route(Maze.Heart, Maze.Entry, fallen: true);
            for (int turn = 0; turn < RunRules.Risers; turn++)
            {
                int[] home = Route(Maze.Heart, Maze.Entry, fallen: true);
                var candidates = new List<int>();
                for (int k = 2; k + 2 < home.Length; k++) candidates.Add(k);
                dice.Shuffle(candidates);
                foreach (int k in candidates)
                {
                    int a = home[k], b = home[k + 1], d = 0;
                    while (Maze.Beside(a, d) != b) d++;
                    if ((bays[a].Gates | bays[b].Gates) != 0 || bays[a].Ring == Ring.Heart || bays[b].Ring == Ring.Heart) continue;
                    Point at = (bays[a].At + bays[b].At) * .5f;
                    bool close = false;
                    foreach (var s in spots) close |= s.At.Distance(at) < 5.5f && MathF.Abs((s.At - at).Dot(Maze.Ways[d])) < 1.7f + s.Solid;
                    foreach (var s in spikes) close |= s.At.Distance(at) < 6 && MathF.Abs((s.At - at).Dot(Maze.Ways[d])) < 1.7f;
                    if (close) continue;
                    // It should catch the crew before they are past it.
                    int delay = Math.Max(20, k * RunRules.RiserPace);
                    risers.Add(new Riser(at, Maze.Ways[d], island.Sample(at).Y, a, b, delay, AreaOf(a)));
                    int[] round = Route(Maze.Heart, Maze.Entry, fallen: true);
                    if (round.Length > home.Length && round.Length <= first.Length + RunRules.LongestDetour && Whole()) break;
                    risers.RemoveAt(risers.Count - 1);
                }
            }
        }

        // The proposed spans still reserve their foundations when furnishing
        // each court. Keep both ways out once the crew trips the shutters.
        void ProtectReturn()
        {
            if (falls.Count == 0 && risers.Count == 0) return;
            // Removing a span can only shorten a walk. Compare the
            // worst short walk with the best long one. This covers any
            // order of rising, including a wall held down by a body.
            int oldWay = Route(Maze.Heart, Maze.Entry, shortcut: false).Length;
            int direct = Route(Maze.Heart, Maze.Entry).Length;
            int limit = Math.Max(direct, oldWay - Maze.MinimumSaving);
            var loose = falls.ToArray();
            var rising = risers.ToArray();
            falls.Clear();
            risers.Clear();
            foreach (var wall in loose)
            {
                falls.Add(wall);
                if (!Useful()) falls.RemoveAt(falls.Count - 1);
            }
            foreach (var wall in rising)
            {
                risers.Add(wall);
                if (!Useful()) risers.RemoveAt(risers.Count - 1);
            }

            bool Useful()
            {
                int distance = Route(Maze.Heart, Maze.Entry, fallen: true).Length;
                return distance > 0 && distance <= limit &&
                    Route(Maze.Heart, Maze.Entry, shortcut: false, fallen: true).Length > 0;
            }
        }

        void InstallRisers()
        {
            for (int i = 0; i < risers.Count; i++)
            {
                var r = risers[i];
                Point half = new Point(MathF.Abs(r.Normal.X), MathF.Abs(r.Normal.Z)) * Riser.Thick +
                             new Point(MathF.Abs(r.Normal.Z), MathF.Abs(r.Normal.X)) * Riser.Half;
                Built.Add(new Built(BuiltKind.Riser, r.Area, r.From, r.At, half, r.Y - 2, r.Y + Riser.Height, key: i));
            }
        }

        bool Rises(int a, int b)
        {
            for (int i = 0; i < risers.Count; i++)
                if (risers[i].From == a && risers[i].To == b || risers[i].From == b && risers[i].To == a) return true;
            return false;
        }

        // ------------------------------------------------------------ ladders

        int PutAt(SpotKind kind, Ring ring, Point at, float y, Point facing, float solid, int arg = 0, int link = -1,
                  int coins = 0, Lot a = default, Lot b = default, Lot c = default)
        {
            spots.Add(new Spot(kind, ring, at, y, facing, solid, (byte)arg, (short)link, (byte)coins, a, b, c));
            return spots.Count - 1;
        }

        // Siting a crossing uses the survey, so fitting the surviving
        // courses cannot move a ladder or displace a later piece of work.
        public float Crest(Point edge, Point along) => Crest(island.Walls, edge, along);

        static float Crest(IReadOnlyList<Block> walls, Point edge, Point along)
        {
            float top = float.MinValue;
            for (int j = 0; j < walls.Count; j++)
                for (int i = -1; i <= 1; i++)
                {
                    Point p = edge + along * (i * .5f);
                    if (walls[j].Contains(p, .3f)) top = MathF.Max(top, walls.Profile(j).Head(p, .3f));
                }
            return top;
        }

        // Ladders lie along the top of a few walls. Whoever has gone the long
        // way round can let one down, and it stays down for everybody.
        void LeanLadders(Pitches land, List<int> free)
        {
            var bays = Maze.Bays;
            var found = new List<(int Gain, int Near, int Far, int Way)>();
            for (int i = 0; i < bays.Count; i++)
            for (int d = 0; d < 4; d++)
            {
                int n = Maze.Beside(i, d);
                if (n < 0 || Maze.Open(i, d) || bays[i].Depth < 1 || bays[n].Depth < 0 || bays[i].Ring > bays[n].Ring ||
                    bays[n].Ring == Ring.Heart || (bays[i].Gates | bays[n].Gates) != 0 || lofty.Contains(i) || lofty.Contains(n)) continue;
                int gain = bays[n].Depth - bays[i].Depth;
                if (gain < RunRules.LadderGain) continue;
                found.Add((gain, i, n, d));
            }
            // Prefer the great shortcuts, then the first in the chart.
            found.Sort((a, b) => a.Gain != b.Gain ? b.Gain.CompareTo(a.Gain) : a.Near != b.Near ? a.Near.CompareTo(b.Near) : a.Way.CompareTo(b.Way));
            var made = new List<Point>();
            var rings = new int[4];
            foreach (var (gain, i, n, d) in found)
            {
                if (made.Count == RunRules.Ladders) break;
                if (rings[(int)bays[i].Ring] == 3) continue;
                Point way = Maze.Ways[d], edge = bays[i].At + way * (Maze.Pitch * .5f);
                bool close = false;
                foreach (var p in made) close |= p.Distance(edge) < 3.5f * Maze.Pitch;
                if (close) continue;
                foreach (float along in new[] { 0f, 2.6f, -2.6f })
                {
                    Point at = edge + way.Right * along, near = at - way * 1.45f, far = at + way * 1.45f;
                    float top = Crest(at, way.Right);
                    if (!land.Foothold(near, .45f) || !land.Foothold(far, .45f) ||
                        !land.Foothold(near - way * 1.6f, .6f) || !land.Foothold(far + way * 1.6f, .6f)) continue;
                    float ya = island.Sample(near).Y, yb = island.Sample(far).Y;
                    if (top - MathF.Min(ya, yb) > 19 || top < MathF.Max(ya, yb) + 1) continue;
                    int first = spots.Count;
                    PutAt(SpotKind.Ladder, bays[i].Ring, near, ya, way, 0, 0, first + 1);
                    PutAt(SpotKind.Ladder, bays[n].Ring, far, yb, way * -1f, 0, 1, first);
                    land.Keep(near, 1.2f); land.Keep(far, 1.2f);
                    made.Add(edge);
                    rings[(int)bays[i].Ring]++;
                    free.Remove(i); free.Remove(n);
                    break;
                }
            }
        }

        // How high a climb to a spot goes before it comes down again: over the
        // wall between the two, or on to the floor.
        public float Brow(int to)
        {
            Spot b = spots[to], a = spots[b.Link];
            float crest = MathF.Max(a.Y, b.Y) + .12f;
            return Walled(a, b) ? MathF.Max(crest, Crest(island.FittedWalls(), (a.At + b.At) * .5f, a.Facing.Right) + .1f) : crest;
        }
        // The other ladders lead up to a floor. Their foot is number 2.
        static bool Walled(in Spot a, in Spot b) => a.Kind == SpotKind.Hold || a.Arg < 2 && b.Arg < 2;

        // Where somebody is, part of the way up a ladder, over a wall or
        // through the air on a rope. The far end is a spot, and so is this one.
        public void Carry(int to, float u, out Point at, out float y,
                          Point previous = default, float feet = 0, int ticks = 0)
        {
            Spot b = spots[to], a = spots[b.Link];
            u = Rules.Clamp(u, 0, 1);
            Point span = b.At - a.At;
            if (a.Kind == SpotKind.Swing)
            {
                float ease = u * u * (3 - 2 * u);
                at = a.At + span * ease;
                y = a.Y + (b.Y - a.Y) * ease - MathF.Sin(MathF.PI * ease) * .5f + .05f;
                return;
            }
            float crest = Brow(to);
            // An arm's length from the rungs, and close in on a rope.
            float reach = !Walled(a, b) ? .3f : a.Kind == SpotKind.Ladder ? .48f : .62f;
            float up = crest - a.Y, over = MathF.Max(.6f, span.Length), down = crest - b.Y, all = up + over + down, s = u * all;
            if (s < up) { at = a.At + a.Facing * reach; y = a.Y + s; }
            else if (s < up + over) { at = a.At + span * ((s - up) / over); y = crest; }
            else { at = b.At + b.Facing * reach; y = crest - (s - up - over); }
            if (u >= 1) { at = b.At; y = b.Y; }
            // An earlier expedition can resume beside a taller fitted wall.
            // Spread the missing rise over the remaining vertical travel
            // on that side. On the crossing itself every foot must be clear.
            if (ticks > 0 && Walled(a, b) && (s < up || s >= up + over) && at.Equals(previous))
            {
                float step = all / ticks;
                float behind = (s < up ? y - step : y + step) - feet;
                float left = s < up ? up - s : all - s;
                if (behind > .001f) y -= behind * (left / (left + step));
            }
            // The ground may bank up towards the foot of the wall.
            y = MathF.Max(y, island.Sample(at).Y + .02f);
        }

        // Ticks to get from one end to the other.
        public int Haul(int to)
        {
            Spot b = spots[to], a = spots[b.Link];
            if (a.Kind == SpotKind.Swing) return 42;
            Carry(to, .5f, out _, out float top);
            float metres = 2 * top - a.Y - b.Y;
            return (int)Rules.Clamp(metres / RunRules.ClimbPace * Rules.Hz + 12, 24, 220);
        }
    }
}
