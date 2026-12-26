using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Geometry;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckTown(SurveyedIsland island)
        {
            var town = (ISettlement)island;
            var atlas = island.Atlas;
            var sites = atlas.Town.Sites;
            var p = island.Port;
            var harbor = p.Harbor;
            foreach (var home in Guardians.For(island))
            {
                var s = atlas.Ancients.Sites[home.Site - 1];
                Point root = island.Frame.ToWorld(s.At);
                for (int k = 1; k < island.Road.Count; k++)
                {
                    Point a = island.Road[k - 1], b = island.Road[k];
                    Require(Segment(root, a, b) >= s.Radius + Travel.Load &&
                            Segment(home.At, a, b) >= home.Radius + Travel.Load,
                            $"Freight crosses the {home.Kind} refuge on {island.Seed} near {a}");
                }
            }
            int Cell(Point at) => SurveyGrid.Index(island.Frame.ToGeographic(at));
            Point World(SiteRecord s) => island.Frame.ToWorld(s.At);
            SiteRecord Only(Feature k) => sites.Single(s => s.Kind == k);
            foreach (var s in sites)
                Require(s.Year > 0 && s.Year <= TownSurvey.Present && s.Why != Cause.None &&
                        SurveyGrid.Owner(s.At) >= 0 && (uint)s.Source < SurveyGrid.Count &&
                        Rules.Finite(s.Y) && s.Radius > 0, $"Missing placement evidence for {s.Kind}");
            var houses = sites.Where(s => s.Kind == Feature.House).ToArray();
            var field = Only(Feature.Field);
            var well = Only(Feature.Well);
            var fish = Only(Feature.Fishery);
            var beacon = Only(Feature.Beacon);
            var gate = Only(Feature.Quest);
            Require(houses.Length == island.Plots.Count && Only(Feature.Landing).Year == 1 &&
                    World(Only(Feature.Landing)).Distance(p.Landing) < .001f && houses[0].Year > 1 &&
                    houses[1].Year < field.Year && field.Year < Only(Feature.Mill).Year &&
                    Only(Feature.Court).Year < Only(Feature.Inn).Year && Only(Feature.Bridge).Year >= field.Year,
                    "Port built before the traffic or production that supports it");
            Require(TownSurvey.Fresh(atlas.Land[well.Source]) &&
                    TownSurvey.Fish(atlas.Land[fish.Source], atlas.Wildlife.Map[fish.Source]) > 0 &&
                    World(fish).Distance(harbor.Berth) < .001f && island.MillKilowatts > 0 &&
                    town.Drive.RadiansPerSecond * town.Drive.Flow.Z > 0 &&
                    World(Only(Feature.Mill)).Distance(p.Wheel) < .001f,
                    "Dry fishery, well or wheel");
            Require(World(field).Distance(town.Farm.Crop) < .001f &&
                    TownSurvey.Crop(atlas.Land[field.Source], atlas.Regrowth[field.Source]) > 0 &&
                    atlas.Town[field.Cell].Cultivation > 0 && atlas.Town[Only(Feature.Garden).Cell].Cultivation > 0 &&
                    atlas.Town[Cell(p.Market)].Traffic > 0, "Tillage or main street missed its measured use");
            Require(atlas.Land[beacon.Source].Depth > 0 && atlas.Land[beacon.Source].Catchment == 0 &&
                    World(beacon).Distance(p.Beacon) < .001f, "Light lost its shoal");
            LanternCrown();
            var trees = atlas.Regrowth.Sites.Where(s => s.Kind == Feature.Tree).ToDictionary(s => s.Cell);
            Point shoal = island.Frame.ToWorld(SurveyGrid.At(beacon.Source));
            foreach (var eye in new[] { harbor.Berth, harbor.Ship, harbor.Ship - North * Harbor.ShipHalfLength, shoal })
                CheckLantern(island, eye, trees);
            Require(Only(Feature.Stock).Subtype == p.Stock && Only(Feature.Shop).Subtype == (byte)p.Supplier &&
                    p.Stock > 0 && gate.Source == Cell(island.Works.Entrance.Center) &&
                    World(gate).Distance(p.Counter) < .001f && gate.Source != Cell(island.Works.Chest) &&
                    (p.Abandoned == (p.Supplier == Supplier.TradingBoat)), "Unstaffed trade or ungrounded request");
            int people = 0, housesBuilt = 0;
            foreach (var season in island.History)
            {
                people += season.Arrivals - season.Departures;
                Require(people == season.Occupied && people <= season.Houses && season.Houses >= housesBuilt &&
                        season.Repairs == season.Arrivals - (season.Houses - housesBuilt) &&
                        season.Shortage == Math.Max(0, 2 * people - season.Grain - season.Fish - season.Imports),
                        "Arrivals, vacancies, repairs and supply do not balance");
                housesBuilt = season.Houses;
            }
            Require(sites.Count(s => s.Kind == Feature.Workshop && s.Why == Cause.Shortage) ==
                    island.History.Sum(s => s.Departures) &&
                    sites.Count(s => s.Kind == Feature.Workshop && s.Why == Cause.Salvage) ==
                    island.History.Sum(s => s.Repairs), "Missing vacancy or repair");
            var records = sites.Where(s => s.Kind == Feature.Resident).ToArray();
            Require(records.Length == town.Homes.Count && people == records.Length, "Missing residents");
            var ground = new Ground(town, people > 0);
            var village = new Village(town);
            var span = Only(Feature.Bridge);
            Block deck = p.Bridge;
            Require(World(span).Distance(deck.Center) < .001f && span.Y == deck.Top && span.Radius == deck.Half.X &&
                    span.Subtype == Round(deck.Half.Z * 20), "Bridge record differs from the working deck");
            CheckBridgeStone(island, span);
            CheckDeck(island, ground, deck);
            CheckFoundations(island);
            CheckStreetGrade(island);
            CheckLots(island);
            foreach (var patch in town.Grazing)
                Require(Segment(patch, town.Farm.Drink, town.Farm.Shelter) >= Holding.DroveHalfWidth &&
                        ground.Clear(patch, town.Farm.Pasture, .32f), "Flock grazing on the hay track");
            DutyWalk(town);
            Turning(town);
            int metres = 0, longest = 0;
            foreach (var villager in village.Residents)
            {
                int id = villager.Id;
                var lease = town.Homes[id];
                var bed = records[id];
                var job = sites[bed.Parent - 1];
                Require(World(bed).Distance(lease.Bed) < .001f && World(job).Distance(lease.Workplace) < .001f,
                        "Job assigned to the wrong address");
                switch ((Livelihood)bed.Subtype)
                {
                    case Livelihood.Miller:
                        Require(job.Source == Cell(p.Wheel), "Mill without a current");
                        break;
                    case Livelihood.Sailor:
                    case Livelihood.Fisher:
                        Require(lease.Workplace.Equals(p.Landing) && atlas.Land[job.Source].Depth > 0,
                                "Boat work on a dry bank");
                        break;
                    case Livelihood.Gardener:
                    case Livelihood.Farmer:
                        Require(atlas.Town[job.Source].Cultivation > 0, "Uncultivated holding");
                        break;
                    case Livelihood.Innkeeper:
                        Require(lease.Workplace.Equals(p.Market) && atlas.Town[job.Source].Traffic > 0, "Inn off the lane");
                        break;
                    case Livelihood.Hunter:
                        Require(TownSurvey.Game(atlas.Wildlife, job.Source) > 0 && job.Parent > 0 &&
                                atlas.Wildlife.Map.Sites[job.Parent - 1].Kind == Feature.Colony, "Hunter without prey");
                        break;
                    case Livelihood.Forester:
                    {
                        Require(TownSurvey.Timber(atlas.Regrowth[job.Source]) > 0 && job.Parent > 0 &&
                                atlas.Regrowth.Sites[job.Parent - 1].Cell == job.Source, "Camp without woodland");
                        var stem = atlas.Regrowth.Sites[job.Parent - 1];
                        Point root = World(stem);
                        Require(stem.Kind == Feature.Tree && Segment(root, p.Beacon, harbor.Ship) >= 3 &&
                                Segment(root, p.Beacon, harbor.Berth) >= 3 &&
                                island.Plots.All(lot => !lot.Walls.Contains(root, 3.5f)),
                                "Forester leased a foundation or the lantern clearing");
                        break;
                    }
                    case Livelihood.Merchant:
                    case Livelihood.Shopkeeper:
                        Require(town.Attendant == id && lease.Workplace.Equals(p.Seller) &&
                                (p.Supplier == Supplier.Shop) == ((Livelihood)bed.Subtype == Livelihood.Shopkeeper),
                                "Seller left the wrong address");
                        break;
                    default: throw new InvalidOperationException("Unknown livelihood");
                }
                var h = villager.Home;
                bool BothWays(Point a, Point b) =>
                    ground.Clear(a, b, .3149f, id, h) && ground.Clear(b, a, .3149f, id, h);
                Require(BothWays(h.Approach, h.Turn) && BothWays(h.Turn, h.Bed),
                        $"Blocked sill or bedside at {island.Seed}/{id}");
                var path = sites.Where(s => s.Kind == Feature.Trail && s.Why == Cause.Occupation &&
                                      s.Subtype == id + 1).Select(World).ToArray();
                float length = 0;
                for (int i = 1; i < path.Length; i++)
                {
                    Point a = path[i - 1], b = path[i];
                    Require(ground.Clear(a, b, .3149f) && ground.Clear(b, a, .3149f),
                            $"Blocked work walk {island.Seed}/{id} from {a} to {b}");
                    length += a.Distance(b);
                }
                Require(path.Length >= 2 && path[0].Distance(lease.Approach) < .001f &&
                        path[^1].Distance(lease.Workplace) < .001f && MathF.Abs(length - lease.WorkMetres) <= .51f &&
                        length <= 200.01f, "Unpaid travel time");
                metres += lease.WorkMetres;
                longest = Math.Max(longest, lease.WorkMetres);
            }
            int roads = 0;
            foreach (var s in sites.Where(s => s.Kind == Feature.Road))
            {
                Require(island.Frame.ToWorld(s.At - s.Direction * s.Radius).Distance(island.Road[roads]) < .001f &&
                        island.Frame.ToWorld(s.At + s.Direction * s.Radius).Distance(island.Road[roads + 1]) < .001f &&
                        atlas.Town[s.Cell].Traffic > 0, "Worn road differs from its crossing");
                roads++;
            }
            Require(roads == island.Road.Count - 1, "Missing road segments");
            WoodlandRide(island);
            int fell = ForestUse(island);
            int exposed = ExposedPort(island);
            string jobs = string.Join(",", records.Select(s => (Livelihood)s.Subtype).Distinct());
            Console.WriteLine($"Town {island.Seed} {p.Supplier} {people}/{housesBuilt} occupied, {metres} m to work, " +
                $"longest {longest} m, {p.Stock} provisions, {fell} stems cut, {exposed} households on exposed coast, {jobs}");
        }

        static void CheckLots(SurveyedIsland island)
        {
            float area = 0, cut = 0, fill = 0;
            foreach (var lot in island.Plots)
            {
                var wall = lot.Walls;
                float floor = 4 * wall.Half.X * wall.Half.Z;
                float minimum = lot.Use switch
                {
                    Trade.Inn => 85, Trade.Market => 66, Trade.Mill => 54, Trade.Fish => 48, _ => 37
                };
                Require(floor >= minimum, $"Cramped {lot.Use} on {island.Seed}, {floor:F1} m²");
                area += floor;
                Require(Settlement.Footprint(island.Frame, wall.Center, wall.Half, p =>
                {
                    var natural = island.Natural(p);
                    var bed = island.Sample(p);
                    return natural.Depth == 0 && bed.Depth == 0 && natural.Water == bed.Water;
                }), $"Wet edge of {lot.Use} at {wall.Center} on {island.Seed}");
                for (int z = -1; z <= 1; ++z)
                for (int x = -1; x <= 1; ++x)
                {
                    Point foot = wall.Center + new Point(wall.Half.X * x, wall.Half.Z * z);
                    Surface before = island.Natural(foot), after = island.Sample(foot);
                    Require(before.Depth == 0 && after.Depth == 0 && after.Water == before.Water,
                            $"Built across water at {foot} on {island.Seed}");
                    cut = MathF.Max(cut, before.Y - after.Y);
                    fill = MathF.Max(fill, after.Y - before.Y);
                }
            }
            float Gap(Trade use, Point destination) =>
                island.Plots.First(l => l.Use == use).Door.Distance(destination);
            float inn = Gap(Trade.Inn, island.Port.Market);
            float shop = Gap(Trade.Market, island.Port.Market);
            float fish = Gap(Trade.Fish, island.Port.Landing);
            Require(inn <= 25 && shop <= 25 && fish < 33,
                    $"Public door outside its district on {island.Seed}");
            Console.WriteLine($"Port {island.Seed} footprint {area:F1} m², cut/fill {cut:F2}/{fill:F2} m, " +
                $"court to inn/shop {inn:F1}/{shop:F1} m, landing to first fish house {fish:F1} m");
        }

        static void CheckBridgeStone(SurveyedIsland island, SiteRecord span)
        {
            var atlas = island.Atlas;
            var deck = island.Port.Bridge;
            foreach (var cut in atlas.Town.Sites)
            {
                if (cut.Kind != Feature.Quarry) continue;
                int index = cut.Parent - 1;
                Require(cut.From == Epoch.Land && (uint)index < atlas.Land.Sites.Count &&
                        !atlas.Exposed(index), "Town quarry still blocks travel");
                var original = atlas.Land.Sites[index];
                Require(original.Kind is Feature.Boulder or Feature.Outcrop &&
                        cut.Source == original.Cell && cut.At.Equals(original.At) &&
                        cut.Direction.Equals(original.Direction) && cut.Y == original.Y &&
                        cut.Radius == original.Radius && cut.Height == original.Height &&
                        cut.Subtype == original.Subtype, "Town quarry lost its geological parent");
                if (cut.Why == Cause.Crossing)
                    Require(cut.Year == span.Year, "Stone cut at the wrong crossing date");
            }
            foreach (var rock in island.Relief.Rocks)
                Require(!rock.Intersects(deck.Center, East, deck.Half.X + 1, deck.Half.Z),
                        $"Stone at {rock.Center} in the bridge or its dry approaches");

            // A rock below the landward end of one rail may lie clear
            // of the road and every tread sample. On a copy, add exactly
            // one such stone and repeat the extraction from its inputs.
            Point at = deck.Center - East * (deck.Half.X + .6f) - North * (deck.Half.Z - .4f);
            var geo = island.Frame.ToGeographic(at);
            int cell = SurveyGrid.Index(geo);
            var obstruction = new SiteRecord
            {
                At = geo, Y = deck.Top - .15f, Direction = North,
                Radius = .45f, Height = .9f, Kind = Feature.Boulder, Why = Cause.Rockfall,
                Source = cell, Subtype = (byte)atlas.Land[cell].Rock, From = Epoch.Land
            };
            var land = atlas.Land.AppendSites(new[] { obstruction });
            var copy = new Plan(island.Land, island.Region, island.Site, island.Offers,
                                new List<string>(), island.Ground) { Port = island.Port };
            copy.Plots.AddRange(island.Plots);
            copy.Road.AddRange(island.Road);
            copy.ToCounter.AddRange(((ISettlement)island).ToCounter);
            var prior = new LayerMap<TownCell>(atlas.Town.Cells.ToArray(),
                atlas.Town.Sites.Where(s => s.Kind != Feature.Quarry).ToArray());
            var revised = Quarry.Open(copy, land, atlas.Ancients, prior).Sites;
            var last = revised[revised.Count - 1];
            Require(last.Kind == Feature.Quarry && last.Why == Cause.Crossing && last.Year == span.Year &&
                    last.Parent == land.Sites.Count && last.At.Equals(geo) &&
                    revised.Take(revised.Count - 1).SequenceEqual(atlas.Town.Sites),
                    "A rock at the abutment blocked an approach or changed unrelated works");
        }

        static void CheckDeck(SurveyedIsland island, Ground ground, Block deck)
        {
            // Keep a centimetre between the shoulder and the cap.
            // The former outside lane ran through the timber on both banks.
            float lane = BridgeRails.ClearWidth(2 * deck.Half.Z) / 2 - Mechanics.SailorRadius - .01f;
            Point run = East * (deck.Half.X + 1);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Point old = deck.Center + North * (sign * (deck.Half.Z - Mechanics.SailorRadius - .015f));
                Require(!ground.Clear(old - run, old + run, Mechanics.SailorRadius) &&
                        !ground.Clear(old + run, old - run, Mechanics.SailorRadius),
                        $"Walked the length of a guard at {old}");
            }
            for (int j = -10; j <= 10; j++)
            {
                Point centre = deck.Center + North * (j * lane / 10);
                Require(ground.Clear(centre - run, centre + run, Mechanics.SailorRadius) &&
                        ground.Clear(centre + run, centre - run, Mechanics.SailorRadius),
                        $"Unsupported bank or flooded load crossing at {centre}");
            }
            // A denser independent grid catches grass intruding on the
            // boards and a wet corner just beyond either dry support.
            int length = (int)MathF.Ceiling(40 * deck.Half.X);
            int width = (int)MathF.Ceiling(40 * deck.Half.Z);
            for (int z = 0; z <= width; z++)
            {
                Point centre = deck.Center + North * (deck.Half.Z * (2f * z / width - 1));
                for (int x = 0; x <= length; x++)
                {
                    Point at = centre + East * (deck.Half.X * (2f * x / length - 1));
                    Surface bank = island.Sample(at);
                    Require(bank.Y + .01f < deck.Top && bank.Water + .14f < deck.Top,
                            "Terrain or high water reaches the bridge planks");
                }
                for (int side = -1; side <= 1; side += 2)
                for (int x = 0; x <= 20; x++)
                {
                    Point at = centre + East * (side * (deck.Half.X + .005f + .05f * x));
                    Surface foot = island.Sample(at);
                    Require(foot.Depth == 0 && (x != 0 || MathF.Abs(foot.Y - deck.Top) <= .21f),
                            "Lost a dry step beside the guard");
                }
            }
        }

        static int ForestUse(SurveyedIsland island)
        {
            var a = island.Atlas;
            var standing = new HashSet<int>(island.Trees.Select(s => (int)(s.Identity >> 8)));
            var stumps = new HashSet<int>();
            var sites = a.Town.Sites;
            var roots = a.Regrowth.Sites.Where(s => s.Kind == Feature.Tree).ToDictionary(s => s.Cell);
            for (int index = 0; index < sites.Count; index++)
            {
                var cut = sites[index];
                if (cut.Kind != Feature.FallenTree) continue;
                Require(cut.From == Epoch.Plants && cut.Why == Cause.Timber && cut.Parent > 0 &&
                        stumps.Add(cut.Source) && !standing.Contains(cut.Source), "Double-counted cargo");
                var stem = a.Regrowth.Sites[cut.Parent - 1];
                Require(stem.Kind == Feature.Tree && stem.Cell == cut.Source && stem.Subtype == cut.Subtype &&
                        a.Town[cut.Source].Clearing > 0, "Timber without a felled stem");
                Point at = stem.At;
                float haul = 0;
                for (int k = index + 1; k < sites.Count; k++)
                {
                    var leg = sites[k];
                    if (leg.Kind != Feature.Trail || leg.Why != Cause.Timber) break;
                    Point from = leg.At - leg.Direction * leg.Radius, to = leg.At + leg.Direction * leg.Radius;
                    Require(leg.From == Epoch.Town && leg.Parent == index + 1 && leg.Year == cut.Year &&
                            from.Distance(at) < .001f && roots.TryGetValue(leg.Source, out var seed) &&
                            Segment(seed.At, from, to) >= 3.36f, "Timber haul lost its stump or struck the seed tree");
                    at = to;
                    haul += 2 * leg.Radius;
                }
                Require(haul > 0 && haul <= 28.001f && (at - cut.At).Unit.Dot(cut.Direction) > .999f,
                        "Timber never reached the yard");
            }
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                var c = a.Town[i];
                var animal = a.Wildlife.Map[i];
                byte timber = standing.Contains(i) ? Fraction(TownSurvey.Timber(a.Regrowth[i])) : (byte)0;
                float before = TownSurvey.Danger(a.Land[i], animal, a.Ruins[i]);
                Require(c.Timber == timber && c.Safety >= Fraction(1 - before) &&
                        c.Game <= Fraction(TownSurvey.Game(a.Wildlife, i)) &&
                        c.Fish <= Fraction(TownSurvey.Fish(a.Land[i], animal)), "Occupation created free resources");
                if (c.Cultivation != 0 || c.Traffic != 0 || c.Clearing != 0)
                    Require(c.Year > 0 && c.Year <= TownSurvey.Present, "Undated ground use");
            }
            return stumps.Count;
        }

        static void LanternCrown()
        {
            // A beam rises one metre per metre. At the axis it is 5 m
            // above the eye, at the near edge just under 4 m. Neither
            // comparing centrelines nor excluding every stem proves it.
            const float y = Harbor.Deck + 1.6f;
            var crown = new SiteRecord { Y = y, Radius = .9f, Height = 3.90f };
            var root = new Point(5, 0);
            var lens = new Point(12, 0);
            Require(!Woodland.Lantern.Screens(root, crown, default, lens, y + 12.21f),
                "Scrub clear below the whole beam blocked the lamp");
            crown.Height = 4;
            Require(Woodland.Lantern.Screens(root, crown, default, lens, y + 12.21f) &&
                    !Woodland.Lantern.Screens(root + new Point(0, 2), crown, default, lens, y + 12.21f),
                "The windward edge of the crown failed to screen the lower lens");
        }

        static void CheckLantern(SurveyedIsland island, Point eye, Dictionary<int, SiteRecord> trees)
        {
            Point lens = island.Port.Beacon;
            float top = island.Sample(lens).Y + Settlement.FocalHeight;
            int n = (int)MathF.Ceiling(eye.Distance(lens) * 2);
            for (int k = 1; k < n; k++)
            {
                float t = k / (float)n;
                Point p = eye + (lens - eye) * t;
                float y = (Harbor.Deck + 1.6f) * (1 - t) + top * t;
                Require(island.Sample(p).Y < y && !island.Plots.Any(h => h.Walls.Top > y && h.Walls.Contains(p)),
                        $"Hidden light at {island.Seed} from {eye}");
            }
            foreach (var tree in island.Trees)
            {
                int cell = SurveyGrid.Index(island.Frame.ToGeographic(tree.At));
                var site = trees[cell];
                // Independently clip a whole horizontal chord to this
                // sightline and check the lower of its two ray heights.
                float reach = site.Radius + .12f;
                Point direction = (lens - eye).Unit;
                float along = (tree.At - eye).Dot(direction);
                float side = (tree.At - eye - direction * along).Squared;
                if (side >= reach * reach) continue;
                float half = MathF.Sqrt(reach * reach - side);
                float length = eye.Distance(lens);
                float first = MathF.Max(0, along - half);
                float last = MathF.Min(length, along + half);
                if (first > last) continue;
                float slope = (top - .21f - (Harbor.Deck + 1.6f)) / length;
                float lower = Harbor.Deck + 1.6f + slope * (slope > 0 ? first : last);
                Require(site.Y + tree.Height + .002f <= lower,
                    $"Tree at {tree.At} crosses lantern ray from {eye} on {island.Seed} at {lower:F2} m");
            }
        }

        // A second community receives exactly the same aged island and
        // renewal. Remove shelter on this particular approach only. Both
        // the wet grounds and the first addresses must remain in place.
        static int ExposedPort(SurveyedIsland island)
        {
            var a = island.Atlas;
            var offers = Coast.Rank(island.Land, island.Region, default);
            var inlet = Labyrinth.World.Approach.Find(offers, a.Land, a.Plants, a.Animals)
                .Single(r => r.Inlet.Frame.North.Equals(island.Frame.North)).Inlet;
            var early = new Plan(island.Land, island.Region, inlet, offers.Count, new List<string>());
            var original = BeforeTime.Raise(early, a.Land, a.Plants, a.Animals, default);
            AfterTime.Age(early, a.Land, a.Plants, a.Animals, original, default);
            var s = island.Site;
            var changed = new Offer(s.Frame, s.Landing, s.Wheel, s.Bridge, s.Id, s.Score, s.Fisheries, 0, s.Power, s.Gap, s.Harbor.Bays, s.Harbor.Davits);
            var plan = early.Settle(changed);
            var town = new TownSurvey(plan, a.Land, a.Regrowth, a.Wildlife, a.Ancients, a.Ruins);
            Settlement.Found(town, default);
            Require(plan.Port.Well.Equals(island.Port.Well) && plan.Port.Landing.Equals(island.Port.Landing) &&
                    plan.Farm.Crop.Equals(island.Farm.Crop) && plan.Walls.SequenceEqual(island.Walls) &&
                    plan.Plots.Take(6).SequenceEqual(island.Plots.Take(6)), "Trade changed earlier geography or addresses");
            var prior = island.History[0];
            var next = plan.History[0];
            // The charter has one boat, a full shoal and no specialist exports.
            // Check loads before rounding and the actual bookings on both shores.
            byte wind = a.Land[town.Cell(s.Landing)].Wind;
            float stock = TownEconomy.ShoalCapacity(town.Fishery);
            (float fish, float cargo) Charter(Offer shore, Census census)
            {
                float fish = TownEconomy.Catch(town.Fishery, stock, 1, shore.Shelter);
                float cargo = TownEconomy.Cargo(TownEconomy.Connection(shore, wind), shore.Shelter, 0, 0, 0);
                Require(census.Fish == Round(fish) && census.Imports == Round(cargo),
                        $"Charter {island.Seed} at shelter {shore.Shelter} booked {census.Fish} fish from {fish:F3}, " +
                        $"{census.Imports} imports from {cargo:F3}");
                return (fish, cargo);
            }
            var actual = Charter(s, prior);
            var open = Charter(changed, next);
            Require(open.fish < actual.fish && open.cargo <= actual.cargo && next.Grain == prior.Grain,
                    $"Shelter {island.Seed} catch {actual.fish:F3} to {open.fish:F3}, " +
                    $"cargo {actual.cargo:F3} to {open.cargo:F3}, grain {prior.Grain} to {next.Grain}");
            if (next.Fish == prior.Fish && next.Imports == prior.Imports)
                Console.WriteLine($"Shelter {island.Seed} catch {actual.fish:F3} to {open.fish:F3}, " +
                    $"cargo {actual.cargo:F3} to {open.cargo:F3}, both book {next.Fish} fish, " +
                    $"{next.Imports} imports and {next.Grain} grain");
            return plan.History.Last().Occupied;
        }
    }
}
