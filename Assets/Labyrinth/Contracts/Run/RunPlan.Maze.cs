using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        int Put(SpotKind kind, Ring ring, Point at, Point facing, float solid, int arg = 0, int link = -1,
                int coins = 0, Lot a = default, Lot b = default, Lot c = default)
        {
            spots.Add(new Spot(kind, ring, at, island.Sample(at).Y, facing, solid, (byte)arg, (short)link, (byte)coins, a, b, c));
            return spots.Count - 1;
        }

        // Keep the way through a bay open. Prefer the wall opposite the only
        // entrance, then the corners.
        bool Stand(Pitches land, int bay, float solid, out Point at, out Point facing, bool corner = false)
        {
            var place = Maze.Bays[bay];
            int exit = 0;
            while (exit < 3 && !Maze.Open(bay, exit)) exit++;
            Point ahead = Maze.Ways[exit], side = ahead.Right;
            facing = ahead;
            for (int pass = 0; pass < 2; pass++)
            foreach (float depth in new[] { 4.1f, 3.2f, 2.2f })
            foreach (float across in corner ? new[] { 4, -4, 3.2f, -3.2f, 2.4f, -2.4f } : new[] { 0f, 2, -2, 4, -4 })
            {
                at = place.At - ahead * depth + side * across;
                if (pass == 1) at = place.At + ahead * (depth * .5f) + side * across;
                if (!land.Clear(at, solid + .15f, road: false) || !land.Walk(place.At, at, .4f)) continue;
                land.Keep(at, solid + .8f);
                return true;
            }
            at = default;
            return false;
        }

        void SettleMaze(Pitches land, Dice dice)
        {
            var bays = Maze.Bays;
            var used = new HashSet<int> { Maze.Entry, Maze.Gate, Maze.Heart };
            var w = island.Works;
            foreach (var p in new[] { w.Pan, w.Ballast, w.Plate, w.Barrel, w.Pen, w.Den, w.Latch, w.Fruit, w.Chest })
            {
                used.Add(Maze.Find(p));
                land.Keep(p, 2.4f);
            }
            foreach (var gate in new[] { w.Entrance, w.Lock, w.Shortcut, w.Sluice })
            {
                used.Add(Maze.Find(gate.Along(6))); used.Add(Maze.Find(gate.Along(-6)));
                land.Keep(gate.Center, 2.6f);
            }
            foreach (var home in Guardians.For(island)) used.Add(Maze.Find(home.At));
            for (int i = 0; i < bays.Count; i++) if (bays[i].Ring == Ring.Heart || bays[i].Depth < 0) used.Add(i);
            var way = new HashSet<int>(Way);

            // Blind returns first, nearest the entrance first. Then any bay
            // that a crew can miss.
            List<int> Quiet(Ring ring)
            {
                var ends = new List<int>();
                for (int i = 0; i < bays.Count; i++)
                    if (bays[i].Ring == ring && !used.Contains(i) && !way.Contains(i)) ends.Add(i);
                ends.Sort((a, b) =>
                {
                    int by = (bays[a].Exits == 1 ? 0 : 1).CompareTo(bays[b].Exits == 1 ? 0 : 1);
                    if (by == 0) by = bays[a].Depth.CompareTo(bays[b].Depth);
                    return by != 0 ? by : a.CompareTo(b);
                });
                int blind = 0;
                while (blind < ends.Count && bays[ends[blind]].Exits == 1) blind++;
                if (blind >= 7) ends.RemoveRange(blind, ends.Count - blind);
                return ends;
            }
            // Start at the wanted depth and look on until something fits.
            int Claim(Ring ring, int percent, Func<int, bool> fit)
            {
                var ends = Quiet(ring);
                for (int i = 0; i < ends.Count; i++)
                {
                    int bay = ends[(ends.Count * percent / 100 + i) % ends.Count];
                    if (!fit(bay)) continue;
                    used.Add(bay);
                    return bay;
                }
                return -1;
            }
            bool Fit(SpotKind kind, int bay, float solid, out Point at, int arg = 0, int coins = 0,
                     Lot a = default, Lot b = default, Lot c = default, bool corner = false)
            {
                at = default;
                if (bay < 0 || !Stand(land, bay, solid, out at, out Point facing, corner)) return false;
                Put(kind, bays[bay].Ring, at, facing, solid, arg, -1, coins, a, b, c);
                return true;
            }

            // The hedge ring: people, a key and a first safe fire.
            int rest = Claim(Ring.Hedge, 22, bay => Fit(SpotKind.Hearth, bay, .75f, out _));
            if (!Fit(SpotKind.Person, rest, .8f, out _, (int)Person.Peddler, corner: true))
                Claim(Ring.Hedge, 25, bay => Fit(SpotKind.Person, bay, .8f, out _, (int)Person.Peddler));
            Claim(Ring.Hedge, 92, bay => Fit(SpotKind.Person, bay, .6f, out _, (int)Person.Tobin));
            Claim(Ring.Hedge, 55, bay => Fit(SpotKind.Fallen, bay, .5f, out _, 1, 3, new Lot(Ware.Key), new Lot(Ware.Bread, 2)));
            Claim(Ring.Hedge, 75, bay => Fit(SpotKind.KeyCoffer, bay, .7f, out _, 0, 9, new Lot(Ware.Mail), new Lot(Ware.Bandage, 2)));
            Claim(Ring.Hedge, 35, bay => Fit(SpotKind.Chest, bay, .7f, out _, 0, 5, new Lot(Ware.Firepot, 2), new Lot(Ware.Flask)));
            // The stone ring: two puzzles, each with its answer inside.
            Claim(Ring.Stone, 20, bay => Fit(SpotKind.Hearth, bay, .75f, out _));
            Claim(Ring.Stone, 50, bay => Pillars(land, bay));
            Claim(Ring.Stone, 80, bay => Bells(land, bay));
            Claim(Ring.Stone, 40, bay => Fit(SpotKind.Chest, bay, .7f, out _, 0, 6, new Lot(Ware.Bandage, 2), new Lot(Ware.Salt)));
            Claim(Ring.Stone, 65, bay => Fit(SpotKind.Fallen, bay, .5f, out _, 2, 4, new Lot(Ware.Rope), new Lot(Ware.Firepot)));

            // Along the way itself, so that no seed starves a crew.
            var supplies = new[]
            {
                new Lot(Ware.Flask), new Lot(Ware.Bandage), new Lot(Ware.Bread, 2),
                Theme == Theme.Plague ? new Lot(Ware.Tonic) : new Lot(Ware.Bandage), new Lot(Ware.Flask), new Lot(Ware.Firepot),
                new Lot(Ware.Bandage), new Lot(Ware.Flask)
            };
            int given = 0, tablets = 0;
            bool mural = false, ansel = false, runeMural = false;
            for (int k = 2; k < Way.Count; k++)
            {
                int bay = Way[k];
                if (used.Contains(bay)) continue;
                var ring = bays[bay].Ring;
                if (ring == Ring.Stone && !mural)
                {
                    if (mural = Fit(SpotKind.Mural, bay, .6f, out _, 2, corner: true)) used.Add(bay);
                    continue;
                }
                if (ring == Ring.Stone && !runeMural && k > 3)
                {
                    if (runeMural = Fit(SpotKind.Mural, bay, .6f, out _, 1, corner: true)) used.Add(bay);
                    continue;
                }
                if (ring == Ring.Hedge && !ansel && k >= 6)
                {
                    if (ansel = Fit(SpotKind.Person, bay, .6f, out _, (int)Person.Ansel, corner: true)) used.Add(bay);
                    continue;
                }
                if (k % 4 == 2 && given < supplies.Length)
                {
                    if (Fit(SpotKind.Barrel, bay, .5f, out _, 0, 1 + dice.Below(2), supplies[given], corner: true)) given++;
                }
                else if (k % 7 == 5 && tablets < 3)
                {
                    if (Fit(SpotKind.Tablet, bay, .5f, out _, 3 + tablets, corner: true)) tablets++;
                }
            }

            Climb(land, used);
            LaySpikes(land);
            DropWalls(dice);
            Populate(dice, used, way);
        }

        // Three turning pillars in front of a coffer.
        bool Pillars(Pitches land, int bay)
        {
            var place = Maze.Bays[bay];
            int exit = 0;
            while (exit < 3 && !Maze.Open(bay, exit)) exit++;
            Point ahead = Maze.Ways[exit], side = ahead.Right;
            Point back = place.At - ahead * 4;
            if (!land.Clear(back, .7f, false)) return false;
            for (int i = 0; i < 3; i++)
                if (!land.Clear(place.At - ahead * .8f + side * ((i - 1) * 3), .45f, false)) return false;
            land.Keep(back, 1);
            for (int i = 0; i < 3; i++)
            {
                Point at = place.At - ahead * .8f + side * ((i - 1) * 3);
                Put(SpotKind.Rune, place.Ring, at, ahead, .42f, i);
                land.Keep(at, 1);
            }
            Put(SpotKind.RuneCoffer, place.Ring, back, ahead, .7f, 0, -1, 12,
                new Lot(Theme == Theme.Overgrown ? Ware.Axe : Ware.Maul), new Lot(Ware.Bandage, 2), new Lot(Ware.Tonic));
            return true;
        }

        // Listen to the chime, then ring the bells in the same order.
        bool Bells(Pitches land, int bay)
        {
            var place = Maze.Bays[bay];
            int exit = 0;
            while (exit < 3 && !Maze.Open(bay, exit)) exit++;
            Point ahead = Maze.Ways[exit], side = ahead.Right;
            Point back = place.At - ahead * 4;
            Point Place(int i) => place.At + ahead * (i % 3 == 0 ? .4f : -1.6f) + side * (i * 2.5f - 3.75f);
            Point altar = place.At + ahead * 2.6f + side * 3.4f;
            if (!land.Clear(back, .7f, false) || !land.Clear(altar, .5f, false)) return false;
            for (int i = 0; i < 4; i++) if (!land.Clear(Place(i), .35f, false)) return false;
            land.Keep(back, 1);
            for (int i = 0; i < 4; i++)
            {
                Point at = Place(i);
                Put(SpotKind.Bell, place.Ring, at, ahead, .3f, i);
                land.Keep(at, .9f);
            }
            Put(SpotKind.Chime, place.Ring, altar, ahead, .5f);
            Put(SpotKind.BellCoffer, place.Ring, back, ahead, .7f, 0, -1, 8,
                new Lot(Bane, Bane == Ware.Handbell ? (byte)1 : (byte)3), new Lot(Ware.Bandage, 2), new Lot(Ware.Jerkin));
            return true;
        }

        // Staples in the wall between the rings. A rope here is a second way
        // past the weight lock, in and out, with or without the load.
        void Climb(Pitches land, HashSet<int> used)
        {
            var bays = Maze.Bays;
            int best = -1, dir = 0, saved = 7;
            for (int i = 0; i < bays.Count; i++)
            for (int d = 0; d < 4; d++)
            {
                int n = Maze.Beside(i, d);
                if (n < 0 || Maze.Open(i, d) || bays[i].Ring != Ring.Hedge || bays[n].Ring != Ring.Stone ||
                    used.Contains(i) || used.Contains(n) || bays[i].Depth < 5 || MathF.Abs(bays[i].Y - bays[n].Y) > 5) continue;
                Point edge = bays[i].At + Maze.Ways[d] * (Maze.Pitch * .5f);
                if (!land.Clear(edge - Maze.Ways[d] * 1.7f, .45f, false) || !land.Clear(edge + Maze.Ways[d] * 1.7f, .45f, false)) continue;
                int gain = Route(Maze.Entry, n, shortcut: false).Length - bays[i].Depth;
                if (gain <= saved) continue;
                saved = gain; best = i; dir = d;
            }
            if (best < 0) return;
            Point wall = bays[best].At + Maze.Ways[dir] * (Maze.Pitch * .5f);
            Point near = wall - Maze.Ways[dir] * 1.7f, far = wall + Maze.Ways[dir] * 1.7f;
            int first = spots.Count;
            Put(SpotKind.Hold, Ring.Hedge, near, Maze.Ways[dir], 0, 0, first + 1);
            Put(SpotKind.Hold, Ring.Stone, far, Maze.Ways[dir] * -1f, 0, 0, first);
            land.Keep(near, 1.2f); land.Keep(far, 1.2f);
        }

        void LaySpikes(Pitches land)
        {
            var bays = Maze.Bays;
            int rows = 0, last = -9;
            for (int k = 1; k + 1 < Way.Count && rows < 3; k++)
            {
                int a = Way[k], b = Way[k + 1];
                if (bays[a].Ring != Ring.Stone || bays[b].Ring != Ring.Stone || k - last < 3) continue;
                int d = 0;
                while (Maze.Beside(a, d) != b) d++;
                if ((bays[a].Gates & 1 << d) != 0) continue;
                Point across = Maze.Ways[d].Right, edge = (bays[a].At + bays[b].At) * .5f;
                bool level = true;
                for (int i = 0; i < 4; i++) level &= land.Clear(edge + across * (i * 2.7f - 4.05f), .8f, false);
                if (!level) continue;
                for (int i = 0; i < 4; i++)
                {
                    Point at = edge + across * (i * 2.7f - 4.05f);
                    spikes.Add(new Spikes(at, across, island.Sample(at).Y, i * Labyrinth.Contracts.Spikes.Period / 4));
                }
                rows++;
                last = k;
            }
        }

        // Close the short way home without ever closing the last one.
        void DropWalls(Dice dice)
        {
            var bays = Maze.Bays;
            for (int turn = 0; turn < 2; turn++)
            {
                int[] home = Route(Maze.Heart, Maze.Entry, fallen: true);
                var candidates = new List<int>();
                for (int k = 2; k + 2 < home.Length; k++) candidates.Add(k);
                dice.Shuffle(candidates);
                foreach (int k in candidates)
                {
                    int a = home[k], b = home[k + 1], d = 0;
                    while (Maze.Beside(a, d) != b) d++;
                    if ((bays[a].Gates | bays[b].Gates) != 0) continue;
                    Point at = (bays[a].At + bays[b].At) * .5f;
                    falls.Add(new Fall(at, Maze.Ways[d], island.Sample(at).Y, a, b));
                    int[] round = Route(Maze.Heart, Maze.Entry, fallen: true);
                    if (round.Length > home.Length && round.Length <= home.Length + 14 && Whole()) break;
                    falls.RemoveAt(falls.Count - 1);
                }
            }
        }

        bool Whole()
        {
            var bays = Maze.Bays;
            for (int i = 0; i < bays.Count; i++)
                if (bays[i].Depth >= 0 && i != Maze.Entry && Route(i, Maze.Entry, fallen: true).Length == 0) return false;
            return true;
        }

        void Populate(Dice dice, HashSet<int> used, HashSet<int> way)
        {
            var bays = Maze.Bays;
            FoeKind Pick(Ring ring)
            {
                int n = dice.Below(100);
                if (ring == Ring.Hedge)
                    return Theme switch
                    {
                        Theme.Overgrown => n < 62 ? FoeKind.Briar : n < 80 ? FoeKind.Rat : n < 92 ? FoeKind.Moth : FoeKind.Acolyte,
                        Theme.Haunted => n < 34 ? FoeKind.Briar : n < 72 ? FoeKind.Moth : n < 86 ? FoeKind.Rat : FoeKind.Acolyte,
                        _ => n < 38 ? FoeKind.Briar : n < 76 ? FoeKind.Rat : n < 90 ? FoeKind.Moth : FoeKind.Acolyte
                    };
                return Theme switch
                {
                    Theme.Haunted => n < 40 ? FoeKind.Sentinel : n < 70 ? FoeKind.Moth : FoeKind.Acolyte,
                    Theme.Overgrown => n < 32 ? FoeKind.Sentinel : n < 62 ? FoeKind.Acolyte : FoeKind.Briar,
                    _ => n < 38 ? FoeKind.Sentinel : n < 80 ? FoeKind.Acolyte : FoeKind.Rat
                };
            }
            void Settle(Ring ring, int count, bool woken)
            {
                var open = new List<int>();
                for (int i = 0; i < bays.Count; i++)
                    if (bays[i].Ring == ring && !used.Contains(i) && bays[i].Depth > 2 && (!woken || !way.Contains(i))) open.Add(i);
                dice.Shuffle(open);
                var taken = new List<int>();
                foreach (int bay in open)
                {
                    if (taken.Count == count) break;
                    bool crowded = false;
                    foreach (int other in taken) crowded |= bays[other].At.Distance(bays[bay].At) < 2.2f * Maze.Pitch;
                    if (crowded) continue;
                    taken.Add(bay);
                    var kind = Pick(ring);
                    Point at = bays[bay].At;
                    if (kind == FoeKind.Rat)
                        for (int i = 0; i < 3; i++) lairs.Add(new FoeDen(kind, at + Maze.Ways[i] * 1.2f, bay, 1, woken));
                    else lairs.Add(new FoeDen(kind, at, bay, taken.Count > count - 3 && !woken ? 1 + taken.Count - (count - 3) : 1, woken));
                }
            }
            Settle(Ring.Hedge, 9, false);
            Settle(Ring.Stone, 9, false);
            Settle(Ring.Hedge, 4, true);
            Settle(Ring.Stone, 4, true);
        }
    }
}
