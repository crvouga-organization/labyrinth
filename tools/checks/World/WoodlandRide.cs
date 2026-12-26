using System;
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
        static void WoodlandRide(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var plan = new Plan(island.Land, island.Region, island.Site, island.Offers, new List<string>())
            {
                Port = island.Port,
                Works = island.Works
            };
            var town = new TownSurvey(plan, atlas.Land, atlas.Regrowth, atlas.Wildlife, atlas.Ancients, atlas.Ruins);
            var inland = island.Road.SkipWhile(x => !x.Equals(plan.Port.Exit)).SkipLast(1).ToArray();
            Require(inland.Length >= 2, "Missing country road");
            // Same stand, one change at a time. The opening beside
            // a bend or in shade costs more wood than a sunny straight.
            const float high = 12;
            var shade = atlas.Land[town.Cell(inland[inland.Length / 2])];
            shade.Sun = 0;
            var sun = shade;
            sun.Sun = 255;
            float edge = TownSurvey.RideEdge(high, sun, default, 0);
            Require(edge < TownSurvey.RideEdge(high, shade, default, 0) &&
                    edge < TownSurvey.RideEdge(high, sun, default, 1) &&
                    edge > TownSurvey.RideEdge(high * .5f, sun, default, 0), "Ride ignores exposure, turn or growth");

            Require(Woods.RubbleReach(10, 800) == 3 && Woods.RubbleReach(10, 1000) == 0 &&
                    Woods.RubbleReach(32, 0) == 24, "Fallen stone ignored its foundation");

            CheckShoulder(plan, town, inland);
            // Replay only the clearance pass on fresh soil. No wear,
            // bed or water change may accompany the felling of a stem.
            town.WoodlandRide(inland);
            var cover = new Surface(0, -1, 0, 0, 0, 1, 0, default);
            int cleared = 0;
            var standing = island.Trees.Select(s => s.At).ToHashSet();
            foreach (var tree in atlas.Regrowth.Sites)
            {
                if (tree.Kind != Feature.Tree) continue;
                Point root = island.Frame.ToWorld(tree.At);
                var after = plan.Ground.Apply(cover, root);
                Require(after.Y == 0 && after.Water == -1 && after.Wear == 0, "A verge graded or walked the bank");
                if (after.Cover >= 1) continue;
                cleared++;
                if (root.Distance(plan.Port.Landing) < 192) continue;
                Require(!standing.Contains(root),
                        $"A cut tree survived at {root} on {island.Seed}");
            }
            Console.WriteLine($"Ride {island.Seed} cleared roots={cleared}, surveyed trees retained={island.Trees.Count}");
        }

        // Find an ordinary dry bench on this survey. A single raised
        // patch 1 m off the line is invisible at both two-metre nodes,
        // and on their cardinal probes. The load still has to go around.
        static void CheckShoulder(Plan plan, TownSurvey town, Point[] inland)
        {
            bool Flat(Point p)
            {
                if (!town.Free(p, 8) || p.Length < 140 || p.Distance(plan.Port.Landing) < 120) return false;
                for (int z = -4; z <= 4; z++)
                for (int x = -4; x <= 6; x++)
                {
                    Point at = p + new Point(x, z);
                    var s = plan.Sample(at);
                    if (s.Depth > 0 || s.Y < Harbor.Sea + .5f ||
                        MathF.Abs(plan.Sample(at + East).Y - s.Y) > .22f ||
                        MathF.Abs(plan.Sample(at + North).Y - s.Y) > .22f) return false;
                }
                return true;
            }
            IEnumerable<Point> Banks()
            {
                foreach (var p in inland)
                {
                    if (p.X % 2 != 0 || p.Z % 2 != 0) continue;
                    yield return p;
                    foreach (var axis in Axes)
                    {
                        yield return p + axis * 4;
                        yield return p + axis * 8;
                    }
                }
            }
            Point a = Banks().FirstOrDefault(Flat);
            if (a.Equals(default(Point)))
            {
                Console.WriteLine($"Shoulder {plan.Land.Seed} no level test bank beside this route");
                return;
            }
            Point b = a + East * 2;
            var pad = new Point(10, 10);
            Travel.Field Field() => new Travel.Field(plan, a - pad, b + pad, 2, Travel.Load, town, town.Routes.Country);
            var before = Field().Haul(a, b, default);
            var center = a + East;
            float height = plan.Sample(center).Y;
            ref var lip = ref plan.Ground.Edit((int)center.X, (int)center.Z + 1);
            lip.Rise = 125;
            var coarse = Field();
            coarse.Search(a, b, default);
            Require(before.SequenceEqual(coarse.To(b, "Test bank")), "The shoulder probe moved a grid node");
            var detour = Field().Haul(a, b, default);
            var back = Field().Haul(b, a, default);
            Require(before.Count == 2 && detour.Count > 2 && back.Count > 2 && plan.Sample(center).Y == height,
                    "A lost shoulder did not divert the load on the same dry bank");
            lip.Rise = 0;
            Require(before.SequenceEqual(Field().Haul(a, b, default)), "Repairing the shoulder did not restore the direct route");
            Console.WriteLine($"Shoulder {plan.Land.Seed} {center} detour out={detour.Count}, back={back.Count}, repaired");
        }
    }
}
