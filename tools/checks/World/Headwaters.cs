using System;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Terrain;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Trace wet edges through quiet spillways too. A receiving lake
        // must not hide a dry gap between a headwater and the sea.
        static void CheckHeadwaters(Terrain land, LayerMap<LandCell> map, Terrain season)
        {
            int heads = 0, pools = 0, slower = 0, worst = 0, deepest = 0;
            int springs = 0, drier = 0;
            var traced = new bool[Length];
            for (int i = 0; i < Length; i++)
            {
                LandCell c = map[i];
                if ((c.Form & Landform.Channel) == 0) continue;
                bool incoming = false, pond = false;
                int feeder = -1;
                foreach (int step in Drainage.Edges)
                {
                    int n = i + step;
                    if (map[n].Downstream != i) continue;
                    if (map[n].Depth > 0)
                    {
                        incoming = true;
                        pond |= Still(map[n]);
                    }
                    if (feeder < 0 || map[n].Catchment > map[feeder].Catchment) feeder = n;
                }
                if (pond) pools++;
                if (!incoming)
                {
                    heads++;
                    int depth = c.WaterCm - c.BedCm;
                    if (depth > deepest) { deepest = depth; worst = i; }
                    Require(feeder >= 0 && depth <= 12 && map[feeder].BedCm >= c.WaterCm &&
                            map[feeder].Moisture >= season.Survey[feeder].Moisture,
                            $"Abrupt or unfed channel at {land.Seed}/{i}");
                    if ((c.Form & Landform.Spring) != 0) springs++;
                    if (map[feeder].Moisture > season.Survey[feeder].Moisture) drier++;
                    if (c.Current.Squared > season.Survey[i].Current.Squared) slower++;
                }
                for (int j = i; map[j].Downstream >= 0 && !traced[j]; j = map[j].Downstream)
                {
                    traced[j] = true;
                    int n = map[j].Downstream;
                    Require(map[j].Depth > 0 && map[j].WaterCm >= map[n].WaterCm && map[n].Depth > 0,
                            $"Dry or uphill spill at {land.Seed}/{j}");
                    Require(map[n].Downstream >= 0 || map[j].Catchment >= 360,
                            $"Runnel without a perennial catchment at {land.Seed}/{j}");
                    Point a = At(j), delta = At(n) - a;
                    for (int k = 1; k < 8; k++)
                        Require(land.Sample(a + delta * (k / 8f)).Depth > 0,
                                $"Detached channel facet at {land.Seed}/{j}");
                }
            }
            Require(heads + pools > 0 && (heads == 0 || slower > 0), "No source or rainfall response");
            Console.WriteLine($"  Sources {land.Seed} · {heads} heads ({springs} springs), {pools} pond-fed reaches, " +
                              $"deepest start {deepest} cm at {worst}, {slower} slower, {drier} drier feeders in half rain");
        }
    }
}
