using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        // Negative home values already present in expedition saves.
        public const short BlindHome = -2, WatchHome = -3, QuayWatch = -7;

        // Stable ground for the extra inhabitants. Existing job indices
        // and the scavenger's camp precede these slots in every new run.
        public IReadOnlyList<FoeDen> Dens { get; private set; } = Array.Empty<FoeDen>();
        readonly List<(Point Bed, Point Post, int Leave)> watches = new List<(Point, Point, int)>();
        readonly Dictionary<Point, int> blinds = new Dictionary<Point, int>();
        Point? ansel, dask;

        public Person Challenger(in Foe f)
        {
            if (f.Kind == FoeKind.Rival && dask is Point rival && rival.Equals(f.Anchor)) return Person.Dask;
            if (f.Kind == FoeKind.Acolyte && ansel is Point priest && priest.Equals(f.Anchor)) return Person.Ansel;
            return Person.Count;
        }

        public bool Covered(Point home, RunState run) =>
            !blinds.TryGetValue(home, out int spot) || !run.Has(spot, RunState.Opened);

        public bool WatchPost(Point home, int clock, out Point at)
        {
            for (int i = 0; i < watches.Count; i++)
            {
                var shift = watches[i];
                if (home.Equals(shift.Bed) && clock >= shift.Leave)
                {
                    at = shift.Post;
                    return true;
                }
            }
            at = home;
            return false;
        }

        // The candidates come from the sheltered courts and the survey
        // of the road. Survey again against the final occupied island.
        // No free ground, no inhabitant. Leave space for hires and rescues.
        IReadOnlyList<FoeDen> FitDens(Pitches land)
        {
            foreach (var s in spots)
            {
                if (s.Kind != SpotKind.Person) continue;
                if (s.Arg == (byte)Person.Ansel) ansel = s.PersonAt;
                if (s.Arg == (byte)Person.Dask) dask = s.PersonAt;
            }
            int free = RunState.MostFoes - 2 - (Supply == null ? 0 : 1);
            foreach (var l in lairs) if (!l.Woken) free--;
            // Preserve the usual eight free places. On crowded visits the
            // watch can still stand here, filling its own company place.
            int room = Math.Max(0, free - 8);
            var kept = new List<FoeDen>();

            bool Fits(FoeKind kind, Point p, bool country)
            {
                var card = Foes.Card(kind);
                float r = card.Radius + .08f;
                if (country == Maze.Contains(p) || !land.Clear(p, r, country)) return false;
                float y = island.Sample(p).Y;
                if (Built.Occupied(p, y, y + card.Height, r)) return false;
                if (island.Works.Den.Distance(p) < 3 + r || Arena.Distance(p) < 4 + r) return false;
                foreach (var f in lairs)
                    if (!f.Woken && f.At.Distance(p) < r + Foes.Card(f.Kind).Radius + .25f) return false;
                foreach (var f in kept)
                    if (f.At.Distance(p) < r + Foes.Card(f.Kind).Radius + .12f) return false;
                foreach (var s in spots)
                    if (s.At.Distance(p) < r + s.Solid + .65f) return false;
                foreach (var h in Hazards)
                    if (h.At.Distance(p) < r + h.Reach) return false;
                return true;
            }

            // The watch already has a dry post looking down the road
            // before anyone in the port has reason to vouch for the crew.
            if (jobs.Exists(job => job.Card.Friend) && free >= Mates.Party)
            {
                float best = float.PositiveInfinity;
                Point post = default;
                for (int j = 0; j < 144; j++)
                {
                    Point p = Quay + Point.Forward(j % 24 * MathF.PI / 12) * (3 + j / 24 * 2);
                    Point road = Nearest(p);
                    float gap = p.Distance(road);
                    float cost = p.Distance(Quay) + MathF.Abs(gap - 2.5f);
                    if (cost >= best || !Fits(FoeKind.Porter, p, true) || !land.Walk(p, road, .45f)) continue;
                    best = cost;
                    post = p;
                }
                if (!float.IsPositiveInfinity(best))
                    kept.Add(new FoeDen(FoeKind.Porter, post, QuayWatch, yaw: Face(post).Yaw));
            }

            // A watch fire can draw only the hounds that actually have
            // quarters nearby. They can also be met before accepting it.
            foreach (var job in jobs)
            {
                if (job.Card.Kind != QuestKind.Stand) continue;
                var fire = spots[job.Spots[0]];
                int found = 0;
                for (int k = 0; k < 36 && found < job.Card.Foes && kept.Count < room; k++)
                {
                    Point p = fire.At + Point.Forward(k * 2.4f) * (12 + k % 4 * 2);
                    Point landing = fire.At + (p - fire.At).Unit * (fire.Solid + 1);
                    if (land.Stems(p, 9) < 1 || !Fits(job.Card.Foe, p, true) ||
                        !land.Walk(p, landing, Foes.Card(job.Card.Foe).Radius)) continue;
                    kept.Add(new FoeDen(job.Card.Foe, p, -1, yaw: (landing - p).Yaw));
                    found++;
                }
            }

            // Keep a short walk from real cover to the verge. An animal
            // can still be disturbed at its resting place in broad day.
            for (int i = 0; i < Card.Nights && kept.Count < room; i++)
            {
                var l = walkers[i];
                if (l.At.Distance(island.Port.Center) < 34 || Maze.Contains(l.At)) continue;
                float best = float.NegativeInfinity;
                Point at = default;
                for (int k = 0; k < 24; k++)
                {
                    Point p = l.At + Point.Forward(k * (2 * MathF.PI / 12)) * (k < 12 ? 5 : 8);
                    var s = island.Sample(p);
                    float shelter = s.Cover + MathF.Min(1, land.Stems(p, 9) * .1f);
                    float quality = shelter - s.Flood - s.Wear;
                    if (quality <= best || quality < .1f || !Fits(l.Kind, p, true) ||
                        !land.Walk(p, l.At, Foes.Card(l.Kind).Radius + .05f)) continue;
                    best = quality;
                    at = p;
                }
                if (best == float.NegativeInfinity) continue;
                kept.Add(new FoeDen(l.Kind, at, WatchHome, yaw: (l.At - at).Yaw));
                // Deep cover loses the light earlier than bare ground.
                int wait = (int)((1 - island.Sample(at).Cover) * (Rules.Night - Rules.Dusk));
                watches.Add((at, l.At, Rules.Dusk + wait));
            }

            // The backs of blinds are solid brush. Reserve the foot of
            // the opening and set its occupants either side of that gap.
            foreach (var hide in ambushes)
            {
                if (kept.Count >= room) break;
                Point to = (hide.Road - hide.At).Unit;
                float r = Foes.Card(hide.Kind).Radius;
                int found = 0;
                for (int j = 0; j < 6 && found < hide.Count && kept.Count < room; j++)
                {
                    Point p = hide.At + to * (.92f + (j / 2) * 1.15f) +
                        to.Right * ((j % 2 == 0 ? 1 : -1) * (r + .7f));
                    if (!Fits(hide.Kind, p, true) || !land.Walk(p, hide.Road, r)) continue;
                    kept.Add(new FoeDen(hide.Kind, p, BlindHome, yaw: (hide.Road - p).Yaw));
                    blinds.Add(p, hide.Spot);
                    found++;
                }
            }

            // Prefer small enclosed side courts. Keep an entire nest or
            // tethered pair together. Ties retain the surveyed order.
            var rooms = new List<(int First, int Last, int Open)>();
            for (int i = 0; i < lairs.Count;)
            {
                int first = i;
                var l = lairs[i++];
                if (!l.Woken || l.Bay < 0) continue;
                while (i < lairs.Count && lairs[i].Woken && lairs[i].Bay == l.Bay) i++;
                int open = 0;
                for (int d = 0; d < 4; d++) if (Maze.Open(l.Bay, d)) open++;
                if (open > 0 && open <= 2) rooms.Add((first, i, open));
            }
            rooms.Sort((a, b) => a.Open == b.Open ? a.First.CompareTo(b.First) : a.Open.CompareTo(b.Open));
            foreach (var group in rooms)
            {
                int start = kept.Count;
                if (start + group.Last - group.First > room) continue;
                for (int j = group.First; j < group.Last; j++)
                {
                    var l = lairs[j];
                    if (Maze.Find(l.At) != l.Bay || !Fits(l.Kind, l.At, false))
                    {
                        kept.RemoveRange(start, kept.Count - start);
                        break;
                    }
                    kept.Add(new FoeDen(l.Kind, l.At, l.Bay, yaw: l.Yaw));
                }
            }
            return kept.AsReadOnly();
        }
    }
}
