using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Upper floors in the Empty Houses, along one blind side of a court: in by
    // the door, up a stair at the back, along a gallery whose boards are not
    // what they were, and over the room to whatever was left behind there.
    // Whoever comes through the boards stands in the same house, and walks out
    // by the same door.
    public sealed partial class RunPlan
    {
        readonly Dictionary<int, int> storeyed = new Dictionary<int, int>(); // court, and the side it stands on
        readonly List<(int Bay, Point At, float Yaw)> rooms = new List<(int, Point, float)>();

        // Courts of an area with nothing in them yet, and those with something.
        void Idle(Area area, Dice dice, List<int> idle, List<int> busy)
        {
            foreach (int bay in area.Bays)
            {
                if (Maze.Bays[bay].Depth < 1 || lofty.Contains(bay) || storeyed.ContainsKey(bay) || dials.Contains(bay) || Puzzling(bay)) continue;
                bool taken = false;
                foreach (var s in spots) taken |= Maze.Find(s.At) == bay;
                foreach (var den in lairs) taken |= den.Bay == bay && !den.Woken;
                (taken ? busy : idle).Add(bay);
            }
            dice.Shuffle(idle);
            dice.Shuffle(busy);
        }

        void RaiseStoreys(Pitches land, Dice dice)
        {
            foreach (var area in areas)
            {
                if (area.Kind != AreaKind.Ruins) continue;
                var courts = new List<int>();
                var busy = new List<int>();
                Idle(area, dice, courts, busy);
                courts.AddRange(busy);
                int made = 0;
                foreach (int bay in courts)
                {
                    if (made > area.Bays.Count / 4) break;
                    int turn = dice.Below(4), hand = dice.Below(2) * 2 - 1;
                    for (int k = 0; k < 8 && !storeyed.ContainsKey(bay); k++)
                        if (Storey(land, bay, (turn + k) & 3, k < 4 ? hand : -hand, dice)) made++;
                }
            }
        }

        // X runs along the blind wall from the stair to the far room, Z out
        // from the wall, both in metres.
        bool Storey(Pitches land, int bay, int back, int hand, Dice dice)
        {
            var n = new Nook(this, land, bay);
            if (n.Through(back) || Boards + 2 > RunState.MostBoards) return false;
            var f = new Blind(n.At, Maze.Ways[(back + 2) & 3]);
            Point P(float x, float z) => f.P(hand * x, z);
            for (int d = 0; d < 4; d++) if (d != ((back + 2) & 3) && n.Out[d] < 5.4f) return false;
            // Room for a head by the door and the stair. At the far end the
            // ground may rise a little further towards the floor.
            n.Court.Ground(P(0, -4), f.Turn(5.38f, 1.42f), out float low, out float crown);
            n.Court.Ground(P(-1.4f, -4), f.Turn(3.4f, 1.42f), out _, out float high);
            n.Court.Ground(P(-2.3f, -3.3f), f.Turn(1.6f, .7f), out float under, out _);
            Point foot = P(-.85f, -4.72f);
            float deck = high + 2.42f, y0 = island.Sample(foot).Y;
            if (deck - crown < 1.6f || deck - under > 3.3f || deck - y0 > 3.05f || Crest(P(0, -6), f.Side) < deck + .5f) return false;
            // Nor may the floor lead over a wall into the court beside it.
            foreach (int e in new[] { -1, 1 })
            {
                int side = 0;
                while (Maze.Ways[side].Dot(f.Side) * hand * e < .5f) side++;
                if (!n.Through(side) && Crest(P(e * 6, -4), f.Ahead) < deck + .5f) return false;
            }
            var parts = new List<Built>();
            void Part(BuiltKind kind, float x, float z, float hx, float hz, float bottom, float top, int face = 0, int key = -1, Point rise = default) =>
                parts.Add(new Built(kind, n.Area, bay, P(x, z), f.Turn(hx, hz), bottom, top, face, rise, key));
            float climb = (deck - .03f - y0 - .1f) * .5f;
            Part(BuiltKind.Stairs, -3.02f, -4.72f, 1.73f, .68f, MathF.Min(low, y0) - .5f, deck - .03f - climb, 0, -1, f.Side * (-hand * climb));
            Part(BuiltKind.Deck, -5.07f, -4, .32f, 1.42f, deck - .24f, deck);
            Part(BuiltKind.Deck, -4.32f, -3.29f, .43f, .71f, deck - .24f, deck, 1);
            Part(BuiltKind.Deck, 2.35f, -4, 3.03f, 1.42f, deck - .24f, deck, 2);
            // One plank in two only creaks, as long as nobody asks too much of it.
            int roll = dice.Below(100);
            for (int i = 0; i < 2; i++)
                Part(BuiltKind.Trap, -3.1f + 1.6f * i, -3.29f, .79f, .7f, deck - .14f, deck - .01f, (roll < 80 && i == roll % 2 || roll < 25 ? 4 : 0) + i, Boards + i);
            // The front of the house, with the doorway in it.
            Part(BuiltKind.Ruin, -3.2f, -2.72f, 2.15f, .12f, low - .4f, deck - .26f, dice.Below(4));
            Part(BuiltKind.Ruin, 3.2f, -2.72f, 2.15f, .12f, low - .4f, deck - .26f, dice.Below(4));
            foreach (var part in parts) if (!n.Try(part, .2f)) return false;
            if (!land.Clear(P(3.5f, -1.6f), .5f, false)) return false;
            Boards += 2;
            foreach (var part in parts) Built.Add(part);

            var place = Maze.Bays[bay];
            var left = new[] { new Lot(Ware.Bread, 2), new Lot(Ware.Flask), new Lot(Ware.Bandage), new Lot(Ware.Whetstone), new Lot(Ware.Firepot), new Lot(Ware.Rope), new Lot(Ware.Planks) };
            int chest = PutAt(SpotKind.Chest, place.Ring, P(4.7f, -4.66f), deck, f.Ahead, .55f, 0, -1, 2 + dice.Below(4), left[dice.Below(left.Length)]);
            int ladder = spots.Count;
            PutAt(SpotKind.Ladder, place.Ring, P(3.5f, -3.1f), deck, f.Ahead, 0, 1, ladder + 1);
            PutAt(SpotKind.Ladder, place.Ring, P(3.5f, -1.75f), island.Sample(P(3.5f, -1.75f)).Y, f.Ahead * -1f, 0, 2, ladder);
            land.Keep(P(3.5f, -1.6f), 1.1f);
            land.Keep(P(0, -2.4f), 1);   // the doorway
            lofts.Add(new Loft(bay, n.Area, GapKind.Boards, foot, P(-5.05f, -4.72f), P(-4.4f, -3.29f), P(-.2f, -3.29f), deck, chest, ladder));
            storeyed.Add(bay, back);
            rooms.Add((bay, P(3.3f, -4.1f), (f.Side * -hand).Yaw));
            return true;
        }

        // Something has moved into about half of the rooms below. It is at
        // home at the far end, where it can be heard and seen from the door.
        // More of them lie behind the fronts of courts with nothing in them.
        void Lodge(Pitches land, Dice dice)
        {
            foreach (var area in areas)
            {
                if (area.Kind != AreaKind.Ruins) continue;
                var idle = new List<int>();
                Idle(area, dice, idle, new List<int>());
                foreach (int bay in idle)
                {
                    bool quiet = dice.Below(100) < 60;
                    foreach (var h in hazards) quiet &= h.Bay != bay;
                    if (quiet && Corner(land, bay, dice.Below(4), out Point at)) rooms.Add((bay, at, (Maze.Bays[bay].At - at).Yaw));
                }
            }
            foreach (var (bay, at, yaw) in rooms)
            {
                bool guarded = false;
                foreach (var den in lairs) guarded |= den.Bay == bay && !den.Woken;
                int roll = dice.Below(100);
                if (guarded || roll >= (storeyed.ContainsKey(bay) ? 60 : 100)) continue;
                int had = lairs.Count;
                if (roll < 34) for (int i = 0; i < 3; i++) lairs.Add(new FoeDen(FoeKind.Rat, at + Maze.Ways[i] * .7f, bay, 1, false, yaw));
                else lairs.Add(new FoeDen(roll < 48 ? FoeKind.Pilferer : FoeKind.Briar, at, bay, 1, false, yaw));
                if (AtFire(had)) lairs.RemoveRange(had, lairs.Count - had);
            }
        }

        // A corner of a court with room to lie in, out of sight of the lane if
        // there is one.
        bool Corner(Pitches land, int bay, int from, out Point at)
        {
            var court = new Pitches.Court(land, Maze.Bays[bay].At);
            at = default;
            foreach (bool hidden in new[] { true, false })
                for (int k = 0; k < 12; k++)
                {
                    Point a = Maze.Ways[(from + k) & 3], b = Maze.Ways[(from + k + 1) & 3];
                    at = court.At + a * (k < 4 ? 4 : k < 8 ? 3.4f : 4.3f) + b * (k < 4 ? 4 : k < 8 ? 4.3f : 3.4f);
                    if (court.Taken(at, .8f) || MathF.Abs(island.Sample(at).Y - Maze.Bays[bay].Y) > 1.2f) continue;
                    bool room = true, behind = false;
                    foreach (var box in Built.All)
                    {
                        if (box.Bay != bay) continue;
                        room &= box.Gap(at) > .6f;
                        behind |= box.Kind == BuiltKind.Ruin && box.Gap(at + (court.At - at) * .45f) < .5f;
                    }
                    if (room && (behind || !hidden)) return true;
                }
            return false;
        }
    }
}
