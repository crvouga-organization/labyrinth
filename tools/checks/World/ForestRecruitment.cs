using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Keep the same inhabitants, routes, graded ground and standing
        // timber. Change only the recorded traffic on one 4 m quadrat.
        sealed class Hoofprints : ISettlement, ILayeredIsland, IIslandRelief, IStonework
        {
            readonly SettledIsland source;
            public ulong Seed => source.Seed;
            public Geography Frame => source.Frame;
            public Port Port => source.Port;
            public Works Works => source.Works;
            public Farm Farm => source.Farm;
            public Climate Climate => source.Climate;
            public IReadOnlyList<Plot> Plots => source.Plots;
            public IReadOnlyList<Block> Walls => source.Walls;
            public IReadOnlyList<Block> FinishedWalls => source.FinishedWalls;
            public IReadOnlyList<Stem> Trees => source.Trees;
            public IReadOnlyList<Point> Road => source.Road;
            public Surface Sample(Point at) => source.Sample(at);
            public IslandRelief Relief => source.Relief;
            public MillDrive Drive => source.Drive;
            public IReadOnlyList<Residence> Homes => source.Homes;
            public int Attendant => source.Attendant;
            public IReadOnlyList<Point> ToCounter => source.ToCounter;
            public Point FarmTrailhead => source.FarmTrailhead;
            public IReadOnlyList<Point> Grazing => source.Grazing;
            public IslandAtlas Atlas { get; }

            internal Hoofprints(SettledIsland island, int cell)
            {
                source = island;
                var a = island.Atlas;
                var animals = a.Wildlife.Map.Cells.ToArray();
                animals[cell].Trail = 255;
                var herd = new AnimalMap(new LayerMap<AnimalCell>(animals, a.Wildlife.Map.Sites.ToArray()),
                                         a.Wildlife.Homes.ToArray());
                Atlas = new IslandAtlas(a.Land, a.Plants, a.Animals, a.Ancients, a.Ruins, a.Regrowth,
                                        herd, a.Town, a.JointedRock, a.BeddedRock, a.RegionalFlora, a.StandHistory);
            }
        }

        static void CheckBrowse(SettledIsland island, Woods wood)
        {
            var probe = wood.Trunks.First(t => !t.Surveyed && !t.Young);
            int i = Index(island.Frame.ToGeographic(probe.At));
            var far = wood.Trunks.First(t => !t.Surveyed && t.At.Distance(probe.At) > 120);
            var trampled = new Hoofprints(island, i);
            var altered = Woods.For(trampled);
            Require(!altered.Trunks.Any(t => !t.Surveyed && !t.Young && Index(island.Frame.ToGeographic(t.At)) == i) &&
                    altered.Trunks.Contains(far) && wood.Trunks.Contains(probe) &&
                    island.Atlas.Wildlife.Map[i].Trail < 255 && island.Sample(probe.At).Equals(trampled.Sample(probe.At)),
                    $"Hooves ignored at {i} on {island.Seed} or a distant grove changed");
        }

        // Inspect the population the player actually meets. The atlas alone
        // misses the younger generation between its widely spaced adults.
        static void CheckRecruitment(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var wood = Woods.For(island);
            var roots = new bool[Count];
            int kept = 0, recruits = 0, palms = 0, needles = 0;
            float far = 0;
            Require(atlas.RegionalFlora, "Fresh survey lost its recruitment rules");
            if (island is SettledIsland occupied) CheckBrowse(occupied, wood);
            var adults = atlas.Regrowth.Sites.Where(site => site.Kind == Feature.Tree).ToDictionary(site => site.Cell);
            foreach (var trunk in wood.Trunks)
            {
                int i = Index(island.Frame.ToGeographic(trunk.At));
                var species = FieldGuide.Plant(trunk.Species);
                var bed = PlantHabitat.Measure(atlas.Land, atlas.Ruins, i);
                if (species.Form == GrowthForm.Palm) palms++;
                if (species.Form == GrowthForm.Conifer) needles++;
                if (atlas.StandHistory && species.Form != GrowthForm.Mangrove && atlas.Land[i].Salt > 2)
                    Require(island.Sample(trunk.At).Y - Harbor.Sea > .77f,
                        $"High water reaches a {species.Name} on {island.Seed} at {i}");
                if (trunk.Surveyed)
                {
                    Require(!roots[i] && atlas.Regrowth[i].Tree == trunk.Species && bed.Reproduces(species),
                        $"Replaced an inventoried {species.Name} on {island.Seed} at {i}");
                    var site = adults[i];
                    Require(site.Height == trunk.Height && site.Radius == trunk.Crown &&
                            trunk.Radius == PlantSupport.TrunkRadius(site) && trunk.Radius <= Woods.Stoutest,
                        $"Rescaled an inventoried {species.Name} on {island.Seed} at {i}");
                    roots[i] = true;
                    kept++;
                    continue;
                }

                bool under = (species.Support & Rooting.Litter) != 0 && species.Light.Max < 1;
                Require(trunk.Height > 0 && trunk.Height <= species.Height + .001f &&
                        trunk.Crown > 0 && trunk.Crown <= species.Spread + .001f,
                    $"Exceeded the stature of a {species.Name} on {island.Seed} at {i}");
                byte light = under ? atlas.Regrowth[i].Light : bed.Sun;
                Require(bed.Fits(species, light) && bed.Reproduces(species) && atlas.Town[i].Cultivation == 0,
                    $"Unsuitable {species.Name} on {island.Seed} at {i}, {bed.Temperature:F1}°C, {bed.Salt:P0} salt");
                float distance = float.PositiveInfinity;
                foreach (int j in wood.Around(trunk.At, species.Dispersal))
                {
                    ref readonly var donor = ref wood[j];
                    if (donor.Surveyed && donor.Species == trunk.Species)
                        distance = MathF.Min(distance, donor.At.Distance(trunk.At));
                }
                Require(distance <= species.Dispersal, $"No source for {species.Name} on {island.Seed} at {i}");
                far = MathF.Max(far, distance);
                var seat = island.Sample(trunk.At);
                Require(seat.Depth == 0 && seat.Wear == 0 && species.Elevation.Allows(seat.Y - Harbor.Sea),
                    $"Root left the dry, untrampled bank on {island.Seed} at {i}");
                recruits++;
            }
            Require(kept == island.Trees.Count, "Missing mature stems");
            Console.WriteLine($"Forest {island.Seed} {kept} retained, {recruits} recruits up to {far:F2} m from a parent, " +
                              $"{palms} palms, {needles} conifers");
        }
    }
}
