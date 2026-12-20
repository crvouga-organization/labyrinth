using System;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static void RockSurvey(SurveyedIsland island)
        {
            // Cross the shared diagonal of a four-metre cell. The east
            // vertex carries eroded rock and the north one a deposit.
            var hill = new Terrain(0,0,default,default);
            int sw = Terrain.Index(new Point(-4,-4));
            ref var east = ref hill.Cells[sw+1];
            east.Bed = 300;
            east.Rock = 420;
            east.Resistance = 204;
            east.Exposure = 102;
            hill.Cells[sw+Terrain.Size].Bed = 64;
            var p = new Point(-1,-3);
            var q = new Point(-3,-1);
            var stone = hill.RockAt(p);
            Require(MathF.Abs(stone.Loss-.6f) < 1e-6f && MathF.Abs(hill.RockAt(q).Loss+.32f) < 1e-6f &&
                    stone.Resistance == .4f && stone.Exposure == .2f,"rock triangle or centimetre units");
            var bed = hill.Sample(p);
            east.Resistance = 51;
            Require(hill.RockAt(p).Resistance == .1f && hill.Sample(p).Equals(bed) &&
                    hill.RockAt(q).Resistance == 0,"resistance changed the ground or the opposite face");

            // A port may be rotated away from north. A world-space query
            // still retrieves the original survey, before any earthworks.
            IRockSurvey chart = island;
            int at = Terrain.Index(island.Frame.ToGeographic(island.Port.Center));
            ref readonly var raw = ref island.Land.Cells[at];
            var mounted = chart.RockAt(island.Frame.ToWorld(Terrain.At(at)));
            Require(MathF.Abs(raw.Resistance/255f-mounted.Resistance) < .0001f &&
                    MathF.Abs(raw.Exposure/255f-mounted.Exposure) < .0001f &&
                    MathF.Abs((raw.Rock-raw.Bed)*.01f-mounted.Loss) < .0001f,
                    "rock sample lost its geographical frame");
        }
    }
}
