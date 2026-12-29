using System;
using System.Collections.Generic;
using System.Threading;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // Fit the ordered geographic trails against the occupied ground once.
    // No placement, resource search or simulation state belongs to a view.
    public sealed partial class WildlifeRoutes
    {
        public IReadOnlyList<WildRange> Ranges { get; private set; }

        WildlifeRoutes() { }

        public WildlifeRoutes(IIsland island, CancellationToken token = default)
        {
            foreach (var _ in Shape(island, token)) { }
        }

        IEnumerable<object> Shape(IIsland island, CancellationToken token)
        {
            if (island == null) throw new ArgumentNullException(nameof(island));
            var atlas = (island as ILayeredIsland)?.Atlas;
            var map = atlas?.Wildlife;
            if (map == null || map.Homes.Count == 0)
            {
                Ranges = Array.Empty<WildRange>();
                yield break;
            }
            token.ThrowIfCancellationRequested();
            var fit = new Fitting(island, atlas, map.Homes);
            var sites = map.Map.Sites;
            var paths = new Dictionary<int, List<SiteRecord>>();
            var roots = new Dictionary<(Point, byte), int>();
            for (int i = 0; i < sites.Count; ++i)
            {
                var site = sites[i];
                if (site.Kind == Feature.Colony) roots.Add((site.At, site.Subtype), i + 1);
                if (site.Kind != Feature.Trail) continue;
                if (!paths.TryGetValue(site.Parent, out var path))
                    paths.Add(site.Parent, path = new List<SiteRecord>());
                path.Add(site);
            }

            var result = new WildRange[map.Homes.Count];
            for (int i = 0; i < result.Length; ++i)
            {
                token.ThrowIfCancellationRequested();
                var c = map.Homes[i];
                int id = roots[(c.Root, c.Species)];
                paths.TryGetValue(id, out var records);
                var prey = c.Prey > 0 && c.Prey <= i ? result[c.Prey - 1] : null;
                result[i] = fit.Range(i, c, FieldGuide.Animal(c.Species), sites[id - 1], records, prey);
                yield return null;
            }

            List<SiteRecord> shelters = null;
            if (atlas.StandHistory)
                foreach (var s in atlas.Town.Sites)
                    if (s.Kind == Feature.Colony && s.Why == Cause.Shelter)
                        (shelters ??= new List<SiteRecord>()).Add(s);

            // Reserve the actual journeys before fitting resting room
            // beside them, including paths from neighbouring colonies.
            foreach (var r in result)
            {
                token.ThrowIfCancellationRequested();
                if (r.HomeStatus != TrailEnd.Resource || r.Colony.Home != Refuge.Lair) continue;
                foreach (var beds in fit.Beds(r, result))
                {
                    if (beds != null)
                        result[r.Index] = new WildRange(r.Index, r.Colony, r.Site, r.Species, r.Facing, r.Food, r.Water,
                                                       beds.Length == 0 ? TrailEnd.Obstacle : r.HomeStatus,
                                                       shelters == null ? fit.Departures : null,
                                                       beds.Length == 0 ? null : beds, island, r.Bank);
                    yield return null;
                }
            }
            if (shelters != null)
                foreach (var _ in RestoreShelters(fit, atlas, result, shelters, token)) yield return null;
            foreach (var _ in fit.Departures.Settle(token)) yield return null;
            Ranges = Array.AsReadOnly(result);
        }

        sealed partial class Fitting
        {
            readonly IIsland island;
            readonly IIslandLevels levels;
            readonly Port port;
            readonly GateShelter shelter;
            public readonly WildRange.Departures Departures = new WildRange.Departures();
            readonly Geography frame;
            readonly Dictionary<int, SiteRecord> trees = new Dictionary<int, SiteRecord>();
            readonly IslandAtlas atlas;
            readonly IslandRelief relief;
            readonly Wellhead well;
            readonly TradeStand stand;
            readonly float standTop;
            readonly QuayFitting tower, cask;
            readonly QuayFitting[] moorings;
            readonly Farmstead fold;
            readonly Dictionary<(int, int), List<Barrier>> blocks = new Dictionary<(int, int), List<Barrier>>();

            // Only gather nearby obstacles once, then test the actual
            // rotated slab or tapered rock where a trip reaches its box.
            readonly struct Barrier
            {
                internal readonly Block Box;
                internal readonly int Slab, Rock;
                internal readonly float Underside;

                internal Barrier(Block box, int slab, int rock, float underside)
                {
                    Box = box; Slab = slab; Rock = rock; Underside = underside;
                }
            }
            readonly List<TrailPoint> steps = new List<TrailPoint>();
            readonly List<TrailPoint> returning = new List<TrailPoint>();
            readonly List<Point> corners = new List<Point>();

            public Fitting(IIsland island, IslandAtlas atlas, IReadOnlyList<Colony> colonies)
            {
                this.island = island;
                levels = island as IIslandLevels;
                port = island.Port;
                shelter = island.EntranceShelter();
                frame = island.Frame;
                this.atlas = atlas;
                var plants = atlas.Regrowth;
                foreach (var b in island.FittedWalls()) Index(b);
                foreach (var p in island.Plots) Index(p.Walls);
                foreach (var part in MillShaft.Contacts(island)) Index(part.Box, underside: part.Bottom);
                Landing(port.Landing);
                var harbor = port.Harbor;
                for (int i = 0; i < harbor.Wharf.Count; i++)
                    Index(harbor.Wharf.House(harbor, i).Floor, underside: Harbor.Deck - .17f);
                foreach (var part in Wharf.Parts(harbor)) Index(part.Box, underside: part.Bottom);
                well = new Wellhead(island);
                tower = QuayFitting.Light(island);
                cask = QuayFitting.Cask(port.Landing);
                moorings = new QuayFitting[port.Harbor.PierParts];
                for (int i = 0; i < moorings.Length; ++i) moorings[i] = QuayFitting.Timber(island, i);
                stand = TradeStand.Fit(island);
                if (stand.Present)
                    standTop = (stand.Exchange ? stand.Level(island) : Level(stand.Center, out _)) + TradeStand.Ridge;
                fold = new Farmstead(island);
                relief = IslandRelief.For(island);
                for (int j = 0; j < relief.Masonry.Count; ++j)
                {
                    var slab = relief.Masonry[j];
                    Index(new Block(slab.Center, slab.Bounds, slab.Top), slab: j);
                }
                for (int j = 0; j < relief.Rocks.Count; ++j)
                {
                    var stone = relief.Rocks[j];
                    float radius = stone.Radius * 1.42f;
                    Index(new Block(stone.Center, new Point(radius, radius), stone.Top), rock: j);
                }
                if (plants == null) return;
                // Only a surviving stem can support an arboreal home.
                var stems = new HashSet<Point>();
                foreach (var stem in island.Trees) stems.Add(stem.At);
                var needed = new HashSet<int>();
                for (int i = 0; i < colonies.Count; ++i)
                {
                    needed.Add(colonies[i].Cell);
                }
                for (int i = 0; i < plants.Sites.Count; ++i)
                {
                    var site = plants.Sites[i];
                    if (site.Kind != Feature.Tree || !stems.Contains(frame.ToWorld(site.At))) continue;
                    if (needed.Contains(site.Cell)) trees[site.Cell] = site;
                    if (site.Subtype != 0) Index(new Stem(island, site));
                }
            }

            // Match PlantSupport.OnTimber and the fitted apron in
            // Waterfront. The exposed bank ends at the boards even
            // when its original elevation was higher than the deck.
            void Landing(Point at)
            {
                const float half = Harbor.PierHalfWidth;
                float run = port.Harbor.PierLength * .5f;
                const float depth = PlantSupport.ApronDepth;
                Index(new Block(at - new Point(0, run), new Point(half, run), Harbor.Deck),
                      underside: Harbor.Deck - .171f);
                float low = Harbor.Deck, high = Harbor.Deck;
                for (int i = 0; i <= 12; ++i)
                {
                    float y = Level(at + new Point(i * (2 * half / 12) - half, depth), out _) + .012f;
                    low = Min(low, y); high = Max(high, y);
                }
                Index(new Block(at + new Point(0, depth * .5f), new Point(half, depth * .5f), high),
                      underside: low - .178f);
            }

            static int Bin(float n) => (int)Floor(n / 16);
            void Index(Block block, int slab = -1, int rock = -1, float underside = float.NegativeInfinity)
            {
                Point a = block.Center - block.Half, b = block.Center + block.Half;
                for (int z = Bin(a.Z); z <= Bin(b.Z); ++z)
                for (int x = Bin(a.X); x <= Bin(b.X); ++x)
                {
                    if (!blocks.TryGetValue((x, z), out var list)) blocks.Add((x, z), list = new List<Barrier>());
                    list.Add(new Barrier(block, slab, rock, underside));
                }
            }

            // Later works can occupy only part of a colony's old cell.
            // Allow a dry entrance round the outside of the structure,
            // never through the remains or across a fenced field.
            bool Occupied(TrailPoint p, float room)
            {
                if (fold.UnderCover(p.At, p.At, p.Y, room)) return true;
                foreach (var slab in relief.Masonry)
                    if (slab.Blocks(p.At, p.Y - room, p.At, p.Y - room, room, room * 2)) return true;
                return false;
            }

            bool BuiltOver(Point p, float room)
            {
                foreach (var plot in island.Plots)
                    if (plot.Walls.Contains(p, room)) return true;
                return false;
            }

            // Continuous swept test, including a thin corner between two
            // height samples. High flight can clear a low wall.
            bool Blocked(in TrailPoint start, in TrailPoint end, float pad)
            {
                Point a = start.At, b = end.At;
                float y = Min(start.Y, end.Y);
                if (well.Blocks(a, start.Y - pad, b, end.Y - pad, pad, pad * 2)) return true;
                if (tower.Blocks(a, start.Y - pad, b, end.Y - pad, pad, pad * 2) ||
                    cask.Blocks(a, start.Y - pad, b, end.Y - pad, pad, pad * 2)) return true;
                if (QuayFitting.NearPier(port.Harbor, a, b, pad))
                    foreach (var part in moorings)
                        if (part.Blocks(a, start.Y - pad, b, end.Y - pad, pad, pad * 2)) return true;
                if (y < standTop + pad && stand.Crosses(a, b, pad)) return true;
                // Ground trails already carry the sole elevation. Flight
                // and swimming need clearance on both sides of the body.
                bool walking = start.Support == WildSupport.Ground && end.Support == WildSupport.Ground;
                float low = walking ? .02f : -pad;
                if (relief.TimberBlocks(a, start.Y + low, b, end.Y + low, pad, pad * 2)) return true;
                if (shelter?.Crosses(a, start.Y + low, b, end.Y + low, pad, pad * 2) == true) return true;
                if (fold.UnderCover(a, b, y, pad)) return true;
                Point d = (b - a) * .5f, mid = (a + b) * .5f;
                for (int z = Bin(Min(a.Z, b.Z) - pad); z <= Bin(Max(a.Z, b.Z) + pad); ++z)
                for (int x = Bin(Min(a.X, b.X) - pad); x <= Bin(Max(a.X, b.X) + pad); ++x)
                {
                    if (!blocks.TryGetValue((x, z), out var list)) continue;
                    for (int i = 0; i < list.Count; ++i)
                    {
                        var obstacle = list[i];
                        var block = obstacle.Box;
                        bool timber = obstacle.Underside > float.NegativeInfinity;
                        if (block.Top < y - pad &&
                            !(timber && (start.Support == WildSupport.Ground || end.Support == WildSupport.Ground)))
                            continue;
                        if (timber && start.Support == WildSupport.Water && end.Support == WildSupport.Water &&
                            Max(start.Y, end.Y) + pad < obstacle.Underside) continue;
                        var p = mid - block.Center;
                        float w = block.Half.X + pad, h = block.Half.Z + pad;
                        if (Abs(p.X) >= w + Abs(d.X) || Abs(p.Z) >= h + Abs(d.Z) ||
                            Abs(p.X * d.Z - p.Z * d.X) > w * Abs(d.Z) + h * Abs(d.X)) continue;
                        if (obstacle.Slab >= 0 &&
                            !relief.Masonry[obstacle.Slab].Blocks(a, y - pad, b, y - pad, pad, pad * 2)) continue;
                        if (obstacle.Rock >= 0)
                        {
                            var r = relief.Rocks[obstacle.Rock];
                            if (r.Joints != null)
                            {
                                if (!r.Joints.Blocks(a, b, pad, y - pad)) continue;
                            }
                            else
                            {
                                var foot = mid - d * Rules.Clamp(p.Dot(d) / Max(.000001f, d.Squared), -1, 1);
                                if (!r.Contains(foot, pad) || r.Roof(foot) < y - pad) continue;
                            }
                        }
                        return true;
                    }
                }
                return false;
            }

            float Level(Point at, out float water)
            {
                if (levels != null) return levels.Elevation(at, out water);
                var surface = island.Sample(at);
                water = surface.Water;
                return surface.Y;
            }

            static bool WalksOnTimber(AnimalSpecies s) =>
                s.Form != Creature.Fish && !WildRange.Flies(s.Form) && WildTrail.Immersion(s.Form) == 0;

            float TrailLevel(AnimalSpecies s, Point at, out float water)
            {
                float y = Level(at, out water);
                if (WalksOnTimber(s) && relief.OnTimber(at, out float top)) return Max(y, top);
                return y;
            }

            static bool Steep(AnimalSpecies s, float run, float rise) =>
                Abs(rise) > run * (s.Form == Creature.Goat ? 1.24f : .81f) + .03f;

            static TrailEnd Passage(AnimalSpecies s, float depth)
            {
                if (s.Form == Creature.Fish) return depth < .29f * s.Length ? TrailEnd.Dry : TrailEnd.Resource;
                if (WildTrail.Immersion(s.Form) == 0 && s.Form != Creature.Crab &&
                    depth > Max(.02f, s.Length * .19f)) return TrailEnd.Flooded;
                return TrailEnd.Resource;
            }

            static TrailPoint Footing(AnimalSpecies species, Point at, float bed, float water)
            {
                if (species.Form == Creature.Fish)
                    return new TrailPoint(at, water - Min(.45f * (water - bed), .73f * species.Length),
                                          WildSupport.Water);
                float draft = WildTrail.Immersion(species.Form) * species.Length;
                if (draft <= 0) return new TrailPoint(at, bed, WildSupport.Ground);
                float depth = water - bed;
                byte weight = (byte)(255 * Rules.Ease((depth / draft - .4f) / 1.2f) + .5f);
                return depth > draft ? new TrailPoint(at, water, WildSupport.Water, 0, weight) :
                                       new TrailPoint(at, bed, WildSupport.Ground, 0, weight);
            }

            public WildRange Range(int i, Colony c, AnimalSpecies s, SiteRecord site,
                                   List<SiteRecord> records, WildRange prey, Point? refuge = null, Point? remnant = null)
            {
                Point dir = PlantSupport.Outward(site);
                Point facing = frame.North.Right * dir.X + frame.North * dir.Z;
                Point root = frame.ToWorld(refuge ?? c.Root);
                float bed = TrailLevel(s, root, out float water);
                var home = Footing(s, root, bed, water);
                var status = TrailEnd.Resource;
                Point outward = default;
                float throat = 0;
                bool tree = (s.Habitat & Rooting.Tree) != 0 && WildRange.Flies(s.Form) &&
                    (c.Home == Refuge.Hollow || c.Home == Refuge.Hive ||
                     c.Home == Refuge.Nest || c.Home == Refuge.Roost);
                if (tree && trees.TryGetValue(c.Cell, out var plant))
                {
                    PlantSupport.Perch(plant, out var perch, out float y, out float radius);
                    if (s.Form == Creature.Bat) y -= 2 * radius;
                    Point branch = frame.ToWorld(perch);
                    home = new TrailPoint(branch, y, WildSupport.Perch);
                    if (WildRange.HasWingBones(s.Form))
                    {
                        var axis = PlantSupport.Outward(plant);
                        outward = frame.North.Right * axis.X + frame.North * axis.Z;
                        throat = radius;
                        root = frame.ToWorld(plant.At);
                    }
                }
                else if (tree && (s.Habitat == Rooting.Tree || site.Parent > 0)) status = TrailEnd.Cleared;
                else if (WildRange.Flies(s.Form) && home.Support == WildSupport.Ground && water > bed)
                    home = new TrailPoint(root, water + WildTrail.Hover * s.Length, WildSupport.Air);
                else if (s.Form == Creature.Fish && water - bed < .29f * s.Length) status = TrailEnd.Dry;
                else if (home.Support == WildSupport.Ground && water - bed > Max(.07f, .26f * s.Length) &&
                         s.Form != Creature.Crab) status = TrailEnd.Flooded;
                bearing = home.Support == WildSupport.Perch ? c.Cell : -1;
                float room = Max(site.Radius, (WildRange.Flies(s.Form) ? WildTrail.FlightRadius(s) : .52f) * s.Length);
                bool displaced = Blocked(home, home, .52f * s.Length);
                if (displaced)
                {
                    if (status != TrailEnd.Resource || home.Support != WildSupport.Ground ||
                        !WildRange.Walker(s) ||
                        !(BuiltOver(home.At, room) || c.Home == Refuge.Lair && Occupied(home, room)) ||
                        !Entrance(s, c.Cell, facing, room, default, ref home))
                        status = TrailEnd.Obstacle;
                }
                if (status == TrailEnd.Resource && bearing < 0 &&
                    MeetsTree(home, home, room, out var obstruction) &&
                    !Entrance(s, c.Cell, facing, room, obstruction, ref home))
                    status = TrailEnd.Obstacle;

                BankContact? bank = null;
                bool relocated = refuge.HasValue;
                if (relocated) displaced = true;
                var food = Fit(c.Food, false);
                var drink = Fit(c.Water, true);
                // The surveyed colony predates occupation. Fit its present
                // entrance once, retaining the historical identity and both
                // resource addresses for saves and for the food web.
                if (!relocated && atlas.StandHistory && c.Home == Refuge.Lair && WildRange.Walker(s) &&
                    (status == TrailEnd.Flooded || PlantSupport.Remaining(atlas.Regrowth[c.Cell].Cover,
                        atlas.Town[c.Cell]) * 2 < atlas.Regrowth[c.Cell].Cover))
                {
                    var candidates = new List<(float Cost, int Cell)>();
                    Point crop = SurveyGrid.At(c.Food), pool = SurveyGrid.At(c.Water);
                    float radius = Min(s.Radius, s.WaterRange);
                    int rings = (int)Ceiling(radius / SurveyGrid.Step);
                    for (int z = -rings; z <= rings; z++)
                    for (int x = -rings; x <= rings; x++)
                    {
                        Point p = c.Root + new Point(x,z) * SurveyGrid.Step;
                        int j = SurveyGrid.Index(p);
                        if (j < 0 || j == c.Cell || p.Distance(c.Root) > radius) continue;
                        int cover = PlantSupport.Remaining(atlas.Regrowth[j].Cover, atlas.Town[j]);
                        if (cover <= atlas.Regrowth[c.Cell].Cover / 2) continue;
                        float feed = p.Distance(crop) / s.Radius, thirst = p.Distance(pool) / s.WaterRange;
                        if (feed > 1 || thirst > 1) continue;
                        candidates.Add((feed + thirst + p.Distance(c.Root)/radius - cover/255f, j));
                    }
                    candidates.Sort();
                    int trials = 0;
                    var prior = (status, bank, home);
                    displaced = relocated = true;
                    status = TrailEnd.Resource;
                    foreach (var candidate in candidates)
                    {
                        Point p = frame.ToWorld(SurveyGrid.At(candidate.Cell));
                        var ground = island.Sample(p);
                        if (ground.Depth > 0 || ground.Wear > .42f) continue;
                        var pad = new TrailPoint(p, ground.Y, WildSupport.Ground);
                        if (Blocked(pad,pad,room) || MeetsTree(pad,pad,room,out _)) continue;
                        if (++trials > 16) break;
                        home = pad;
                        bank = null;
                        var meal = Fit(c.Food, false);
                        if (meal.End != TrailEnd.Resource || meal.Length > s.Radius) continue;
                        var waterway = Fit(c.Water, true);
                        if (waterway.End != TrailEnd.Resource || waterway.Length > s.WaterRange) continue;
                        food = meal;
                        drink = waterway;
                        prior = (status, bank, home);
                        break;
                    }
                    (status, bank, home) = prior;
                }
                if (status == TrailEnd.Resource && WildTrail.CanineBrush(s.Form) > 0)
                    facing = HomeFacing(s, home, facing);
                return new WildRange(i, c, site, s, facing, food, drink, status,
                                     c.Home == Refuge.Lair ? null : Departures, island: island, bank: bank);

                WildTrail Fit(int cell, bool drinking, bool dry = false, Point? lip = null)
                {
                    steps.Clear();
                    steps.Add(home);
                    if (status != TrailEnd.Resource) return new WildTrail(steps, status);
                    if ((uint)cell >= SurveyGrid.Count) return new WildTrail(steps, TrailEnd.Missing);
                    corners.Clear();
                    corners.Add(home.At);
                    bool found = false;
                    Point source = drinking && remnant.HasValue ? remnant.Value : frame.ToWorld(SurveyGrid.At(cell));
                    if (relocated)
                    {
                        Add(source);
                        found = true;
                    }
                    else if (records != null)
                    {
                        foreach (var r in records)
                        {
                            if (r.Subtype != (drinking ? 2 : 1)) continue;
                            // The first point is the geographic root. An
                            // arboreal colony leaves from its actual branch.
                            // A tree away from its cell centre has both the root
                            // and that cell address in the trace. Start a distant
                            // commute from the fork, never through the trunk to
                            // the address. Keep a resource in that very cell.
                            if (found && corners.Count == 1 && cell != c.Cell &&
                                (bearing >= 0 || !home.At.Equals(root)) &&
                                r.At.Equals(SurveyGrid.At(c.Cell))) continue;
                            if (found || !r.At.Equals(c.Root)) Add(frame.ToWorld(r.At));
                            found = true;
                        }
                    }
                    if (!found) return new WildTrail(steps, TrailEnd.Missing);
                    if (lip.HasValue) Add(lip.Value);
                    bool nectar = !drinking && s.Activity == Behaviour.Pollinate;
                    bool bloom = false;
                    float head = 0;
                    if (nectar && PlantSupport.VisibleFlower(island, atlas, cell, out var flower))
                    {
                        PlantSupport.Bloom(flower, out var at, out head);
                        Point center = SurveyGrid.At(cell);
                        if (corners.Count > 1 && !center.Equals(flower.At) &&
                            corners[corners.Count - 1].Equals(frame.ToWorld(center)))
                            corners.RemoveAt(corners.Count - 1);
                        Add(frame.ToWorld(at));
                        bloom = true;
                    }
                    // A bank is the last dry point on the supplied
                    // segment. Do not continue to the wet cell centre.
                    bool wet = false;
                    if (drinking)
                    {
                        float ground = Level(source, out float stage);
                        wet = stage > ground;
                    }
                    TrailEnd end;
                    surveyed.Clear();
                    surveyed.AddRange(corners);
                    avoidWater = dry;
                    int budget = 12;
                    do
                    {
                        if (steps.Count > 1) steps.RemoveRange(1, steps.Count - 1);
                        end = Walk(s, drinking, bloom, head, outward, throat, root, cell, budget-- > 0, out bool retry);
                        if (!retry) break;
                    } while (true);
                    // Only a failed passage needs the more expensive
                    // water tests on each candidate detour.
                    if (!dry && end == TrailEnd.Flooded && (budget < 11 || !home.At.Equals(root)))
                        return Fit(cell, drinking, true, lip);
                    if (drinking && !wet && end == TrailEnd.Resource) end = TrailEnd.Dry;
                    if (nectar && !bloom && end == TrailEnd.Resource) end = TrailEnd.Missing;
                    if (end == TrailEnd.Resource && corners.Count > surveyed.Count + 1)
                    {
                        float direct = 0;
                        for (int j = 1; j < surveyed.Count; ++j)
                            direct += surveyed[j - 1].Distance(surveyed[j]);
                        if (steps[steps.Count - 1].Along > direct + 1.8f)
                            Shorten(s, drinking, bloom, head, outward, throat, root, cell);
                    }
                    if (displaced && (!drinking || wet) && end == TrailEnd.Obstacle &&
                        ByHouse(s, cell, home, drinking)) end = TrailEnd.Resource;
                    if (!drinking && prey?.HomeStatus == TrailEnd.Resource &&
                        end == TrailEnd.Resource && WildRange.Walker(s))
                        Investigate(s, prey);
                    if (drinking && end == TrailEnd.Resource && WildMuzzle.For(s.Form).High > 0)
                    {
                        bank = Drink(s, facing, source);
                        if (!bank.HasValue)
                        {
                            // Later earthwork can leave the surveyed edge high
                            // and dry. Extend only its last leg to the same
                            // water source through the ordinary trail checks.
                            if (!lip.HasValue && NextBank(s, source, out var edge))
                                return Fit(cell, true, dry, edge);
                            end = TrailEnd.Dry;
                        }
                    }
                    var inbound = c.Population > 1 ? Passing(s, end, throat > 0) : null;
                    return new WildTrail(steps, end, WildTrail.Immersion(s.Form) * s.Length, inbound,
                                         TurnLeft(s, inbound));
                }
            }

            // A second worn line beside the trail lets groups pass on
            // repeated trips. Sample its own footing and sweep the same
            // envelope all the way back to the original line before
            // accepting a step. The entrances themselves stay fixed.
            WildTrail Passing(AnimalSpecies s, TrailEnd end, bool perched)
            {
                int last = steps.Count - 1;
                if (last < 2) return null;
                float length = s.Length, span = steps[last].Along;
                bool wide = WildRange.Walker(s);
                float draft = WildTrail.Immersion(s.Form) * length;
                bool fly = WildRange.Flies(s.Form);
                float pad = (fly ? WildTrail.FlightRadius(s) : .52f) * length;
                bool changed = false;
                var from = steps[0];
                returning.Clear();
                returning.Add(from);
                for (int j = 1; j <= last; ++j)
                {
                    var point = steps[j];
                    // Keep a single file across a stem. Two admissible
                    // offsets can still cut across a curved shoulder.
                    bool narrow = point.Support == WildSupport.Ground && relief.OnTimber(point.At, out _);
                    if (j < last && !narrow && (!perched || steps[j - 1].Along >= WildTrail.Release * length))
                    {
                        var next = steps[j + 1];
                        Point before = steps[j - 1].At;
                        Point tangent = (next.At - before).Unit;
                        float room = Min(Min(point.Along, span - point.Along) * (wide ? 1.04f : .53f), length);
                        float across = wide ? .75f : .54f;
                        // Bisect the bend to keep a constant shoulder,
                        // then tighten it against the same grade and
                        // obstacle tests. Never step back into a turn.
                        if (wide)
                        {
                            Point incoming = (point.At - before).Unit;
                            Point bend = (incoming + (next.At - point.At).Unit).Unit;
                            if (bend.Squared > .99f)
                            {
                                tangent = bend;
                                across /= Max(.76f, bend.Dot(incoming));
                            }
                        }
                        for (int n = 0; n < (wide ? 3 : 1); ++n)
                        {
                            Point at = point.At + tangent.Right * ((n == 0 ? across : n == 1 ? .61f : .48f) * room);
                            float bed = TrailLevel(s, at, out float water);
                            var side = fly ? new TrailPoint(at, Max(point.Y + 1.41f * room, Max(bed, water)), WildSupport.Air)
                                           : Footing(s, at, bed, water);
                            if (side.Support != point.Support ||
                                (!fly && Passage(s, water - bed) != TrailEnd.Resource) ||
                                (wide && (side.At - from.At).Dot(point.At - before) <= 0) ||
                                !Free(from, side) || !Free(side, next)) continue;
                            point = side;
                            changed = true;
                            break;
                        }
                    }
                    float ds = point.At.Distance(from.At);
                    float dy = WildTrail.Height(point, draft) - WildTrail.Height(from, draft);
                    from = point.Travel(from.Along + Sqrt(ds * ds + dy * dy));
                    returning.Add(from);
                }
                return changed ? new WildTrail(returning, end, draft) : null;

                bool Free(TrailPoint a, TrailPoint b)
                {
                    float distance = a.At.Distance(b.At);
                    if (distance < .0001f) return false;
                    if (!fly)
                    {
                        float dy = WildTrail.Height(a, draft) - WildTrail.Height(b, draft);
                        if (Steep(s, distance, dy) || Bend(s, a, b, out _, out _)) return false;
                    }
                    return !Blocked(a, b, pad) && !MeetsTree(a, b, pad, out _);
                }
            }

            void Add(Point p)
            {
                if (p.Distance(corners[corners.Count - 1]) > .001f) corners.Add(p);
            }

            // A straight step can bridge a narrow ridge or skip a
            // waterline even when both ends have good footing. Refine
            // the measured bend on the primary trail. Refuse a passing
            // lane on which the same sweep does not fit.
            bool Bend(AnimalSpecies s, TrailPoint a, TrailPoint b, out TrailPoint mid, out float depth)
            {
                Point at = (a.At + b.At) * .5f;
                float bed = TrailLevel(s, at, out float water);
                depth = water - bed;
                mid = Footing(s, at, bed, water);
                if (a.Support != b.Support || a.Support != mid.Support ||
                    Passage(s, depth) != TrailEnd.Resource) return true;
                // On a short insect step the usual 6 mm floor would
                // let the body vanish below the curve between contacts.
                float gap = Rules.Clamp(s.Length * .052f, .006f, .017f);
                if (Abs(mid.Y - (a.Y + b.Y) * .5f) > Min(gap, s.Length * .085f)) return true;
                if (mid.Support != WildSupport.Ground) return false;
                // A crossing ridge and hollow can cancel at the middle.
                // Compare both shoulders before accepting the chord.
                return OffGrade(.25f) || OffGrade(.75f);

                bool OffGrade(float t)
                {
                    Point p = a.At + (b.At - a.At) * t;
                    return Abs(TrailLevel(s, p, out _) - (a.Y + (b.Y - a.Y) * t)) > .025f;
                }
            }

            // A failed leg along a stem needs a different fit from a
            // transverse path. Use the surveyed bearing before a root
            // moved an entrance. A recorded stop can be on the wood.
            bool AlongTimber(Point from, int k, Point at, float room,
                             out (LogCrossing stem, float from, float to) crossing)
            {
                Point to = k == corners.Count - 1 ? surveyed[surveyed.Count - 1] : corners[k];
                for (int i = 0; i < relief.Timber.Count; ++i)
                {
                    var span = relief.Timber[i];
                    if (!span.Covers(at, room)) continue;
                    float a = (from - span.Center).Dot(span.Along);
                    float b = (to - span.Center).Dot(span.Along);
                    float lo = Max(Min(a, b), -span.HalfLength), hi = Min(Max(a, b), span.HalfLength);
                    if (hi - lo < 2 * span.HalfLength / LogCrossing.Runs) continue;
                    Point slope = (to - from) * (1 / (b - a));
                    Point mid = from + slope * ((lo + hi) * .5f - a);
                    Point reach = slope * ((hi - lo) * .375f);
                    if (!span.Supports(mid, out _) || !span.Supports(mid - reach, out _) ||
                        !span.Supports(mid + reach, out _)) continue;
                    // A root can push a stop sideways into the span.
                    // Keep the surveyed extent through the embedded
                    // ends before turning towards the new address.
                    crossing = (span, a, b);
                    return true;
                }
                crossing = default;
                return false;
            }

            TrailEnd Walk(AnimalSpecies species, bool drink, bool bloom, float head,
                          Point outward, float throat, Point root, int cell, bool steer, out bool retry, bool toBed = false)
            {
                retry = false;
                float length = species.Length;
                bool fly = WildRange.Flies(species.Form);
                float draft = WildTrail.Immersion(species.Form) * length;
                float span = 0;
                for (int k = 1; k < corners.Count; k++) span += corners[k - 1].Distance(corners[k]);
                if (span < .001f) return TrailEnd.Resource;
                var home = steps[0];
                Point target = corners[corners.Count - 1];
                if (fly && !bloom)
                {
                    float floor = Level(target, out float surface);
                    head = Max(floor, surface);
                }
                float travel = 0;
                // A commuting bird clears a standing adult between
                // landing and departure. Smaller insects stay nearer
                // the flowers. Reserve space for extended flight feathers.
                float cruise = .59f + 4 * length;
                if (fly && length > .08f) cruise = Max(cruise, 2.32f + length);
                float pad = (fly ? WildTrail.FlightRadius(species) : .52f) * length;
                var prev = home;
                Intercept hit = default;
                if (throat > 0)
                {
                    // A perch has solid wood below its top and above its
                    // underside. Release the feet before turning to commute.
                    float rise = species.Form == Creature.Bat ? -1.15f : 1.07f;
                    float height = home.Y + rise * length;
                    var goal = corners[1] - home.At;
                    Point right = outward.Right;
                    if (goal.Dot(right) < 0) right = -right;
                    Point lift = goal.Dot(outward) > .37f * goal.Length ? goal.Unit :
                        (outward * .24f + right).Unit;
                    var clear = home.At + lift * (.31f * length);
                    if (!Step(new TrailPoint(clear, height, WildSupport.Air), 0, out var blocked)) return blocked;
                    // Full span beyond the broken tip. If the next turn
                    // lies behind the trunk, pass it on the nearer side.
                    float room = 1.75f * throat + 1.84f * length;
                    float inset = home.At.Distance(root);
                    bool behind = goal.Dot(outward) < -inset && goal.Dot(right) * inset < room * goal.Length;
                    if (behind) room += .64f * length;
                    var tip = home.At + lift * room;
                    if (!Step(new TrailPoint(tip, height, WildSupport.Air), 0, out blocked)) return blocked;
                    if (behind)
                    {
                        tip = root + right * room;
                        if (!Step(new TrailPoint(tip, height, WildSupport.Air), 0, out blocked)) return blocked;
                    }
                    span += tip.Distance(corners[1]) - home.At.Distance(corners[1]);
                }
                var launch = prev;
                for (int k = 1; k < corners.Count; ++k)
                {
                    int start = steps.Count;
                    Point a = k == 1 ? launch.At : corners[k - 1], delta = corners[k] - a;
                    float run = delta.Length;
                    if (run < .0001f && k != corners.Count - 1) continue;
                    int count = run < .0001f ? 1 : Math.Max(fly ? 3 : 1, (int)Ceiling(run / (fly ? 1.56f : .60f)));
                    for (int j = 1; j <= count; ++j)
                    {
                        Point p = a + delta * (j / (float)count);
                        float bed = TrailLevel(species, p, out float water);
                        float stride = p.Distance(prev.At);
                        travel += stride;
                        var next = Footing(species, p, bed, water);
                        if (fly)
                        {
                            // Continuous climb and flare. Keep the wings
                            // above the valley floor on a long crossing.
                            float remaining = Max(0, span - travel);
                            float climb = Min(Min(travel, remaining) * .83f, cruise);
                            float y = launch.Y + (head - launch.Y) * (span < .0001f ? 1 : travel / span);
                            y = Max(Max(water, bed), y) + climb;
                            if (k == corners.Count - 1 && j == count)
                            {
                                if (bloom) next = new TrailPoint(p, head, WildSupport.Perch);
                                else if (water > bed && next.Support != WildSupport.Water)
                                    next = new TrailPoint(p, water + WildTrail.Hover * length, WildSupport.Air);
                            }
                            else next = new TrailPoint(p, y, WildSupport.Air);
                        }
                        if (!Step(next, water - bed, out var stop))
                        {
                            if (steer && relief.Timber.Count != 0 && WalksOnTimber(species) &&
                                AlongTimber(k == 1 ? root : a, k, prev.At, pad + stride, out var crossing))
                            {
                                // Leave occupied addresses to the ordinary
                                // same-cell search. A turn around a root in
                                // midstream must keep its feet on the stem.
                                Point goal = corners[k];
                                float y = TrailLevel(species, goal, out float pool);
                                var foot = Footing(species, goal, y, pool);
                                if (!MeetsTree(foot, foot, pad, out var obstacle))
                                {
                                    Point pinch = hit.Stem != null ? hit.Center :
                                        k == 1 && !launch.At.Equals(root) ? launch.At : goal;
                                    if (SingleFile(crossing, start, goal, pinch, out stop)) break;
                                    return stop;
                                }
                                hit = obstacle;
                            }
                            if (steer && hit.Stem != null)
                                retry = Around(hit, species, a, k, pad, cell, !bloom && !drink);
                            return stop;
                        }
                    }
                }
                return TrailEnd.Resource;

                // Try progressively wider lines, with the same bend,
                // grade and shoulder sweeps as every other step. If no
                // line fits, retain the walk up to the actual obstruction.
                bool SingleFile((LogCrossing stem, float from, float to) crossing,
                                int start, Point goal, Point pinch, out TrailEnd stop)
                {
                    var (log, a, b) = crossing;
                    float bend = Rules.Clamp((pinch - log.Center).Dot(log.Along), -log.HalfLength, log.HalfLength);
                    // Turn back to the middle within two body or stem
                    // lengths. The widest line leaves 2% of the tread.
                    float run = Max(log.Diameter, length);
                    for (int n = 1; n <= 4; n++)
                        if (Line(-.12f * n, out stop) || Line(.12f * n, out stop)) return true;
                    return Line(0, out stop);

                    bool Line(float across, out TrailEnd end)
                    {
                        steps.RemoveRange(start, steps.Count - start);
                        prev = steps[start - 1];
                        for (int j = 0; j <= LogCrossing.Runs; ++j)
                        {
                            int i = b > a ? j : LogCrossing.Runs - j;
                            float x = log.Station(i);
                            if (x < Min(a, b) || x > Max(a, b)) continue;
                            Point left = log.Corner(i, 0, out _), right = log.Corner(i, 1, out _);
                            float side = .5f + across * Rules.Ease(2 - Abs(x - bend) / run);
                            if (!Follow(left + (right - left) * side, out end)) return false;
                        }
                        return Follow(goal, out end);
                    }

                    bool Follow(Point p, out TrailEnd end)
                    {
                        Point from = prev.At;
                        int n = Math.Max(1, (int)Ceiling(from.Distance(p) / .60f));
                        for (int i = 1; i <= n; ++i)
                        {
                            Point q = from + (p - from) * (i / (float)n);
                            float y = TrailLevel(species, q, out float pool);
                            if (!Step(Footing(species, q, y, pool), pool - y, out end)) return false;
                        }
                        end = TrailEnd.Resource;
                        return true;
                    }
                }

                bool Step(TrailPoint next, float depth, out TrailEnd stop)
                {
                    float run = prev.At.Distance(next.At);
                    if (!fly && run > .045f && Bend(species, prev, next, out var mid, out float pool))
                    {
                        if (!Step(mid, pool, out stop)) return false;
                        return Step(next, depth, out stop);
                    }
                    float dy = WildTrail.Height(next, draft) - WildTrail.Height(prev, draft);
                    stop = TrailEnd.Resource;
                    if (!fly)
                    {
                        stop = Passage(species, depth);
                        if (stop != TrailEnd.Resource)
                        {
                            // A turn into another flooded hollow does
                            // not reach the recorded drinking bank.
                            if (drink && stop == TrailEnd.Flooded && SamePool(next.At, target))
                            {
                                stop = TrailEnd.Resource;
                                // The last 60 cm step can span an entire
                                // small mammal. Walk to the actual edge,
                                // testing the same grade and barriers.
                                if (WildMuzzle.For(species.Form).High > 0 &&
                                    BankEdge(species, prev, next.At, out var edge, out float wetness))
                                    Step(edge, wetness, out stop);
                            }
                            return false;
                        }
                        if (Steep(species, run, dy))
                        {
                            stop = TrailEnd.Grade;
                            return false;
                        }
                    }
                    if (Blocked(prev, next, pad) || MeetsTree(prev, next, pad, out hit))
                    {
                        stop = TrailEnd.Obstacle;
                        return false;
                    }
                    float along = prev.Along + Sqrt(run * run + dy * dy);
                    if (along == prev.Along) return true;
                    if (toBed && !BedStep(prev.At, next.At))
                    {
                        stop = TrailEnd.Obstacle;
                        return false;
                    }
                    prev = next.Travel(along);
                    steps.Add(prev);
                    return true;
                }
            }
        }
    }
}
