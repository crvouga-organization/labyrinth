using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Independent of the survey, its seed and the placement passes.
        internal static void CheckSpecies()
        {
            Require(FieldGuide.PlantCount >= 48 && FieldGuide.PlantCount <= byte.MaxValue &&
                    FieldGuide.AnimalCount >= 32 && FieldGuide.AnimalCount < 64, "Species ID budget");
            Require(FieldGuide.Plant(0).Equals(default(PlantSpecies)) &&
                    FieldGuide.Animal(0).Equals(default(AnimalSpecies)), "Occupied empty species ID");
            var plants = Enumerable.Range(1, FieldGuide.PlantCount).Select(FieldGuide.Plant).ToArray();
            var animals = Enumerable.Range(1, FieldGuide.AnimalCount).Select(FieldGuide.Animal).ToArray();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Rooting supports = Enum.GetValues<Rooting>().Aggregate((a, b) => a | b);
            void Identity(int id, int expected, string name, Rooting support)
            {
                Require(id == expected && !string.IsNullOrWhiteSpace(name) && names.Add(name),
                        $"Species ID {expected} has invalid identity {id} {name}");
                Require(support != Rooting.None && (support & ~supports) == 0, $"Invalid support for {name}");
            }
            void Band(string name, Tolerance band, float min, float max, bool dry = false)
            {
                Require(Rules.Finite(band.Min) && Rules.Finite(band.Max) && band.Min >= min && band.Max <= max &&
                        (band.Min < band.Max || dry && band.Min == 0 && band.Max == 0) &&
                        band.Allows(band.Min) && band.Allows(band.Max) &&
                        !band.Allows(MathF.BitDecrement(band.Min)) && !band.Allows(MathF.BitIncrement(band.Max)),
                        $"Invalid closed band for {name} [{band.Min}, {band.Max}]");
            }
            bool Positive(float value) => Rules.Finite(value) && value > 0;

            for (int i = 0; i < plants.Length; i++)
            {
                PlantSpecies p = plants[i];
                Identity(p.Id, i + 1, p.Name, p.Support);
                Require(p.Form != GrowthForm.Bare && Enum.IsDefined(p.Form) && Positive(p.Height) &&
                        Positive(p.Spread) && Positive(p.Dispersal), $"Invalid plant dimensions for {p.Name}");
                Band(p.Name + " soil", p.Soil, 0, ushort.MaxValue * .01f);
                Band(p.Name + " fertility", p.Fertility, 0, 1);
                Band(p.Name + " moisture", p.Moisture, 0, 1);
                Band(p.Name + " light", p.Light, 0, 1);
                Band(p.Name + " slope", p.Slope, 0, ushort.MaxValue * .001f);
                Band(p.Name + " elevation", p.Elevation, short.MinValue * .01f - Harbor.Sea,
                     short.MaxValue * .01f - Harbor.Sea);
                Band(p.Name + " salt", p.Salt, 0, 1);
                Band(p.Name + " temperature", p.Temperature, short.MinValue * .1f, short.MaxValue * .1f);
                Band(p.Name + " water", p.Depth, 0, ushort.MaxValue * .01f, true);
                if (p.Form == GrowthForm.Lily)
                    Require(p.Support == Rooting.StillWater && p.Depth.Min > 0 && p.Salt.Max <= .03f, p.Name);
                if (p.Form == GrowthForm.Vine)
                    Require((p.Support & ~(Rooting.Tree | Rooting.Masonry)) == 0, $"Unsupported vine {p.Name}");
                if (p.Form == GrowthForm.Fern || p.Form == GrowthForm.Moss)
                    Require(p.Fruit == 0 && p.Seeds == 0 && p.Nectar == 0, $"Fruiting spore plant {p.Name}");
            }
            foreach (GrowthForm form in Enum.GetValues<GrowthForm>())
                Require(form == GrowthForm.Bare || plants.Any(p => p.Form == form), $"Absent plant form {form}");
            CheckSpeciesBeds(plants);

            ulong all = 0, nourished = 0;
            for (int id = 1; id <= animals.Length; id++) all |= 1UL << id;
            foreach (Creature form in Enum.GetValues<Creature>())
                Require(form == Creature.None || animals.Any(a => a.Form == form), $"Absent creature form {form}");
            for (int i = 0; i < animals.Length; i++)
            {
                AnimalSpecies a = animals[i];
                Identity(a.Id, i + 1, a.Name, a.Habitat);
                Require(a.Form != Creature.None && Enum.IsDefined(a.Form) && Enum.IsDefined(a.Activity) &&
                        a.Awake < 24 && a.Sleep < 24 && a.Awake != a.Sleep, $"Invalid activity for {a.Name}");
                Require(Positive(a.Length) && Positive(a.Radius) && Positive(a.WaterRange) && Positive(a.Demand),
                        $"Invalid dimensions or demand for {a.Name}");
                Band(a.Name + " moisture", a.Moisture, 0, 1);
                Band(a.Name + " canopy", a.Canopy, 0, 1);
                Band(a.Name + " temperature", a.Temperature, short.MinValue * .1f, short.MaxValue * .1f);
                Require(a.Home != Refuge.None && Enum.IsDefined(a.Home) && PossibleRefuge(a),
                        $"No compatible refuge for {a.Name}");
                Require(((a.Prey | a.HuntedBy) & ~all) == 0 && (a.Prey & ~nourished) == 0,
                        $"Unknown animal or ungrounded food chain for {a.Name}");
                Diet direct = PossiblePlantFood(a, plants), prey = Diet.None;
                foreach (AnimalSpecies b in animals)
                {
                    bool hunts = (a.Prey & (1UL << b.Id)) != 0;
                    Require(hunts == ((b.HuntedBy & (1UL << a.Id)) != 0), $"One-way link {a.Name} to {b.Name}");
                    if (!hunts) continue;
                    prey |= PreyDiet(b.Form);
                    if (a.Form == Creature.Fish && b.Form == Creature.Fish)
                        Require((a.Habitat & b.Habitat) != 0, $"Fish in separate waters {a.Name} and {b.Name}");
                    Require(a.Temperature.Min <= b.Temperature.Max && b.Temperature.Min <= a.Temperature.Max &&
                            Enumerable.Range(0, 24).Any(h => Active(a, h) && Active(b, h)),
                            $"Incompatible activity or climate for {a.Name} and {b.Name}");
                }
                Require(a.Eats != Diet.None && (a.Prey == 0 ? (a.Eats & ~direct) == 0 : a.Eats == prey),
                        $"Missing food source or prey diet mismatch for {a.Name}");
                nourished |= 1UL << a.Id;
            }
        }

        static bool Active(AnimalSpecies a, int hour) =>
            a.Awake < a.Sleep ? hour >= a.Awake && hour < a.Sleep : hour >= a.Awake || hour < a.Sleep;

        static bool PossibleRefuge(AnimalSpecies a) => a.Home switch
        {
            Refuge.Hive => (a.Habitat & Rooting.Tree) != 0,
            Refuge.Hollow or Refuge.Roost => (a.Habitat & (Rooting.Tree | Rooting.Masonry | Rooting.Rock)) != 0,
            Refuge.Pool => (a.Habitat & (Rooting.Sea | Rooting.Stream | Rooting.StillWater | Rooting.Marsh)) != 0,
            Refuge.ReedBed => (a.Habitat & (Rooting.Bank | Rooting.Stream | Rooting.StillWater | Rooting.Marsh)) != 0,
            _ => (a.Habitat & ~(Rooting.Sea | Rooting.Stream | Rooting.StillWater)) != 0
        };

        static Diet PreyDiet(Creature form) => form switch
        {
            Creature.Bee or Creature.Moth or Creature.Butterfly or Creature.Fly or Creature.Beetle or
                Creature.Cricket or Creature.Ant or Creature.Dragonfly => Diet.Insects,
            Creature.Fish => Diet.Fish,
            Creature.Deer or Creature.Goat or Creature.Boar => Diet.LargePrey,
            _ => Diet.SmallPrey
        };

        // A possible producer in the animal's climate. Actual stock and paths belong to FoodWeb.
        static Diet PossiblePlantFood(AnimalSpecies a, PlantSpecies[] plants)
        {
            Diet food = Diet.None;
            foreach (var p in plants)
            {
                if (a.Temperature.Min > p.Temperature.Max || p.Temperature.Min > a.Temperature.Max) continue;
                if ((a.Form == Creature.Fish || a.Form == Creature.Turtle) &&
                    ((p.Support & a.Habitat) == 0 || p.Depth.Max == 0)) continue;
                if (p.Fruit > 0) food |= Diet.Fruit;
                if (p.Seeds > 0) food |= Diet.Seeds;
                if (p.Nectar > 0 && (a.Activity != Behaviour.Pollinate ||
                    p.Form == GrowthForm.Flower || p.Form == GrowthForm.Herb)) food |= Diet.Nectar;
                if (p.Leaves == 0) continue;
                food |= Diet.Leaves | Diet.Litter;
                if (p.Form == GrowthForm.Grass || p.Form == GrowthForm.TallGrass) food |= Diet.Grass;
                if ((p.Support & Rooting.Soil) != 0 && p.Soil.Min > 0) food |= Diet.Roots;
            }
            return food;
        }

        static void CheckSpeciesBeds(PlantSpecies[] plants)
        {
            bool Fits(PlantSpecies p, LandCell cell, Rooting support) =>
                (p.Support & support) != 0 && p.Elevation.Allows(cell.Height - Harbor.Sea) &&
                p.Depth.Allows(cell.Depth) && p.Slope.Allows(cell.Slope) && p.Soil.Allows(cell.SoilCm * .01f) &&
                p.Moisture.Allows(cell.Moisture / 255f) && p.Salt.Allows(cell.Salt / 255f) &&
                p.Fertility.Allows(cell.Fertility / 255f) && p.Light.Allows(cell.Sun / 255f) &&
                p.Temperature.Allows(cell.Temperature10 * .1f);

            var shoal = new LandCell
            {
                BedCm = -658, WaterCm = -618, Grade = 80, SoilCm = 34, Fertility = 94,
                Moisture = 255, Salt = 255, Sun = 194, Temperature10 = 230
            };
            Require(MathF.Abs(shoal.Height - Harbor.Sea + .4f) < .001f &&
                    plants.Any(p => p.Form == GrowthForm.Mangrove && Fits(p, shoal, Rooting.Sea) &&
                                    !p.Elevation.Allows(shoal.Height)) &&
                    plants.Any(p => p.Form == GrowthForm.Aquatic && p.Seeds > 0 && Fits(p, shoal, Rooting.Sea)),
                    "Coastal plants need elevation relative to sea level");
            var reef = shoal;
            reef.SoilCm = 0;
            Require(!plants.Any(p => p.Seeds > 0 && Fits(p, reef, Rooting.Sea)) &&
                    plants.Any(p => p.Form == GrowthForm.Aquatic && p.Leaves > 0 && Fits(p, reef, Rooting.Sea)),
                    "A bare reef can support attached algae after losing its seagrass");

            // These physical limits are exactly representable in the survey. Decoding an
            // integer slope or height rounds differently from a stand-alone float literal.
            var edge = shoal;
            edge.Grade = 260;
            edge.SoilCm = 8;
            edge.BedCm = -702;
            var stilt = FieldGuide.Plant(16);
            Require(stilt.Form == GrowthForm.Mangrove && Fits(stilt, edge, Rooting.Sea),
                    "Stilt mangrove excluded at 26% grade, 8 cm soil, 84 cm water");
            edge.Grade++;
            Require(!Fits(stilt, edge, Rooting.Sea), "Stilt mangrove above maximum grade");
            edge.BedCm = -318;
            Require(stilt.Elevation.Allows(edge.Height - Harbor.Sea), "Closed 3 m elevation limit");
            Require(FieldGuide.Plant(34).Fertility.Allows(204 / 255f), "Closed 80% fertility limit");

            var pond = shoal;
            pond.BedCm = -418;
            pond.WaterCm = -378;
            pond.Salt = 0;
            var brackish = pond;
            brackish.Salt = 32;
            Require(plants.Any(p => p.Form == GrowthForm.Lily && Fits(p, pond, Rooting.StillWater)) &&
                    !plants.Any(p => p.Form == GrowthForm.Lily && Fits(p, brackish, Rooting.StillWater)) &&
                    plants.Any(p => p.Form == GrowthForm.Aquatic && Fits(p, pond, Rooting.StillWater) &&
                                    Fits(p, brackish, Rooting.StillWater)) && pond.Depth == brackish.Depth,
                    "Salt should exclude lilies while pondweed retains the same water column");
            var ridge = new LandCell
            {
                BedCm = 5182, Grade = 620, SoilCm = 9, Fertility = 58, Moisture = 105, Sun = 190, Temperature10 = 135
            };
            Require(plants.Any(p => p.Form == GrowthForm.Conifer && p.Elevation.Min > 0 &&
                                    Fits(p, ridge, Rooting.Rock) && !p.Elevation.Allows(0)),
                    "Missing shallow-rooted ridge conifer");

            var clearing = new LandCell
            {
                BedCm = 1582, Grade = 90, SoilCm = 84, Fertility = 170,
                Moisture = 205, Sun = 225, Temperature10 = 255
            };
            var shade = clearing;
            shade.Sun = 49;
            Require(plants.Any(p => p.Form == GrowthForm.Broadleaf && p.Height >= 20 &&
                                    Fits(p, clearing, Rooting.Soil) && !Fits(p, shade, Rooting.Soil)) &&
                    plants.Any(p => p.Form == GrowthForm.Fern && !Fits(p, clearing, Rooting.Soil) &&
                                    Fits(p, shade, Rooting.Soil)),
                    "Light should separate canopy recruits from understory ferns on the same wet soil");
        }
    }
}
