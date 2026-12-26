using System;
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
        // One rich seed patch, one pond, a shallow nest eight metres
        // away and a better protected nest twenty metres away.
        static readonly Lazy<bool> NestReach = new Lazy<bool>(() =>
        {
            int field = Index(default), near = field + 2, far = field + 5, local = far - 1;
            int pond = near + Side;
            var land = new LandCell[Count];
            var plants = new PlantCell[Count];
            for (int z = -7; z <= 7; z++)
            for (int x = -7; x <= 12; x++)
                land[field + x + z * Side] = new LandCell
                    { BedCm = 25, SoilCm = 20, Moisture = 100, Temperature10 = 360 };
            land[pond] = new LandCell { BedCm = -80, WaterCm = 0 };
            plants[field].Seeds = 180;
            plants[near].Cover = 40;
            plants[far].Cover = 255;
            var terrain = new LayerMap<LandCell>(land);
            var paths = new FoodWeb.Workspace();
            Colony Ant()
            {
                var crop = new LayerMap<PlantCell>(plants.ToArray());
                var found = FoodWeb.Settle(0, terrain, crop, null, CancellationToken.None, paths);
                AuditAnimals(terrain, crop, null, found);
                return found.Homes.Single(c => FieldGuide.Animal(c.Species).Form == Creature.Ant);
            }

            var first = Ant();
            var ant = FieldGuide.Animal(first.Species);
            var reach = WildRange.ForagingReach(ant);
            Require(first.Cell == near && first.Food == field && first.Water == pond &&
                    reach.Food < 5 * Step && reach.Both > 3 * Step,
                    "Deep cover outweighed an attainable food and water circuit");

            // Remove just the reachable nest. A group which can only
            // search must keep its surveyed trip, including its failure.
            plants[near].Cover = 0;
            var search = Ant();
            Require(search.Cell == far && search.Food == field && search.Water == pond &&
                    search.Population == first.Population,
                    "An unreachable harvest changed yield or erased an isolated colony");

            // A smaller crop within the same territory can feed fewer
            // animals. The old station must not pay for local meals.
            plants[local].Seeds = 70;
            var fed = Ant();
            Require(fed.Cell == far && fed.Food == local && fed.Water == pond &&
                    fed.Population == (int)(70 / ant.Demand) && fed.Population < search.Population &&
                    plants[field].Seeds == 180 && terrain[pond].BedCm == -80,
                    "The nearer crop did not carry the cost of the new local circuit");
            plants[local].Seeds = 0;
            return Ant().Equals(search);
        });

        // The first separate survey station is four metres away. Even
        // without rest a wood snail can only travel 1.875 m all night.
        static readonly Lazy<bool> DampHollow = new Lazy<bool>(() =>
        {
            int home = Index(default), pool = home + Side, side = home - 1;
            var land = new LandCell[Count];
            var plants = new PlantCell[Count];
            for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 4; x++)
                land[home + x + z * Side] = new LandCell
                    { BedCm = 50, SoilCm = 0, Moisture = 155, Temperature10 = 220, Sun = 110 };
            land[home].Rock = Lithology.Granite;
            land[pool].BedCm = -40;
            land[side].BedCm = 78;
            plants[home] = new PlantCell { Canopy = 80, Litter = 52 };
            var patch = new LayerMap<PlantCell>(plants);
            var paths = new FoodWeb.Workspace();
            Colony Snail()
            {
                var terrain = new LayerMap<LandCell>(land.ToArray());
                var web = FoodWeb.Settle(0, terrain, patch, null, CancellationToken.None, paths);
                AuditAnimals(terrain, patch, null, web);
                return web.Homes.Single(c => FieldGuide.Animal(c.Species).Form == Creature.Snail);
            }

            Colony flat = Snail();
            land[side].Moisture = 255;
            Colony damp = Snail();
            Require(flat.Cell == home && flat.Root.Equals(At(home)) && damp.Root.X < flat.Root.X &&
                    damp.Cell == home && damp.Food == home && damp.Population == flat.Population &&
                    damp.Water == flat.Water && damp.Water == pool,
                    "A moist crevice did not move the shelter independently of the crop and pond");
            land[side].Moisture = 155;
            return Snail().Equals(flat);
        });
    }
}
