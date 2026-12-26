using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Geometry;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Rebuild only the house pads and the original cart tread.
        // Hold the lots, survey and work trips fixed while fitting
        // the entrances. Inspect the resulting ground independently.
        static void CheckStreetGrade(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var plan = new Plan(island.Land, island.Region, island.Site, island.Offers, new List<string>())
            {
                Port = island.Port, Farm = island.Farm
            };
            plan.Plots.AddRange(island.Plots);
            var town = new TownSurvey(plan, atlas.Land, atlas.Regrowth, atlas.Wildlife, atlas.Ancients, atlas.Ruins)
            {
                Garden = island.Frame.ToWorld(atlas.Town.Sites.First(s => s.Kind == Feature.Garden).At)
            };
            foreach (var plot in plan.Plots) Settlement.Foundation(plan, plot);
            for (int i = 1; i < island.Road.Count; i++)
            {
                plan.Tread(island.Road[i - 1], island.Road[i], Travel.RoadRadius, .98f);
                if (island.Road[i].Equals(plan.Port.Exit)) break;
            }
            var pads = new Occupation();
            foreach (var tile in plan.Ground.Tiles) pads.Tiles.Add(tile.Key, (Change[])tile.Value.Clone());
            Surface Before(Point p) => pads.Apply(plan.Natural(p), p);

            Settlement.FitApproaches(town);
            var examined = new HashSet<Point>();
            int changes = 0, regained = 0;
            foreach (var plot in plan.Plots)
            for (int x = -9; x <= 9; x++)
            for (int z = -9; z <= 9; z++)
            {
                Point p = Snap(plot.Door) + new Point(x, z);
                var a = Before(p);
                var b = plan.Sample(p);
                if (a.Y == b.Y) continue;
                changes++;
                Require(a.Water == b.Water && a.Wear == b.Wear && b.Depth == 0 &&
                        !Holding.Contains(plan.Farm, p, 1.5f) && town.Free(p, 1.5f) &&
                        plan.Plots.All(q => !q.Walls.Contains(p, 1.5f)),
                        $"Street changed water, wear, a holding or a foundation on {island.Seed} at {p}");
                for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    Point q = p + new Point(i, j) * Foundations.Cell;
                    if (!examined.Add(q)) continue;
                    Face(q, Foundations.Cell);
                    Face(q, -Foundations.Cell);
                }
            }
            Require(changes == 0 || regained > 0, $"Unnecessary street grading on {island.Seed}");
            var port = island.Port;
            foreach (var at in new[] { port.Exit, port.Landing, port.Well, port.Beacon, port.Wheel, port.Bridge.Center })
                Require(Before(at).Y == plan.Sample(at).Y, $"Street grading moved {at} on {island.Seed}");

            void Face(Point q, float d)
            {
                Point x = q + new Point(d, 0), z = q + new Point(0, d);
                float u = Before(q).Y, v = plan.Sample(q).Y;
                bool old = Foundations.Bears(Before(x).Y - u, Before(z).Y - u);
                bool now = Foundations.Bears(plan.Sample(x).Y - v, plan.Sample(z).Y - v);
                if (old && !now) Require(false, $"Street grading lost footing on {island.Seed} at {q}");
                if (!old && now) regained++;
            }
        }
    }
}
