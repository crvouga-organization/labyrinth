using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class Woods
    {
        // How hard old flocks and the wind keep each square of the survey
        // open, up to 255, and below zero how much a hollow helps the trees.
        // The flocks walked the way inland, spread from
        // there as far as the slope let them, and lay on the high dry ground
        // at night. Woods closed again in the hollows they passed through.
        static short[] Pasture(IslandAtlas atlas, IReadOnlyList<int> way, int sea)
        {
            var land = atlas.Land;
            var close = new Relief(12, i => Math.Max((int)land[i].BedCm, sea), i => true);
            var broad = new Relief(24, i => Math.Max((int)land[i].BedCm, sea), i => true);
            // The old way inland, and how high each part of it lies above the
            // rest of it nearby.
            var trodden = new bool[SurveyGrid.Count];
            foreach (int i in way) trodden[i] = true;
            var crest = new Relief(24, i => land[i].BedCm, i => trodden[i]);
            int Airy(int i) => crest[i] + broad[i] * GrazeBroad / 100;
            // There were only so many mouths. They took the airiest parts first.
            var airs = new List<int>(way.Count);
            foreach (int i in way) airs.Add(Airy(i));
            airs.Sort();
            int least = airs.Count == 0 ? 0 : airs[(airs.Count - 1) * (100 - GrazeShare) / 100];

            // Walking effort, a decimetre of level ground to the unit, in
            // buckets by the metre. A flock was in no hurry to leave a rise
            // and never stopped in a hollow.
            const int Limit = 180;
            var effort = new int[SurveyGrid.Count];
            var open = new List<int>[Limit + 8];
            for (int k = 0; k < open.Length; k++) open[k] = new List<int>();
            for (int i = 0; i < effort.Length; i++)
            {
                effort[i] = int.MaxValue;
                if (!trodden[i]) continue;
                int late = Math.Max(0, (least - Airy(i)) * GrazeRise / 100);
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
                    // A slope of one in three costs twice the steps.
                    int step = effort[i] + (u == x || v == z ? 40 : 57) * (100 + land[j].Grade / 3) / 100;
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
                int grazed = effort[i] == int.MaxValue ? 0 : (GrazeReach - effort[i]) * 100 / GrazeSoft;
                // A knoll in the wind sheds its soil and prunes what grows there.
                int bared = Math.Max(0, close[i] - 120) * Math.Max(0, c.Wind - 120) / 900 + Math.Max(0, 24 - c.SoilCm) * 5;
                int open_ = Math.Max(0, grazed) + bared;
                // Out of the wind, where soil and water gather, the roof closes.
                kept[i] = (short)(open_ > 0 ? Math.Min(255, open_) : -Math.Min(DaleMost, Math.Max(0, -crest[i]) / 4));
            }
            return kept;
        }
        public static int GrazeShare = 27, GrazeRise = 1000, GrazeSoft = 60, GrazeReach = 750, DaleMost = 60, GrazeBroad = 60;

        // How far a square of the survey stands above those around it, in cm.
        sealed class Relief
        {
            readonly Func<int, int> height;
            readonly long[] sums, counts;
            readonly int reach;
            public Relief(int reach, Func<int, int> height, Func<int, bool> counted)
            {
                this.reach = reach; this.height = height;
                sums = new long[(Side + 1) * (Side + 1)]; counts = new long[sums.Length];
                for (int z = 0; z < Side; z++)
                {
                    long row = 0, some = 0;
                    for (int x = 0; x < Side; x++)
                    {
                        int i = z * Side + x, at = (z + 1) * (Side + 1) + x + 1;
                        if (counted(i)) { row += height(i); some++; }
                        sums[at] = sums[at - Side - 1] + row;
                        counts[at] = counts[at - Side - 1] + some;
                    }
                }
            }
            public int this[int i]
            {
                get
                {
                    int x = i % Side, z = i / Side;
                    int x0 = Math.Max(0, x - reach), x1 = Math.Min(Side, x + reach + 1);
                    int z0 = Math.Max(0, z - reach) * (Side + 1), z1 = Math.Min(Side, z + reach + 1) * (Side + 1);
                    long Box(long[] all) => all[z1 + x1] - all[z0 + x1] - all[z1 + x0] + all[z0 + x0];
                    return height(i) - (int)(Box(sums) / Math.Max(1, Box(counts)));
                }
            }
        }
    }
}
