using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Who lives where in the second edition. The courts were chosen with the
    // maze. This decides what lies in them, so that every ring asks its own
    // questions and no run is short of variety.
    public sealed partial class RunPlan
    {
        // What waits at the heart. The first edition knew only one.
        public FoeKind Boss { get; private set; } = FoeKind.Warden;
        // A smaller one that keeps a court of the stone ring, off the way, or Count.
        public FoeKind Lesser { get; private set; } = FoeKind.Count;

        // Two for each weakness. The weakness was drawn before anything else.
        static readonly FoeKind[][] Thrones =
        {
            new[] { FoeKind.Rootmother, FoeKind.Weaver }, new[] { FoeKind.Warden, FoeKind.PaleMother }, new[] { FoeKind.Carillon, FoeKind.BlindKing }
        };

        // It needs a level court with walls to put between you, two ways out
        // and nobody else's business in it.
        void Enthrone(Pitches land, Dice dice, List<FoeDen> guards)
        {
            Boss = Thrones[Weakness][dice.Below(2)];
            var small = new List<FoeKind> { FoeKind.Rootmother, FoeKind.Weaver, FoeKind.PaleMother, FoeKind.Carillon };
            small.Remove(Boss);
            var courts = new List<int>();
            for (int i = 0; i < Maze.Bays.Count; i++)
            {
                var bay = Maze.Bays[i];
                if (bay.Ring != Ring.Stone || bay.Depth < 0 || bay.Exits < 2 || bay.Gates != 0 || OnWay(i)) continue;
                if (!land.Clear(bay.At, 1.9f, false)) continue;
                bool free = true;
                foreach (var s in spots)
                    free &= s.At.Distance(bay.At) > (s.Kind == SpotKind.Hearth ? 1.7f : .75f) * Maze.Pitch;
                foreach (var g in guards) free &= g.Woken || g.At.Distance(bay.At) > .8f * Maze.Pitch;
                if (free) courts.Add(i);
            }
            var kind = small[dice.Below(small.Count)];
            if (courts.Count == 0) return;
            // The emptier the better, and one beside the way is met more often.
            int court = courts[dice.Below(courts.Count)];
            Lesser = kind;
            land.Keep(Maze.Bays[court].At, 3);
            guards.Add(new FoeDen(kind, Maze.Bays[court].At, court));
        }

        sealed class Pack
        {
            internal Point At;
            internal short Bay;
            internal byte Threat;
            internal bool Woken, Company; // the second of two that lie together
            internal FoeKind Kind;
        }

        // Each kind is dealt once before any is dealt again.
        static List<FoeKind> Deck(Ring ring, Theme theme, bool woken)
        {
            var deck = new List<FoeKind>();
            void Add(FoeKind kind, int n = 1) { for (int i = 0; i < n; i++) deck.Add(kind); }
            if (woken)
            {
                Add(FoeKind.Rat); Add(FoeKind.Hound); Add(FoeKind.Moth); Add(FoeKind.Crier);
                if (ring == Ring.Hedge) { Add(FoeKind.Briar); Add(FoeKind.FeverSac); }
                else { Add(FoeKind.Tethered); Add(FoeKind.Sentinel); Add(FoeKind.Acolyte); }
                return deck;
            }
            if (ring == Ring.Hedge)
            {
                Add(FoeKind.Briar, theme == Theme.Overgrown ? 3 : 2);
                Add(FoeKind.Rat, theme == Theme.Plague ? 2 : 1);
                Add(FoeKind.Moth, theme == Theme.Haunted ? 2 : 1);
                Add(FoeKind.FeverSac, theme == Theme.Plague ? 2 : 1);
                Add(FoeKind.Pilferer); Add(FoeKind.Crier); Add(FoeKind.FalseCoffer);
                if (theme == Theme.Haunted) Add(FoeKind.Tethered);
                return deck;
            }
            Add(FoeKind.Sentinel, theme == Theme.Haunted ? 2 : 1);
            Add(FoeKind.Crawler, theme == Theme.Overgrown ? 2 : 1);
            Add(FoeKind.Tethered); Add(FoeKind.Acolyte); Add(FoeKind.Listener); Add(FoeKind.Lurker);
            Add(FoeKind.Doorward); Add(FoeKind.FalseCoffer);
            Add(theme switch { Theme.Plague => FoeKind.FeverSac, Theme.Haunted => FoeKind.Moth, _ => FoeKind.Briar });
            return deck;
        }

        partial void GrowFoes(Pitches land, Dice dice)
        {
            var packs = new List<Pack>();
            var abroad = new List<FoeDen>();
            foreach (var den in lairs)
            {
                if (den.Bay < 0) { abroad.Add(den); continue; }
                var last = packs.Count > 0 ? packs[packs.Count - 1] : null;
                bool same = last != null && last.Bay == den.Bay && last.Woken == den.Woken && last.Threat == den.Threat;
                if (Warm(den.At)) continue;
                if (same && last.Kind == FoeKind.Rat && den.Kind == FoeKind.Rat && last.At.Distance(den.At) < 2) continue;
                packs.Add(new Pack { At = den.At, Bay = den.Bay, Threat = den.Threat, Woken = den.Woken, Kind = den.Kind, Company = same });
            }
            lairs.Clear();
            var decks = new Dictionary<int, List<FoeKind>>();
            var dealt = new int[(int)FoeKind.Count];
            FoeKind before = FoeKind.Count;
            foreach (var pack in packs)
            {
                var ring = Maze.Bays[pack.Bay].Ring;
                int key = (int)ring * 2 + (pack.Woken ? 1 : 0);
                if (!decks.TryGetValue(key, out var deck)) decks.Add(key, deck = new List<FoeKind>());
                bool placed = false;
                // Deal until something suits the court. What did not stays on top for the next.
                for (int pass = 0; pass < 2 && !placed; pass++)
                {
                    if (deck.Count == 0 || pass == 1) { var fresh = Deck(ring, Theme, pack.Woken); dice.Shuffle(fresh); deck.AddRange(fresh); }
                    for (int i = 0; i < deck.Count && !placed; i++)
                    {
                        var kind = deck[i];
                        int first = lairs.Count;
                        if (!Suits(kind, pack, before, dealt) || !Lay(land, pack, kind)) continue;
                        bool warm = false;
                        for (int k = first; k < lairs.Count; k++) warm |= Warm(lairs[k].At);
                        if (warm) { lairs.RemoveRange(first, lairs.Count - first); continue; }
                        deck.RemoveAt(i);
                        dealt[(int)kind]++;
                        before = pack.Woken ? FoeKind.Count : kind;
                        placed = true;
                    }
                }
                if (!placed) lairs.Add(new FoeDen(FoeKind.Rat, pack.At, pack.Bay, pack.Threat, pack.Woken));
            }
            Enthrone(land, dice, lairs);
            lairs.AddRange(abroad);
        }

        // Nobody keeps house beside a fire that a stranger might sit at. Some
        // fires were laid after the first lairs were dug.
        bool Warm(Point at)
        {
            foreach (var s in spots) if (s.Kind == SpotKind.Hearth && s.Ring != Ring.None && s.At.Distance(at) < 6.2f) return true;
            return false;
        }

        // At most this many of the ones that shape a whole court around them.
        static int Most(FoeKind kind) => kind switch
        {
            FoeKind.Listener or FoeKind.Doorward or FoeKind.Lurker or FoeKind.FalseCoffer => 2,
            FoeKind.Crier or FoeKind.Pilferer or FoeKind.Tethered => 3, _ => 99
        };

        static bool Suits(FoeKind kind, Pack pack, FoeKind before, int[] dealt)
        {
            if (!pack.Woken && dealt[(int)kind] >= Most(kind)) return false;
            if (!pack.Company) return true;
            // Two that lie together must ask for different answers, and never
            // for more than somebody alone can give at once.
            static bool Heavy(FoeKind k) => k is FoeKind.Listener or FoeKind.Doorward or FoeKind.Lurker or FoeKind.Tethered or
                FoeKind.Sentinel or FoeKind.FalseCoffer;
            return kind != before && !(Heavy(kind) && Heavy(before)) && kind != FoeKind.FalseCoffer && kind != FoeKind.Lurker;
        }

        bool Lay(Pitches land, Pack pack, FoeKind kind)
        {
            var bay = Maze.Bays[pack.Bay];
            Point at = pack.At;
            float yaw = float.NaN;
            void Put(Point p) => lairs.Add(new FoeDen(kind, p, pack.Bay, pack.Threat, pack.Woken, yaw));
            switch (kind)
            {
                case FoeKind.Rat:
                    for (int i = 0; i < (pack.Company ? 1 : 3); i++) Put(at + Maze.Ways[i] * (pack.Company ? 0 : 1.2f));
                    return true;
                case FoeKind.Tethered:
                    Point beside = default;
                    bool room = false;
                    for (int d = 0; d < 4 && !room; d++)
                    {
                        beside = at + Maze.Ways[(d + pack.Bay) % 4] * 2;
                        room = Maze.Find(beside) == pack.Bay && land.Clear(beside, .5f, false);
                    }
                    if (!room) return false;
                    Put(at);
                    Put(beside);
                    return true;
                case FoeKind.Hound when pack.Woken:
                    Put(at);
                    return true;
                case FoeKind.Lurker:
                    // It brings its own water, and leaves a dry way round.
                    if (!land.Clear(bay.At, FoeRules.Sump + .1f, false)) return false;
                    foreach (var other in lairs) if (other.Bay == pack.Bay && !other.Woken) return false;
                    at = bay.At;
                    land.Keep(at, FoeRules.Sump);
                    Put(at);
                    return true;
                case FoeKind.Crawler:
                    if (!Ledge(pack.Bay, out at, out yaw)) return false;
                    Put(at);
                    return true;
                case FoeKind.Doorward:
                    if (!Doorway(land, pack.Bay, out at, out yaw)) return false;
                    Put(at);
                    return true;
                case FoeKind.FalseCoffer:
                    // Where a coffer would be, and never beside a real one.
                    foreach (var s in spots) if (s.Holds && Maze.Find(s.At) == pack.Bay) return false;
                    if (bay.Exits > 2 || !Stand(land, pack.Bay, .7f, out at, out Point face)) return false;
                    yaw = face.Yaw;
                    Put(at);
                    return true;
                default:
                    Put(at);
                    return true;
            }
        }

        bool OnWay(int bay)
        {
            for (int k = 0; k < Way.Count; k++) if (Way[k] == bay) return true;
            return false;
        }

        // The foot of a wall with nothing against it and room to drop.
        bool Ledge(int bay, out Point at, out float yaw)
        {
            var place = Maze.Bays[bay];
            var near = new List<Block>();
            foreach (var block in island.Walls)
                if (block.Contains(place.At, Maze.Pitch * .5f) && block.Top > place.Y + FoeRules.Perch + .5f) near.Add(block);
            for (int k = 0; k < 8; k++)
            {
                int d = (k + bay) % 4;
                if (Maze.Open(bay, d)) continue;
                Point way = Maze.Ways[d], side = way.Right * (k < 4 ? 0 : 2.2f);
                for (float r = 2.5f; r < Maze.Pitch * .5f; r += .1f)
                {
                    Point p = place.At + way * r + side;
                    bool wall = false;
                    foreach (var block in near) wall |= block.Contains(p);
                    if (!wall) continue;
                    at = p - way * .5f;
                    yaw = (way * -1f).Yaw;
                    foreach (var s in spots) if (s.At.Distance(at) < s.Solid + 1) { wall = false; break; }
                    if (wall && MathF.Abs(island.Sample(at).Y - place.Y) < 1) return true;
                    break;
                }
            }
            at = default;
            yaw = 0;
            return false;
        }

        // Inside the opening that leads on, or, in a blind court, the only one.
        bool Doorway(Pitches land, int bay, out Point at, out float yaw)
        {
            int way = -1;
            for (int k = 0; k + 1 < Way.Count; k++)
                if (Way[k] == bay)
                    for (int d = 0; d < 4; d++) if (Maze.Open(bay, d) && Maze.Beside(bay, d) == Way[k + 1]) way = d;
            bool inward = way >= 0;
            if (way < 0 && Maze.Bays[bay].Exits == 1) for (int d = 0; d < 4; d++) if (Maze.Open(bay, d)) way = d;
            at = default;
            yaw = 0;
            if (way < 0 || (Maze.Bays[bay].Gates & 1 << way) != 0) return false;
            at = Maze.Bays[bay].At + Maze.Ways[way] * (Maze.Pitch * .5f - 1.7f);
            yaw = (Maze.Ways[way] * (inward ? -1f : 1f)).Yaw;
            return land.Clear(at, .7f, false);
        }
    }

    // Numbers that a foe, its picture and whoever plays against it all need.
    public static class FoeRules
    {
        public const float Sump = 2.2f;    // radius of an eel's water, metres
        public const float Perch = 2.6f;   // how high a crawler hangs
        public const float Leash = 3.3f;   // how far a doorward follows from its door
        public const float Chain = 4.4f;   // between two on one chain
        public const float Lesser = .34f;  // health of a keeper away from the heart, as a share of a great one's
        public const float Shield = .35f;  // cosine of the arc a doorward covers
        public const int Lost = 200, Patience = 14 * Rules.Hz;         // ticks the Hunter keeps to a cold trail, and stalks before it runs in
        public const int Lying = 8 * Rules.Hz, Raising = 3 * Rules.Hz; // before the fallen half of a pair is dead, or up again
    }
}
