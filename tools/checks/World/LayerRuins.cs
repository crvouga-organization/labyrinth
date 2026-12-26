using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Geometry;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckRuins(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var ruins = atlas.Ruins;
            var original = atlas.Ancients;
            // Repeat the early fit with only the original position and compass.
            var inlet = new Offer(island.Frame, default, default, default, 0, 0, 0, 0, 0, 0);
            var early = new Plan(island.Land, island.Region, inlet, 0, new List<string>());
            var untouched = BeforeTime.Raise(early, atlas.Land, atlas.Plants, atlas.Animals, default);
            var asBuilt = new SurveyedIsland(early);
            var plan = early.Settle(inlet);
            var again = AfterTime.Age(plan, atlas.Land, atlas.Plants, atlas.Animals, untouched, default);
            Require(untouched.Sites.SequenceEqual(original.Sites) && untouched.Cells.SequenceEqual(original.Cells),
                    "Abandonment changed the builders' survey");
            Require(ruins.Cells.SequenceEqual(again.Cells) && ruins.Sites.SequenceEqual(again.Sites) &&
                    plan.Walls.SequenceEqual(island.Walls), "A second pass changed the ruins or their supports");

            CheckEarthworks(early, plan, ruins);
            var fitted = new Plan(island.Land, island.Region, inlet, 0, new List<string>(), island.Ground);
            Require(AfterTime.CrossingsHold(plan, ruins, atlas.Plants), $"Unstable recorded crossing on {island.Seed}");
            Require(AfterTime.CrossingsHold(fitted, ruins, atlas.Plants), $"A ground cut displaced a trunk on {island.Seed}");
            int wall = 0, blocked = 0, spans = 0, roofs = 0, road = 0, lost = 0;
            float gap = 0, depth = 0;
            foreach (var site in ruins.Sites)
            {
                Require(site.Year > 0 && site.Year <= AfterTime.Years && site.Height > 0 &&
                        MathF.Abs(site.Direction.Squared - 1) < .001f && SurveyGrid.Owner(site.At) >= 0 &&
                        (uint)site.Source < SurveyGrid.Count, "Invalid support or date in ruins");
                if (site.Kind == Feature.FallenTree)
                {
                    CheckTrunk(island, plan, site);
                    if (spans == 0) Undercut(plan, island, site);
                    spans++;
                    continue;
                }
                if (site.Kind == Feature.Flood)
                {
                    depth = CheckBasin(island, asBuilt, site);
                    continue;
                }
                Require(site.From == Epoch.Ancients && (uint)(site.Parent - 1) < original.Sites.Count,
                        "Missing original work");
                var parent = original.Sites[site.Parent - 1];
                Require(site.Source == parent.Cell, "Changed original support cell");
                if (site.Kind == Feature.Rubble)
                {
                    Require(parent.Kind == Feature.Wall && site.Why == Cause.Collapse, "Unexplained blockage");
                    gap = CheckDiversion(island, asBuilt, site);
                    blocked++;
                    continue;
                }
                Require(site.At.Equals(parent.At) && site.Direction.Equals(parent.Direction) &&
                        site.Radius == parent.Radius && site.Height <= parent.Height + .001f,
                        "A surviving member moved or grew");
                if (site.Kind == Feature.Ruin)
                {
                    Block before = asBuilt.Walls[wall], after = island.Walls[wall++];
                    Require(parent.Kind == Feature.Wall && parent.Subtype == site.Subtype &&
                            after.Center.Equals(before.Center) && after.Half.Equals(before.Half) &&
                            MathF.Abs(site.Y + site.Height - after.Top) < .001f &&
                            MathF.Abs(parent.Y + parent.Height - before.Top) < .001f &&
                            ruins[site.Cell].WallCm > 0 && ruins[site.Cell].Fracture > 0,
                            "Surviving stone disagrees with its bearing or its parent");
                    if (after.Top < before.Top) lost++;
                }
                else if (site.Kind == Feature.Roof)
                {
                    Point p = Snap(island.Frame.ToWorld(site.At)), axis = SiteAxis(island.Frame, site).Right;
                    foreach (var side in new[] { axis, -axis })
                        Require(island.Walls.Any(b => b.Contains(p + side * site.Radius) &&
                                b.Top >= site.Y + site.Height), "Unsupported roof");
                    roofs++;
                }
                else
                {
                    Require(site.Kind == parent.Kind && (site.Kind == Feature.Road ||
                            site.Kind == Feature.Causeway || site.Kind == Feature.Stair) &&
                            site.Height < parent.Height, "Invalid remnant of a paved route");
                    Point p = island.Frame.ToWorld(site.At);
                    if (plan.Sample(p).Wear < asBuilt.Sample(p).Wear) road++;
                }
            }
            Require(wall == asBuilt.Walls.Count && wall + blocked == island.Walls.Count &&
                    lost > 0 && road > 0 && ruins.Cells.Any(c => c.Road > 0) &&
                    ruins.Cells.Any(c => c.WallCm == 0 && c.Debris >= 24 && c.Debris < 192),
                    "No physical loss, surviving road metal or accessible stone apron");
            if (spans > 0) CheckTrailBearings(fitted, island);
            float saved = CheckExposure(early, atlas);
            float seated = CheckSettlement(early, atlas);
            CheckRootSource(early, atlas);
            CheckTrail(early, atlas);
            CheckRecharge(early, atlas);
            var route = Proof.Verify(island, default);
            Walks.District(island);
            string state = depth > Mechanics.SwimDraft ? "swim" : depth > 0 ? "wade" : "dry";
            Console.WriteLine($"Ruins {island.Seed} · {lost}/{wall} lowered · blockages {blocked} · {gap:F0} m detour " +
                $"· {depth:F2} m across room ({state}) · logs {spans} · roofs {roofs} · worn runs {road} " +
                $"· shelter saved {saved:F2} m · bed saved {seated:F2} m · return {route.Long}/{route.Short} m");
        }

        // Audit the whole sparse edit bank, including rejected basin sites.
        // Earlier headwater and pavement changes are already in the baseline.
        static void CheckEarthworks(Plan early, Plan aged, LayerMap<RuinCell> ruins)
        {
            var frame = early.Site.Frame;
            var pools = ruins.Sites.Where(s => s.Kind == Feature.Flood)
                .Select(s => Snap(frame.ToWorld(s.At))).ToArray();
            var logs = ruins.Sites.Where(s => s.Kind == Feature.FallenTree).Select(s =>
                (A: frame.ToWorld(s.At - s.Direction * s.Radius),
                 B: frame.ToWorld(s.At + s.Direction * s.Radius), R: s.Height / 2)).ToArray();
            foreach (var tile in aged.Ground.Tiles)
            {
                early.Ground.Tiles.TryGetValue(tile.Key, out var before);
                int x = ((tile.Key & 255) - 128) * Occupation.Edge;
                int z = ((tile.Key >> 8) - 128) * Occupation.Edge;
                for (int n = 0; n < Occupation.TileArea; n++)
                {
                    Change a = before == null ? default : before[n], b = tile.Value[n];
                    if (a.Rise == b.Rise && a.WaterRise == b.WaterRise && a.Clear == b.Clear) continue;
                    var p = new Point(x + n % Occupation.Edge, z + n / Occupation.Edge);
                    if (pools.Any(c => MathF.Max(MathF.Abs(p.X - c.X), MathF.Abs(p.Z - c.Z)) <= Stonework.Bay / 2))
                        Require(b.WaterRise > a.WaterRise && b.Rise <= a.Rise, "Raised floor or drained pool");
                    else
                        Require(b.WaterRise == a.WaterRise && b.Rise == a.Rise && b.Clear == 255 &&
                                logs.Any(log => Segment(p, log.A, log.B) <= log.R + .841f),
                                $"Unexplained earthwork at {p}");
                }
            }
        }

        static Point SiteAxis(Geography f, SiteRecord s) =>
            (f.North.Right * s.Direction.X + f.North * s.Direction.Z).Unit;

        static float CheckExposure(Plan early, IslandAtlas atlas)
        {
            // Give one exposed standing wall shelter. All other driver cells,
            // the measured footing and the original masonry stay identical.
            var survivors = atlas.Ruins.Sites.Where(s => s.Kind == Feature.Ruin).ToArray();
            var exposed = survivors.Where(s => s.Height > 7 && s.Radius > 6 && s.Year == AfterTime.Years)
                .OrderByDescending(s => atlas.Land[s.Source].Wind * s.Height).First();
            var remote = survivors.OrderByDescending(s => s.At.Distance(exposed.At)).First();
            var ground = atlas.Land.Cells.ToArray();
            ground[exposed.Source].Wind = 0;
            var layer = new LayerMap<LandCell>(ground, atlas.Land.Sites.ToArray());
            var variant = AfterTime.Age(early.Settle(early.Site), layer, atlas.Plants, atlas.Animals,
                                        atlas.Ancients, default);
            SiteRecord Result(SiteRecord s) => variant.Sites.Single(x => x.Kind == s.Kind && x.Parent == s.Parent);
            var sheltered = Result(exposed);
            Require(sheltered.Height > exposed.Height && sheltered.Y == exposed.Y &&
                    Result(remote).Equals(remote) && atlas.Land[exposed.Source].Wind > 0,
                    "Shelter failed to spare local masonry or shifted distant stone");
            return sheltered.Height - exposed.Height;
        }

        static float CheckSettlement(Plan early, IslandAtlas atlas)
        {
            const float t = Stonework.Thickness;
            // Half the bond and a one in twenty crossfall place the load
            // 12.5 cm off-centre in a ten metre wall. Its intact bed has
            // a 10.83 cm kern. Shedding one course is just insufficient.
            float drop = AfterTime.DetachedHeight(10, 4, .05f, .5f);
            Require(drop == 2 * t && drop == AfterTime.DetachedHeight(10, 4, -.05f, .5f) &&
                    AfterTime.DetachedHeight(10, 4, 0, .5f) == 0 &&
                    AfterTime.DetachedHeight(10, 4, .05f, .25f) == 0 &&
                    AfterTime.DetachedHeight(10, 8, .05f, .5f) == t &&
                    AfterTime.DetachedHeight(10, 9, .05f, .5f) == 0 &&
                    AfterTime.DetachedHeight(30, 4, .2f, .5f) == 5 * t,
                    "A stepped fracture lost the bed, crossed a return or ignored its footing");

            // Ordinary weather can remove at most 34% before a complete
            // failure. Look for an intact span which lost more, with
            // at least a quarter of its bond left. Some islands have
            // no such footing to level.
            var walls = atlas.Ruins.Sites.Where(s => s.Kind == Feature.Ruin).ToArray();
            var loose = walls.Where(s => s.Why == Cause.Collapse && s.Year == AfterTime.Years &&
                atlas.Ruins[s.Cell].Fracture < 192 &&
                s.Height + .1f < .66f * atlas.Ancients.Sites[s.Parent - 1].Height)
                .OrderByDescending(s => atlas.Ancients.Sites[s.Parent - 1].Height - s.Height).FirstOrDefault();
            if (loose.Kind != Feature.Ruin) return 0;

            // Correct the crossfall at the middle of the footing. Change
            // the two outside samples in opposite directions, preserving
            // every centreline elevation, the end bearings and the load.
            var trial = early.Settle(early.Site);
            Point p = Snap(early.Site.Frame.ToWorld(loose.At));
            Point u = Cardinal(SiteAxis(early.Site.Frame, loose));
            Point end = u * (Stonework.Bay / 2), side = u.Right * (t / 2);
            float Fall(Point q) => early.Sample(q + side).Y - early.Sample(q - side).Y;
            int change = Round(100 * (Fall(p - end) + 2 * Fall(p) + Fall(p + end)) / (2 * t));
            foreach (int sign in new[] { -1, 1 })
            {
                Point q = p + u.Right * sign;
                ref Change bed = ref trial.Ground.Edit(Round(q.X), Round(q.Z));
                bed.Rise = checked((short)(bed.Rise - sign * change));
            }
            var aged = AfterTime.Age(trial, atlas.Land, atlas.Plants, atlas.Animals, atlas.Ancients, default);
            var remote = walls.OrderByDescending(s => s.At.Distance(loose.At)).First();
            var standing = aged.Sites.Single(s => s.Kind == Feature.Ruin && s.Parent == loose.Parent);
            float saved = standing.Height - loose.Height;
            Require(saved > t - .011f && MathF.Abs(saved - Round(saved / t) * t) < .011f &&
                    standing.Y == loose.Y && aged.Sites.Contains(remote),
                    $"Reseating {p} saved {saved:F3} m or disturbed a distant wall");
            return saved;
        }

        static void CheckRootSource(Plan early, IslandAtlas atlas)
        {
            // On a court where one shrub is the only local woody source,
            // remove just that source. A barren island has no such comparison.
            int cell = -1;
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                var r = atlas.Ruins[i];
                if (r.WallCm != 0 || r.Roots == 0 || atlas.Ancients[i].Floor == 0) continue;
                var p = atlas.Plants[i];
                if (p.Tree == 0 && p.Shrub != 0 && p.Climber == 0 &&
                    (cell < 0 || r.Roots > atlas.Ruins[cell].Roots)) cell = i;
            }
            if (cell < 0) return;
            var plants = atlas.Plants.Cells.ToArray();
            plants[cell].Shrub = 0;
            var source = new LayerMap<PlantCell>(plants, atlas.Plants.Sites.ToArray());
            var changed = AfterTime.Age(early.Settle(early.Site), atlas.Land, source, atlas.Animals,
                                         atlas.Ancients, default);
            // Neighbouring wall height, shade and damp can all respond. The
            // opposite end of the district supplies an independent control.
            var old = atlas.Ruins[cell];
            var remote = DistantWall(atlas, cell);
            Require(changed[cell].Roots == 0 && changed[cell].Fracture <= old.Fracture &&
                    changed.Sites.Contains(remote) && atlas.Plants[cell].Shrub != 0,
                    $"Removing shrub {cell} left root damage or shifted distant masonry");
        }

        static SiteRecord DistantWall(IslandAtlas atlas, int cell) =>
            atlas.Ruins.Sites.Where(s => s.Kind == Feature.Ruin)
                .OrderByDescending(s => s.At.Distance(SurveyGrid.At(cell))).First();

        static void CheckTrail(Plan early, IslandAtlas atlas)
        {
            // Hooves suppress woody regrowth in a cracked bed. Test a
            // real track with enough pressure to resolve one byte of roots.
            int cell = -1, strongest = 0;
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                var r = atlas.Ruins[i];
                if (r.WallCm != 0 || atlas.Ancients[i].Floor == 0) continue;
                int pressure = atlas.Animals.Map[i].Trail * r.Roots;
                if (pressure <= strongest) continue;
                strongest = pressure;
                cell = i;
            }
            if (strongest < 600) return;
            var tracks = atlas.Animals.Map.Cells.ToArray();
            tracks[cell].Trail = 0;
            var map = new LayerMap<AnimalCell>(tracks, atlas.Animals.Map.Sites.ToArray());
            var quiet = new AnimalMap(map, atlas.Animals.Homes.ToArray());
            var changed = AfterTime.Age(early.Settle(early.Site), atlas.Land, atlas.Plants, quiet,
                                         atlas.Ancients, default);
            Require(changed[cell].Roots > atlas.Ruins[cell].Roots &&
                    changed.Sites.Contains(DistantWall(atlas, cell)) && atlas.Animals.Map[cell].Trail > 0,
                    $"Removing animal traffic at {cell} failed to release roots or moved distant masonry");
        }

        static void CheckRecharge(Plan early, IslandAtlas atlas)
        {
            foreach (var pool in atlas.Ruins.Sites)
            {
                if (pool.Kind != Feature.Flood) continue;
                var ground = atlas.Land.Cells.ToArray();
                ground[pool.Source].Moisture = 0;
                var dry = early.Settle(early.Site);
                AfterTime.Age(dry, new LayerMap<LandCell>(ground, atlas.Land.Sites.ToArray()), atlas.Plants,
                              atlas.Animals, atlas.Ancients, default);
                Point p = Snap(early.Site.Frame.ToWorld(pool.At));
                Require(dry.Sample(p).Depth == 0 && dry.Sample(p).Y == early.Sample(p).Y &&
                        dry.Natural(p).Y == early.Natural(p).Y && atlas.Land[pool.Source].Moisture > 0,
                        "Removing recharge left the same inundation or changed the rock");
            }
        }

        static float CheckBasin(SurveyedIsland island, SurveyedIsland before, SiteRecord site)
        {
            Point at = Snap(island.Frame.ToWorld(site.At)), along = Cardinal(SiteAxis(island.Frame, site));
            float level = site.Y + site.Height;
            Require(site.From == Epoch.Land && site.Source == site.Cell && before.Sample(at).Depth == 0 &&
                    level > Harbor.Sea && level <= 160 && level * 100 <= AfterTime.HeadCm(island.Atlas.Land[site.Source]) + 1 &&
                    MathF.Abs(island.Sample(at).Depth - site.Height) < .001f &&
                    !island.Walls.Any(b => b.Contains(at - along * 6, Mechanics.SailorRadius)),
                    "Unsupported pool or blocked approach");
            float shallow = float.MaxValue;
            for (int i = -24; i <= 24; i++)
            {
                float d = i * .25f;
                foreach (var side in Axes)
                {
                    var rim = island.Sample(at + side * 6 + side.Right * d);
                    Require(rim.Depth == 0 && rim.Y > level, "Water escaping the rim");
                }
                Point p = at + along * d;
                var s = island.Sample(p);
                if (i <= 0) CheckClearance(island, p, s.Y);
                float bed = ((IIslandLevels)island).Elevation(p, out float water);
                Require(MathF.Abs(water - level) < .002f && s.Y == bed && s.Water == water &&
                        (i == -24 || MathF.Abs(island.Sample(p - along * .25f).Y - bed) <= .163f),
                        "Flood stage or walkable slope disagrees with the contact surface");
                float offset = i * (site.Radius - Mechanics.SailorRadius) / 24;
                shallow = MathF.Min(shallow, island.Sample(at + along.Right * offset).Depth);
            }
            Require(shallow > .01f, "Dry bypass beside the flooded room");
            return shallow;
        }

        static void CheckClearance(SurveyedIsland island, Point p, float y)
        {
            Require(!island.Relief.InsideRock(p, y, Mechanics.SailorRadius) &&
                    !island.Relief.Blocked(p, y, p, y, Mechanics.SailorRadius, Mechanics.SailorHeight),
                    "Stone obstructs a water crossing");
        }

        // Send real herd and burrow trails over each log. The stored
        // corners alone can miss a strand cut by a passing animal.
        static void CheckTrailBearings(Plan fitted, SurveyedIsland island)
        {
            var a = island.Atlas;
            var homes = new List<Colony>();
            var goals = new List<Point>();
            var sites = new List<SiteRecord>();
            var walkers = Enumerable.Range(1, FieldGuide.AnimalCount).Select(i => FieldGuide.Animal(i))
                .Where(s => s.Form == Creature.Hare || s.Form == Creature.Goat || s.Form == Creature.Rodent)
                .GroupBy(s => s.Form).Select(g => g.OrderBy(s => s.Length).First()).ToArray();
            foreach (var log in island.Relief.Timber)
            foreach (var s in walkers)
            foreach (int direction in new[] { -1, 1 })
            {
                Point reach = log.Along * ((log.HalfLength + .67f) * direction);
                Point p = island.Frame.ToGeographic(log.Center - reach);
                Point q = island.Frame.ToGeographic(log.Center + reach);
                goals.Add(log.Center + reach);
                int food = SurveyGrid.Index(q), parent = sites.Count + 1;
                homes.Add(new Colony { Species = s.Id, Home = Refuge.Burrow, Population = 3, Root = p,
                    Cell = SurveyGrid.Index(p), Food = food, Water = -1, RangeMetres = 25 });
                sites.Add(new SiteRecord { Kind = Feature.Colony, Subtype = s.Id, At = p, Direction = (q - p).Unit });
                foreach (var point in new[] { p, q })
                    sites.Add(new SiteRecord { Kind = Feature.Trail, Subtype = 1, Parent = parent, At = point, Source = food });
            }
            var changed = new AnimalMap(new LayerMap<AnimalCell>(a.Wildlife.Map.Cells.ToArray(), sites.ToArray()), homes.ToArray());
            // These test walkers replace the historical colonies. Remove
            // only the later decisions whose parents were just replaced.
            var town = new LayerMap<TownCell>(a.Town.Cells.ToArray(), a.Town.Sites
                .Where(s => s.Kind != Feature.Colony || s.Why != Cause.Shelter).ToArray());
            fitted.Atlas = new IslandAtlas(a.Land, a.Plants, a.Animals, a.Ancients, a.Ruins, a.Regrowth, changed,
                                           town, a.JointedRock, a.BeddedRock, a.RegionalFlora, a.StandHistory);
            fitted.Works = island.Works;
            fitted.Port = island.Port;
            fitted.Farm = island.Farm;
            fitted.Walls.AddRange(island.Walls);
            fitted.Trees.AddRange(island.Trees);
            fitted.Plots.AddRange(island.Plots);
            fitted.Road.AddRange(island.Road);
            var routes = new WildlifeRoutes(new SurveyedIsland(fitted));
            int index = 0;
            foreach (var log in island.Relief.Timber)
            {
                bool open = false;
                for (int j = 0; j < walkers.Length; ++j)
                {
                    bool outward = Crosses(routes.Ranges[index++], log);
                    bool returning = Crosses(routes.Ranges[index++], log);
                    open |= outward && returning;
                }
                Require(open, $"No round trip on {island.Seed} at stem {log.Center.X:f2},{log.Center.Z:f2}");
                // If the far bank is obstructed, cut the nearest standing
                // tree in the trial. Keep the original address and test
                // every foot on the newly reachable tread both ways.
                for (int j = index - 2 * walkers.Length; j < index; ++j)
                {
                    var before = routes.Ranges[j].Food;
                    if (before.End != TrailEnd.Obstacle || before.Length < log.HalfLength || fitted.Trees.Count == 0)
                        continue;
                    var tree = fitted.Trees.OrderBy(t => t.At.Distance(goals[j])).First();
                    int slot = fitted.Trees.IndexOf(tree);
                    fitted.Trees.RemoveAt(slot);
                    var next = new WildlifeRoutes(new SurveyedIsland(fitted)).Ranges[j];
                    fitted.Trees.Insert(slot, tree);
                    if (!Crosses(next, log)) continue;
                    var last = next.Food[next.Food.Count - 1];
                    Require(SurveyGrid.Index(island.Frame.ToGeographic(last.At)) == homes[j].Food &&
                            next.Food[0].At.Equals(before[0].At),
                            $"Removing one root changed the food or burrow on {island.Seed}");
                }
            }

            bool Crosses(WildRange group, LogCrossing log)
            {
                foreach (var trail in new[] { group.Food, group.Food.Inbound })
                {
                    // A neighbouring root can stop a large animal. Reject
                    // detours off a shoulder into the channel or over a lip.
                    Require(trail.End == TrailEnd.Resource || trail.End == TrailEnd.Obstacle,
                            $"{group.Species.Form} trail {group.Index} on {island.Seed} ended at {trail.End}");
                    bool overWater = false;
                    int count = (int)MathF.Ceiling(trail.Length / .025f);
                    for (int j = 0; j <= count && count > 0; j++)
                    {
                        trail.At(trail.Length * j / count, out var step, out _, out _);
                        var soil = island.Sample(step.At);
                        float y = soil.Y;
                        if (log.Supports(step.At, out float top) && top > y)
                        {
                            overWater |= soil.Depth > 0;
                            y = top;
                        }
                        Require(step.Support == WildSupport.Ground && MathF.Abs(y - step.Y) <= .05f,
                                $"Lost {group.Species.Form} footing on {island.Seed}");
                    }
                    if (trail.End != TrailEnd.Resource) continue;
                    float start = (trail[0].At - log.Center).Dot(log.Along);
                    float end = (trail[trail.Count - 1].At - log.Center).Dot(log.Along);
                    Require(overWater && start * end < 0, $"Missed the stem on {island.Seed}");
                }
                return group.Food.End == TrailEnd.Resource && group.Food.Inbound.End == TrailEnd.Resource;
            }
        }

        static void Undercut(Plan plan, SurveyedIsland island, SiteRecord site)
        {
            var atlas = island.Atlas;
            foreach (int end in new[] { -1, 1 })
            {
                var cut = plan.Settle(plan.Site);
                Point p = cut.Site.Frame.ToWorld(site.At + site.Direction * (end * site.Radius));
                int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
                for (int a = 0; a <= 1; a++)
                for (int b = 0; b <= 1; b++) cut.Ground.Edit(x + a, z + b).Rise -= 80;
                Require(!AfterTime.CrossingsHold(cut, atlas.Ruins, atlas.Plants) &&
                        cut.Natural(p).Y == plan.Natural(p).Y, "A missing bank still carries the log");
                Reject(() => new IslandRelief(atlas, island.Frame, cut.Sample), "undermined log on mount");
            }

            var sites = atlas.Ruins.Sites.ToArray();
            int i = Array.FindIndex(sites, s => s.Kind == Feature.FallenTree);
            LayerMap<RuinCell> Changed() => new LayerMap<RuinCell>(atlas.Ruins.Cells.ToArray(), sites);
            IslandRelief Mount(Plan bank)
            {
                var mixed = new IslandAtlas(atlas.Land, atlas.Plants, atlas.Animals, atlas.Ancients, Changed(),
                    atlas.Regrowth, atlas.Wildlife, atlas.Town, atlas.JointedRock, atlas.BeddedRock);
                return new IslandRelief(mixed, island.Frame, bank.Sample);
            }
            sites[i].At += site.Direction.Right * .21f;
            Require(!AfterTime.CrossingsHold(plan, Changed(), atlas.Plants), "Displaced log still rooted");
            Reject(() => Mount(plan), "displaced tree on mount");
            sites[i] = site;
            sites[i].Parent = 0;
            Require(!AfterTime.CrossingsHold(plan, Changed(), atlas.Plants), "Orphaned log still rooted");
            Reject(() => Mount(plan), "missing parent on mount");
            // Issued falls used the occupation grid. Even a partly
            // lowered ledger must not gain a second, suspended contact.
            sites[i] = site;
            sites[i].Why = Cause.Erosion;
            var middle = island.Frame.ToWorld(site.At);
            var remnant = plan.Settle(plan.Site);
            int east = (int)MathF.Floor(middle.X), north = (int)MathF.Floor(middle.Z);
            for (int x = 0; x <= 1; ++x)
            for (int z = 0; z <= 1; ++z) remnant.Ground.Edit(east + x, north + z).Rise += 37;
            var relief = Mount(remnant);
            Require(remnant.Sample(middle).Y > plan.Sample(middle).Y && !relief.OnTimber(middle, out _) &&
                    relief.Timber.Count == island.Relief.Timber.Count - 1 && IslandRelief.Empty.Timber.Count == 0,
                    "Mixed ledger changed how another crossing is mounted");
            foreach (var other in relief.Timber)
                Require(island.Relief.OnTimber(other.Center, out float high) && high == other.Crown,
                        "Mixing old and new falls moved another tree");
        }

        static void CheckTrunk(SurveyedIsland island, Plan aged, SiteRecord site)
        {
            var atlas = island.Atlas;
            Require(LogCrossing.Lodged(site) && (uint)(site.Parent - 1) < atlas.Plants.Sites.Count,
                    "Unrooted fallen tree");
            var tree = atlas.Plants.Sites[site.Parent - 1];
            Point a = island.Frame.ToWorld(tree.At);
            Point b = island.Frame.ToWorld(site.At + site.Direction * site.Radius);
            Require(tree.Kind == Feature.Tree && tree.Cell == site.Source && tree.Subtype == site.Subtype &&
                    tree.At.Distance(site.At - site.Direction * site.Radius) < .002f &&
                    tree.Height >= a.Distance(b) && atlas.Regrowth[site.Source].Tree == 0 &&
                    island.Natural(a).Depth == 0 && island.Natural(b).Depth == 0,
                    "Trunk has moved, outgrown its tree or lacks two banks");
            var log = new LogCrossing(site, island.Frame, tree);
            Point centre = island.Frame.ToWorld(site.At);
            Require(island.Relief.OnTimber(centre, out float high) && high == site.Y + site.Height &&
                    log.Seated(island.Sample(a), island.Sample(b)), "Missing timber or bank");
            var ground = new Life.Ground(island, !island.Port.Abandoned);
            Point from = log.Root - log.Along * .75f, to = log.Tip + log.Along * .75f;
            Require(ground.Clear(from, to, Mechanics.SailorRadius) && ground.Clear(to, from, Mechanics.SailorRadius),
                    $"A resident cannot cross the log on {island.Seed} at {centre}");
            // Sweep the portable sailor through the actual plots, standing
            // timber and rock, with no gaps between successive drives.
            Point berth = island.Port.Harbor.Berth;
            var frame = new MotionFrame { Boat = berth, BoatTo = berth };
            var sled = new Body(island.Works.Ballast, island.Works.Lock.Base);
            frame.Bodies[(int)BodyId.Ballast] = new BodyDrive(sled, Mechanics.BallastKg,
                Mechanics.BallastHalf, 1, default, 0, fixedBody: true);
            for (int d = 0; d < (int)DoorId.Count; d++)
                frame.Guides[d] = Mechanics.Drive((DoorId)d, island.Works, default, false, false, false);
            using var contacts = new Journey.SurveyContacts();
            contacts.Bind(island, frame);
            var report = new ContactReport();
            float wet = 0;
            Point channel = default;
            int steps = (int)MathF.Ceiling(from.Distance(to) * 16);
            Body Drive(BodyId id, Body body, Point v)
            {
                var (mass, radius, height) = id switch
                {
                    BodyId.Tideglass => (Harbor.CargoKg, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight),
                    BodyId.Barrel => (VoyageTuning.Default.BarrelKg, Foundations.CaskRadius, Foundations.CaskHeight),
                    BodyId.Grazer => (VoyageTuning.Default.GrazerKg, .31f, .90f),
                    BodyId.Hunter => (85f, .38f, 1.36f),
                    _ => (Mechanics.SailorKg, Mechanics.SailorRadius, Mechanics.SailorHeight)
                };
                frame.Bodies[(int)id] = new BodyDrive(body, mass, radius, height, v,
                    Expedition.WalkingRise(island, body, v));
                report.Begin();
                contacts.Solve(frame, report);
                Body result = report.Read(id, frame[id]);
                frame.Bodies[(int)id] = default;
                return result;
            }
            foreach (var id in new[] { BodyId.Seat0, BodyId.Grazer, BodyId.Hunter })
            for (int direction = -1; direction <= 1; direction += 2)
            {
                Point start = direction < 0 ? to : from;
                Point run = (to - from) * direction;
                Body body = new Body(start, island.Sample(start).Y, support: Support.Ground);
                for (int j = 1; j <= steps; ++j)
                {
                    Point p = start + run * (j / (float)steps);
                    var original = island.Natural(p);
                    var s = island.Sample(p);
                    var early = aged.Sample(p);
                    Require(s.Y == original.Y && s.Water == original.Water && s.Flow.Equals(original.Flow) &&
                            early.Y == s.Y && early.Water == s.Water, "The lodged tree edited its bed or flow");
                    if (s.Flow.Length > .15f && s.Depth > wet) { wet = s.Depth; channel = p; }
                    body = Drive(id, body, (p - body.Position) * Rules.Hz);
                    bool wood = log.Supports(p, out float top) && top > s.Y;
                    float y = wood ? top : s.Y;
                    if (body.Position.Distance(p) > .001f || MathF.Abs(body.Y - y) > .001f ||
                        y < s.Water || !body.On(wood ? Support.Bridge : Support.Ground))
                        throw new System.IO.InvalidDataException($"Blocked {id} at {p} on {island.Seed} above {y}");
                }
            }
            Require(wet > .18f, "Spanning trunk never crossed running water");
            float x = (channel - centre).Dot(log.Along);
            float crest = log.Top(x), keel = log.Bottom(x), middle = (crest + keel) * .5f;
            Point side = log.Along.Right * log.Girth(x);
            Require(keel > island.Sample(channel).Y + .16f &&
                    !contacts.Clear(channel - side, middle, channel + side, middle) &&
                    contacts.Clear(channel - side, keel - .04f, channel + side, keel - .04f) &&
                    !island.Relief.OnTimber(channel + side, out _), "Missing side, excessive width or sealed channel");
            Point across = log.Along.Right * .75f;
            float Screen(float y) => new Audio.SoundContact(Audio.Cue.Call, channel + across, y)
                .Screened(island, new Audio.AcousticScene(channel - across, y, 0)).Obstruction;
            var foot = Audio.SoundContact.Step(channel, crest, Audio.Footing.Timber, 1, 0, 1);
            var ear = new Audio.AcousticScene(channel + across * 2, crest + 1.6f, 0);
            Require(Screen(middle) > 0 && Screen(keel - .04f) == 0 &&
                    foot.Screened(island, ear).Obstruction == 0, "Timber screened the wrong sound path");
            Drop(BodyId.Tideglass, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight);
            Drop(BodyId.Barrel, Foundations.CaskRadius, Foundations.CaskHeight);

            void Drop(BodyId id, float radius, float height)
            {
                Body Fall(Point p, float y)
                {
                    var load = new Body(p, y);
                    for (int i = 0; i < 36 && load.Support == Support.None; ++i)
                        load = Drive(id, load, default);
                    return load;
                }
                // In addition to a centred landing, put the centre clear
                // of the side, with just the rim still over the tread.
                for (int n = -1; n <= 1; ++n)
                {
                    Point edge = log.Corner(LogCrossing.Runs / 2, n < 0 ? 0 : 1, out _);
                    Point p = n == 0 ? channel : edge + log.Along.Right * (n * .65f * radius);
                    Body rest = Fall(p, high + .7f);
                    float bearing = n == 0 ? crest : high;
                    for (int j = 0; j < 64; ++j)
                    {
                        Point rim = p + Point.Forward(MathF.PI * j / 32) * radius;
                        if (log.Supports(rim, out float y)) bearing = MathF.Max(bearing, y);
                    }
                    Require(rest.On(Support.Bridge) && rest.Y >= bearing - .0001f &&
                            rest.Y <= bearing + .02f && rest.Position.Equals(p),
                            $"{id} missed a timber bearing on {island.Seed}");
                }
                Point bank = centre + log.Along.Right * (log.Diameter + radius);
                float bed = island.Sample(bank).Y;
                Body clear = Fall(bank, MathF.Max(high, bed) + .7f);
                Require(clear.On(Support.Ground) && MathF.Abs(clear.Y - bed) < .001f,
                        $"{id} hung beyond the log on {island.Seed}");

                // In a deep cut, lift it from the bed into the underside.
                // There must be a way back down without crossing the wood.
                bed = island.Sample(channel).Y;
                if (!Journey.LogBearing.Range(log, channel, radius, out float low, out _) ||
                    low < bed + height + .04f) return;
                var lift = new Body(channel, low - height - .04f, vertical: 3);
                Body under = Drive(id, lift, default);
                Require(under.Support == Support.None && under.Vertical == 0 &&
                        MathF.Abs(under.Y + height - low) < .001f &&
                        Fall(channel, under.Y).On(Support.Ground),
                        $"{id} entered the lower face on {island.Seed}");

                // An issued pose may already have the lip in the wood.
                // It may descend, but must not climb through the trunk.
                var stuck = new Body(channel, low - height + .025f, vertical: 3);
                Body stop = Drive(id, stuck, default);
                Require(stop.Y == stuck.Y && stop.Vertical == 0 &&
                        Fall(channel, stop.Y).On(Support.Ground),
                        $"{id} carried an embedded lip through timber on {island.Seed}");
            }

            // A step off the side must clear the shoulder, fall to the
            // water and encounter the flank on trying to return below it.
            var slip = new Body(channel, crest, support: Support.Bridge);
            for (int i = 0; i < 30; ++i)
                slip = Drive(BodyId.Seat0, slip, i < 10 ? log.Along.Right * 3.6f : default);
            var bank = island.Sample(slip.Position);
            Require(slip.On(Support.Ground) && MathF.Abs(slip.Y - bank.Y) < .001f &&
                    slip.Position.Distance(channel) > 1.15f, "A departing sailor hung on the side of the log");
            for (int i = 0; i < 12; ++i) slip = Drive(BodyId.Seat0, slip, log.Along.Right * -3.6f);
            Require(!slip.On(Support.Bridge) && (slip.Position - channel).Dot(log.Along.Right) > .16f,
                    "Approach from the stream climbed through the trunk");
        }

        // An observer follows complete stretches of the surviving haulways,
        // never the builder's links or the weathering pass's bay search.
        static float CheckDiversion(SurveyedIsland island, SurveyedIsland before, SiteRecord site)
        {
            Point at = Snap(island.Frame.ToWorld(site.At)), along = Cardinal(SiteAxis(island.Frame, site));
            Point from = at - along.Right * 6, to = at + along.Right * 6;
            for (int j = -24; j <= 24; j++)
            {
                Point old = at + along.Right * (j * .25f), now = at + along * (j * .25f);
                Require(before.Sample(old).Depth == 0 && !before.Walls.Any(b => b.Contains(old, .8f)) &&
                        island.Walls.Any(b => b.Contains(now, Mechanics.SailorRadius)),
                        "Collapse missed a real dry passage or left a gap");
            }

            var links = new Dictionary<Point, List<Point>>();
            void Join(Point p, Point q)
            {
                if (!links.TryGetValue(p, out var list)) links.Add(p, list = new List<Point>());
                list.Add(q);
            }
            var solids = new List<Block>(island.Walls);
            // The diversion must work even if every shutter is down.
            for (int d = 0; d < (int)DoorId.Count; d++)
            {
                Guide g = Mechanics.Drive((DoorId)d, island.Works, default, false, false, false);
                var o = g.Opening;
                Point half = o.Outward.X == 0 ? new Point(o.HalfWidth, g.Depth / 2) :
                                                 new Point(g.Depth / 2, o.HalfWidth);
                solids.Add(new Block(o.Center, half, o.Base + g.Height));
            }
            foreach (var tree in island.Trees)
                if (tree.At.Squared < 155 * 155)
                {
                    float r = Rules.Clamp(tree.Height * .028f, .08f, .55f);
                    solids.Add(new Block(tree.At, new Point(r, r), tree.Height));
                }
            bool Clear(Point a, Point b)
            {
                Point along = (b - a).Unit;
                int n = (int)MathF.Ceiling(a.Distance(b) * 2);
                float last = 0;
                for (int j = 0; j <= n; j++)
                {
                    Point p = a + (b - a) * (j / (float)n);
                    foreach (var block in solids) if (block.Contains(p, .81f)) return false;
                    var s = island.Sample(p);
                    if (island.Relief.InsideRock(p, s.Y, .81f) ||
                        island.Relief.Blocked(p, s.Y, p, s.Y, .81f, Mechanics.SailorHeight) ||
                        s.Depth > .01f || j > 0 && MathF.Abs(s.Y - last) > .32f ||
                        island.Sample(p + along.Right * .8f).Depth > .01f ||
                        island.Sample(p - along.Right * .8f).Depth > .01f) return false;
                    last = s.Y;
                }
                return true;
            }
            bool wasOpen = false;
            foreach (var path in island.Atlas.Ancients.Sites)
            {
                if (path.Kind != Feature.Causeway && path.Kind != Feature.Stair) continue;
                Point v = path.Direction * path.Radius;
                Point a = Snap(island.Frame.ToWorld(path.At - v)), b = Snap(island.Frame.ToWorld(path.At + v));
                if (a.Equals(from) && b.Equals(to) || a.Equals(to) && b.Equals(from)) wasOpen = true;
                if (!Clear(a, b)) continue;
                Join(a, b); Join(b, a);
            }
            int Distance(Point a, Point b)
            {
                var queue = new Queue<Point>();
                queue.Enqueue(a);
                var seen = new Dictionary<Point, int> { [a] = 0 };
                while (queue.Count != 0)
                {
                    Point p = queue.Dequeue();
                    if (!links.TryGetValue(p, out var near)) continue;
                    foreach (var q in near)
                    {
                        if (!seen.TryAdd(q, seen[p] + 1)) continue;
                        if (q.Equals(b)) return seen[q] * Stonework.Bay;
                        queue.Enqueue(q);
                    }
                }
                return -1;
            }
            int length = Distance(from, to);
            Require(wasOpen && length > Stonework.Bay && length == Distance(to, from),
                    $"No two-way loaded diversion around {at} on {island.Seed}");
            return length;
        }
    }
}
