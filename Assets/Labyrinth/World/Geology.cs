using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.Terrain;

namespace Labyrinth.World
{
    // Only the creation worker measures these fields. In particular, mounting a
    // legacy chart never guesses a receiver from the already incised channel.
    internal static class Geology
    {
        internal static LayerMap<LandCell> Measure(Terrain land, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return land.Survey ?? throw new InvalidOperationException("Missing unoccupied survey");
        }

        internal static LayerMap<LandCell> Finish(Terrain land, LandCell[] map, CancellationToken token)
        {
            Earth[] cells = land.Cells;
            float rain = land.Climate.RainMm / 300;
            float pole = MathF.Sin(land.Climate.Latitude), up = MathF.Cos(land.Climate.Latitude);
            var morning = new Point(0.8660254f, -0.5f * pole);
            var afternoon = new Point(-morning.X, morning.Z);
            var noon = new Point(0, -pole);
            var distance = CoastDistance(cells);
            for (int i = 0; i < Length; i++)
            {
                if ((i & 2047) == 0) token.ThrowIfCancellationRequested();
                ref Earth e = ref cells[i];
                ref LandCell m = ref map[i];
                m.BedCm = e.Bed;
                m.WaterCm = e.Stage;
                m.Catchment = e.Catchment;
                m.Vx = e.Vx;
                m.Vz = e.Vz;
                m.Resistance = e.Resistance;
                bool sea = e.Catchment == 0;
                var p = At(i);
                float elevation = e.Height - Harbor.Sea;
                float grade = 0;
                Point rise = default;
                if (Inside(p))
                {
                    for (int k = 0; k < Adjacent.Length; k++)
                    {
                        int dz = Math.Abs(cells[i + Adjacent[k]].Bed - e.Bed);
                        grade = MathF.Max(grade, dz * (k < 4 ? 1f : 0.70710678f) / (100 * Step));
                    }
                    if (!e.Wet)
                        rise = new Point(cells[i+1].Height - cells[i-1].Height,
                                         cells[i+Size].Height - cells[i-Size].Height) * (0.5f / Step);
                }
                m.Grade = (ushort)Round(grade * 1000);
                float level = MathF.Max(e.Stage, e.Bed) * 0.01f;
                float shade = Horizon(cells, p, -land.Wind, level);
                float exposure = Saturate(0.84f + rise.Dot(land.Wind) * 0.34f - 2.45f * shade);
                float direct = Beam(cells, p, level, rise, morning, 0.5f * up) +
                               Beam(cells, p, level, rise, noon, up) * 2 +
                               Beam(cells, p, level, rise, afternoon, 0.5f * up);
                float sun = Saturate(0.17f + 0.83f * direct / (3 * MathF.Sqrt(1 + rise.Squared)));
                m.Sun = Fraction(sun);
                m.Temperature10 = (short)Round(10 * (land.Climate.HeatC - (level - Harbor.Sea) * 0.0065f +
                                                     (sun - 0.75f) * 2.4f - exposure * 0.8f));
                if (sea)
                {
                    m.Salt = m.Flood = m.Moisture = e.Flood = e.Moisture = 255;
                    // In a bay the wind has only the open-water fetch to rebuild.
                    if (elevation > -16)
                    {
                        float fetch = Fetch(cells, i, land.Wind, out int shores);
                        if (shores >= 4) m.Form |= Landform.Bay;
                        exposure *= 0.43f + 0.57f * fetch;
                    }
                    m.Wind = e.Exposure = Fraction(exposure);
                    // A shallow protected mudflat can anchor tidal plants.
                    if (elevation > -1.2f && grade < 0.3f)
                    {
                        m.SoilCm = (ushort)Round(52 * (1 - grade / 0.3f) * (1 - exposure * 0.65f));
                        m.Rock = Lithology.Sediment;
                    }
                    continue;
                }

                float spray = Saturate(1 - distance[i] / 48f) * Saturate(1 - elevation / 12);
                m.Salt = Fraction(e.Wet ? 0 : spray * spray * (0.37f + 0.63f * exposure));
                m.Wind = e.Exposure = Fraction(exposure);
                if (e.Bed - e.Rock >= 5 && grade < 0.4f && (m.Form & Landform.Vent) == 0) m.Rock = Lithology.Alluvium;
                if (!e.Wet && distance[i] <= 12)
                {
                    float fetch = Fetch(cells, i, land.Wind, out int shores);
                    if (shores <= 3) m.Form |= Landform.Headland;
                    if (elevation < 1.55f && grade < 0.29f && fetch < 0.68f &&
                        (e.Resistance < 165 || e.Bed > e.Rock))
                    {
                        m.Form |= Landform.Beach;
                        m.Rock = Lithology.Sediment;
                    }
                }
                Relief(cells, i, ref m);
                Soil(cells, i, ref m, rain, grade, exposure, sun);
            }
            return new LayerMap<LandCell>(map, RockSites.Fit(land, map, token));
        }

