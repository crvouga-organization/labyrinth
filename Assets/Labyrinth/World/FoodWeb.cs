using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.World
{
    internal static partial class FoodWeb
    {
        // All seed-dependent inputs are already in the predecessor maps.
        // Each population gets fresh claims, harvests and hunting budgets.
        internal static AnimalMap Settle(ulong seed, LayerMap<LandCell> land,
            LayerMap<PlantCell> plants, LayerMap<RuinCell> ruins, CancellationToken token,
            Workspace workspace = null)
        {
            token.ThrowIfCancellationRequested();
            return (workspace ?? new Workspace()).Populate(land, plants, ruins, token);
        }

        // Owned by one survey scale. The paths never enter an AnimalMap.
        internal sealed class Workspace
        {
            readonly Paths paths = new Paths();
            internal AnimalMap Populate(LayerMap<LandCell> land, LayerMap<PlantCell> plants,
                LayerMap<RuinCell> ruins, CancellationToken token) =>
                new Communities(land, plants, ruins, token, paths).Establish();
        }

        // Grass, roots and browse draw on the same living crop. A station
        // commits its edible harvest to one group, including the remainder
        // too small to feed another member. Other crops remain available.
        static int Harvest(in AnimalSpecies animal, in Patch g, in PlantCell p, Diet taken, out Diet crop)
        {
            crop = animal.Eats;
            if (((crop & Diet.Grass) != 0 && g.Grass) || ((crop & Diet.Roots) != 0 && g.Roots))
                crop |= Diet.Leaves;
            crop &= ~taken;
            if (animal.Activity == Behaviour.Pollinate && !g.Bloom) return 0;
            return ((crop & Diet.Leaves) != 0 ? p.Leaves : 0) +
                   ((crop & Diet.Litter) != 0 ? p.Litter : 0) +
                   ((crop & Diet.Fruit) != 0 ? p.Fruit : 0) +
                   ((crop & Diet.Seeds) != 0 ? p.Seeds : 0) +
                   ((crop & Diet.Nectar) != 0 ? p.Nectar : 0);
        }

        // Fraction of shelter lost to the strongest local stress. Temperature
        // already includes lapse with elevation. Use the midpoint of the
        // tolerated interval as a neutral point, not a second climate map.
        // Flood is exposure, not today's water depth. A nest in a tree has
        // different risks from a burrow underneath it.
        static float Exposure(in AnimalSpecies animal, in LandCell land, in PlantCell plants,
            byte moisture, bool elevated)
        {
            if (animal.Home == Refuge.Pool) return 0;
            static float Edge(Tolerance band, float value) => band.Max == band.Min ? 0 :
                Rules.Clamp((2 * value - band.Min - band.Max) / (band.Max - band.Min), -1, 1);
            float thermal = Edge(animal.Temperature, land.Temperature10 * .1f);
            float dry = -Edge(animal.Moisture, moisture / 255f);
            float sky = 1 - plants.Canopy / 255f;
            float wind = land.Wind / 255f, sun = land.Sun / 255f;
            float stress = MathF.Max(thermal < 0 ? -thermal * wind : thermal * sun,
                                     dry * MathF.Max(wind, sun)) * sky;
            if (!elevated && animal.Home != Refuge.ReedBed)
                stress = MathF.Max(stress, land.Flood / 255f);
            return stress;
        }

        sealed partial class Communities
        {
            readonly LayerMap<LandCell> land;
            readonly LayerMap<PlantCell> plants;
            readonly Patch[] ground;
            readonly CancellationToken token;
            readonly Epoch origin;
            readonly Paths paths;
            readonly AnimalCell[] cells = new AnimalCell[Count];
            readonly List<Colony> homes = new List<Colony>();
            readonly List<SiteRecord> sites = new List<SiteRecord>();
            readonly List<float> surplus = new List<float>();
            readonly Diet[] taken = new Diet[Count];
            readonly List<int> growers = new List<int>();
            readonly List<int> sources = new List<int>();
            readonly int[] value = new int[Count];
            readonly List<int> peaks = new List<int>();
            readonly List<int> local = new List<int>();
            readonly byte[] covered = new byte[Count];
            readonly byte[] claimed = new byte[Count];

            internal Communities(LayerMap<LandCell> land, LayerMap<PlantCell> plants,
                LayerMap<RuinCell> ruins, CancellationToken token, Paths paths)
            {
                this.land = land;
                this.plants = plants;
                this.token = token;
                origin = ruins == null ? Epoch.Plants : Epoch.Ruins;
                ground = Measure(land, plants, ruins, token);
                this.paths = paths;
                paths.Prepare(ground, token);
                for (int i = 0; i < Count; i++)
                {
                    PlantCell p = plants[i];
                    if (p.Leaves + p.Litter + p.Fruit + p.Nectar + p.Seeds > 0) growers.Add(i);
                }
            }

            internal AnimalMap Establish()
            {
                // The guide validates a topological order, including hunters
                // that themselves feed later hunters. Never infer prey from a
                // habitat score, a population heat map or a potential species.
                for (int id = 1; id <= FieldGuide.AnimalCount && growers.Count != 0; id++)
                {
                    token.ThrowIfCancellationRequested();
                    AnimalSpecies animal = FieldGuide.Animal(id);
                    Passage mode = Travel(animal);
                    Network net = paths.Access(mode);
                    if (animal.Prey == 0)
                    {
                        foreach (int i in growers)
                        {
                            if ((ground[i].Pass & mode) == 0) continue;
                            int supply = Harvest(animal, ground[i], plants[i], taken[i], out _);
                            Offer(animal, net, i, supply);
                        }
                    }
                    else
                    {
                        for (int n = 0; n < homes.Count; n++)
                        {
                            Colony prey = homes[n];
                            if ((animal.Prey & (1UL << prey.Species)) == 0 || (ground[prey.Cell].Pass & mode) == 0)
                                continue;
                            Offer(animal, net, prey.Cell, surplus[n]);
                        }
                    }
                    // Adjacent maxima are cheap to find. Then compare only
                    // within reachable feeding grounds. A stronger patch
                    // across a divide cannot evict a resident on this side.
                    foreach (int i in sources)
                        if (LocalPeak(i, net.Links[i])) peaks.Add(i);
                    peaks.Sort(Compare);
                    foreach (int food in peaks)
                    {
                        if (covered[food] == id) continue;
                        paths.Forage(net, food, (int)animal.Radius);
                        bool best = true;
                        foreach (int i in paths.Range)
                        {
                            if (value[i] == 0) continue;
                            bool higher = Compare(i, food) < 0;
                            if (higher || claimed[i] == id) best = false;
                            if (!higher) covered[i] = animal.Id;
                        }
                        if (!best || !Room(animal, mode)) continue;
                        int home = RefugeAt(animal, net, mode, out int visits);
                        if (home < 0) continue;
                        foreach (int i in paths.Range) claimed[i] = animal.Id;
                        int meal = visits == 0 && animal.Prey == 0 ? Nearer(animal, mode, net, home, food) : food;
                        Occupy(animal, mode, net, meal, home);
                    }
                    peaks.Clear();
                    foreach (int food in sources) value[food] = 0;
                    sources.Clear();
                }
                return new AnimalMap(new LayerMap<AnimalCell>(cells, sites.ToArray()), homes.ToArray());
            }

            void Offer(in AnimalSpecies animal, Network net, int food, float supply)
            {
                ref readonly Leg water = ref net.Drink[food];
                if (supply < animal.Demand || water.Next == 0 ||
                    water.Cm > 100 * (animal.Radius + animal.WaterRange)) return;
                // Compare the harvest in sixteenths of a food unit. The
                // low 12 bits break ties with cover and metres to water
                // (one cover step offsets 0.8 m of extra travel).
                value[food] = (int)(supply * 16) * 4096 + ground[food].Cover * 8 +
                              Math.Max(0, 2047 - water.Cm / 10);
                sources.Add(food);
            }

            // The feeding station must dominate its own accessible patch.
            // Geographic position only resolves exact ties.
            int Compare(int a, int b) => value[a] != value[b] ? value[b] - value[a] : a - b;

            bool LocalPeak(int i, int links)
            {
                for (int d = 0; links != 0; d++, links >>= 1)
                    if ((links & 1) != 0 && Compare(i + Steps[d], i) < 0) return false;
                return true;
            }

            // A pool or a narrow stream needs swimming length. A dry
            // territory needs ground for a return circuit inside the range.
            bool Room(in AnimalSpecies animal, Passage mode)
            {
                if (mode == Passage.Foot)
                    return paths.Range.Length * Step * Step >= MathF.PI * .25f * animal.Radius * animal.Radius;
                if (mode != Passage.Stream && mode != Passage.Sea) return true;
                foreach (int cell in paths.Range)
                    if (paths.Feed[cell].Cm >= 25 * animal.Radius) return true;
                return false;
            }

            // A rich patch can dominate a territory while its only
            // suitable nest lies beyond a day's trip. Reserve that same
            // territory and check the other edible channels inside it.
            int Nearer(in AnimalSpecies animal, Passage mode, Network net, int home, int food)
            {
                var reach = WildRange.ForagingReach(animal);
                int tree = Tree(animal, ground[home]);
                float offset = tree > 0 ? plants.Sites[tree - 1].At.Distance(At(home)) : 0;
                float limit = MathF.Min(animal.Radius, reach.Food) - offset;
                if (limit < 0) return food;
                local.Clear();
                foreach (int i in paths.Range)
                    if (i != food && value[i] > 0 && (At(i) - At(home)).Squared <= limit * limit) local.Add(i);
                if (local.Count == 0) return food;
                // Start with the richest remaining harvest. A path back
                // from any prospective crop must pass the same area and
                // range tests as the first, over its own measured steps.
                local.Sort(Compare);
                int best = food;
                float water = Walk(home, net.Drink, mode) + offset;
                foreach (int i in local)
                {
                    paths.Forage(net, i, (int)animal.Radius);
                    if (paths.Feed[home].Next == 0 || !Room(animal, mode)) continue;
                    float distance = Walk(home, paths.Feed, mode);
                    if (distance > limit) continue;
                    if (distance + offset + water <= reach.Both) return i;
                    if (best == food) best = i;
                }
                // No full circuit fits. Keep the best feasible feeding
                // trip if any, otherwise the original search.
                paths.Forage(net, best, (int)animal.Radius);
                return best;
            }

            int RefugeAt(in AnimalSpecies animal, Network net, Passage mode, out int rank)
            {
                var reach = WildRange.ForagingReach(animal);
                int best = -1;
                rank = -1;
                float score = float.NegativeInfinity;
                foreach (int i in paths.Range)
                {
                    ref readonly Patch g = ref ground[i];
                    // Slope and both journey costs only subtract. Without
                    // a trunk, even perfect access cannot beat this bound.
                    if (rank == 2 && g.Tree == 0 && g.Cover <= score) continue;
                    int resident = cells[i].Home;
                    if (resident != 0 && homes[resident - 1].Cell == i) continue;
                    Leg water = net.Drink[i];
                    if (water.Next == 0 || water.Cm > 100 * animal.WaterRange) continue;
                    LandCell l = land[i];
                    int trunk = Tree(animal, g);
                    float offset = trunk == 0 ? 0 : 100 * plants.Sites[trunk - 1].At.Distance(At(i));
                    float toFood = paths.Feed[i].Cm + offset, toWater = water.Cm + offset;
                    if (toFood > 100 * animal.Radius || toWater > 100 * animal.WaterRange) continue;
                    float cover = trunk > 0 ? 255 : g.Cover;
                    float merit = cover - 80 * l.Slope - toFood / animal.Radius - toWater / animal.WaterRange;
                    if ((rank == 2 && merit <= score) || !Shelter(animal, g, l, plants[i])) continue;
                    // Try to eat and drink before sleep. A shorter day can
                    // still fit a meal, or leave only time to search.
                    float food = Walk(i, paths.Feed, mode) + offset * .01f;
                    int visits = food > reach.Food ? 0 :
                        food + Walk(i, net.Drink, mode) + offset * .01f > reach.Both ? 1 : 2;
                    if (visits < rank) continue;
                    // Full exposure costs as much as walking one full range.
                    merit -= 100 * Exposure(animal, l, plants[i], g.Moisture, trunk > 0);
                    if (visits > rank || merit > score)
                    {
                        rank = visits;
                        score = merit;
                        best = i;
                    }
                }
                return best;
            }

            // A crawler that cannot reach another sample can shelter
            // on the damper, darker side of its own plot. Keep the meal
            // at the measured station. On uniform ground leave both
            // points together.
            Point Hollow(in AnimalSpecies animal, Network net, int home, ref float level)
            {
                Point middle = At(home);
                float reach = WildRange.ForagingReach(animal).Food;
                if (reach >= Step) return middle;
                int Shade(int i) => ground[i].Cover + ground[i].Moisture - land[i].Sun;
                int sheltered = home;
                for (int d = 0; d < 4; d++)
                {
                    if ((net.Links[home] & (1 << d)) == 0) continue;
                    int next = home + Steps[d];
                    if (Shade(next) > Shade(sheltered)) sheltered = next;
                }
                if (sheltered == home) return middle;

                // Up to half a meal's reach. Honour the measured distance
                // to water, including the terminal bank step in full.
                float spare = animal.WaterRange - .01f * net.Drink[home].Cm;
                float run = MathF.Min(.5f * reach, spare - .01f);
                if (run < animal.Length) return middle;
                level += (land[sheltered].Height - level) * (run / Step);
                return middle + (At(sheltered) - middle) * (run / Step);
            }

            void Occupy(in AnimalSpecies animal, Passage mode, Network net, int food, int home)
            {
                int prey = 0;
                float supply;
                if (animal.Prey == 0)
                {
                    supply = Harvest(animal, ground[food], plants[food], taken[food], out Diet crop);
                    taken[food] |= crop;
                }
                else
                {
                    prey = cells[food].Home;
                    supply = surplus[prey - 1];
                }
                int population = (int)(supply / animal.Demand);
                float consumed = population * animal.Demand;
                if (prey > 0) surplus[prey - 1] -= consumed;
                // Only the renewable fraction, never the entire colony,
                // enters the next trophic level's joint budget.
                surplus.Add(.25f * consumed);

                int water = home;
                while (net.Drink[water].Cm > 0) water = net.Drink[water].Next;
                int tree = Tree(animal, ground[home]);
                float level = tree == 0 ? land[home].Height : plants.Sites[tree - 1].Y;
                Point root = tree == 0 ? At(home) : plants.Sites[tree - 1].At;
                if (home == food && tree == 0 && mode == Passage.Foot && animal.Home == Refuge.Hollow)
                    root = Hollow(animal, net, home, ref level);
                var colony = new Colony
                {
                    Cell = home, Food = food, Water = water, Prey = prey,
                    Root = root,
                    Species = animal.Id, Home = animal.Home, Population = checked((ushort)population),
                    RangeMetres = (ushort)animal.Radius
                };
                homes.Add(colony);
                Record(animal, colony, mode, net, tree, level);
                Territory(animal, colony, consumed);
            }

            // Project use only as far as an animal could actually travel via
            // its feeding station. Preserve the resident at its own refuge.
            void Territory(in AnimalSpecies animal, in Colony colony, float consumed)
            {
                ushort number = checked((ushort)homes.Count);
                bool insect = animal.Form >= Creature.Bee && animal.Form <= Creature.Spider ||
                              animal.Form == Creature.Dragonfly;
                int strength = Math.Min(255, 1 + (int)(9 * MathF.Sqrt(consumed)));
                int outward = paths.Feed[colony.Cell].Cm + (int)MathF.Ceiling(100 * colony.Root.Distance(At(colony.Cell)));
                int reach = colony.RangeMetres * 100;
                foreach (int i in paths.Range)
                {
                    if (i != colony.Cell && i != colony.Food && (ground[i].Support & animal.Habitat) == 0) continue;
                    int distance = outward + 2 * paths.Feed[i].Cm;
                    if (i != colony.Cell && distance > reach) continue;
                    byte pressure = i == colony.Cell ? (byte)strength :
                        (byte)Math.Max(1, strength * (reach - distance) / reach);
                    ref AnimalCell c = ref cells[i];
                    if (i == colony.Cell || (pressure > Math.Max(c.Insects, Math.Max(c.Grazers, c.Predators)) &&
                        (c.Home == 0 || homes[c.Home - 1].Cell != i))) c.Home = number;
                    if (insect) c.Insects = Math.Max(c.Insects, pressure);
                    if (colony.Prey > 0) c.Predators = Math.Max(c.Predators, pressure);
                    else if (!insect) c.Grazers = Math.Max(c.Grazers, pressure);
                }
            }
        }
    }
}
