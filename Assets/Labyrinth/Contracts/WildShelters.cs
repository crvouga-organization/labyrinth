using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class WildlifeRoutes
    {
        // A lair can lose its shade without its entrance being built over.
        // Keep at least half the former cover. An open grass bed can also
        // be lost to repeated passage or to a clearing.
        public static bool LostShelter(IslandAtlas atlas, int cell)
        {
            if ((uint)cell >= SurveyGrid.Count) return true;
            var cover = atlas.Regrowth[cell].Cover;
            var use = atlas.Town[cell];
            return 2 * PlantSupport.Remaining(cover, use) < cover || use.Traffic > 127 || use.Clearing > 127;
        }

        // The survey can try a new entrance against the mounted routes.
        // Commit only a whole colony with both original resources in reach.
        // This copy keeps each previous acceptance, leaving the survey and
        // the cached walking routes on the undisturbed island untouched.
        public sealed class ShelterFit
        {
            readonly Fitting fit;
            readonly WildRange[] groups;

            public ShelterFit(IIsland island, CancellationToken token)
            {
                var atlas = ((ILayeredIsland)island).Atlas;
                fit = new Fitting(island, atlas, atlas.Wildlife.Homes);
                var routes = For(island, token).Ranges;
                groups = new WildRange[routes.Count];
                for (int i = 0; i < groups.Length; ++i) groups[i] = routes[i];
            }

            public bool Exposed(int index) => fit.Exposed(groups[index]);

            public bool Try(int index, Point geographic, out float radius)
            {
                radius = ShelterRadius(groups[index]);
                foreach (var next in fit.Shelter(groups, index, geographic, radius))
                {
                    if (next == null) continue;
                    groups[index] = next;
                    return true;
                }
                return false;
            }
        }

        static float ShelterRadius(WildRange r) => Max(r.Site.Radius, .52f * r.Species.Length);

        // Reapply only the recorded decisions, in the order they were
        // made. Old charts have none. Do not let a new feeder path move
        // an earlier animal out of a bed it already occupied.
        static IEnumerable<object> RestoreShelters(Fitting fit, IslandAtlas atlas, WildRange[] groups,
                                                   IReadOnlyList<SiteRecord> records, CancellationToken token)
        {
            var homes = atlas.Wildlife.Map.Sites;
            var seen = new HashSet<int>();
            foreach (var record in records)
            {
                token.ThrowIfCancellationRequested();
                int parent = record.Parent - 1;
                if ((uint)parent >= homes.Count || homes[parent].Kind != Feature.Colony ||
                    homes[parent].Subtype != record.Subtype || homes[parent].Cell != record.Source ||
                    record.From != Epoch.Animals || record.Cell < 0 || !seen.Add(parent))
                    throw new InvalidDataException("Shelter without a distinct historical lair");

                var old = homes[parent];
                int index = Array.FindIndex(groups, r => r.Colony.Species == old.Subtype &&
                                                        r.Colony.Root.Equals(old.At));
                WildRange restored = null;
                if (index >= 0)
                    foreach (var next in fit.Shelter(groups, index, record.At, ShelterRadius(groups[index])))
                    {
                        if (next == null) yield return null;
                        else restored = next;
                    }
                if (restored == null)
                    throw new InvalidDataException("Occupied shelter has lost its beds, food or water");
                groups[index] = restored;
                yield return null;
            }
            foreach (var range in groups)
                if (range.BedCount > 0) groups[range.Index] = fit.Schedule(range);
        }

        sealed partial class Fitting
        {
            public bool Exposed(WildRange range)
            {
                busy.Clear();
                ReserveLanes(range);
                for (int i = 0; i < range.BedCount; ++i)
                {
                    var line = range.Bed(i);
                    var at = line[line.Count - 1].At;
                    if (LostShelter(atlas, SurveyGrid.Index(frame.ToGeographic(at)))) return true;
                    foreach (var corridor in busy)
                        if (corridor.Through(at)) return true;
                }
                return false;
            }

            void ReserveLanes(WildRange range, float span = float.PositiveInfinity)
            {
                float room = .64f * range.Species.Length;
                Point prior = default;
                int household = -1;
                foreach (var s in atlas.Town.Sites)
                {
                    if (s.Kind != Feature.Trail || s.Why != Cause.Occupation) continue;
                    Point at = frame.ToWorld(s.At);
                    if (household == s.Parent &&
                        new Run(prior, at, span + room + s.Radius).Through(range.Food[0].At))
                        busy.Add(new Run(prior, at, room + s.Radius));
                    prior = at;
                    household = s.Parent;
                }
                foreach (var plot in island.Plots)
                    if (plot.Door.Distance(range.Food[0].At) < span + room + FieldMargin.DoorRoom)
                        busy.Add(new Run(plot.Door, plot.Door, room + FieldMargin.DoorRoom));
            }

            public IEnumerable<WildRange> Shelter(WildRange[] groups, int index, Point geographic, float radius)
            {
                var old = groups[index];
                var c = old.Colony;
                var s = old.Species;
                if (c.Home != Refuge.Lair || s.Form == Creature.Cat || old.BedCount == 0 ||
                    old.Food.End != TrailEnd.Resource || old.Water.End is not (TrailEnd.Resource or TrailEnd.Dry)) yield break;
                Point? pool = null;
                if (old.Water.End == TrailEnd.Dry)
                {
                    if (WildMuzzle.For(s.Form).High <= 0) yield break;
                    pool = RetainedPool(c.Water);
                    if (!pool.HasValue) yield break;
                }
                bool same = frame.ToGeographic(old.Food[0].At).Equals(geographic);
                var current = old;
                if (!same || pool.HasValue)
                {
                    Point entrance = frame.ToWorld(geographic);
                    var soil = island.Sample(entrance);
                    if (soil.Depth > .002f || soil.Wear > .42f) yield break;
                    var pad = new TrailPoint(entrance, soil.Y, WildSupport.Ground);
                    if (Blocked(pad, pad, radius) || MeetsTree(pad, pad, radius, out _)) yield break;
                    current = Range(index, c, s, old.Site, null, null, geographic, pool);
                    if (current.HomeStatus != TrailEnd.Resource ||
                        current.Food.End != TrailEnd.Resource || current.Water.End != TrailEnd.Resource ||
                        current.Food.Length > s.Radius || current.Water.Length > s.WaterRange ||
                        current.Food[0].At.Distance(entrance) > .001f || CrossesBeds(current, groups)) yield break;
                    if (pool.HasValue)
                    {
                        if (current.DrinkingAt is not Point lip) yield break;
                        var wet = Waters.For(island).At(lip, 0, 0);
                        if (wet.Marine || wet.Depth <= BankContact.MinimumDepth) yield break;
                    }
                }

                foreach (var beds in Beds(current, groups, true))
                {
                    if (beds == null) yield return null;
                    else if (beds.Length >= c.Population)
                        yield return new WildRange(index, c, old.Site, s, current.Facing, current.Food, current.Water,
                                                   current.HomeStatus, null, beds, island, current.Bank);
                }
            }

            // The occupied surface is piecewise linear on the local metre
            // grid. At a filled-in pond centre a surviving corner of the
            // same square can still be wet inside the old survey cell.
            Point? RetainedPool(int cell)
            {
                Point centre = frame.ToWorld(SurveyGrid.At(cell));
                float soil = Level(centre, out float stage);
                if (stage > soil || atlas.Land[cell].Depth <= 0) return null;
                Point? result = null;
                float best = BankContact.MinimumDepth;
                for (int z = 0; z <= 1; ++z)
                for (int x = 0; x <= 1; ++x)
                {
                    Point corner = new Point(Floor(centre.X) + x, Floor(centre.Z) + z);
                    if (SurveyGrid.Index(frame.ToGeographic(corner)) != cell) continue;
                    float y = Level(corner, out float level);
                    if (level - y <= best) continue;
                    var pool = Waters.For(island).At(corner, 0, 0);
                    if (pool.Depth <= BankContact.MinimumDepth || pool.Marine) continue;
                    best = level - y;
                    result = corner;
                }
                return result;
            }

            static float Separation(WildRange resting, WildRange moving) =>
                (resting.Species.Form == Creature.Cat ? 1.06f : .65f) * resting.Species.Length +
                (moving.Species.Form == Creature.Cat ? .77f : .64f) * moving.Species.Length;

            static bool CrossesBeds(WildRange next, WildRange[] groups)
            {
                foreach (var other in groups)
                {
                    if (other.Index == next.Index || other.BedCount == 0) continue;
                    float size = other.Species.Length;
                    float guard = Separation(other, next);
                    for (int i = 0; i < other.BedCount; ++i)
                    {
                        var bed = other.Bed(i);
                        var at = bed[bed.Count - 1].At;
                        float reach = guard + .27f * size;
                        if (at.X < next.Minimum.X - reach || at.X > next.Maximum.X + reach ||
                            at.Z < next.Minimum.Z - reach || at.Z > next.Maximum.Z + reach) continue;
                        if (Cuts(next.Food) || Cuts(next.Water)) return true;

                        bool Cuts(WildTrail line)
                        {
                            for (int j = 1; j < line.Count; ++j)
                                if (new Run(line[j - 1].At, line[j].At, guard).Through(at)) return true;
                            return line[line.Count - 1].At.Distance(at) < reach ||
                                   line.Inbound != line && Cuts(line.Inbound);
                        }
                    }
                }
                return false;
            }

            public WildRange Schedule(WildRange r) => r.Schedule(Departures, island);
        }
    }

    public sealed partial class WildRange
    {
        // Inner radius of the first ring of beds, in metres.
        public float BedRadius => Max(1.58f, .194f * Colony.Population) * Species.Length;

        internal WildRange Schedule(Departures departures, IIsland island) =>
            new WildRange(Index, Colony, Site, Species, Facing, Food, Water, HomeStatus,
                          departures, beds, island, Bank);
    }
}
