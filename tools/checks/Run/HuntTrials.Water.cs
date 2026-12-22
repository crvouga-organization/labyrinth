using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntTrials
    {
        // Two packs are left in the water and nobody touches them. Then
        // somebody wades.
        internal void Drift(out float ashore, out float down, out float waded, out float dry)
        {
            var island = chart.First;
            var waters = Waters.For(island);
            var brook = waters.Brook;
            using var g = Mount(start);
            var run = g.Hunt;
            for (int i = 0; i < run.FoeCount; i++) run.Foes[i].State = FoeState.Dead;
            // A long quiet run of the brook, well above the sea.
            Brook.Station from = default;
            float length = 0;
            foreach (var reach in brook.Reaches)
                if (reach[reach.Length - 1].Along > length && reach[0].Level > Harbor.Sea + 2)
                {
                    length = reach[reach.Length - 1].Along;
                    from = Array.Find(reach, s => s.Along > length * .3f && s.Level - island.Sample(s.At).Y > .16f);
                }
            Program.Require(from.Speed > 0, "no brook deep enough to float a pack");
            Point landing = g.Harbor.Landing, sea = landing;
            for (float o = 0; o < 40 && island.Sample(sea).Depth < 1; o += .5f) sea = landing - waters.Swell.Way(landing) * o;
            Program.Require(island.Sample(sea).Depth >= .8f, "no surf off the landing");
            run.Piles.Clear();
            run.Piles.Add(new Pile { At = sea, Y = Harbor.Sea, Ware = Ware.Rope, Count = 1 });
            run.Piles.Add(new Pile { At = from.At, Y = from.Level, Ware = Ware.Rope, Count = 1 });
            float still = 0, swum = 0;
            Point last = sea;
            for (int t = 0; t < 240 * Rules.Hz; t++)
            {
                Tick(g);
                Program.Require(run.Piles.Count == 2, "a pack was lost in the water");
                foreach (var pile in run.Piles)
                    Program.Require(pile.At.Finite && float.IsFinite(pile.Y) && pile.Y > island.Sample(pile.At).Y - .02f, "a pack sank into the ground");
                if (run.Piles[0].At.Distance(last) > .02f) { still = t; last = run.Piles[0].At; }
            }
            ashore = still * Rules.Seconds;
            down = run.Piles[1].At.Distance(from.At);
            swum = island.Sample(run.Piles[0].At).Y;
            Program.Require(down > 1, "a pack in the brook stayed where it was");
            Program.Require(swum > Harbor.Sea - .6f, $"a pack in the surf did not come in, the bed under it lies {swum - Harbor.Sea:F1} m under the sea");
            // Somebody walks the same way on the beach and thigh deep in it.
            waded = Pace(g, sea, waters, .55f);
            dry = Pace(g, sea, waters, -1.2f);
            Program.Require(waded < dry * .85f && waded > .4f, $"wading at {waded:F2} m/s against {dry:F2} on land");
        }

        // Metres a second along the shore where the still sea is this deep.
        float Pace(Expedition g, Point sea, Waters waters, float depth)
        {
            var island = chart.First;
            Point inland = waters.Swell.Way(sea), p = sea;
            for (int i = 0; i < 200 && Harbor.Sea - island.Sample(p).Y > depth; i++) p += inland * .25f;
            using var walk = Mount(start);
            for (int i = 0; i < walk.Hunt.FoeCount; i++) walk.Hunt.Foes[i].State = FoeState.Dead;
            Walk(walk, walk.Harbor.Landing);
            Walk(walk, p);
            Point begin = walk[0].Position, along = inland.Right;
            float gone = 0;
            for (int t = 0; t < 4 * Rules.Hz; t++) { Point was = walk[0].Position; Tick(walk, along, along); gone += MathF.Abs((walk[0].Position - was).Dot(along)); }
            return gone / 4;
        }
    }
}
