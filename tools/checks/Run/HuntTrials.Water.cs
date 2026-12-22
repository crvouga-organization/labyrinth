using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntTrials
    {
        // Two packs are left in the water and nobody touches them. Then
        // somebody wades.
        internal void Drift(out float ashore, out float ends, out float down, out float waded, out float dry)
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
            float still = 0;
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
            ends = island.Sample(run.Piles[0].At).Y - Harbor.Sea;
            Program.Require(down > 1, "a pack in the brook stayed where it was");
            Program.Require(ends > -.6f, $"a pack in the surf did not come in, the bed under it lies {-ends:F1} m under the sea");
            // Somebody walks the same way on the beach and thigh deep in it.
            waded = Pace(waters, .75f, landing);
            dry = Pace(waters, -.25f, landing);
            Program.Require(waded < dry * .85f && waded > .4f, $"wading at {waded:F2} m/s against {dry:F2} on land");
        }

        // Metres a second along the shore where the still sea is this deep.
        float Pace(Waters waters, float depth, Point near)
        {
            var island = chart.First;
            using var walk = Mount(start);
            for (int i = 0; i < walk.Hunt.FoeCount; i++) walk.Hunt.Foes[i].State = FoeState.Dead;
            // A beach that can be walked to, then straight down it.
            var map = Passages.Country(island, walk.HuntPlan, .6f, false);
            for (int k = 0; k < 24; k++)
            {
                Point sand = near + Point.Forward(k * MathF.PI / 12) * (14 + k % 3 * 6);
                float dry = island.Sample(sand).Y - Harbor.Sea;
                if (dry < .3f || dry > 1.6f) continue;
                var route = map.Route(walk, sand, 0, 2, null);
                if (route == null) continue;
                Point down = waters.Swell.Way(sand) * -1f, p = sand;
                for (int i = 0; i < 80 && Harbor.Sea - island.Sample(p).Y < depth; i++) p += down * .25f;
                if (Harbor.Sea - island.Sample(p).Y < depth || p.Distance(sand) > 16) continue;
                foreach (var stop in route) Walk(walk, stop);
                Walk(walk, p);
                if (walk[0].Position.Distance(p) > 1.5f) continue;
                Point along = down.Right;
                float gone = 0;
                for (int t = 0; t < 4 * Rules.Hz; t++) { Point was = walk[0].Position; Tick(walk, along, along); gone += (walk[0].Position - was).Dot(along); }
                return gone / 4;
            }
            throw new System.IO.InvalidDataException("no beach near the landing");
        }
    }
}
