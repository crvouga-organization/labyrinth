using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Who lives in the maze this time. Each belongs to a kind of place, so
    // the areas of a run decide whom it has room for.
    public sealed partial class RunPlan
    {
        public bool MerritHonest { get; private set; }

        // The area somebody sits in, or None when they are not here.
        public AreaKind Home(Person who)
        {
            for (int i = 0; i < spots.Count; i++)
                if (spots[i].Kind == SpotKind.Person && spots[i].Arg == (byte)who) return AreaAt(spots[i].At);
            return AreaKind.None;
        }

        // A place to get your breath back once the Warden is down, and the
        // last supplies before the way home.
        void LightHeart(Pitches land)
        {
            var bays = Maze.Bays;
            var near = new List<int>();
            for (int i = 0; i < bays.Count; i++) if (bays[i].Ring == Ring.Heart && bays[i].Depth >= 0) near.Add(i);
            near.Sort((a, b) => a == Maze.Heart ? 1 : b == Maze.Heart ? -1 : bays[a].Depth != bays[b].Depth ? bays[b].Depth.CompareTo(bays[a].Depth) : a.CompareTo(b));
            bool Settle(SpotKind kind, float solid, Lot a = default, Lot b = default, Lot c = default)
            {
                foreach (int bay in near)
                {
                    if (!Stand(land, bay, solid, out Point at, out Point facing, true)) continue;
                    // Nothing sleeps beside a fire, or gets up beside one.
                    bool quiet = true;
                    foreach (var den in lairs) quiet &= kind != SpotKind.Hearth || den.At.Distance(at) > 7;
                    if (!quiet) continue;
                    Put(kind, Ring.Heart, at, facing, solid, 0, -1, 0, a, b, c);
                    return true;
                }
                return false;
            }
            Settle(SpotKind.Hearth, .75f);
            Settle(SpotKind.Chest, .7f, new Lot(Ware.Bandage, 3), new Lot(Ware.Flask, 2), new Lot(Ware.Tonic));
        }

        void SettleFolk(Pitches land, Dice dice, List<int> free)
        {
            LightHeart(land);
            MerritHonest = dice.Below(2) == 0;
            var bays = Maze.Bays;
            var middle = new HashSet<int>();
            // How deep in a ring a court lies, from none to all of the way.
            float Depth(int bay)
            {
                int low = int.MaxValue, high = 0;
                foreach (var b in bays) if (b.Ring == bays[bay].Ring && b.Depth >= 0) { low = Math.Min(low, b.Depth); high = Math.Max(high, b.Depth); }
                return high > low ? (bays[bay].Depth - low) / (float)(high - low) : 0;
            }
            void Settle(Person who, Ring ring, float depth, params AreaKind[] kinds)
            {
                var found = new List<(float Rank, int Bay)>();
                foreach (int bay in free)
                {
                    int liking = Array.IndexOf(kinds, AreaOf(bay));
                    if (bays[bay].Ring != ring || kinds.Length > 0 && liking < 0 || middle.Contains(bay)) continue;
                    // Out of the way, but not at the far end of everything.
                    found.Add((MathF.Max(0, liking) * .4f + MathF.Abs(Depth(bay) - depth) + (bays[bay].Exits == 1 ? 0 : .15f), bay));
                }
                found.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Bay.CompareTo(b.Bay));
                foreach (var (_, bay) in found)
                {
                    if (!Stand(land, bay, .8f, out Point at, out Point facing, true)) continue;
                    Put(SpotKind.Person, ring, at, facing, .8f, (int)who);
                    free.Remove(bay);
                    middle.Add(bay);
                    return;
                }
            }
            Settle(Person.Ibb, Ring.Stone, .5f, AreaKind.Library);
            Settle(Person.Esker, Ring.Stone, .3f, AreaKind.Clock, AreaKind.Halls);
            Settle(Person.Maren, Ring.Stone, .4f, AreaKind.Crypt, AreaKind.Halls, AreaKind.Flood);
            Settle(Person.Dask, Ring.Stone, .15f);
            Settle(Person.Merrow, Ring.Stone, .6f);
            Settle(Person.Una, Ring.Hedge, .3f, AreaKind.Garden, AreaKind.Hedges);
            Settle(Person.Halvard, Ring.Hedge, .7f, AreaKind.Ruins, AreaKind.Alleys);
            Settle(Person.Merrit, Ring.Hedge, .5f);
        }
    }
}