        // Two-pass chamfer distance, metres to the nearest connected salt
        // water. Cap at the maximum spray reach, beyond which salinity is zero.
        static byte[] CoastDistance(Earth[] cells)
        {
            var d = new byte[Length];
            for (int i = 0; i < Length; i++)
            {
                if (cells[i].Catchment == 0) continue;
                d[i] = (byte)Math.Min(48, Math.Min(4 + Math.Min(d[i-1], d[i-Size]),
                                                   6 + Math.Min(d[i-Size-1], d[i-Size+1])));
            }
            for (int i = Length - 1; i >= 0; i--)
            {
                if (d[i] == 0) continue;
                d[i] = (byte)Math.Min(d[i], Math.Min(4 + Math.Min(d[i+1], d[i+Size]),
                                                      6 + Math.Min(d[i+Size-1], d[i+Size+1])));
            }
            return d;
        }

        static float Horizon(Earth[] cells, Point p, Point direction, float level)
        {
            float horizon = 0;
            for (int m = Step; m <= 96; m *= 2)
            {
                Point q = p + direction * m;
                if (!Inside(q)) break;
                ref Earth e = ref cells[Index(q)];
                horizon = MathF.Max(horizon, (MathF.Max(e.Bed, e.Stage) * 0.01f - level) / m);
            }
            return horizon;
        }

        // Three representative hour angles. Project sunlight onto the local
        // slope and reject rays hidden by terrain. Diffuse sky remains.
        static float Beam(Earth[] cells, Point p, float level, Point rise, Point direction, float up)
        {
            float cosine = up - direction.Dot(rise);
            if (cosine <= 0 || up <= Horizon(cells, p, direction, level)) return 0;
            return cosine;
        }

        static float Fetch(Earth[] cells, int i, Point wind, out int shores)
        {
            float open = 0, total = 0;
            shores = 0;
            foreach (int step in Adjacent)
            {
                var axis = (At(i + step) - At(i)).Unit;
                float weight = 0.25f + MathF.Max(0, -wind.Dot(axis));
                int reach = 0;
                for (int m = 1; m <= 12; m++)
                {
                    int n = i + m * step;
                    if ((uint)n >= Length || Math.Abs(n % Size - i % Size) > 12) { reach = 12; break; }
                    if (cells[n].Catchment != 0) break;
                    reach++;
                }
                int far = i + 10 * step;
                if ((uint)far < Length && Math.Abs(far % Size - i % Size) <= 10 && cells[far].Catchment != 0)
                    shores++;
                open += weight * reach;
                total += weight * 12;
            }
            return open / total;
        }

