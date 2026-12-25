using System;

namespace Labyrinth.Contracts
{
    public sealed partial class Woods
    {
        // The last cohort comes from the standing inventory. Seed rain,
        // aggregated over a 4 m square, falls to zero at each species'
        // dispersal limit. A tree lost to the saw or the river cannot
        // contribute. The array is temporary, never a frame-time query.
        sealed class Nursery
        {
            const int Pitch = SurveyGrid.Step * 100;
            const int Corner = 283; // cm from centre to the farthest possible root
            readonly byte[] pressure = new byte[SurveyGrid.Count * Inland];
            readonly IslandAtlas atlas;
            readonly PlantSpecies[] species = new PlantSpecies[Inland + 1];

            internal Nursery(IslandAtlas atlas)
            {
                this.atlas = atlas;
                for (int k = 1; k <= Inland; k++) species[k] = FieldGuide.Plant(k);
            }

            internal void Scatter(int x, int z, int id)
            {
                // Mangroves belong only to measured tidal flats.
                if (id == 0 || id > Inland) return;
                int radius = (int)(species[id].Dispersal * 100) - Corner;
                int x0 = Math.Max(0, (x - radius + Pitch - 1) / Pitch), x1 = Math.Min(Side - 1, (x + radius) / Pitch);
                int z0 = Math.Max(0, (z - radius + Pitch - 1) / Pitch), z1 = Math.Min(Side - 1, (z + radius) / Pitch);
                int reach = radius * radius;
                for (int v = z0; v <= z1; v++)
                for (int u = x0; u <= x1; u++)
                {
                    int dx = x - u * Pitch, dz = z - v * Pitch;
                    int room = reach - (dx * dx + dz * dz);
                    if (room <= 0) continue;
                    int share = (int)(room * 100L / reach);
                    int slot = (v * Side + u) * Inland + id - 1;
                    pressure[slot] = (byte)Math.Min(255, pressure[slot] + share * share / 160);
                }
            }

            // A seed must be able to establish here. The mean resource
            // shortfall and competition from nearby seedlings then decide
            // who wins the gap. A dense stand can cross poor but viable
            // ground. It cannot cross a salt or inundation limit.
            internal (byte Species, byte Stress, byte Rain) Recruit(int i)
            {
                var bed = PlantHabitat.Measure(atlas.Land, atlas.Ruins, i);
                var soil = atlas.Land[i];
                int best = int.MinValue;
                (byte, byte, byte) winner = default;
                for (int k = 1; k <= Inland; k++)
                {
                    byte rain = pressure[i * Inland + k - 1];
                    if (rain == 0) continue;
                    ref readonly var plant = ref species[k];
                    bool under = (plant.Support & Rooting.Litter) != 0 && plant.Light.Max < 1;
                    byte light = under ? atlas.Regrowth[i].Light : bed.Sun;
                    if (!bed.Fits(plant, light) || !bed.Reproduces(plant)) continue;
                    int stress = Math.Abs(soil.Temperature10 - (Habits[k].Cool + Habits[k].Warm) * 5) / 5 +
                                 Math.Abs(2 * Math.Max(soil.Moisture, atlas.Ruins[i].Damp) -
                                          Niches[k].WetSum) / 6 +
                                 Math.Max(0, (int)(plant.Height * 3) - soil.SoilCm) / 2 +
                                 Math.Max(0, soil.Wind - 175) / 4;
                    int rank = rain - stress * 2;
                    if (rank <= best) continue;
                    best = rank;
                    winner = ((byte)k, (byte)stress, rain);
                }
                return winner;
            }
        }
    }
}
