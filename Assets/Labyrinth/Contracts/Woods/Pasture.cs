using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class Woods
    {
        // A high shoulder loses soil in the prevailing wind. In a hollow
        // there is more shelter, but pressure from grazing and hooves can
        // still hold open a drinking place or the far end of a trail.
        static int Pressure(in LandCell ground, in PlantCell growth, in AnimalCell wild,
                            in TownCell town, int reliefCm)
        {
            int cleared = Math.Max(town.Clearing, Math.Max(town.Cultivation, town.Traffic));
            int grazed = wild.Grazers * (300 - growth.Canopy / 2) / 512;
            int worn = Math.Max(cleared, Math.Min(255, grazed + 3 * wild.Trail));

            int hollow = Math.Min(Dale, Math.Max(0, -reliefCm) / 3);
            int lee = hollow * (255 - ground.Wind) * Math.Min(60, (int)ground.SoilCm) / (255 * 60);
            return Math.Min(255, worn + Bare(ground, reliefCm) - lee);
        }

        static int Bare(in LandCell ground, int reliefCm) =>
            Math.Max(0, reliefCm - 120) * Math.Max(0, ground.Wind - 120) / 900 + Math.Max(0, 24 - ground.SoilCm) * 5;

        // Issued charts retain their historical route and flock estimate.
        // How hard old flocks and the wind keep each square of the survey
        // open, up to 255, and below zero how much a hollow helps the trees.
        // The flocks walked the way inland and lay on its high windy shoulders,
        // away from the flies. From there they grazed as far as slope and wind
        // let them, on every side. They kept out of the dips, where wet ground
        // rots a hoof. What is bitten off in the wind does not come back. In
        // the lee the seedlings outgrew them, and the wood closed over the way.
        // Per cent of the way that was grazed, how far from it in decimetres of
        // level walking, and over how many of those the wood thins out.
        const int Grazed = 36, Reach = 1300, Edge = 60, Dale = 100;
        // Wind that keeps grazed ground open and water that makes it a bog, in
        // the units of the survey.
        const int Windy = 200, Boggy = 180;
        static short[] Pasture(IslandAtlas atlas, IReadOnlyList<int> way, int sea)
        {
            var land = atlas.Land;
            var groundLevel = new Relief(i => Math.Max((int)land[i].BedCm, sea));
            if (atlas.RegionalFlora)
            {
                var browse = new short[SurveyGrid.Count];
                var wildlife = atlas.Wildlife.Map;
                for (int i = 0; i < browse.Length; i++)
                {
                    var ground = land[i];
                    if (ground.BedCm <= sea || ground.WaterCm > ground.BedCm) continue;
                    browse[i] = (short)Pressure(ground, atlas.Regrowth[i], wildlife[i], atlas.Town[i], groundLevel[i, 12]);
                }
                return browse;
            }
            // The old way inland, and how high each part of it lies above the
            // rest of it nearby. A fresh wind is worth a metre of height.
            var trodden = new bool[SurveyGrid.Count];
            foreach (int i in way) trodden[i] = true;
            var crest = new Relief(i => land[i].BedCm, trodden);
            int Airy(int i) => crest[i, 24] + groundLevel[i, 24] * 3 / 5 + (land[i].Wind - 150) * 2;
            // There were only so many mouths. They took the airiest parts first.
            var airs = new List<int>(way.Count);
            foreach (int i in way) airs.Add(Airy(i));
            airs.Sort();
            int least = airs.Count == 0 ? 0 : airs[(airs.Count - 1) * (100 - Grazed) / 100];

            // Walking effort, a decimetre of level ground to the unit, in
            // buckets by the metre. A flock was in no hurry to leave a rise
            // and never stopped in a hollow.
            const int Limit = Reach / 10 + 1;
            var effort = new int[SurveyGrid.Count];
            var open = new List<int>[Limit + 8];
            for (int k = 0; k < open.Length; k++) open[k] = new List<int>();
            for (int i = 0; i < effort.Length; i++)
            {
                effort[i] = int.MaxValue;
                if (!trodden[i]) continue;
                int late = Math.Max(0, (least - Airy(i)) * 20);
                if (late >= Limit * 10) continue;
                effort[i] = late;
                open[late / 10].Add(i);
            }
            for (int metre = 0; metre < Limit; metre++)
            for (int n = 0; n < open[metre].Count; n++)
            {
                int i = open[metre][n], x = i % Side, z = i / Side;
                if (effort[i] / 10 != metre) continue;
                for (int k = 0; k < 8; k++)
                {
                    int u = x + (k < 3 ? -1 : k < 5 ? 0 : 1), v = z + (k == 0 || k == 3 || k == 5 ? -1 : k == 1 || k == 6 ? 0 : 1);
                    if ((uint)u >= Side || (uint)v >= Side) continue;
                    int j = v * Side + u;
                    if (land[j].WaterCm > land[j].BedCm) continue;
                    // A slope of one in three costs twice the steps. So does
                    // a dip a metre below the way, and the scrub that thrives
                    // where a third of the wind is gone.
                    int rough = 100 + land[j].Grade / 3 + Math.Max(0, Windy - land[j].Wind) * 3 / 2
                        + Math.Max(0, -crest[j, 24]) + Math.Max(0, land[j].Moisture - Boggy);
                    int step = effort[i] + (u == x || v == z ? 40 : 57) * rough / 100;
                    if (step >= effort[j] || step / 10 >= open.Length) continue;
                    effort[j] = step;
                    open[step / 10].Add(j);
                }
            }

            var kept = new short[SurveyGrid.Count];
            for (int i = 0; i < kept.Length; i++)
            {
                var c = land[i];
                if (c.WaterCm > c.BedCm) continue;
                int grazed = effort[i] == int.MaxValue ? 0 : (Reach - effort[i]) * 100 / Edge;
                // A knoll in the wind sheds its soil and prunes what grows there.
                int worn = Math.Max(0, grazed) + Bare(c, groundLevel[i, 12]);
                // Out of the wind, where soil and water gather, the roof closes.
                kept[i] = (short)(worn > 0 ? Math.Min(255, worn) : -Math.Min(Dale, Math.Max(0, -crest[i, 24]) / 3));
            }
            return kept;
        }

        // How far a square of the survey stands above those around it, in cm.
        sealed class Relief
        {
            readonly Func<int, int> height;
            readonly long[] sums, counts;
            // Both distances sample the same heights. Only the path
            // excludes cells, so only it needs a separate count.
            public Relief(Func<int, int> height, bool[] counted = null)
            {
                this.height = height;
                sums = new long[(Side + 1) * (Side + 1)];
                if (counted != null) counts = new long[sums.Length];
                for (int z = 0; z < Side; z++)
                {
                    long row = 0, some = 0;
                    for (int x = 0; x < Side; x++)
                    {
                        int i = z * Side + x, at = (z + 1) * (Side + 1) + x + 1;
                        if (counted == null || counted[i]) { row += height(i); some++; }
                        sums[at] = sums[at - Side - 1] + row;
                        if (counts != null) counts[at] = counts[at - Side - 1] + some;
                    }
                }
            }
            public int this[int i, int reach]
            {
                get
                {
                    int x = i % Side, z = i / Side;
                    int x0 = Math.Max(0, x - reach), x1 = Math.Min(Side, x + reach + 1);
                    int z0 = Math.Max(0, z - reach) * (Side + 1), z1 = Math.Min(Side, z + reach + 1) * (Side + 1);
                    long Box(long[] all) => all[z1 + x1] - all[z0 + x1] - all[z1 + x0] + all[z0 + x0];
                    long n = counts == null ? (x1 - x0) * ((z1 - z0) / (Side + 1)) : Math.Max(1, Box(counts));
                    return height(i) - (int)(Box(sums) / n);
                }
            }
        }
    }
}