        // Compare opposite valley walls or ridge flanks. High absolute altitude
        // alone cannot distinguish a summit, a shelf or a deep cut.
        static void Relief(Earth[] cells, int i, ref LandCell m)
        {
            int h = m.BedCm, above = h - Tide;
            int flank = 0, channel = 0, relief = 0, range = 0;
            foreach (int step in Adjacent)
            {
                int a = i + 5 * step, b = i - 5 * step;
                if ((uint)a >= Length || (uint)b >= Length ||
                    Math.Abs(a % Size - i % Size) > 5 || Math.Abs(b % Size - i % Size) > 5) continue;
                int l = cells[a].Bed, r = cells[b].Bed;
                flank = Math.Max(flank, h - Math.Max(l, r));
                channel = Math.Max(channel, Math.Min(l, r) - h);
                range = Math.Max(range, Math.Abs(l - h));
                int far = i + 14 * step;
                if ((uint)far < Length && Math.Abs(far % Size - i % Size) <= 14)
                    relief = Math.Max(relief, h - Math.Max(cells[far].Bed, Tide));
            }
            if (m.Catchment >= 12 && channel > 105)
            {
                m.Form |= Landform.Valley;
                if (channel > 290) m.Form |= Landform.Ravine;
                if (channel > 580 && m.Catchment >= 48) m.Form |= Landform.Canyon;
            }
            if (cells[i].Wet) return;
            foreach (int step in Drainage.Edges)
            {
                int drop = h - cells[i + step].Bed;
                if (drop >= (Math.Abs(step) == Size+1 ? 425 : 300)) m.Form |= Landform.Cliff;
            }
            if (flank >= 170) m.Form |= Landform.Ridge;
            if (above >= 3400 && relief >= 960) m.Form |= Landform.Mountain;
            else if (above >= 700 && relief >= 410 && flank >= 80) m.Form |= Landform.Hill;
            if (above >= 950 && range <= 205 && relief >= 340 && m.Grade <= 120)
                m.Form |= Landform.Plateau;
        }

        static void Soil(Earth[] cells, int i, ref LandCell m, float rain, float grade, float exposure, float sun)
        {
            ref Earth e = ref cells[i];
            float water = 0;
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            {
                ref Earth near = ref cells[i + z * Size + x];
                if (!near.Wet) continue;
                float head = MathF.Max(0, e.Height - near.Stage * 0.01f);
                water = MathF.Max(water, 1 / (1 + head * 0.85f + 0.35f * (x*x + z*z)));
            }
            // Converging soil water reaches the surface before a continuous
            // channel forms. Keep the seasonal signal upstream of open water.
            float seep = Saturate((e.Catchment - 8) / 56f) * Saturate(rain * 1.5f);
            water = MathF.Max(water, seep);
            float fines = Saturate(MathF.Sqrt(e.Catchment) * 0.07f);
            float deposit = Rules.Clamp((e.Bed - e.Rock) * 0.01f, -0.6f, 0.6f);
            float retention = 0.81f - 0.51f * e.Resistance / 255 + 0.46f * fines - 0.88f * grade;
            if (m.Rock == Lithology.Sediment) retention *= 0.46f;
            float soil = Rules.Clamp(retention + deposit, 0, 1.6f);
            m.SoilCm = (ushort)Round(100 * soil);
            float wet = Saturate(0.15f + rain * 0.66f + water * 0.44f + fines * 0.23f +
                0.16f * soil - grade * 0.26f - exposure * 0.1f - sun * 0.125f);
            float flood = Saturate(water * 0.8f + fines * 0.16f + rain * 0.08f - grade * 0.2f);
            float fertility = Saturate(0.64f + soil * 0.28f + fines * 0.2f - grade * 0.55f -
                e.Resistance * 0.001f - flood * 0.44f - MathF.Abs(wet - 0.58f) * 0.34f - m.Salt * 0.0012f);
            float cover = wet * 0.65f + fertility * 0.61f + (soil - 0.42f) * 0.33f -
                exposure * 0.24f - grade * 0.3f - flood * 0.27f;
            m.Moisture = e.Moisture = Fraction(e.Wet ? 1 : wet);
            m.Fertility = e.Fertility = Fraction(e.Wet ? 0 : fertility);
            m.Flood = e.Flood = Fraction(e.Wet ? 1 : flood);
            e.Cover = Fraction(e.Wet ? 0 : cover);
            if (!e.Wet && grade < 0.17f && wet >= 0.63f && flood > 0.36f && (m.Form & Landform.Beach) == 0)
                m.Form |= Landform.Marsh;
        }
    }
}
