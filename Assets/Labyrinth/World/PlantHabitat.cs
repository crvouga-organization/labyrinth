using System;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Root conditions on a single survey node. Only the later cohort sees
    // impounded water, retained moisture and shadow from damaged works.
    internal readonly struct PlantHabitat
    {
        internal readonly float Soil, Fertility, Moisture, Salt, Elevation, Temperature, Slope, Depth, Wind;
        internal readonly Rooting Ground;
        internal readonly byte Sun;
        internal readonly bool TidalMud;

        // A dry sounding can meet flooded neighbours. Reuse the exact bank
        // test after rotation into the harbour frame, including high tide
        // where interpolation can put a dry foot micrometres under water.
        internal static PlantHabitat Measure(LayerMap<LandCell> land, LayerMap<RuinCell> ruins,
                                              int i, bool stone = false)
        {
            bool Wet(int j) => land[j].Depth > 0 || ruins != null && ruins[j].FloodCm > 0;
            const int side = SurveyGrid.Side;
            bool bank = !Wet(i) && (i % side > 0 && Wet(i - 1) || i % side < side - 1 && Wet(i + 1) ||
                        i >= side && Wet(i - side) || i < SurveyGrid.Count - side && Wet(i + side));
            return new PlantHabitat(land[i], ruins == null ? default : ruins[i], bank, stone);
        }

        PlantHabitat(in LandCell land, in RuinCell ruin, bool bank, bool stone)
        {
            Soil = land.SoilCm * .01f;
            Fertility = land.Fertility / 255f;
            Moisture = Scalar.Max(land.Moisture, ruin.Damp) / 255f;
            Salt = land.Salt / 255f;
            Elevation = land.Height - Harbor.Sea;
            Temperature = land.Temperature10 * .1f;
            Depth = Scalar.Max(land.Depth, ruin.FloodCm * .01f);
            Slope = land.Slope;
            Wind = land.Wind / 255f;
            Sun = (byte)((land.Sun * (255 - ruin.Shade) + 127) / 255);

            bool sea = (land.Form & Landform.Sea) != 0;
            bool marsh = (land.Form & Landform.Marsh) != 0;
            bool fine = land.Rock == Lithology.Sediment || land.Rock == Lithology.Alluvium;
            bool running = land.Vx != 0 || land.Vz != 0 || (land.Form & Landform.Channel) != 0;
            bool tide = land.WaterCm == Terrain.Tide && land.Depth > 0;
            TidalMud = !running && Soil > 0 && Salt > 0 && (fine || marsh) &&
                       (tide && sea || Depth == 0 && Elevation >= 0 && Elevation <= 1.2f &&
                        (marsh || bank) && land.Flood > 0);

            Ground = land.SoilCm > 0 ? Rooting.Soil : Rooting.None;
            if (bank || TidalMud) Ground |= Rooting.Bank;
            if (marsh) Ground |= Rooting.Marsh;
            if (sea) Ground |= Rooting.Sea;
            if ((land.Form & Landform.Beach) != 0) Ground |= Rooting.Sand;
            if (stone || (land.Form & (Landform.Cliff | Landform.Talus)) != 0 ||
                (!fine && land.SoilCm <= 6)) Ground |= Rooting.Rock;
            if (ruin.WallCm != 0 || ruin.Debris != 0) Ground |= Rooting.Masonry;
            if (Depth > 0 && !sea)
            {
                if (running) Ground |= Rooting.Stream;
                else if (!tide && ((land.Form & (Landform.Lake | Landform.Pond | Landform.Marsh)) != 0 ||
                         ruin.FloodCm > 0)) Ground |= Rooting.StillWater;
            }
        }

        internal bool Fits(in PlantSpecies plant, byte light, Rooting extra = Rooting.None)
        {
            if ((plant.Support & (Ground | extra)) == 0 || !plant.Depth.Allows(Depth) ||
                !plant.Moisture.Allows(Moisture) || !plant.Light.Allows(light / 255f) ||
                !plant.Salt.Allows(Salt) || !plant.Temperature.Allows(Temperature) ||
                !plant.Soil.Allows(Soil) || !plant.Fertility.Allows(Fertility) ||
                !plant.Slope.Allows(Slope) || !plant.Elevation.Allows(Elevation)) return false;

            switch (plant.Form)
            {
                case GrowthForm.Mangrove: return TidalMud;
                case GrowthForm.Lily: return (Ground & Rooting.StillWater) != 0 && Salt <= .03f;
                case GrowthForm.Moss:
                    return (plant.Support & Ground & (Rooting.Rock | Rooting.Masonry)) != 0 &&
                           Moisture >= .5f && light <= 127;
                default: return true;
            }
        }
    }
}
