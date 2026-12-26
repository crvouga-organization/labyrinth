using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class CoverScatter
    {
        // A feeding spot and the pressure on its bed describe an ordinary
        // day. A disturbance during play can interrupt a later visit.
        readonly Dictionary<int, Point> meals;

        Dictionary<int, Point> GatherMeals()
        {
            var result = new Dictionary<int, Point>();
            foreach (var r in WildlifeRoutes.For(island).Ranges)
            {
                int cell = r.Colony.Food;
                if ((uint)cell >= SurveyGrid.Count || !EatsGrass(r,layered.Atlas.Regrowth[cell]) ||
                    !r.TryFirstMeal(out var feeding)) continue;
                Point at = feeding.At;
                if (SurveyGrid.Index(island.Frame.ToGeographic(at)) == cell) result[cell] = at;
            }
            return result;
        }

        internal static bool EatsGrass(WildRange r, in PlantCell crop)
        {
            if (r.Colony.Prey != 0 || crop.Herb == 0 || crop.Cover == 0 ||
                FieldGuide.Plant(crop.Herb).Form is not (GrowthForm.Grass or GrowthForm.TallGrass)) return false;
            Diet eats = r.Species.Eats;
            return (eats & Diet.Seeds) != 0 && crop.Seeds > 0 || (eats & Diet.Grass) != 0 && crop.Leaves > 0;
        }

        // The grass remains after seed has gone. Leaves of the living
        // crown stand in small, rooted tussocks in undisturbed patches.
        // Growth is limited to the original occupied four-metre plot.
        void Leaves(Bed bed, Point root, ulong key, in PlantObservation plant, bool tall)
        {
            if (plant.Tier != PlantTier.Herb || plant.Cover < 16 || maze != null && maze.Contains(root)) return;
            float cover = plant.Cover / 255f;
            var m = new LandMottle(root);
            float drifts = RegionalCover.Rough(m);
            int count = (int)((tall ? 7 : 4) * cover * drifts + Rules.Unit(key,26));
            float turn = 2 * PI * Rules.Unit(key,27);
            for (int i = 0; i < count; ++i)
            {
                ulong id = Rules.Stream(key,(ulong)i + 0xa00);
                float radius = Min(1.55f,plant.Site.Radius * (1.12f + .55f * Sqrt(i)));
                Point p = i == 0 ? root : root + Point.Forward(turn + i * 2.40f) * radius *
                          (.63f + .37f * Rules.Unit(id,1));
                if (SurveyGrid.Index(island.Frame.ToGeographic(p)) != plant.Sample ||
                    !Open(p,.38f,out var s) || Brackish(p,s,PlantKind.Tussock) ||
                    maze != null && maze.Contains(p)) continue;
                float high = RegionalCover.Leaves(s,tall) * (.77f + .38f * Rules.Unit(id,2));
                if (high < .18f || !RegionalCover.TakesRoot(layered.Atlas,plant.Sample,s,plant.Site.Subtype))
                    continue;
                ref readonly var card = ref CoverPlants.At(PlantKind.Tussock);
                float size = high / card.Height;
                if (Hides(p,PlantKind.Tussock,size) || !Seat(p,.14f,.68f,out var at)) continue;
                Put(bed,at,turn+i*2.4f,size,Strewn.Of(PlantKind.Tussock));
            }
        }

        // Seed heads rise above the fine turf only on rested ground.
        // The atlas locates each plant in a four-metre plot. Where a
        // forager visits, keep a crown within one patch radius of its
        // feeding point. Elsewhere thin the heads by the edible yield.
        void SeedHeads(Bed bed, Point root, ulong key, in PlantObservation plant, bool tall)
        {
            var crop = layered.Atlas.Regrowth[plant.Sample];
            if (crop.Seeds == 0 || plant.Tier != PlantTier.Herb) return;
            bool fed = meals.TryGetValue(plant.Sample,out Point meal);
            float seed = plant.Cover / 255f * Min(1, crop.Seeds / 72f);
            if (!fed && Rules.Unit(key,17) > seed * (tall ? .48f : .27f)) return;
            Point offset = Point.Forward(2 * PI * Rules.Unit(key,18)) * plant.Site.Radius * Rules.Unit(key,19);
            Point p = root + offset;
            if (fed) p = meal + (p - meal).Unit * Min((p - meal).Length, Min(.36f,plant.Site.Radius));
            var kind = tall ? PlantKind.Plume : PlantKind.Oat;
            if (!Tussock(bed,p,kind,plant,key,1)) return;

            // Established clumps tiller out from the older crown. A shoot
            // across a wall, a drainage line or the plot boundary fails.
            int shoots = (int)(seed * (tall ? 3.8f : 1.6f) + Rules.Unit(key,20));
            float turn = 2 * PI * Rules.Unit(key,21);
            for (int i = 0; i < shoots; i++)
            {
                ulong id = Rules.Stream(key,(ulong)i + 22);
                float reach = plant.Site.Radius * (.73f + .38f * Sqrt(i) + .48f * Rules.Unit(id,1));
                Point shoot = p + Point.Forward(turn + 2.40f * i) * reach;
                Tussock(bed,shoot,kind,plant,id,.58f + .37f * Rules.Unit(id,2));
            }
        }

        bool Tussock(Bed bed, Point p, PlantKind kind, in PlantObservation plant, ulong key, float maturity)
        {
            if (SurveyGrid.Index(island.Frame.ToGeographic(p)) != plant.Sample ||
                !Open(p,.22f,out var spot) || Brackish(p,spot,kind)) return false;
            float height = HeadHeight(plant.Site.Height * maturity,spot);
            if (height <= 0 || !RegionalCover.TakesRoot(layered.Atlas,plant.Sample,spot,plant.Site.Subtype))
                return false;
            if (maze != null && maze.Contains(p)) height = Min(height,.55f);
            ref readonly var card = ref CoverPlants.At(kind);
            float size = height / card.Height;
            if (Hides(p,kind,size) || !Seat(p,Min(.13f,card.Radius * size),.90f,out var at)) return false;
            Put(bed,at,2 * PI * Rules.Unit(key,61),size,Strewn.Of(kind));
            return true;
        }

        internal static float HeadHeight(float crown, in CoverSpot spot)
        {
            float stress = spot.Cropped;
            if (spot.Grain > 0 || spot.Tall < .15f || spot.Depth > 0 || stress > .65f ||
                spot.Bed.SoilCm < 1 || spot.Wear >= .3f) return 0;
            return crown * (.68f + .32f * spot.Tall) * (1 - .63f * stress);
        }
    }
}
