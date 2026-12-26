using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckAnimals(SurveyedIsland island)
        {
            var a = island.Atlas;
            Require(FieldGuide.AnimalCount >= 30, "Insufficient regional animal species");
            Require(NestReach.Value, "The nest did not recover after the local harvest was gone");
            Require(DampHollow.Value, "The hollow did not recover when the ground dried");
            Require(BurrowFlood.Value, "Flood exposure did not move the burrow independently of its food and water");
            Require(ReedBanks.Value, "An exposed marine sounding supplied an inland reed bed");
            CheckShelters(island);
            if (a.RegionalFlora)
            {
                var stand = TradeStand.Fit(island);
                foreach (var range in WildlifeRoutes.For(island).Ranges)
                for (int i = 0; i < range.BedCount; ++i)
                {
                    var path = range.Bed(i);
                    Point p = path[path.Count - 1].At;
                    float body = range.Species.Length * .64f;
                    Require(p.Distance(island.Port.Counter) >= 1.12f + body &&
                            (!stand.Exchange || p.Distance(stand.Slot) >= 1.12f + body) &&
                            p.Distance(island.Port.Well) >= Wellhead.Apron + body,
                            $"Resting {range.Species.Name} blocks trading or drawing water");
                }
            }
            AuditAnimals(a.Land, a.Plants, null, a.Animals);
            AuditAnimals(a.Land, a.Regrowth, a.Ruins, a.Wildlife);
            foreach (var population in new[] { a.Animals, a.Wildlife })
            {
                Require(population.Homes.Any(c => c.Prey != 0) &&
                        population.Map.Cells.Any(c => c.Insects != 0) &&
                        population.Map.Cells.Any(c => c.Grazers != 0) &&
                        population.Map.Cells.Any(c => c.Trail != 0), "Missing trophic level or ground traffic");
            }

            // A different calling seed cannot change a single observation
            // after land and succession have been measured.
            var token = CancellationToken.None;
            AnimalMap replay = FoodWeb.Settle(Rules.Successor(island.Seed), a.Land, a.Regrowth, a.Ruins, token);
            Require(SamePopulation(replay, a.Wildlife), "Animal survey depends on caller or history");

            // Close a real, busy step. Leave the bed, yields, and original
            // journeys intact. A loss of habitat is a valid response.
            int step = 0;
            for (int i = 0; i < Count; i++)
                if (a.Wildlife.Map[i].Trail > a.Wildlife.Map[step].Trail) step = i;
            var bed = a.Land[step];
            var plant = a.Regrowth[step];
            var barrier = a.Ruins.Cells.ToArray();
            barrier[step].WallCm = 300;
            var closed = new LayerMap<RuinCell>(barrier, a.Ruins.Sites.ToArray());
            var changed = FoodWeb.Settle(island.Seed, a.Land, a.Regrowth, closed, token);
            AuditAnimals(a.Land, a.Regrowth, closed, changed);
            Require(changed.Map[step].Equals(default(AnimalCell)) && a.Wildlife.Map[step].Trail > 0 &&
                    a.Land[step].Equals(bed) && a.Regrowth[step].Equals(plant) && a.Ruins[step].WallCm == 0,
                    "An occupied wall or a modified predecessor after the route was closed");

            var crop = a.Plants.Cells.ToArray();
            for (int i = 0; i < crop.Length; i++)
                crop[i].Fruit = crop[i].Seeds = crop[i].Nectar = crop[i].Leaves = crop[i].Litter = 0;
            var famine = FoodWeb.Settle(island.Seed, a.Land,
                new LayerMap<PlantCell>(crop, a.Plants.Sites.ToArray()), null, token);
            Require(famine.Homes.Count == 0 && famine.Map.Sites.Count == 0 &&
                    famine.Map.Cells.All(c => c.Equals(default(AnimalCell))) && a.Land[step].Equals(bed),
                    "Animal activity without a food web");
            Console.WriteLine($"Animals {island.Seed}  {a.Animals.Homes.Count} first, {a.Wildlife.Homes.Count} renewed, " +
                $"{a.Wildlife.Homes.Select(c => c.Species).Distinct().Count()} species, " +
                $"{a.Wildlife.Homes.Count(c => c.Prey > 0)} hunting groups, " +
                $"{a.Wildlife.Map[step].Trail} wear at {step} closed, {changed.Homes.Count} groups remain");
        }

        static bool SamePopulation(AnimalMap a, AnimalMap b) =>
            a.Homes.SequenceEqual(b.Homes) && a.Map.Sites.SequenceEqual(b.Map.Sites) &&
            a.Map.Cells.SequenceEqual(b.Map.Cells);

        // Two equally sheltered burrows beside one flower. Raise only
        // flood exposure at the chosen burrow, leaving the bank dry today.
        static readonly Lazy<bool> BurrowFlood = new Lazy<bool>(() =>
        {
            int flower = Index(default);
            var land = new LandCell[Count];
            var plants = new PlantCell[Count];
            foreach (int i in new[] { flower - 1, flower + 1 })
            {
                land[i] = new LandCell { SoilCm = 20, Moisture = 90, Temperature10 = 205 };
                plants[i].Cover = 160;
            }
            land[flower + Side].WaterCm = 40;
            plants[flower] = new PlantCell { Cover = 64, Nectar = 18, Herb =
                Enumerable.Range(1, FieldGuide.PlantCount).Select(FieldGuide.Plant)
                    .First(p => p.Form == GrowthForm.Flower && p.Nectar > 0 && p.Support != Rooting.Tree).Id };
            var crop = new LayerMap<PlantCell>(plants);
            var paths = new FoodWeb.Workspace();
            Colony Bee() => FoodWeb.Settle(0, new LayerMap<LandCell>(land), crop, null,
                CancellationToken.None, paths).Homes.Single(c =>
                    FieldGuide.Animal(c.Species).Form == Creature.Bee && c.Home == Refuge.Burrow);
            var before = Bee();
            land[before.Cell].Flood = 255;
            var after = Bee();
            land[before.Cell].Flood = 0;
            return after.Cell != before.Cell && before.Equals(Bee()) && before.Food == flower &&
                   after.Food == flower && after.Water == before.Water && after.Population == before.Population;
        });

        // Seed 20 exposed sedges exactly at sea level. Change only the
        // marine designation between paired sites. Both ponds support
        // midges, but only the landward bank can shelter a fen darter.
        static readonly Lazy<bool> ReedBanks = new Lazy<bool>(() =>
        {
            int bank = Index(new Point(-80, 0)), flat = Index(new Point(80, 0));
            var land = new LandCell[Count];
            var plants = new PlantCell[Count];
            byte sedge = Enumerable.Range(1, FieldGuide.PlantCount).Select(FieldGuide.Plant)
                .First(p => p.Form == GrowthForm.Sedge && (p.Support & Rooting.Bank) != 0 && p.Salt.Allows(1)).Id;
            foreach (int i in new[] { bank, flat })
            {
                land[i] = new LandCell { Moisture = 255, Temperature10 = 165, SoilCm = 25, Salt = 255 };
                land[i + 1] = new LandCell { Form = Landform.Pond, Moisture = 255, Temperature10 = 165,
                                             BedCm = -20 };
                plants[i] = new PlantCell { Herb = sedge, Cover = 128 };
                plants[i + 1].Litter = 96;
            }
            land[flat].Form = Landform.Sea;
            var shore = new LayerMap<LandCell>(land);
            var reeds = new LayerMap<PlantCell>(plants);
            var web = FoodWeb.Settle(0, shore, reeds, null, CancellationToken.None);

            // Close the only inland pond and reopen it in the same search
            // workspace. The other pond still feeds its own midges.
            var wall = new RuinCell[Count];
            wall[bank + 1].WallCm = 300;
            var closed = new LayerMap<RuinCell>(wall);
            var paths = new FoodWeb.Workspace();
            var cut = FoodWeb.Settle(0, shore, reeds, closed, CancellationToken.None, paths);
            var open = FoodWeb.Settle(0, shore, reeds, null, CancellationToken.None, paths);
            var again = FoodWeb.Settle(0, shore, reeds, closed, CancellationToken.None, paths);
            Require(cut.Homes.Count(c => FieldGuide.Animal(c.Species).Form == Creature.Fly) == 1 &&
                    cut.Homes.All(c => FieldGuide.Animal(c.Species).Form != Creature.Dragonfly) &&
                    cut.Map[bank + 1].Equals(default(AnimalCell)) && cut.Map[flat + 1].Insects > 0,
                    "A closed pond fed a group or displaced the other pond's midges");
            Require(SamePopulation(web, open) && SamePopulation(cut, again),
                    "Old links, drinks or claims survived a change to the pond");

            var darters = web.Homes.Where(c => FieldGuide.Animal(c.Species).Form == Creature.Dragonfly).ToArray();
            return web.Homes.Count(c => FieldGuide.Animal(c.Species).Form == Creature.Fly) == 2 &&
                   darters.Length == 1 && darters[0].Cell == bank && darters[0].Food == bank + 1;
        });

        static void AuditAnimals(LayerMap<LandCell> land, LayerMap<PlantCell> plants,
                                 LayerMap<RuinCell> ruins, AnimalMap animals)
        {
            var audit = new AnimalAudit(land, plants, ruins, animals);
            audit.Verify();
        }

        // Read only the public records. Reconstruct the budget and every
        // intermediate survey step without the generator's search fields.
        sealed class AnimalAudit
        {
            readonly LayerMap<LandCell> land;
            readonly LayerMap<PlantCell> plants;
            readonly LayerMap<RuinCell> ruins;
            readonly AnimalMap animals;
            readonly IReadOnlyList<SiteRecord> sites;
            readonly Diet[] spent = new Diet[Count];
            readonly bool[] rocks = new bool[Count];
            readonly byte[] traffic = new byte[Count];
            readonly float[] prey;
            int cursor;

            internal AnimalAudit(LayerMap<LandCell> land, LayerMap<PlantCell> plants,
                                 LayerMap<RuinCell> ruins, AnimalMap animals)
            {
                this.land = land;
                this.plants = plants;
                this.ruins = ruins;
                this.animals = animals;
                sites = animals.Map.Sites;
                prey = new float[animals.Homes.Count];
                foreach (var rock in land.Sites)
                    if (rock.Kind == Feature.Boulder || rock.Kind == Feature.Outcrop) rocks[rock.Cell] = true;
            }

            RuinCell Ruin(int i) => ruins == null ? default : ruins[i];
            int Depth(int i) => Math.Max(Ruin(i).FloodCm, land[i].WaterCm - land[i].BedCm);
            bool Sea(int i) => (land[i].Form & Landform.Sea) != 0;

            internal void Verify()
            {
                Require(30 * animals.Homes.Count + 42 * sites.Count <= 500 * 1024, "Excessive animal metadata");
                for (int n = 0; n < animals.Homes.Count; n++)
                {
                    Colony c = animals.Homes[n];
                    Require((uint)c.Cell < Count && (uint)c.Food < Count && (uint)c.Water < Count &&
                            c.Prey >= 0 && c.Prey <= n && c.Population > 0 && c.Species > 0 &&
                            c.Species <= FieldGuide.AnimalCount && Index(c.Root) == c.Cell &&
                            animals.Map[c.Cell].Home == n + 1, $"Invalid colony {n + 1}");
                    AnimalSpecies a = FieldGuide.Animal(c.Species);
                    int parent = cursor + 1;
                    SiteRecord site = sites[cursor++];
                    Require(site.Kind == Feature.Colony && site.At.Equals(c.Root) && site.Subtype == c.Species &&
                            site.Source == c.Cell && c.Home == a.Home && c.RangeMetres == a.Radius,
                            $"Mismatched refuge for {a.Name}");
                    CheckShelter(c, a, site);
                    CheckSupply(n, c, a);
                    bool marine = a.Habitat == Rooting.Sea;
                    Require(Depth(c.Water) > 0 && Sea(c.Water) == marine &&
                            (marine || land[c.Water].Salt <= 32), $"Wrong drinking water for {a.Name}");
                    Trail(parent, c, a, 1, c.Food);
                    Trail(parent, c, a, 2, c.Water);
                }
                Require(cursor == sites.Count, "Orphan animal sites");
                foreach (var s in sites)
                    Require(s.At.Finite && Owner(s.At) >= 0 && MathF.Abs(s.Direction.Squared - 1) < .001f &&
                            s.Radius > 0 && s.Height > 0 && Rules.Finite(s.Y) && s.Why != Cause.None,
                            "Invalid animal observation");
                for (int i = 0; i < Count; i++)
                {
                    AnimalCell b = animals.Map[i];
                    Require(b.Trail == traffic[i], "Ground wear differs from recorded round trips");
                    Require(b.Home <= animals.Homes.Count &&
                            (b.Home == 0) == ((b.Insects | b.Grazers | b.Predators) == 0),
                            "Untraceable territory");
                    if (b.Home == 0) continue;
                    Colony c = animals.Homes[b.Home - 1];
                    Require(!rocks[i] && Ruin(i).WallCm == 0 && At(i).Distance(c.Root) <= c.RangeMetres + .001f,
                            "Territory outside a colony's reach");
                }
            }

            void CheckShelter(Colony c, AnimalSpecies a, SiteRecord site)
            {
                int i = c.Cell;
                LandCell l = land[i];
                PlantCell p = plants[i];
                RuinCell r = Ruin(i);
                bool dry = Depth(i) == 0 && !Sea(i);
                bool stone = (l.Form & (Landform.Cave | Landform.Talus | Landform.Cliff)) != 0 ||
                    (l.SoilCm < 8 && l.Rock != Lithology.Alluvium && l.Rock != Lithology.Sediment);
                bool bank = dry && new[] { i + 1, i - 1, i + Side, i - Side }.Any(j => Depth(j) > 0);
                bool flow = l.Vx != 0 || l.Vz != 0 || (l.Form & Landform.Channel) != 0;
                Rooting habitat = Sea(i) ? Rooting.Sea : dry ? Rooting.None :
                    flow ? Rooting.Stream : Rooting.StillWater;
                if (dry && l.SoilCm > 0) habitat |= Rooting.Soil;
                if (bank) habitat |= Rooting.Bank;
                if (stone) habitat |= Rooting.Rock;
                if (r.Debris >= 24) habitat |= Rooting.Masonry;
                if ((l.Form & Landform.Beach) != 0) habitat |= Rooting.Sand;
                if ((l.Form & Landform.Marsh) != 0 || Depth(i) is > 0 and <= 24 && !Sea(i) && l.Salt <= 32)
                    habitat |= Rooting.Marsh;
                if (p.Litter != 0) habitat |= Rooting.Litter;
                if (p.Tree != 0) habitat |= Rooting.Tree;
                Require((a.Habitat & habitat) != 0 && a.Moisture.Allows(Math.Max(l.Moisture, r.Damp) / 255f) &&
                        a.Canopy.Allows(p.Canopy / 255f) && a.Temperature.Allows(l.Temperature10 * .1f),
                        $"Unsuitable habitat at {i} for {a.Name}");
                bool tree = site.Parent != 0;
                if (tree)
                {
                    Require(site.Parent > 0 && site.Parent <= plants.Sites.Count, $"Unknown tree for {a.Name}");
                    SiteRecord t = plants.Sites[site.Parent - 1];
                    Require(t.Kind == Feature.Tree && t.At.Equals(c.Root) && t.Subtype == p.Tree &&
                            t.Height > 0 && t.Radius > 0 && t.Y == site.Y &&
                            site.From == Epoch.Plants && (a.Habitat & Rooting.Tree) != 0,
                            $"Invalid tree for {a.Name}");
                }
                else
                {
                    Require(site.From == (ruins == null ? Epoch.Plants : Epoch.Ruins), "Wrong epoch for a ground shelter");
                    Point off = c.Root - At(i);
                    if (off.Squared == 0) Require(site.Y == l.Height, "Unsupported geographic root");
                    else
                    {
                        int next = i + Math.Sign(off.X) + Side * Math.Sign(off.Z);
                        float reach = WildRange.ForagingReach(a).Food;
                        float level = l.Height + (land[next].Height - l.Height) * (off.Length / Step);
                        Require(c.Cell == c.Food && c.Home == Refuge.Hollow && Index(c.Root) == i &&
                                reach < Step && off.Length <= .5f * reach + .001f &&
                                (off.X == 0 || off.Z == 0) && Ruin(next).WallCm == 0 && Depth(next) == 0 &&
                                MathF.Abs(level - site.Y) < .001f, "Unsupported sub-cell hollow");
                    }
                }
                bool cover = p.Shrub != 0 || Math.Max(Math.Max(p.Cover, p.Litter), Math.Max(p.Canopy, r.Debris)) >= 32;
                bool crevice = (habitat & a.Habitat & (Rooting.Masonry | Rooting.Rock)) != 0;
                bool valid = c.Home switch
                {
                    Refuge.Hive => tree && p.Canopy > 0,
                    Refuge.Nest => tree || dry && (cover || crevice),
                    Refuge.Hollow or Refuge.Roost => tree || dry && crevice,
                    Refuge.Burrow => dry && l.Grade <= 500 && l.SoilCm >= Math.Max(6, 30 * a.Length) && r.Debris < 24,
                    Refuge.Den => dry && (crevice || cover && l.SoilCm >= 20 * a.Length),
                    Refuge.Lair => dry && (cover || crevice),
                    Refuge.Pool when a.Form is Creature.Fish or Creature.Turtle =>
                        l.Depth >= Math.Max(.20f, a.Length) && Depth(i) >= 30 * a.Length,
                    Refuge.Pool => !Sea(i) && l.Salt <= 32 && Depth(i) >= 30 * a.Length,
                    Refuge.ReedBed => FieldGuide.Plant(p.Herb).Form is GrowthForm.Reed or GrowthForm.Sedge &&
                        (habitat & (Rooting.Marsh | Rooting.StillWater | Rooting.Stream | Rooting.Bank)) != 0,
                    _ => false
                };
                Require(valid, $"Missing {c.Home} support at {i} for {a.Name}");
            }

            void CheckSupply(int n, Colony c, AnimalSpecies a)
            {
                float load = c.Population * a.Demand;
                prey[n] = .25f * load;
                if (c.Prey > 0)
                {
                    Colony victim = animals.Homes[c.Prey - 1];
                    Require(victim.Cell == c.Food && (a.Prey & (1UL << victim.Species)) != 0 &&
                            (FieldGuide.Animal(victim.Species).HuntedBy & (1UL << c.Species)) != 0,
                            $"Incompatible prey for {a.Name}");
                    prey[c.Prey - 1] -= load;
                    Require(prey[c.Prey - 1] >= -.0001f && prey[c.Prey - 1] < a.Demand + .0001f,
                            $"Hunting group {n + 1} exceeds or underuses the production of prey {c.Prey}");
                    return;
                }

                PlantCell p = plants[c.Food];
                PlantSpecies herb = FieldGuide.Plant(p.Herb);
                if (a.Activity == Behaviour.Pollinate)
                    Require(p.Nectar > 0 && p.Cover > 0 && herb.Nectar > 0 && herb.Support != Rooting.Tree &&
                            herb.Form is GrowthForm.Flower or GrowthForm.Herb, $"Missing flower for {a.Name}");
                Diet available = a.Eats;
                if ((available & Diet.Grass) != 0 && herb.Form is GrowthForm.Grass or GrowthForm.TallGrass)
                    available |= Diet.Leaves;
                if ((available & Diet.Roots) != 0 && land[c.Food].SoilCm > 0 && Depth(c.Food) == 0 && !Sea(c.Food) &&
                    new[] { p.Herb, p.Shrub, p.Tree }.Select(id => FieldGuide.Plant(id)).Any(s =>
                        s.Leaves > 0 && s.Soil.Min > 0 && (s.Support & Rooting.Soil) != 0))
                    available |= Diet.Leaves;
                available &= ~spent[c.Food];
                spent[c.Food] |= available;
                int total = 0;
                if ((available & Diet.Nectar) != 0) total += p.Nectar;
                if ((available & Diet.Leaves) != 0) total += p.Leaves;
                if ((available & Diet.Litter) != 0) total += p.Litter;
                if ((available & Diet.Fruit) != 0) total += p.Fruit;
                if ((available & Diet.Seeds) != 0) total += p.Seeds;
                Require(a.Prey == 0 && total + .0001f >= load && total < load + a.Demand + .0001f,
                        $"Food at {c.Food} cannot support {c.Population} {a.Name}");
            }

            void Trail(int parent, Colony c, AnimalSpecies a, byte kind, int source)
            {
                bool flying = a.Form is Creature.Bee or Creature.Moth or Creature.Butterfly or Creature.Fly or
                    Creature.Dragonfly or Creature.Songbird or Creature.Waterbird or Creature.Raptor or
                    Creature.Owl or Creature.Bat or Creature.Gull;
                bool swimming = a.Form is Creature.Fish or Creature.Turtle;
                bool shore = a.Form is Creature.Crab or Creature.Frog or Creature.Otter;
                bool bank = !flying && !swimming && !shore && kind == 2;
                int wear = flying || swimming || c.Cell == source ? 0 :
                    (int)MathF.Round(2 * c.Population * a.Length * a.Length);
                Cause reason = kind == 2 ? Cause.Water : c.Prey > 0 ? Cause.Hunting :
                    a.Activity == Behaviour.Pollinate ? Cause.Nectar : Cause.Forage;
                bool HasPoint() => cursor < sites.Count && sites[cursor].Kind == Feature.Trail &&
                    sites[cursor].Subtype == kind && sites[cursor].Parent == parent;
                SiteRecord Read()
                {
                    Require(HasPoint(), $"Missing trail for {a.Name} at {c.Cell}");
                    SiteRecord s = sites[cursor++];
                    Require(s.Source == source && s.Why == reason &&
                            s.From == (ruins == null ? Epoch.Plants : Epoch.Ruins), "Incorrect trail provenance");
                    if (a.Form == Creature.Crab)
                        Require(s.Y == land[s.Cell].Height, "Shore crab lost contact with the bed");
                    return s;
                }

                void Clear(int i)
                {
                    Require(i > Side && i < Count - Side && i % Side != 0 && i % Side != Side - 1 &&
                            !rocks[i] && Ruin(i).WallCm == 0, "Blocked trail or closed corner");
                    if (flying) return;
                    if (swimming)
                        Require(Depth(i) >= 30 * a.Length && Sea(i) == (a.Habitat == Rooting.Sea) &&
                                (Sea(i) || land[i].Salt <= 32),
                                $"Swimming route for {a.Name} left its waters at {i} ({Depth(i)} cm)");
                    else if (Depth(i) > 0) Require(shore || bank && i == source, "Drowned foot trail");
                    else Require(!Sea(i) && land[i].Grade <= 600 && Ruin(i).Debris < 192, "No firm footing");
                }

                void Visit(int i)
                {
                    Clear(i);
                    if (Depth(i) == 0) traffic[i] = (byte)Math.Min(255, traffic[i] + wear);
                }

                int cell = c.Cell;
                Visit(cell);
                SiteRecord first = Read();
                Require(first.At.Equals(c.Root), "Trail lost its geographic root");
                float distance = c.Root.Distance(At(cell));
                if (distance > 0) Require(Read().At.Equals(At(cell)), "Missing departure from an offset shelter");
                int lastStep = 0;
                while (HasPoint())
                {
                    SiteRecord next = Read();
                    int dest = HasPoint() ? next.Cell : source;
                    int dx = dest % Side - cell % Side, dz = dest / Side - cell / Side;
                    int step = Math.Sign(dx) + Side * Math.Sign(dz);
                    Require((uint)dest < Count && step != 0 && step != lastStep &&
                            (dx == 0 || dz == 0 || Math.Abs(dx) == Math.Abs(dz)), "Invalid trail turn");
                    lastStep = step;
                    bool diagonal = dx != 0 && dz != 0;
                    bool endAtBank = bank && dest == source;
                    Require(!endAtBank || !diagonal, "Drinking across a corner");
                    while (cell != dest)
                    {
                        int last = cell;
                        cell += step;
                        Visit(cell);
                        if (diagonal)
                        {
                            Clear(last + Math.Sign(dx));
                            Clear(last + Side * Math.Sign(dz));
                        }
                        if (!flying)
                        {
                            int rise = land[cell].BedCm - land[last].BedCm;
                            if (a.Form != Creature.Crab && (!bank || cell != source))
                                rise += Depth(cell) - Depth(last);
                            Require(Math.Abs(rise) <= (swimming ? .2f : .6f) * 100 * At(cell).Distance(At(last)),
                                    $"Excessive rise of {rise} cm for {a.Name} between {last} and {cell}");
                        }
                        distance += At(cell).Distance(At(last));
                    }
                    if (endAtBank)
                    {
                        int last = cell - step;
                        float dry = land[last].BedCm - land[last].WaterCm;
                        float t = dry / (dry + Depth(cell));
                        Point edge = At(last) + (At(cell) - At(last)) * t;
                        float height = land[last].Height + t * (land[cell].Height - land[last].Height);
                        Require(next.At.Distance(edge) < .001f && Math.Abs(next.Y - height) < .001f,
                                "The drinking trail missed its bank");
                    }
                    else Require(next.At.Equals(At(cell)), "Trail left the recorded survey step");
                }
                Require(cell == source && distance <= (kind == 1 ? a.Radius : a.WaterRange) + .001f,
                        $"Trail outside the range of {a.Name}");
            }
        }
    }
}
