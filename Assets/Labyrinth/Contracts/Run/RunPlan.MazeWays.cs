using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        readonly HashSet<int> lofty = new HashSet<int>(); // courts built as a whole

        // A blind court seen from its only way in. X runs along the back wall
        // and Z from the middle towards the way in, both in metres.
        readonly struct Blind
        {
            internal readonly Point At, Ahead, Side;
            internal Blind(Point at, Point ahead) { At = at; Ahead = ahead; Side = ahead.Right; }
            internal Point P(float x, float z) => At + Side * x + Ahead * z;
            internal Point Turn(float x, float z) => new Point(MathF.Abs(Side.X) * x + MathF.Abs(Ahead.X) * z, MathF.Abs(Side.Z) * x + MathF.Abs(Ahead.Z) * z);
        }

        static GapKind GapOf(AreaKind area) => area switch
        {
            AreaKind.Ruins => GapKind.Boards, AreaKind.Alleys => GapKind.Boards, AreaKind.Clock => GapKind.Raft,
            AreaKind.Halls => GapKind.Rope, AreaKind.Crypt => GapKind.Rope, AreaKind.Flood => GapKind.Raft, _ => GapKind.Whole
        };

        void RaiseLofts(Pitches land, Dice dice, List<int> free)
        {
            var bays = Maze.Bays;
            var order = new List<Area>(areas);
            foreach (var area in order)
            {
                if (area.Kind == AreaKind.Heart) continue;
                int made = 0;
                for (int pass = 0; pass < 2 && made < 1 + area.Bays.Count / 24; pass++)
                foreach (int bay in area.Bays)
                {
                    if (made >= 1 + area.Bays.Count / 24) break;
                    if (bays[bay].Exits != 1 || !free.Contains(bay)) continue;
                    var gap = pass == 0 ? GapOf(area.Kind) : GapKind.Whole;
                    if (!Raise(land, bay, gap, dice)) continue;
                    free.Remove(bay);
                    lofty.Add(bay);
                    made++;
                }
            }
            // One court keeps turning you round, somewhere in the inner ring
            // if there is a place for it.
            for (Ring ring = Ring.Stone; ring >= Ring.Hedge && Turning < 0; ring--)
                foreach (int bay in free)
                    if (bays[bay].Ring == ring && bays[bay].Exits == 1 && Turn(land, bay, dice)) { free.Remove(bay); lofty.Add(bay); break; }
        }

        bool Raise(Pitches land, int bay, GapKind gap, Dice dice)
        {
            var place = Maze.Bays[bay];
            int exit = 0;
            while (!Maze.Open(bay, exit)) exit++;
            var n = new Nook(this, land, bay);
            var f = new Blind(place.At, Maze.Ways[exit]);
            // The strip along the back that the floor will hang over.
            n.Court.Ground(f.P(0, -4), f.Turn(5.4f, 1.4f), out float low, out float high);
            Point foot = f.P(-4.65f, 4.1f);
            float y0 = island.Sample(foot).Y, deck = high + 2.75f;
            if (deck - low > 5.2f || deck - y0 > 4.6f || deck - y0 < 1.8f) return false;
            if (Crest(f.P(0, -6), f.Side) < deck + .5f || !land.Clear(foot, .5f, false)) return false;
            var parts = new List<Built>();
            void Part(BuiltKind kind, float x, float z, float hx, float hz, float bottom, float top, int face = 0, int key = -1,
                      Point rise = default, Point travel = default, int period = 0) =>
                parts.Add(new Built(kind, n.Area, bay, f.P(x, z), f.Turn(hx, hz), bottom, top, face, rise, key, travel, period));
            // The stair climbs along the left wall to the floor.
            float climb = (deck - .03f - y0 - .12f) * .5f;
            Part(BuiltKind.Stairs, -4.67f, .55f, .74f, 3.15f, MathF.Min(low, y0) - .5f, deck - .03f - climb, 0, -1, f.Ahead * -climb);
            Part(BuiltKind.Deck, -3.9f, -4, 1.52f, 1.42f, deck - .28f, deck);
            Part(BuiltKind.Deck, 3.9f, -4, 1.52f, 1.42f, deck - .28f, deck, 1);
            Part(BuiltKind.Column, -2.55f, -2.75f, .14f, .14f, low - .4f, deck - .28f, 3);
            Part(BuiltKind.Column, 2.55f, -2.75f, .14f, .14f, low - .4f, deck - .28f, 3);
            int boards = Boards;
            switch (gap)
            {
                case GapKind.Boards:
                    for (int i = 0; i < 3; i++) Part(BuiltKind.Trap, (i - 1) * 1.6f, -4, .79f, 1.3f, deck - .14f, deck - .01f, i, boards + i);
                    if (boards + 3 > RunState.MostBoards) return false;
                    break;
                case GapKind.Raft:
                    Part(BuiltKind.Raft, 0, -4, .92f, 1.15f, deck - .2f, deck - .02f, 0, -1, default, f.Side * 1.42f, 300);
                    break;
                case GapKind.Rope:
                    // Iron stakes behind a parapet. Nobody could take them for anything else.
                    n.Court.Ground(f.P(0, -4), f.Turn(2.3f, 1.4f), out float pit, out float brim);
                    Part(BuiltKind.Rail, 0, -2.5f, 2.6f, .16f, pit - .4f, brim + 1.05f);
                    Part(BuiltKind.Rail, -2.5f, -4, .14f, 1.4f, pit - .4f, brim + 1.05f, 1);
                    Part(BuiltKind.Rail, 2.5f, -4, .14f, 1.4f, pit - .4f, brim + 1.05f, 1);
                    break;
                default:
                    Part(BuiltKind.Deck, 0, -4, 2.38f, 1.42f, deck - .28f, deck, 2);
                    break;
            }
            foreach (var part in parts) if (!n.Try(part, .2f)) return false;
            if (gap == GapKind.Boards) Boards += 3;
            foreach (var part in parts) Built.Add(part);

            if (gap == GapKind.Rope)
            {
                int first = spots.Count;
                PutAt(SpotKind.Swing, place.Ring, f.P(-2.75f, -4), deck, f.Side, 0, 0, first + 1);
                PutAt(SpotKind.Swing, place.Ring, f.P(2.75f, -4), deck, f.Side * -1f, 0, 0, first);
                stakes.Add((f.P(0, -4), f.Turn(2.34f, 1.4f), low));
            }
            Lot good = n.Area switch
            {
                AreaKind.Hedges => new Lot(Ware.Firepot, 2), AreaKind.Garden => new Lot(Ware.Tonic, 2), AreaKind.Ruins => new Lot(Ware.Axe),
                AreaKind.Alleys => new Lot(Ware.Jerkin), AreaKind.Halls => new Lot(Ware.Mail), AreaKind.Flood => new Lot(Ware.Rope),
                AreaKind.Library => new Lot(Ware.Flask, 2), AreaKind.Crypt => new Lot(Ware.Salt, 3), _ => new Lot(Ware.Maul)
            };
            var more = new[] { new Lot(Ware.Tonic), new Lot(Ware.Flask), new Lot(Ware.Bread, 2), new Lot(Ware.Firepot) };
            int chest = PutAt(SpotKind.Chest, place.Ring, f.P(4.55f, -4.6f), deck, f.Ahead, .55f, 0, -1, 4 + dice.Below(5), good, more[dice.Below(4)], new Lot(Ware.Bandage));
            int ladder = spots.Count;
            PutAt(SpotKind.Ladder, place.Ring, f.P(3.5f, -3.1f), deck, f.Ahead, 0, 1, ladder + 1);
            PutAt(SpotKind.Ladder, place.Ring, f.P(3.5f, -1.75f), island.Sample(f.P(3.5f, -1.75f)).Y, f.Ahead * -1f, 0, 2, ladder);
            land.Keep(f.P(3.5f, -1.6f), 1.1f);
            lofts.Add(new Loft(bay, n.Area, gap, foot, f.P(-4.3f, -4), f.P(-2.75f, -4), f.P(2.75f, -4), deck, chest, ladder));
            return true;
        }

        readonly List<(Point At, Point Half, float Y)> stakes = new List<(Point, Point, float)>();
        public IReadOnlyList<(Point At, Point Half, float Y)> Stakes => stakes;

        // A great pillar in a blind court, with a door painted on the side
        // nobody sees from the way in. Each time round the right way the door
        // stands wider. The third time, or the fourth, it is a door.
        bool Turn(Pitches land, int bay, Dice dice)
        {
            var place = Maze.Bays[bay];
            int exit = 0;
            while (!Maze.Open(bay, exit)) exit++;
            var n = new Nook(this, land, bay);
            var f = new Blind(place.At, Maze.Ways[exit]);
            Point at = f.P(0, -.4f);
            n.Court.Ground(at, f.Turn(1.9f, 1.9f), out float low, out float high);
            if (high - low > 1.9f || !n.Court.Room(at, new Point(3.4f, 3.4f), 0)) return false;
            float top = high + 5.6f, y = island.Sample(f.P(0, -1.5f)).Y;
            void Part(BuiltKind kind, float x, float z, float hx, float hz, float bottom, float height, int face, int key = -1) =>
                Built.Add(new Built(kind, n.Area, bay, f.P(x, z - .4f), f.Turn(hx, hz), bottom, height, face, key: key));
            Part(BuiltKind.Core, 0, .55f, 1.9f, 1.35f, low - .5f, top, 0);
            Part(BuiltKind.Core, -1.35f, -1.35f, .55f, .55f, low - .5f, top, 1);
            Part(BuiltKind.Core, 1.35f, -1.35f, .55f, .55f, low - .5f, top, 1);
            Part(BuiltKind.Core, 0, -1.35f, .8f, .55f, y + 2.3f, top, 2);
            Turning = PutAt(SpotKind.TurnCoffer, place.Ring, f.P(0, -1.35f), y, f.Ahead * -1f, .5f, 0, -1, 9,
                new Lot(Theme == Theme.Overgrown ? Ware.Axe : Ware.Maul), new Lot(Ware.Tonic), new Lot(Ware.Bandage, 2));
            Part(BuiltKind.Door, 0, -1.8f, .8f, .1f, low - .5f, y + 2.3f, 0, Turning);
            Laps = (2 + dice.Below(2)) * (dice.Below(2) == 0 ? 1 : -1);
            TurningAt = at;
            land.Keep(at, 3.4f);
            // The clue leans by the way in, where it can be read before trying.
            PutAt(SpotKind.Tablet, place.Ring, f.P(3.9f, 4.2f), island.Sample(f.P(3.9f, 4.2f)).Y, f.Ahead * -1f, .5f,
                  RunStory.MazeStones + (Laps < 0 ? 0 : 2) + (Math.Abs(Laps) == 3 ? 1 : 0));
            return true;
        }

        // Whatever punishes the careless, along the lanes of each area.
        void LayHazards(Pitches land, Dice dice)
        {
            var bays = Maze.Bays;
            bool Quiet(Point at, float reach)
            {
                foreach (var s in spots)
                    if (s.At.Distance(at) < reach + (s.Kind == SpotKind.Hearth ? 6 : s.Kind == SpotKind.Person ? 3.2f : s.Holds ? 1.2f : .8f)) return false;
                foreach (var s in spikes) if (s.At.Distance(at) < reach + 1.6f) return false;
                foreach (var h in hazards) if (h.At.Distance(at) < reach + h.Reach + 1) return false;
                return true;
            }
            // A court with nobody in it, nothing to find, to read or to climb.
            bool Idle(int bay)
            {
                foreach (var s in spots) if (Maze.Find(s.At) == bay) return false;
                foreach (var s in spikes) if (s.At.Distance(bays[bay].At) < 7) return false;
                return true;
            }
            // How far the way across is free to both sides, at the height of the blade.
            float Clear(int bay, Point at, Point side, float y)
            {
                float free = 5.3f;
                bool x = MathF.Abs(side.X) > .5f;
                foreach (var b in Built.All)
                {
                    if (b.Bay != bay || b.Top < y + .4f || b.Bottom > y + 2.6f) continue;
                    Point off = b.At - at;
                    if (MathF.Abs(off.Dot(side.Right)) - (x ? b.Half.Z : b.Half.X) > .3f) continue;
                    free = MathF.Min(free, MathF.Abs(off.Dot(side)) - (x ? b.Half.X : b.Half.Z));
                }
                return free;
            }
            void Lay(HazardKind kind, int bay, Point at, Point along, float reach, float phase) =>
                hazards.Add(new Hazard(kind, AreaOf(bay), bay, at, along, island.Sample(at).Y, reach, (int)(phase * Hazard.Period(kind, false))));
            foreach (var area in areas)
            {
                int turn = 0;
                foreach (int bay in area.Bays)
                {
                    if (bays[bay].Depth < 2 || lofty.Contains(bay) || dials.Contains(bay) || Puzzling(bay)) continue;
                    Point c = bays[bay].At;
                    int way = dice.Below(4);
                    for (int i = 0; i < 4 && !Maze.Open(bay, way); i++) way = (way + 1) & 3;
                    Point d = Maze.Ways[way], side = d.Right;
                    int hand = dice.Below(2) * 2 - 1;
                    int roll = dice.Below(100);
                    bool some = roll < 58 || turn++ == 0;
                    float phase = dice.Below(100) / 100f;
                    // A chimney and a pot on an upper sill are higher than a
                    // roof the survey left. An axe hangs from the roof.
                    float ceiling = area.Kind is AreaKind.Ruins or AreaKind.Alleys or AreaKind.Halls or AreaKind.Clock ? new Pitches.Court(land, c).Ceiling : float.MaxValue;
                    if (ceiling < float.MaxValue && area.Kind is AreaKind.Ruins or AreaKind.Alleys) continue;
                    // In most halls that have nothing else, and in none that do.
                    if (area.Kind == AreaKind.Halls) some = Idle(bay) && roll < 65;
                    if (area.Kind == AreaKind.Alleys)
                    {
                        // These belong to a house that is really there.
                        int mine = 0;
                        for (int i = 0; i < Built.All.Count && mine < 2; i++)
                        {
                            var b = Built.All[i];
                            if (b.Bay != bay || b.Kind != BuiltKind.House) continue;
                            Point off = c - b.At;
                            float dx = MathF.Abs(off.X) - b.Half.X, dz = MathF.Abs(off.Z) - b.Half.Z;
                            // The face that borders the lane.
                            bool alongX = dx > dz;
                            Point face = alongX ? new Point(MathF.Sign(off.X), 0) : new Point(0, MathF.Sign(off.Z));
                            if (dice.Below(100) < 55) continue;
                            Point at = b.At + face * ((alongX ? b.Half.X : b.Half.Z) + Hazard.WindowReach);
                            if (!Quiet(at, 1.1f)) continue;
                            Lay(HazardKind.Window, bay, at, face, 1.05f, phase + mine * .43f);
                            mine++;
                        }
                        continue;
                    }
                    if (!some) continue;
                    switch (area.Kind)
                    {
                        case AreaKind.Hedges:
                            for (int i = 0; i < 2; i++)
                            {
                                Point at = c + d * (3.9f * i) + side * (hand * (1 - 2 * i) * 1.05f);
                                if (Quiet(at, 1.2f)) Lay(HazardKind.Roots, bay, at, d, 1.25f, 0);
                            }
                            break;
                        case AreaKind.Garden:
                        {
                            Point at = c + d * 2.4f + side * (hand * 1.5f);
                            if (Quiet(at, 2.2f)) Lay(HazardKind.Bells, bay, at, d, 2.3f, phase);
                            break;
                        }
                        case AreaKind.Ruins:
                        {
                            Point at = c + d * 2.6f + side * (hand * 1.2f);
                            if (Quiet(at, 1.8f)) Lay(HazardKind.Chimney, bay, at, side * -hand, 1.7f, 0);
                            break;
                        }
                        case AreaKind.Halls:
                        case AreaKind.Clock:
                        {
                            // Across the first way out that has a level floor
                            // and room for the axe between what stands there.
                            for (int k = 0; k < 4; k++)
                            {
                                int w = (way + k) & 3;
                                if (!Maze.Open(bay, w) || Bar(bay, Maze.Beside(bay, w)) >= 0) continue;
                                d = Maze.Ways[w]; side = d.Right;
                                Point at = c + d * 3.4f;
                                float l = island.Sample(at - side * 2.6f).Y, m = island.Sample(at).Y, r = island.Sample(at + side * 2.6f).Y;
                                if (MathF.Abs(l - m) >= .55f || MathF.Abs(r - m) >= .55f || !Quiet(at, 1.6f)) continue;
                                // In steps, so that axes of one length are one mesh.
                                float hang = MathF.Min(Hazard.Gantry, MathF.Floor((ceiling - m - .25f) * 5) / 5);
                                float swing = MathF.Min(Hazard.Widest(hang), Clear(bay, at, side, m) - Hazard.AxeHalf - .1f);
                                if (hang < 2.6f || swing < 1.2f) continue;
                                hazards.Add(new Hazard(HazardKind.Axe, area.Kind, bay, at, side, m, 1.2f, (int)(phase * Hazard.Period(HazardKind.Axe, false)), hang, swing));
                                break;
                            }
                            break;
                        }
                    }
                }
            }
        }
    }
}
