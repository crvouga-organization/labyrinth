using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // A patch of ground can carry a short sward, tall hay, dune grass
    // or emergent rushes. Turf and stems use the same waterline and bed.
    internal static class RegionalCover
    {
        // The last strip of verge ends four metres from the road centre.
        internal const float Shoulder = RoadBed.Shoulder;

        // A thin mantle breaks closed sod into clumps. Where roots
        // cannot draw water even deep loam has open patches. Use the
        // same loss before clamping the ground pigment and blade map.
        internal static float TurfLoss(float rock, float moist) =>
            rock * (.95f + .65f * rock) + .55f * Rules.Ease((.53f - moist) / .37f);

        // A share of standing herbs at a ground vertex, even beyond
        // the moving blade map. Grass needs actual living cover and soil.
        // A leafy canopy and land kept clear suppress a second tall layer.
        internal static float Standing(in GroundFacts bed)
        {
            float roots = Rules.Ease((bed.SoilCm - 1) / 16);
            float left = 1 - Max(bed.Browsed,bed.Cleared - bed.Opening * roots);
            float seed = Rules.Ease((bed.Cover - .04f) * 2.13f);
            float sky = Rules.Ease((bed.Sun - .28f) * 1.85f);
            float moist = bed.Moisture / 255f;
            float water = Rules.Ease((moist - .05f) * 3.35f);
            float blown = Rules.Ease((bed.Wind - .55f) * 2) * (1 - water);
            return left * seed * sky * roots * (.40f + .60f * water) * (1 - .54f * blown) *
                   (1 - bed.Salt) * (1 - bed.Litter / 255f);
        }

        // Standing leaves between clumps of close-growing turf. The
        // same patch in the blade map and the persistent leaf tufts.
        internal static float Rough(in LandMottle m) =>
            .1f + .9f * Rules.Ease((.35f * m.Wide + .65f * m.Mid - .33f) * 3.65f);

        internal static float Leaves(in CoverSpot s, bool tall)
        {
            if (s.Room < .65f || s.Grain > 0 || s.Depth > 0 || s.Cropped > .55f ||
                s.Wear > .2f || s.Tall < .17f || s.Bed.SoilCm < 4 || s.Reed > 0 || s.Dune > 0) return 0;
            float light = Rules.Ease((s.Bed.Sun - .32f) * 1.8f);
            return (tall ? .83f : .55f) * (.24f + .48f * s.Tall + .28f * Standing(s.Bed)) * light *
                   (1 - s.Pressed) * (1 - Rules.Ease(s.Wear * 5));
        }

        internal static void Grow(ref CoverSpot spot, Point p, in Surface surface, bool court, bool pasture,
                                  float passage = 0)
        {
            ref readonly var bed = ref spot.Bed;
            float depth = surface.Water - surface.Y;
            spot.Depth = Max(depth, 0);
            // Repeated walking bends the blades without changing the
            // soil's wear, which the turf and ground shader both read.
            // A busy run leaves a mat of bent grass between the remaining
            // clumps. A lone visitor can lower blades without opening gaps.
            spot.Pressed = .72f * Rules.Ease((passage-.10f) / .16f);
            float unworn = (1 - Rules.Ease(Max(spot.Wear,passage) * 2.6f)) *
                           Rules.Ease((spot.Lane - 1.2f) * .55f);
            float roots = Rules.Ease((bed.SoilCm - 1) / 16);
            float rain = Rules.Ease((spot.Moisture - .10f) * 2);
            float exposed = Rules.Ease((bed.Wind - .52f) * 2.2f);
            // Felling a tree admits light. Only traffic, grazing and
            // cultivation keep a verge cropped. Leave thin, exposed banks
            // and beds beneath surviving crowns slower to recover.
            if (!court && !pasture && spot.Grain <= 0 && bed.Opening > 0)
                spot.Regrowth = bed.Opening * roots * rain * (.4f + .6f * bed.Sun) *
                                (1 - .54f * exposed) * (1 - bed.Salt) * Rules.Ease(surface.Cover * 3);
            // Cut seed heads and standing leaves where livestock graze.
            // The bed's browsing fraction describes wildlife alone.
            spot.Cropped = Max(Max(bed.Cleared - spot.Regrowth,bed.Browsed),pasture ? .96f : 0);
            float kept = Max(spot.Cropped,court ? .72f : 0);
            float meadow = (.19f + .32f * surface.Fertility + .34f * rain + .33f * bed.Cover) *
                           (.42f + .58f * roots) * (1 - .45f * exposed) * (1 - .76f * bed.Salt);
            // The axle keeps the crown cropped even between journeys.
            // A little low grass can return before tall verge plants do.
            float cropped = .24f * (1 - Rules.Ease(Max(spot.Wear,passage) * 2.6f));
            spot.Tall = Min(1, meadow) * (1 - .86f * kept) * (1 - .56f * spot.Litter) * Max(cropped,unworn);
            if (!court && spot.Grain <= 0)
            {
                // Coarse grass catches sand just above high water. Rain
                // and the lee of the next ridge wash out the salt inland.
                float rise = surface.Y - LandMottle.Tide(p);
                spot.Dune = Rules.Ease(rise * 2.3f) * Rules.Ease((4.8f - rise) * .7f) *
                            Rules.Ease(spot.Sand * 2.6f) * Rules.Ease(bed.Salt * 6) *
                            Rules.Ease(bed.SoilCm * .27f) * unworn;
                // Fast water scours the bed. A wet shoulder outside its
                // current can still carry sedge, including at a bend.
                bool fresh = surface.Water > Harbor.Sea + .06f;
                float slack = Rules.Ease(1.2f - surface.Flow.Length * 1.85f);
                float edge = fresh ? Rules.Ease((depth + .46f) * 4) * Rules.Ease((.42f - depth) * 5) : 0;
                float fringe = depth <= 0 ? Rules.Ease(bed.Bank * 2) * Rules.Ease((spot.Moisture - .54f) * 4) : 0;
                spot.Reed = Max(edge * slack, fringe) * (1 - Rules.Ease((bed.Salt - .12f) * 6)) *
                            Rules.Ease(bed.SoilCm * .36f) * (1 - .88f * kept) * unworn;
            }
            if (depth > .02f) spot.Room *= spot.Reed;
        }

        // The three water-storing herbs already compete for sites in the
        // atlas. A rocky ledge, dry dune and patch of salt mud carry quite
        // different forms. Test a runner on its own cell and resting spot.
        internal static PlantKind Succulent(byte species) => species switch
        {
            71 => PlantKind.Rosette, 72 => PlantKind.BeachFig, 73 => PlantKind.Saltwort,
            _ => PlantKind.Count
        };

        internal static bool TakesRoot(IslandAtlas atlas, int cell, in CoverSpot spot, byte species)
        {
            if ((uint)cell >= SurveyGrid.Count) return false;
            var plant = FieldGuide.Plant(species);
            ref readonly var bed = ref spot.Bed;
            if (!plant.Salt.Allows(bed.Salt) || !plant.Moisture.Allows(spot.Moisture) ||
                !plant.Temperature.Allows(bed.HeatC) || !plant.Depth.Allows(spot.Depth) ||
                !plant.Elevation.Allows(spot.Height - Harbor.Sea) ||
                bed.Browsed > .82f || bed.Cleared > .80f) return false;
            var site = PlantHabitat.Measure(atlas.Land, atlas.Ruins, cell);
            return site.Fits(plant, atlas.Regrowth[cell].Light);
        }

        // Small colonies between the survey plants. Height in metres.
        // A draw admits or thins the patch, the bed decides what it is.
        // The survey owns measured flowers, food and every woody trunk.
        internal static PlantKind Colony(in CoverSpot s, in Surface water, float patch, float draw,
                                         out float high, out int shoots)
        {
            high = 0;
            shoots = 1;
            ref readonly var bed = ref s.Bed;
            if (s.Room < .3f || s.Wear > .26f || s.Grain > 0 || bed.SoilCm < 1 ||
                bed.Cleared > .80f || bed.Browsed > .82f) return PlantKind.Count;
            float rest = 1 - Max(bed.Cleared, bed.Browsed);
            float verge = 1 - s.Cropped;
            float rain = Rules.Ease((s.Moisture - .28f) * 2.15f);
            float lee = 1 - Rules.Ease((bed.Wind - .38f) * 1.83f);
            float warm = Rules.Ease((bed.HeatC - 17) * .14f);
            float shade = Rules.Ease((s.Litter - .09f) * 2);
            // Growing in groups leaves bare gaps between them.
            float share = rest * (.35f + .65f * patch) * (.65f + .35f * bed.Cover);
            if (s.Reed > .05f && bed.Salt < .23f)
            {
                if (draw >= s.Reed * (.20f + .54f * patch)) return PlantKind.Count;
                if (patch > .72f && water.Depth == 0 && bed.SoilCm >= 8 && bed.Salt < .19f &&
                    bed.HeatC <= 27 && s.Moisture >= .72f && s.Lane > 3 && bed.Sun >= .35f)
                {
                    high = .92f + .65f * lee;
                    return PlantKind.Willow;
                }
                bool reeds = s.Moisture > .72f && water.Flow.Length < .32f && bed.SoilCm >= 3;
                high = (reeds ? 1.10f : .43f) * (.77f + .66f * patch) * (.78f + .22f * rest);
                shoots = patch > .62f ? 3 : 2;
                return reeds ? PlantKind.Reed : PlantKind.Rush;
            }
            if (water.Depth > 0) return PlantKind.Count;
            if (bed.Salt >= .13f)
            {
                // Bluff thrift tolerates poor, salty sand. In warmer,
                // deeper pockets the tall saltberry shades it out.
                if (bed.Salt > .96f || s.Moisture > .65f || bed.Sun < .47f ||
                    draw >= share * (.10f + .56f * s.Dune)) return PlantKind.Count;
                if (bed.SoilCm >= 5 && bed.Salt <= .94f && s.Moisture >= .13f &&
                    s.Moisture <= .63f && (bed.HeatC > 27 || s.Sand < .25f))
                {
                    high = .32f + .53f * lee + .11f * patch;
                    return PlantKind.Berry;
                }
                if (bed.HeatC > 27 || s.Sand < .14f && bed.Rubble < .1f) return PlantKind.Count;
                high = .14f + .08f * patch;
                shoots = 2 + (int)(patch * 3);
                return PlantKind.Thrift;
            }
            if (s.Sand > .45f) return PlantKind.Count;
            if (shade > .05f)
            {
                float canopy = share * (.19f + .86f * shade) * (.30f + .70f * rain);
                if (draw >= canopy) return PlantKind.Count;
                if (warm * rain * lee > .36f && bed.SoilCm > 19 && patch > .53f)
                {
                    high = .56f + .95f * rain * lee;
                    return bed.Light > .37f ? PlantKind.Broadleaf : PlantKind.Laurel;
                }
                if (rain < .21f || shade < .28f)
                {
                    high = .43f + .45f * patch;
                    return PlantKind.Bracken;
                }
                if (patch < .36f || bed.SoilCm < 5)
                {
                    high = .15f + .08f * lee;
                    shoots = 3;
                    return warm > .55f ? PlantKind.Periwinkle : PlantKind.Sorrel;
                }
                high = .37f + .38f * rain * lee;
                shoots = shade > .62f && rain > .57f ? 2 : 1;
                return lee > .5f ? PlantKind.Buckler : PlantKind.Fern;
            }
            // Grazing and traffic cut back the taller plants. On fertile
            // verges the last unmown strip carries docks and nettles.
            if (s.Lane < Shoulder && s.Lane > 1.8f && draw < .24f * verge)
            {
                if (s.Lane > 2.1f && water.Fertility > .43f && rain > .38f)
                {
                    high = .34f + .33f * rain;
                    return rain > .69f ? PlantKind.Dock : PlantKind.Nettle;
                }
                high = .14f + .11f * patch;
                shoots = 2;
                return PlantKind.Dandelion;
            }
            if (bed.SoilCm < 5 || s.Moisture > .7f || draw >= share * (.03f + .12f * bed.Rubble))
                return PlantKind.Count;
            high = .36f + .55f * lee * rest;
            return PlantKind.Berry;
        }

        // The weathered top of a bed breaks off in groups. Loose pieces
        // collect lower on the same bank, away from the trampled shoulder.
        internal static bool Ravel(in CoverSpot s) =>
            s.Room > .8f && s.Depth <= 0 && s.Lane > 2.8f && s.Wear < .12f &&
            s.Grain == 0 && s.Sand < .16f && s.Bed.SoilCm < 20;

        // A bare face sheds chips, a thick soil buries them. Keep the
        // actual grade and the mapped foot of a scree slope in the test.
        internal static float Gravel(in CoverSpot s, float grade)
        {
            float exposed = Max(s.Bed.Rubble, Rules.Ease((25 - s.Bed.SoilCm) / 23));
            if (s.Lane < 2.4f)
            {
                float margin = Rules.Ease((s.Lane - RunPlan.AxleHalf - .22f) * 2.6f);
                float wash = Rules.Ease((grade - .06f) * 3) * s.Moisture;
                return .01f + margin * (.04f + .11f * exposed + .23f * wash + .08f * s.Wear);
            }
            return .008f + exposed * (.16f + .17f * Rules.Ease((grade - .23f) * 3));
        }
    }
}
