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

            // The compiler has already sized these trees, checked their
            // crowns against the lamp and put wildlife on their branches.
            // Look up the measured crown in geographic cell order. The
            // surviving stems in a chart can arrive in any order.
            internal Trunk Retained(in Stem stem)
            {
                int cell = (int)(stem.Identity >> 8);
                var sites = atlas.Regrowth.Sites;
                int lo = 0, hi = sites.Count;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (sites[mid].Cell < cell) lo = mid + 1;
                    else hi = mid;
                }
                if (lo == sites.Count) throw new InvalidOperationException("Missing tree inventory");
                var site = sites[lo];
                if (site.Cell != cell || site.Kind != Feature.Tree || site.Subtype != (byte)stem.Identity ||
                    site.Height != stem.Height)
                    throw new InvalidOperationException("Changed tree inventory");
                ulong draw = Rules.Stream(stem.Identity, 0x5354414eUL);
                return new Trunk(stem.At, site.Height, PlantSupport.TrunkRadius(site), site.Radius,
                    Habits[site.Subtype].Kind, site.Subtype, (byte)(draw >> 24), (byte)(draw >> 32),
                    0, false, true);
            }

            // How much of its adult stature a tree reaches in thousandths.
            // Exposed ridges prune the leaders progressively. Grazing and
            // hardship hold down both generations, even in a sheltered dip.
            internal static int Vigour(int exposure, int hardship, int pressure)
            {
                int wind = Math.Max(0, exposure - 180);
                return Math.Min(1000, 1030 - Math.Max(0, exposure - 120) * 2 - wind * wind / 27 -
                                2 * hardship - pressure / 2);
            }

            internal void Scatter(int x, int z, in Stem stem)
            {
                // Mangroves belong only to measured tidal flats.
                int id = (byte)stem.Identity;
                if (id == 0 || id > Inland) return;
                // Use the same fraction of adult height as the survey's
                // seed and fruit yields. A tree cropped by the wind casts
                // a smaller crop. Older charts used a uniform 100 percent.
                ref readonly var parent = ref species[id];
                int yield = Math.Max(parent.Seeds, parent.Fruit);
                int crop = atlas.StandHistory ? (65 + yield / 3) * (int)Math.Round(stem.Height * 100d) /
                    Niches[id].HeightCm : 100;
                int radius = (int)(parent.Dispersal * 100) - Corner;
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
                    pressure[slot] = (byte)Math.Min(255, pressure[slot] + crop * share * share / 16000);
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
                    // Deep shade suppresses even a pioneer waiting for a
                    // gap. On the strand loose sand must support the roots.
                    if (atlas.StandHistory && (2 * atlas.Regrowth[i].Light < Niches[k].Sun ||
                        (soil.Form & Landform.Beach) != 0 && (plant.Support & Rooting.Sand) == 0)) continue;
                    bool under = (plant.Support & Rooting.Litter) != 0 && plant.Light.Max < 1;
                    byte light = under ? atlas.Regrowth[i].Light : bed.Sun;
                    if (!bed.Fits(plant, light) || !bed.Reproduces(plant, atlas.StandHistory)) continue;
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
