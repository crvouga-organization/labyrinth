using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.World
{
    internal static partial class FoodWeb
    {
        [Flags]
        enum Passage : byte { Foot = 1, Wing = 2, Shore = 4, Stream = 8, Sea = 16, Crawl = 32 }

        static Passage Travel(in AnimalSpecies species)
        {
            switch (species.Form)
            {
                case Creature.Bee: case Creature.Moth: case Creature.Butterfly: case Creature.Fly:
                case Creature.Dragonfly: case Creature.Songbird: case Creature.Waterbird:
                case Creature.Raptor: case Creature.Owl: case Creature.Bat: case Creature.Gull:
                    return Passage.Wing;
                case Creature.Fish: case Creature.Turtle:
                    return (species.Habitat & Rooting.Sea) != 0 ? Passage.Sea : Passage.Stream;
                case Creature.Crab: return Passage.Crawl;
                case Creature.Frog: case Creature.Otter:
                    return Passage.Shore;
                default:
                    return Passage.Foot;
            }
        }

        // Survey-time scratch. A ruin can change the local support and the
        // accessible water without modifying either earlier bank.
        struct Patch
        {
            internal Rooting Support;
            internal Passage Pass;
            internal short Bed;
            internal ushort Depth;
            internal int Tree;
            internal byte Cover, Moisture;
            internal bool Fresh, Reed, Grass, Bloom, Roots;
        }

        static bool RootCrop(byte id)
        {
            PlantSpecies plant = FieldGuide.Plant(id);
            return (plant.Support & Rooting.Soil) != 0 && plant.Soil.Min > 0 && plant.Leaves > 0;
        }

        static Patch[] Measure(LayerMap<LandCell> land, LayerMap<PlantCell> plants,
            LayerMap<RuinCell> ruins, CancellationToken token)
        {
            // A single swimming graph per water type must accommodate
            // even the deepest body sharing it. Reserve 30% of length.
            int coastal = 1, inland = 1;
            for (int id = 1; id <= FieldGuide.AnimalCount; id++)
            {
                var species = FieldGuide.Animal(id);
                int draft = (int)MathF.Ceiling(30 * species.Length);
                switch (Travel(species))
                {
                    case Passage.Sea: coastal = Scalar.Max(coastal, draft); break;
                    case Passage.Stream: inland = Scalar.Max(inland, draft); break;
                }
            }
            var ground = new Patch[Count];
            for (int n = 0; n < plants.Sites.Count; n++)
            {
                SiteRecord site = plants.Sites[n];
                if (site.Kind == Feature.Tree && site.Height > 0 && site.Radius > 0)
                    ground[site.Cell].Tree = n + 1;
            }
            for (int i = Side + 1; i < Count - Side; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                // The outermost samples cannot support the full footprint of a home.
                int x = i % Side;
                if (x == 0 || x == Side - 1) continue;
                RuinCell r = ruins == null ? default : ruins[i];
                if (r.WallCm > 0) continue;
                LandCell l = land[i];
                PlantCell p = plants[i];
                ref Patch g = ref ground[i];
                g.Bed = l.BedCm;
                g.Moisture = Scalar.Max(l.Moisture, r.Damp);
                g.Depth = (ushort)Scalar.Max(r.FloodCm, l.WaterCm - l.BedCm);
                bool sea = (l.Form & Landform.Sea) != 0;
                g.Fresh = !sea && l.Salt <= 32 && g.Depth > 0;

                g.Pass = Passage.Wing;
                if (g.Depth >= (sea ? coastal : inland) && (sea || g.Fresh))
                    g.Pass |= sea ? Passage.Sea : Passage.Stream;
                if (g.Depth > 0) g.Pass |= Passage.Shore | Passage.Crawl;
                else if (!sea && l.Grade <= 600 && r.Debris < 192)
                    g.Pass |= Passage.Foot | Passage.Shore | Passage.Crawl;

                if (sea) g.Support |= Rooting.Sea;
                else if (g.Depth > 0)
                    g.Support |= l.Vx != 0 || l.Vz != 0 || (l.Form & Landform.Channel) != 0
                        ? Rooting.Stream : Rooting.StillWater;
                if ((l.Form & Landform.Marsh) != 0 || (g.Fresh && g.Depth <= 24))
                    g.Support |= Rooting.Marsh;
                if (!sea && g.Depth == 0 && l.SoilCm > 0) g.Support |= Rooting.Soil;
                if ((l.Form & Landform.Beach) != 0) g.Support |= Rooting.Sand;
                if ((l.SoilCm < 8 && l.Rock != Lithology.Alluvium && l.Rock != Lithology.Sediment) ||
                    (l.Form & (Landform.Cliff | Landform.Talus | Landform.Cave)) != 0)
                    g.Support |= Rooting.Rock;
                if (r.Debris >= 24) g.Support |= Rooting.Masonry;
                if (p.Tree != 0 && g.Tree != 0) g.Support |= Rooting.Tree;
                if (p.Litter > 0) g.Support |= Rooting.Litter;
                PlantSpecies type = FieldGuide.Plant(p.Herb);
                GrowthForm herb = type.Form;
                g.Bloom = (herb == GrowthForm.Flower || herb == GrowthForm.Herb) && p.Cover > 0 &&
                          type.Support != Rooting.Tree && type.Nectar > 0;
                g.Reed = herb == GrowthForm.Reed || herb == GrowthForm.Sedge;
                g.Grass = herb == GrowthForm.Grass || herb == GrowthForm.TallGrass;
                g.Roots = (g.Support & Rooting.Soil) != 0 &&
                          (RootCrop(p.Herb) || RootCrop(p.Shrub) || RootCrop(p.Tree));
                g.Cover = Scalar.Max(Scalar.Max(p.Cover, p.Canopy), Scalar.Max(p.Litter, r.Debris));
            }
            // A geological block owns its half-cell. Leave even the
            // shorter route around it to the same corner-clearance test.
            foreach (var stone in land.Sites)
                if (stone.Kind == Feature.Boulder || stone.Kind == Feature.Outcrop)
                    ground[stone.Cell] = default;
            for (int i = Side + 1; i < Count - Side; i++)
            {
                ref Patch g = ref ground[i];
                // A sounding at exactly sea level has zero depth but
                // remains tidal. Only land can supply a dry bank.
                if (g.Pass == 0 || g.Depth > 0 || (g.Support & Rooting.Sea) != 0) continue;
                if (ground[i - 1].Depth > 0 || ground[i + 1].Depth > 0 ||
                    ground[i - Side].Depth > 0 || ground[i + Side].Depth > 0)
                    g.Support |= Rooting.Bank;
            }
            return ground;
        }

        static int Tree(in AnimalSpecies animal, in Patch g)
        {
            if ((animal.Habitat & g.Support & Rooting.Tree) == 0) return 0;
            return animal.Home == Refuge.Hive || animal.Home == Refuge.Nest ||
                   animal.Home == Refuge.Roost || animal.Home == Refuge.Hollow ? g.Tree : 0;
        }

        static bool Shelter(in AnimalSpecies animal, in Patch g, in LandCell l, in PlantCell p)
        {
            Rooting match = g.Support & animal.Habitat;
            if (match == 0 || !animal.Moisture.Allows(g.Moisture / 255f) ||
                !animal.Canopy.Allows(p.Canopy / 255f) || !animal.Temperature.Allows(l.Temperature10 * .1f))
                return false;
            bool tree = (match & Rooting.Tree) != 0;
            bool cleft = (match & (Rooting.Rock | Rooting.Masonry)) != 0;
            bool dry = g.Depth == 0 && (g.Support & Rooting.Sea) == 0;
            bool covered = g.Cover >= 32 || p.Shrub > 0;
            switch (animal.Home)
            {
                case Refuge.Hive: return tree && p.Canopy > 0;
                case Refuge.Nest: return tree || (dry && (covered || cleft));
                case Refuge.Hollow: case Refuge.Roost: return tree || (dry && cleft);
                case Refuge.Burrow:
                    return dry && l.Grade <= 500 && l.SoilCm >= Scalar.Max(6, 30 * animal.Length) &&
                           (g.Support & Rooting.Masonry) == 0;
                case Refuge.Den:
                    return dry && (cleft || (covered && l.SoilCm >= 20 * animal.Length));
                case Refuge.Lair: return dry && (cleft || covered);
                case Refuge.Pool:
                    if (animal.Form == Creature.Fish || animal.Form == Creature.Turtle)
                    {
                        // Fish may feed in new floods, but their refuge must
                        // outlast a shallow sheet of impounded surface water.
                        return l.Depth >= Scalar.Max(.20f, animal.Length) && g.Depth >= 30 * animal.Length;
                    }
                    return g.Fresh && g.Depth >= 30 * animal.Length;
                case Refuge.ReedBed:
                    return g.Reed && (g.Support & (Rooting.Bank | Rooting.Marsh |
                        Rooting.Stream | Rooting.StillWater)) != 0;
                default: return false;
            }
        }
    }
}
