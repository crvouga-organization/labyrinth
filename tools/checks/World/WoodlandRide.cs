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
            Plan Fresh() => new Plan(island.Land, island.Region, island.Site, island.Offers, new List<string>())
            {
                Port = island.Port,
                Works = island.Works
            };
            TownSurvey Settled(Plan site) =>
                new TownSurvey(site, atlas.Land, atlas.Regrowth, atlas.Wildlife, atlas.Ancients, atlas.Ruins);
            var plan = Fresh();
            var town = Settled(plan);
            var inland = island.Road.SkipWhile(x => !x.Equals(plan.Port.Exit)).SkipLast(1).ToArray();
            Require(inland.Length >= 2, "Missing country road");
            // A constant grade has the same bearing whatever the stride.
            // A crest and a change of course both swing the load.
            var grade = new Travel.Field.BearingLine(East * 2, 1);
            var level = new Travel.Field.BearingLine(East, 0);
            Require(grade.Swing(new Travel.Field.BearingLine(East * 4, 2), Travel.Load) < .0001f &&
                    MathF.Abs(grade.Swing(new Travel.Field.BearingLine(East * 2, -1), Travel.Load) -
                              2 * Travel.Load / MathF.Sqrt(5)) < .0001f &&
                    MathF.Abs(level.Swing(new Travel.Field.BearingLine(North, 0), Travel.Load) -
                              MathF.Sqrt(2) * Travel.Load) < .0001f, "A load ignored pitch or yaw");

            // Same turn on a bank that costs twice as much to traverse.
            var hard = new Travel.Field.BearingLine(East, 0, 2);
            Require(MathF.Abs(hard.Swing(new Travel.Field.BearingLine(North, 0, 2), Travel.Load) -
                              2 * MathF.Sqrt(2) * Travel.Load) < .0001f, "Turn ignored resistance");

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

            // In autumn the larger crown projects farther, especially
            // on the side casting its shadow across the tread.
            float Reach(float latitude, float crown)
            {
                var climate = new Climate(120, latitude, 12, .75f, 18);
                return TownSurvey.RideEdge(high, sun, default, 0, .45f * MathF.Sin(climate.NoonTilt()), crown);
            }
            Require(Reach(-1, 4) > Reach(-1, 1) && Reach(-1, 4) > Reach(1, 4),
                    "Ride lost the crown spread or the direction of the sun");

            var seed = new PlantSpecies { Dispersal = 40 };
            float crown = TownSurvey.SeedShade(seed, high, 20 * 20);
            seed.Dispersal = 20;
            Require(crown == 9 && TownSurvey.SeedShade(seed, high, 20 * 20) == 0 &&
                    TownSurvey.SeedShade(seed, high, 10 * 10) == crown &&
                    TownSurvey.SeedShade(default, high, 0) == 0, "Seed shadow ignored the parent's range");

            Require(Woods.RubbleReach(10, 800) == 3 && Woods.RubbleReach(10, 1000) == 0 &&
                    Woods.RubbleReach(32, 0) == 24, "Fallen stone ignored its foundation");

            CheckShoulder(plan, town, inland);
            // Replay only the clearance pass on fresh soil. No wear,
            // bed or water change may accompany the felling of a stem.
            town.WoodlandRide(inland);
            var reverse = Fresh();
            var homeward = new List<Point> { inland[^1] };
            for (int i = inland.Length - 1; i > 0; --i)
            {
                homeward.Add((inland[i] + inland[i - 1]) * .5f);
                homeward.Add(inland[i - 1]);
            }
            Settled(reverse).WoodlandRide(homeward);
            var cover = new Surface(0, -1, 0, 0, 0, 1, 0, default);
            int cleared = 0;
            var standing = island.Trees.Select(s => s.At).ToHashSet();
            foreach (var tree in atlas.Regrowth.Sites)
            {
                if (tree.Kind != Feature.Tree) continue;
                Point root = island.Frame.ToWorld(tree.At);
                var after = plan.Ground.Apply(cover, root);
                Require(after.Y == 0 && after.Water == -1 && after.Wear == 0, "A verge graded or walked the bank");
                Require(reverse.Ground.Apply(cover, root).Cover == after.Cover,
                        $"Travel direction or sampling density shifted a clearing at {root} on {island.Seed}");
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
            IEnumerable<Point> Stations()
            {
                foreach (var p in inland) yield return p;
                // Long, smooth traverses may have no vertex on a bench.
                // Also try the even grid beside their intermediate cells.
                for (int i = 1; i < inland.Length; i++)
                {
                    Point d = inland[i] - inland[i - 1];
                    for (float m = 4; m < d.Length; m += 4)
                    {
                        Point p = inland[i - 1] + d.Unit * m;
                        yield return new Point(Round(p.X * .5f) * 2, Round(p.Z * .5f) * 2);
                    }
                }
            }
            IEnumerable<Point> Banks()
            {
                foreach (var p in Stations())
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

            // The inside shoulder of a loaded turn reaches soil neither
            // straight traverse touched. Lift only that corner of the bank.
            var square = new List<Point> { a - East * 4, a, a - North * 4 };
            var rolling = Field().Turn(square, default);
            Require(rolling.Count > 3 && rolling[0].Equals(square[0]) && rolling[^1].Equals(square[^1]) &&
                    !rolling.Contains(a), "A supported right angle did not admit a rolling turn");
            ref var bank = ref plan.Ground.Edit((int)a.X - 2, (int)a.Z - 2);
            bank.Rise = 600;
            Require(square.SequenceEqual(Field().Turn(square, default)) &&
                    Field().Haul(square[0], a, default).Count == 2 && Field().Haul(a, square[2], default).Count == 2,
                    "The turn took a shortcut over a lost shoulder on two open straights");
            bank.Rise = 0;
            Require(rolling.SequenceEqual(Field().Turn(square, default)), "Repairing the bank did not restore the bend");
            var snapped = new List<Point> { a, a - East, a + East * 4 };
            Require(Field().Turn(snapped, default).SequenceEqual(new[] { a, a + East * 4 }),
                    "A load left the lane by walking back through its own start");
            Console.WriteLine($"Turn {plan.Land.Seed} {a} fitted {rolling.Count - 3} extra bearings, diverted and restored");

            // A short sloping traverse gives eight possible bearings.
            // Keep the grid and every height. A post on the inside of
            // the bend misses the grid path but clips a straight carry.
            foreach (var forward in Axes)
            for (int bend = -1; bend <= 1; bend += 2)
            {
                Point side = forward.Right * bend;
                Point start = a - forward * 2, end = a + forward * 2 + side * 2;
                var route = Field();
                var direct = route.Haul(start, end, default);
                var corners = route.To(end, "Surveyed bends");
                if (direct.Count != 2 || corners.Count != 3) continue;
                Point post = start + forward * .55f + side * 1.45f;
                if (corners[1].Equals(a + side * 2)) post = start + end - post;
                else if (!corners[1].Equals(a)) continue;
                float baseY = plan.Sample(post).Y;
                var trunk = new Block(post, new Point(.08f, .08f), baseY + 4);
                town.Trunks.Add(trunk);
                var closed = Field();
                var around = closed.Haul(start, end, default);
                Require(Segment(post, start, end) < Travel.Load && around.SequenceEqual(corners) &&
                        closed.To(end, "Checked bends").SequenceEqual(corners) &&
                        Field().Haul(end, start, default).Count > 2,
                        "A fitted bend missed a trunk between surveyed bearings");
                town.Trunks.RemoveAt(town.Trunks.Count - 1);
                Require(plan.Sample(post).Y == baseY && Field().Haul(start, end, default).SequenceEqual(direct),
                        "Removing the trunk failed to restore the same shoulder");
                Console.WriteLine($"Bend {plan.Land.Seed} straight to {end}, trunk {post} kept {corners[1]}, restored");
                return;
            }
            Console.WriteLine($"Bend {plan.Land.Seed} no traversable bend on this bank");
        }
    }
}
