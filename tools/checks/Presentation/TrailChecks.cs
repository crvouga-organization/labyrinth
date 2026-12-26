using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Synthetic measured cause. North is to the right in the game,
        // and the water source is deeper than the bank where the feet stop.
        class TrailIsland : IIsland, ILayeredIsland, IIslandRelief
        {
            public ulong Seed => 17;
            public Geography Frame { get; }
            public Port Port { get; }
            public IslandRelief Relief { get; }
            public virtual IReadOnlyList<Plot> Plots => Array.Empty<Plot>();
            public IReadOnlyList<Block> Walls { get; }
            public IReadOnlyList<Stem> Trees { get; }
            public IReadOnlyList<Point> Road => Array.Empty<Point>();
            public Works Works => default;
            public Farm Farm => default;
            public Climate Climate => default;
            public IslandAtlas Atlas { get; }
            readonly bool shallows, shore, inlet, sill, abrupt;
            readonly float crossSlope;
            readonly float? pool;
            public Surface Sample(Point p)
            {
                float bed = 2 + .08f * p.X + crossSlope * p.Z;
                // Centred on a quarter station of the 8 m test leg.
                if (sill) bed += Max(0, .06f - .49f * Abs(p.X - 3));
                bool hollow = inlet && p.X < -.12f && p.Z > 3f && p.Z < 5.9f;
                float water = p.Z > 6.45f || hollow ? 3 : 0;
                if (!abrupt && p.Z > 6.4f)
                {
                    bed -= Min(1, (p.Z - 6.4f) * .625f);
                    water = Min(3, 2 + crossSlope * 6.4f);
                }
                if (shore)
                {
                    bed = pool.HasValue ? Harbor.Sea - 1 : Harbor.Deck + .017f;
                    water = pool ?? Harbor.Sea;
                }
                if (shallows)
                {
                    // A raised lip halfway through one old step followed
                    // by a sloping bank and a standing pool.
                    bed += Max(0, 1f / 7 - .5f * Abs(p.X - 26f / 7));
                    if (p.X > 4.6f)
                    {
                        bed -= (p.X - 4.6f) * .32f;
                        water = 2.225f;
                    }
                }
                return new Surface(bed, water, .3f, .5f, 0, .8f, 0, default);
            }

            internal TrailIsland(AnimalSpecies s, bool wall = false, bool local = false,
                                 bool felled = false, bool bloom = true, ushort population = 3,
                                 bool buried = false, bool shrine = false, bool tent = false,
                                 bool shallows = false, Point? landing = null, float? pool = null,
                                 bool ledge = false, Point? light = null, Point? wheel = null, Point? meal = null,
                                 bool offCentre = false, bool cellAddress = false, Point? well = null,
                                 Point? trunk = null, bool inlet = false, float crossSlope = 0, bool sill = false,
                                 bool abrupt = false, byte? shade = null, byte? traffic = null, ushort topsoil = 0)
            {
                Frame = new Geography(new Point(offCentre ? 89 : 88, -132), new Point(1, 0));
                this.inlet = inlet;
                this.crossSlope = crossSlope;
                this.sill = sill;
                this.abrupt = abrupt;
                this.shallows = shallows;
                this.pool = pool;
                shore = landing.HasValue;
                Port = new Port(default, landing ?? new Point(-20, -20), light ?? new Point(-18, 18),
                    wheel ?? default, well ?? new Point(-14, 10), default,
                    default, default, new Point(4, 1.7f), new Point(4, 0),
                    tent ? Supplier.Shop : Supplier.TradingBoat, 1, 1, false);
                Walls = wall ? new[] { new Block(new Point(4, 0), new Point(.036f, 2), 12) } :
                        Array.Empty<Block>();
                bool wing = WildRange.Flies(s.Form);
                Point origin = Frame.Origin;
                var food = Frame.ToGeographic(meal ?? new Point(local ? 0 : 8, 0));
                var water = Frame.ToGeographic(new Point(0, 8));
                var colony = new Colony
                {
                    Species = s.Id, Home = shade.HasValue ? s.Home : wing ? Refuge.Nest : Refuge.Burrow, Population = population,
                    Cell = SurveyGrid.Index(origin), Food = SurveyGrid.Index(food), Water = SurveyGrid.Index(water),
                    Root = origin, RangeMetres = 20
                };
                var history = new List<SiteRecord>
                {
                    new SiteRecord { Kind = Feature.Colony, Subtype = s.Id, At = origin,
                                     Direction = Frame.North, Y = 2, Radius = .25f, Height = .18f }
                };
                void Corner(byte leg, Point p)
                {
                    history.Add(new SiteRecord { Kind = Feature.Trail, Subtype = leg, Parent = 1,
                                                  At = p, Source = leg == 1 ? colony.Food : colony.Water });
                }
                Corner(1, origin);
                Corner(2, origin);
                if (cellAddress) Corner(1, SurveyGrid.At(colony.Cell));
                if (!local) Corner(1, food);
                Corner(2, Frame.ToGeographic(new Point(0, 6.4f)));
                var animals = new AnimalMap(new LayerMap<AnimalCell>(new AnimalCell[SurveyGrid.Count],
                                            history.ToArray()), new[] { colony });
                var plants = new PlantCell[SurveyGrid.Count];
                var vegetation = new List<SiteRecord>();
                bool typedPerch = trunk.HasValue && trunk.Value.Equals(default(Point));
                Trees = wing && !felled && !typedPerch ? new[] { new Stem(default, 6, 27) } : Array.Empty<Stem>();
                if (wing && !typedPerch)
                    vegetation.Add(new SiteRecord { Kind = Feature.Tree, At = origin, Y = 2, Radius = 2, Height = 6 });
                var land = new LandCell[SurveyGrid.Count];
                if (bloom)
                {
                    land[colony.Food] = new LandCell { BedCm = (short)(buried ? 110 : 264), Moisture = 190 };
                    plants[colony.Food] = new PlantCell
                        { Herb = 26, Nectar = 156, Cover = 180, Source = colony.Food + 1 };
                }
                if (topsoil > 0)
                    for (int i = 0; i < land.Length; ++i) land[i].SoilCm = topsoil;
                if (shade.HasValue)
                {
                    for (int i = 0; i < land.Length; ++i)
                    {
                        land[i].Temperature10 = (short)(10 * s.Temperature.Max);
                        land[i].Sun = 255;
                        plants[i].Canopy = shade.Value;
                    }
                }
                if (trunk.HasValue)
                {
                    Point p = trunk.Value;
                    var wood = new SiteRecord { Kind = Feature.Tree, Subtype = 2, At = Frame.ToGeographic(p),
                        Y = Sample(p).Y, Height = 6, Radius = 2, Direction = Frame.North };
                    vegetation.Add(wood);
                    var standing = new List<Stem>(Trees) { new Stem(p, wood.Height, 27) };
                    Trees = standing;
                    plants[wood.Cell].Tree = wood.Subtype;
                }
                var stone = new SiteRecord { Kind = Feature.Shrine, At = Frame.ToGeographic(new Point(4, 0)),
                    Radius = .34f, Y = 2, Height = 9 };
                var ancient = new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count], shrine ? new[] { stone } : null);
                var ruins = new LayerMap<RuinCell>(new RuinCell[SurveyGrid.Count]);
                var occupation = new TownCell[SurveyGrid.Count];
                if (traffic.HasValue)
                {
                    plants[colony.Cell].Cover = 200;
                    plants[SurveyGrid.Index(Frame.ToGeographic(new Point(4, 0)))].Cover = 180;
                    occupation[colony.Cell].Traffic = traffic.Value;
                }
                var town = new LayerMap<TownCell>(occupation);
                var outcrop = new SiteRecord { Kind = Feature.Outcrop, At = Frame.ToGeographic(new Point(4, 1.25f)),
                    Direction = Point.Forward(.89f), Radius = .8f, Y = 2.23f, Height = 1.48f };
                outcrop.Source = outcrop.Cell;
                var ground = new LayerMap<LandCell>(land, ledge ? new[] { outcrop } : null);
                Atlas = new IslandAtlas(ground, null, null, ancient, ruins,
                    new LayerMap<PlantCell>(plants, vegetation.ToArray()), animals, town, regionalFlora: shade.HasValue, standHistory: traffic.HasValue);
                Relief = new IslandRelief(Atlas, Frame);
            }
        }

        static AnimalSpecies GuideForm(Creature form)
        {
            for (int i = 1; i <= FieldGuide.AnimalCount; i++)
                if (FieldGuide.Animal(i).Form == form) return FieldGuide.Animal(i);
            throw new InvalidOperationException("No guide entry for " + form);
        }

        static void CheckLastTrip()
        {
            var colony = new TrailIsland(GuideForm(Creature.Ant), population: 280);
            var line = new WildlifeRoutes(colony).Ranges[0];
            var points = new HashSet<(int, int)>();
            int peak = 0, visits = 0, homeward = 0;
            for (int tick = 0; tick < Rules.Day; tick += 23)
            {
                points.Clear();
                for (int slot = 0; slot < line.Slots; ++slot)
                {
                    if (!line.ObserveSlot(tick, slot, out _, out var p)) continue;
                    // The previous fault paired every late return down
                    // to the same millimetre over the whole final leg.
                    if (p.Action == WildAction.Return && p.At.Squared > .01f)
                    {
                        var key = ((int)Round(p.At.X * 1000), (int)Round(p.At.Z * 1000));
                        Require(points.Add(key), "late departures collapsed onto one return");
                        ++homeward;
                    }
                    if (p.Action == WildAction.Feed) ++visits;
                }
                peak = Math.Max(peak, points.Count);
            }
            Require(peak > 8 && visits > 0 && homeward > 0, "no concurrent return traffic");
        }

        static void CheckPaddling(AnimalSpecies visitor, WildTrail route)
        {
            int crossing = 1;
            while (crossing < route.Count && route[crossing].Support == WildSupport.Ground) crossing++;
            Require(crossing < route.Count, "no amphibious contact");
            float start = route[crossing - 1].Along;
            float span = route[crossing].Along - start;
            float worst = 0, change = 0;
            foreach (var rig in new[] { new WildBody(visitor, false), new WildBody(visitor, true) })
            {
                var a = new AnimalSkin.Frame[rig.Coat.Length];
                var b = new AnimalSkin.Frame[rig.Coat.Length];
                for (int phase = 0; phase < 12; ++phase)
                {
                    void Fit(float u, AnimalSkin.Frame[] target)
                    {
                        float travel = start + span * u;
                        route.At(travel, out var p, out var heading, out float grade);
                        var pose = new WildPose(p.At, p.Y, heading, grade, .6f, travel,
                                                WildAction.Outward, p.Support, 0, buoyancy: p.Buoyancy);
                        rig.Pose(pose, phase * .11f, phase, target);
                    }
                    Fit(.499f, a);
                    Fit(.501f, b);
                    for (int j = 0; j < a.Length; j++)
                    {
                        worst = Max(worst, (b[j].At - a[j].At).Length());
                        Require(Abs(b[j].Normal.LengthSquared() - 1) < .002f, "paddling bent a normal");
                    }
                }

                // Hold the support, phase and facing fixed. Follow the
                // change from planted feet to a completely free stroke.
                for (int step = 0; step <= 255; ++step)
                {
                    var pose = new WildPose(default, 0, new Point(0, 1), .12f, .6f, .35f * visitor.Length,
                                            WildAction.Outward, WildSupport.Ground, 0, buoyancy: (byte)step);
                    rig.Pose(pose, .31f, 0, b);
                    if (step > 0)
                        for (int j = 0; j < a.Length; j++)
                            change = Max(change, (b[j].At - a[j].At).Length() / visitor.Length);
                    (a, b) = (b, a);
                }
            }
            Console.WriteLine($"Crossing {visitor.Name} at {span * 2:F3} mm travel, vertex peak {worst * 1000:F3} mm, " +
                              $"paddling step {change:F5} body lengths");
            Require(worst < .002f && change < .008f, "feet snapped at the waterline");
        }

        static void CheckShallows()
        {
            Require(Marshal.SizeOf<WildPose>() == 44 && Marshal.SizeOf<TrailPoint>() == 20,
                    "wet movement data grew the wildlife buffers");
            foreach (var form in new[] { Creature.Otter, Creature.Frog, Creature.Turtle, Creature.Hare })
            {
                var visitor = GuideForm(form);
                var flat = new WildlifeRoutes(new TrailIsland(visitor)).Ranges[0];
                var bank = new TrailIsland(visitor, shallows: true);
                var route = new WildlifeRoutes(bank).Ranges[0];
                bool swims = form != Creature.Hare;
                Require(route.Food.End == (swims ? TrailEnd.Resource : TrailEnd.Flooded) &&
                        route.Water.Length == flat.Water.Length && route.Food[0].At.Equals(flat.Food[0].At),
                        "a bank changed the independent drinking trip or let a land animal cross");
                if (swims) CheckPaddling(visitor, route.Food);
                float draft = (form == Creature.Otter ? .222f : .166f) * visitor.Length;
                foreach (var way in new[] { route.Food, route.Food.Inbound })
                {
                    bool water = false;
                    float previous = way[0].Y, lip = 0;
                    for (int i = 0; i <= 1024; ++i)
                    {
                        way.At(way.Length * (i / 1024f), out var p, out _, out _);
                        var local = bank.Sample(p.At);
                        float y = p.Y;
                        if (p.Support == WildSupport.Water)
                        {
                            water = true;
                            y -= draft;
                        }
                        float target = swims ? Max(local.Y, local.Water - draft) : local.Y;
                        Require(Abs(y - target) < .019f && Abs(y - previous) < .009f,
                                "missed a narrow lip or jumped at the waterline");
                        lip = Max(lip, y);
                        previous = y;
                    }
                    Require(water == swims && lip > 2.431f, "lost a crossing or cut through the bank");
                }
            }
        }

        sealed class MillTrail : TrailIsland, ISettlement
        {
            public MillDrive Drive { get; }
            public override IReadOnlyList<Plot> Plots { get; } = new[]
            {
                new Plot(new Block(new Point(13, 2.4f), new Point(2.8f, 2.1f), 6), new Point(13, -.7f), Trade.Mill)
            };
            public IReadOnlyList<Residence> Homes => Array.Empty<Residence>();
            public int Attendant => -1;
            public IReadOnlyList<Point> ToCounter => Array.Empty<Point>();
            public Point FarmTrailhead => default;
            public IReadOnlyList<Point> Grazing => Array.Empty<Point>();

            public MillTrail(float x) : base(GuideForm(Creature.Ant), wheel: new Point(x, 2.4f), meal: new Point(8, 4))
            {
                Drive = new MillDrive(Port.Wheel, 2.39f, .81f, .6365f, new Point(0, .6f), .3f, .28f, .26f, .25f, 16);
            }
        }

        // The same meal and water source. Moving the wheel farther from
        // the building extends only the spindle across the food trail.
        static void CheckMillTrail()
        {
            var near = new MillTrail(8.5f);
            var far = new MillTrail(1.75f);
            var before = new WildlifeRoutes(near).Ranges[0];
            var after = new WildlifeRoutes(far).Ranges[0];
            var spindle = MillShaft.For(far).Timber;
            var wheel = MillShaft.Wheel(far.Drive);
            bool crossed = false;
            for (int i = 1; i < before.Food.Count; ++i)
            {
                var a = before.Food[i - 1];
                var b = before.Food[i];
                crossed |= spindle.Crosses(a.At, a.Y, b.At, b.Y, 0, 0);
                Require(!wheel.Crosses(a.At, a.Y, b.At, b.Y, .02f, .02f), "Ant crossed the wheel itself");
            }
            Require(crossed && before.Food.End == TrailEnd.Resource && after.Food.End == TrailEnd.Obstacle &&
                    before.Water.End == TrailEnd.Resource && after.Water.End == TrailEnd.Resource &&
                    before.Water.Length == after.Water.Length && before.Food[0].At.Equals(after.Food[0].At),
                    "The shaft left a clear food trail or moved the drinking trail");
        }

        static void CheckLanding()
        {
            static WildRange Road(Creature form, Point landing, float? pool = null) =>
                new WildlifeRoutes(new TrailIsland(GuideForm(form), landing: landing, pool: pool)).Ranges[0];
            var pier = new Point(4, 2);
            var apron = new Point(4, -PlantSupport.ApronDepth * .5f);
            var free = new Point(4, -2);
            var old = Road(Creature.Ant, free);
            // Put the same headland light in the path to the food only.
            var headland = new WildlifeRoutes(new TrailIsland(GuideForm(Creature.Ant),
                landing: free, light: new Point(4, 0))).Ranges[0];
            Require(old.Food.End == TrailEnd.Resource && headland.Food.End == TrailEnd.Obstacle &&
                    headland.Water.Length == old.Water.Length && headland.Food[0].At.Equals(old.Food[0].At),
                    "Light did not block the food trail independently of the water trail");
            var curb = new WildlifeRoutes(new TrailIsland(GuideForm(Creature.Ant),
                landing: free, well: new Point(4, 0))).Ranges[0];
            Require(old.Food.End == TrailEnd.Resource && curb.Food.End == TrailEnd.Obstacle &&
                    curb.Food[curb.Food.Count - 1].At.X <= 4 - Wellhead.Radius &&
                    curb.Water.End == old.Water.End && curb.Water.Length == old.Water.Length &&
                    curb.Food[0].At.Equals(old.Food[0].At), "Well crossed the food trail or moved the water trail");
            foreach (var landing in new[] { pier, apron })
            {
                var ant = Road(Creature.Ant, landing);
                Require(ant.Food.End == TrailEnd.Obstacle && old.Food.End == TrailEnd.Resource &&
                        ant.Water.Length == old.Water.Length && ant.Food[0].At.Equals(old.Food[0].At),
                        "boarding the landing left a dry crossing or moved the unrelated trail");
                foreach (var way in new[] { ant.Food, ant.Food.Inbound })
                    for (int i = 0; i < way.Count; ++i)
                        Require(!PlantSupport.OnTimber(new Harbor(landing), way[i].At, ant.Species.Length * .52f),
                                "dry wildlife entered the boards");
            }
            Require(Road(Creature.Rodent, new Point(0, 1)).HomeStatus == TrailEnd.Obstacle &&
                    Road(Creature.Gull, pier).Food.End == TrailEnd.Resource &&
                    Road(Creature.Fish, pier, Harbor.Sea).Food.End == TrailEnd.Resource &&
                    Road(Creature.Fish, pier, Harbor.Deck - .09f).Food.End == TrailEnd.Obstacle,
                    "landing clearance lost the high flight, submerged passage or deck underside");
        }

        static void CheckWildRoutes()
        {
            CheckWildWeight();
            CheckDrinkingBank();
            CheckLanding();
            CheckMillTrail();
            CheckShallows();
            CheckFlightOpening();
            CheckTreePassage();
            var deer = GuideForm(Creature.Deer);
            WildRange Den(byte traffic) => new WildlifeRoutes(new TrailIsland(GuideForm(Creature.Hare),
                shade: 0, traffic: traffic)).Ranges[0];
            var quiet = Den(0);
            var busy = Den(255);
            Require(quiet.Food[0].At.Equals(default(Point)) && busy.Food[0].At.Equals(new Point(4, 0)) &&
                    busy.Food.End == TrailEnd.Resource && busy.Water.End == TrailEnd.Resource &&
                    busy.Water[0].At.Equals(busy.Food[0].At) && busy.Colony.Equals(quiet.Colony) &&
                    busy.BedCount == busy.Colony.Population, "Occupation left a lair on the road or changed its resources");
            var island = new TrailIsland(deer);
            var route = new WildlifeRoutes(island).Ranges[0];
            var repeat = new WildlifeRoutes(island).Ranges[0];
            var obstructed = new WildlifeRoutes(new TrailIsland(deer, wall: true)).Ranges[0];
            var local = new WildlifeRoutes(new TrailIsland(deer, local: true)).Ranges[0];
            static TrailPoint Tip(WildTrail trail) => trail[trail.Count - 1];
            Require(route.Food.End == TrailEnd.Resource && route.Water.End == TrailEnd.Resource &&
                    Tip(route.Food).At.Distance(new Point(8, 0)) < .001f &&
                    Tip(route.Water).At.Distance(new Point(0, 6.4f)) < .001f, "lost the rotated feeding site or bank");
            Require(obstructed.Food.End == TrailEnd.Obstacle &&
                    Tip(obstructed.Food).At.X < 4 - .5f * deer.Length &&
                    obstructed.Food[0].At.Equals(route.Food[0].At) &&
                    Tip(obstructed.Water).At.Equals(Tip(route.Water).At) &&
                    obstructed.Water.Length == route.Water.Length, "an obstructed trail crossed masonry or lost its water");
            // The path misses the centre of the tilted slab, but its
            // upper shoulder reaches the deer between two samples.
            var ledge = new TrailIsland(deer, ledge: true);
            var stone = ledge.Relief.Rocks[0];
            var hare = GuideForm(Creature.Hare);
            float gap = float.PositiveInfinity;
            for (int j = 0; j < stone.Sides; ++j) gap = Min(gap, stone.Edge(j).Z);
            var broad = new WildlifeRoutes(ledge).Ranges[0];
            var narrow = new WildlifeRoutes(new TrailIsland(hare, ledge: true)).Ranges[0];
            Require(gap > .52f * hare.Length && gap < .52f * deer.Length &&
                    broad.Food.End == TrailEnd.Obstacle && narrow.Food.End == TrailEnd.Resource &&
                    broad.Water.Length == route.Water.Length && broad.Food[0].At.Equals(route.Food[0].At),
                    "missed a ledge between samples or closed the drinking trail");
            var back = route.Food.Inbound;
            Require(back.Length > route.Food.Length && back[0].At.Equals(route.Food[0].At) &&
                    Tip(back).At.Equals(Tip(route.Food).At) &&
                    back[back.Count / 2].At.Distance(route.Food[route.Food.Count / 2].At) > .4f * deer.Length,
                    "returning herd lost the resource or passed through an approaching animal");
            var single = new WildlifeRoutes(new TrailIsland(deer, population: 1)).Ranges[0];
            Require(single.Food == single.Food.Inbound && single.Food.Length == route.Food.Length &&
                    single.Water.Length == route.Water.Length, "group size changed the feeding site");
            for (int j = 0; j < obstructed.Food.Inbound.Count; ++j)
            {
                var p = obstructed.Food.Inbound[j];
                Require(p.At.X < 4 - .5f * deer.Length && Abs(p.Y - island.Sample(p.At).Y) < .0001f,
                        "returning herd slipped through an obstructed corner or rose off the trail");
            }
            CheckLastTrip();
            CheckDepartures();

            var shrine = new WildlifeRoutes(new TrailIsland(deer, shrine: true)).Ranges[0];
            var tent = new WildlifeRoutes(new TrailIsland(deer, tent: true)).Ranges[0];
            Require(shrine.Food.End == TrailEnd.Obstacle && tent.Food.End == TrailEnd.Obstacle &&
                    shrine.Water.Length == route.Water.Length && tent.Water.Length == route.Water.Length &&
                    Tip(tent.Food).At.X < Tip(shrine.Food).At.X, "missed a freestanding wall or an occupied stall");
            int meals = 0, drink = 0, searches = 0, same = 0;
            Point previous = default;
            bool prior = false;
            for (int i = 0; i < Rules.Day; i++)
            {
                bool seen = route.Observe(i, 0, out var step);
                if ((i % 137) == 0)
                {
                    // A fresh observer never sees the intervening frames.
                    bool replayed = repeat.Observe(i, 0, out var other);
                    Require(seen == replayed && step.At.Equals(other.At) && step.Forward.Equals(other.Forward) &&
                            step.Travel == other.Travel && step.Action == other.Action && step.Y == other.Y,
                            "a resumed journey moved");
                }
                if (i > 0 && seen && prior && step.At.Distance(previous) > route.Pace * Rules.Seconds * 1.04f)
                    throw new InvalidOperationException($"wildlife skipped a trail section at {i}, {previous} to {step.At}");
                prior = seen;
                previous = step.At;
                Require(Abs(step.Y - island.Sample(step.At).Y) < .0001f, "unplanted route");
                if (step.Action == WildAction.Feed && step.At.X > 7.99f) meals++;
                if (step.Action == WildAction.Drink && step.At.Z > 6.39f) drink++;
                obstructed.Observe(i, 0, out var stopped);
                Require(stopped.At.X < 4 && stopped.Action != WildAction.Feed, "a wall supplied food");
                if (stopped.Action == WildAction.Search) searches++;
                local.Observe(i, 0, out var there);
                if (there.Action == WildAction.Feed && there.At.Squared == 0) same++;
            }
            Require(meals > 0 && drink > 0 && searches > 0 && same > 0, "missing a feeding, interruption or drinking state");

            var bee = GuideForm(Creature.Bee);
            var visiting = new TrailIsland(bee);
            var airborne = new WildlifeRoutes(visiting).Ranges[0];
            DistrictChecks.CheckRefuges(island, route, airborne);
            var lost = new WildlifeRoutes(new TrailIsland(bee, bloom: false)).Ranges[0];
            var sites = visiting.Atlas.Regrowth.Sites;
            PlantSupport.Perch(sites[0], out var wood, out float tree, out _);
            Require(PlantSupport.Flower(visiting.Atlas, airborne.Colony.Food, out var flower),
                    "missing pollination fixture");
            PlantSupport.Bloom(flower, out var stem, out float petal);
            var tip = Tip(airborne.Food);
            Require(airborne.Food[0].At.Equals(visiting.Frame.ToWorld(wood)) && airborne.Food[0].Y == tree &&
                    tip.At.Distance(visiting.Frame.ToWorld(stem)) < .0001f && tip.Y == petal &&
                    airborne.Food[1].Support == WildSupport.Air && tip.Support == WildSupport.Perch &&
                    lost.Food.End == TrailEnd.Missing && lost.Food[0].Y == tree,
                    "a pollinator missed its flower or left from a different stem");
            var buried = new WildlifeRoutes(new TrailIsland(bee, buried: true)).Ranges[0];
            Require(buried.Food.End == TrailEnd.Missing && buried.Food[0].Y == tree,
                    "the pollinator entered a buried flower");
            var cleared = new WildlifeRoutes(new TrailIsland(bee, felled: true)).Ranges[0];
            Require(cleared.HomeStatus == TrailEnd.Cleared && !cleared.Observe(Rules.Dusk / 2, 0, out _),
                    "a felled tree supported a floating colony");
            var nocturnal = new WildlifeRoutes(new TrailIsland(GuideForm(Creature.Bat))).Ranges[0];
            bool night = false;
            for (int i = 0; i < Rules.Day; i += 3)
            {
                nocturnal.Observe(i, 0, out var bat);
                if (i >= Rules.Night && bat.Action == WildAction.Outward) night = true;
                if (i > 5 * Rules.Hz && i < Rules.Dusk)
                    Require(bat.Action == WildAction.Rest, "nocturnal bat awake in daylight");
            }
            Require(night, "bat never left its roost");
            static float Watch(WildRange r)
            {
                float travel = 0;
                for (int i = 0; i < 512; ++i)
                {
                    r.Observe(i*47 + .5f, i%3, out var sample);
                    travel += sample.Travel;
                }
                return travel;
            }
            float expected = Watch(route);
            long before = GC.GetAllocatedBytesForCurrentThread();
            float measured = Watch(route);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(bytes == 0 && measured > 0 && measured == expected, "warm wildlife observations allocated or diverged");
            Console.WriteLine($"Wildlife day, feeding {route.Food.Length:F2} m, wall stop {obstructed.Food.Length:F2} m, " +
                              $"unchanged bank {route.Water.Length:F2} m, resumed poses equal, 0 B");
        }
    }
}
