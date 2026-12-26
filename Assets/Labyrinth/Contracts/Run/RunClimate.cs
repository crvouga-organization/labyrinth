using System;

namespace Labyrinth.Contracts
{
    // Read the same unoccupied ground, damaged masonry and surviving households
    // as the survey. One immutable tally per mounted page, before the first
    // expedition. No weather, positions or player actions are sampled live.
    internal sealed class RunClimate
    {
        internal readonly int Vents, Shallows, Houses, Inns;
        readonly int rock, wet, fertile, cover, flood, roots, fracture, people, shortage, cargo;
        const int Full = 128, Draws = 1 << 20;
        internal const int Rolls = (int)Theme.Count * Full * Draws;

        internal RunClimate(IIsland island)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            int land = 0, walls = 0;
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                var cell = atlas.Land[i];
                if ((cell.Form & Landform.Sea) != 0) continue;
                land++;
                wet += cell.Moisture;
                fertile += cell.Fertility;
                flood += cell.Flood;
                cover += atlas.Regrowth[i].Cover;
                if ((cell.Form & Landform.Channel) != 0 && cell.WaterCm > (Harbor.Sea + .06f) * 100 &&
                    cell.WaterCm > cell.BedCm && cell.Depth <= IslandRules.IceDepth) Shallows++;
                if (cell.BedCm > Harbor.Sea * 100 && cell.WaterCm <= cell.BedCm &&
                    (cell.Rock == Lithology.Basalt || cell.Rock == Lithology.Tuff))
                {
                    if ((cell.Form & Landform.Vent) != 0) Vents++;
                    if (cell.SoilCm < 10) rock++;
                }
                if (atlas.Ancients[i].WallCm == 0) continue;
                walls++;
                roots += atlas.Ruins[i].Roots;
                fracture += atlas.Ruins[i].Fracture;
            }
            land = Math.Max(1, land); walls = Math.Max(1, walls);
            wet /= land; fertile /= land; flood /= land; cover /= land;
            roots /= walls; fracture /= walls;
            cargo = island.Port.Stock;
            if (island.Port.Abandoned || !(island is ISettlement town)) return;
            foreach (var house in town.Homes)
            {
                if (house.Residents == 0) continue;
                Houses++;
                people += house.Residents;
                if (house.Shortfall != 0) shortage++;
                if (house.Work == Trade.Inn) Inns++;
            }
        }

        // Relative chances, not a forecast of degrees below freezing or days
        // of rain. HeatC is the island's normal. A severe winter can take up
        // to 15 C off it. Only the shallows can carry ice in the water model.
        internal int Weight(Theme theme, Climate climate)
        {
            int heat = (int)MathF.Round(climate.HeatC * 10);
            int rain = (int)MathF.Round(climate.RainMm);
            int weight = theme switch
            {
                Theme.Plague => Houses == 0 ? 0 : people + 4 * shortage + wet / 4 + (heat - 120) / 3,
                Theme.Haunted => 12 + fracture / 3 + (Houses == 0 ? 48 : 0),
                Theme.Overgrown => cover == 0 ? 0 : (2 * cover + 2 * fertile + 3 * roots) / 4 - 64,
                Theme.Pirates => 24 + 2 * cargo + (Houses == 0 ? 80 : 0),
                Theme.Flooded => Shallows == 0 || rain == 0 ? 0 : rain / 4 + flood + wet / 4 - 28,
                Theme.Frozen => Shallows == 0 ? 0 : 4 * (150 - heat),
                Theme.Ashen => Vents == 0 ? 0 : 32 + Vents + rock / 16,
                Theme.Masked => Inns == 0 ? 0 : 24 + 4 * (Houses - shortage) + cargo,
                _ => throw new ArgumentOutOfRangeException(nameof(theme))
            };
            return Math.Max(0, Math.Min(Full, weight));
        }

        // The low bits are the old card. Keep its share of 128 tickets and
        // redistribute the unused tickets in proportion to local evidence.
        // Both decisions use spare bits of that one draw, never a retry.
        internal Theme Choose(Climate climate, int roll)
        {
            var first = (Theme)(roll % (int)Theme.Count);
            roll /= (int)Theme.Count;
            if (roll % Full < Weight(first, climate)) return first;
            int total = 0;
            for (Theme t = 0; t < Theme.Count; t++) total += Weight(t, climate);
            // Keep the position within the range as the survey changes.
            // One extra vent should move only nearby boundaries.
            int remaining = (roll / Full) * total / Draws;
            for (Theme t = 0; t < Theme.Count; t++)
                if ((remaining -= Weight(t, climate)) < 0) return t;
            throw new InvalidOperationException("Unassigned theme ticket");
        }
    }
}
