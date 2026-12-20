using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Geometry;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckRuins(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var ruins = atlas.Ruins;
            var original = atlas.Ancients;
            var offers = Coast.Rank(island.Land, island.Region, default);
            var inlet = Labyrinth.World.Approach.Find(offers, atlas.Land, atlas.Plants, atlas.Animals)
                .Single(r => r.Inlet.Frame.North.Equals(island.Frame.North)).Inlet;
            var early = new Plan(island.Land, island.Region, inlet, offers.Count, new List<string>());
            var untouched = BeforeTime.Raise(early, atlas.Land, atlas.Plants, atlas.Animals, default);
            var asBuilt = new SurveyedIsland(early);
            var plan = early.Settle(inlet);
            var again = AfterTime.Age(plan, atlas.Land, atlas.Plants, atlas.Animals, untouched, default);
            Require(untouched.Sites.SequenceEqual(original.Sites) && untouched.Cells.SequenceEqual(original.Cells),
                    "Abandonment changed the builders' survey");
            Require(ruins.Cells.SequenceEqual(again.Cells) && ruins.Sites.SequenceEqual(again.Sites) &&
                    plan.Walls.SequenceEqual(island.Walls), "A second pass changed the ruins or their supports");

            int wall = 0, blocked = 0, spans = 0, roofs = 0, road = 0, lost = 0;
            float gap = 0, depth = 0;
            foreach (var site in ruins.Sites)
            {
                Require(site.Year > 0 && site.Year <= AfterTime.Years && site.Height > 0 &&
                        MathF.Abs(site.Direction.Squared - 1) < .001f && SurveyGrid.Owner(site.At) >= 0 &&
                        (uint)site.Source < SurveyGrid.Count, "Invalid support or date in ruins");
                if (site.Kind == Feature.FallenTree)
                {
                    CheckTrunk(island, site);
                    spans++;
                    continue;
                }
                if (site.Kind == Feature.Flood)
                {
                    depth = CheckBasin(island, asBuilt, site);
                    continue;
                }
                Require(site.From == Epoch.Ancients && (uint)(site.Parent - 1) < original.Sites.Count,
                        "Missing original work");
                var parent = original.Sites[site.Parent - 1];
                Require(site.Source == parent.Cell, "Changed original support cell");
                if (site.Kind == Feature.Rubble)
                {
                    Require(parent.Kind == Feature.Wall && site.Why == Cause.Collapse, "Unexplained blockage");
                    gap = CheckDiversion(island, asBuilt, site);
                    blocked++;
                    continue;
                }
                Require(site.At.Equals(parent.At) && site.Direction.Equals(parent.Direction) &&
                        site.Radius == parent.Radius && site.Height <= parent.Height + .001f,
                        "A surviving member moved or grew");
                if (site.Kind == Feature.Ruin)
                {
                    Block before = asBuilt.Walls[wall], after = island.Walls[wall++];
                    Require(parent.Kind == Feature.Wall && parent.Subtype == site.Subtype &&
                            after.Center.Equals(before.Center) && after.Half.Equals(before.Half) &&
                            MathF.Abs(site.Y + site.Height - after.Top) < .001f &&
                            MathF.Abs(parent.Y + parent.Height - before.Top) < .001f &&
                            ruins[site.Cell].WallCm > 0 && ruins[site.Cell].Fracture > 0,
                            "Surviving stone disagrees with its bearing or its parent");
                    if (after.Top < before.Top) lost++;
                }
                else if (site.Kind == Feature.Roof)
                {
                    Point p = Snap(island.Frame.ToWorld(site.At)), axis = SiteAxis(island.Frame, site).Right;
                    foreach (var side in new[] { axis, -axis })
                        Require(island.Walls.Any(b => b.Contains(p + side * site.Radius) &&
                                b.Top >= site.Y + site.Height), "Unsupported roof");
                    roofs++;
                }
                else
                {
                    Require(site.Kind == parent.Kind && (site.Kind == Feature.Road ||
                            site.Kind == Feature.Causeway || site.Kind == Feature.Stair) &&
                            site.Height < parent.Height, "Invalid remnant of a paved route");
                    Point p = island.Frame.ToWorld(site.At);
                    if (plan.Sample(p).Wear < asBuilt.Sample(p).Wear) road++;
                }
            }
            Require(wall == asBuilt.Walls.Count && wall + blocked == island.Walls.Count &&
                    lost > 0 && road > 0 && ruins.Cells.Any(c => c.Road > 0) &&
                    ruins.Cells.Any(c => c.WallCm == 0 && c.Debris >= 24 && c.Debris < 192),
                    "No physical loss, surviving road metal or accessible stone apron");
            float saved = CheckExposure(early, atlas);
            var route = Proof.Verify(island, default);
            Walks.District(island);
            Console.WriteLine($"Ruins {island.Seed} · {lost}/{wall} lowered · {blocked} falls · {gap:F0} m detour " +
                $"· {depth:F2} m wet width minimum · {spans} logs · {roofs} roofs · {road} worn runs " +
                $"· shelter saved {saved:F2} m · return {route.Long}/{route.Short} m");
        }

        static Point SiteAxis(Geography f, SiteRecord s) =>
            (f.North.Right * s.Direction.X + f.North * s.Direction.Z).Unit;

        static float CheckExposure(Plan early, IslandAtlas atlas)
        {
            // Give one exposed standing wall shelter. All other driver cells,
            // the measured footing and the original masonry stay identical.
            var survivors = atlas.Ruins.Sites.Where(s => s.Kind == Feature.Ruin).ToArray();
            var exposed = survivors.Where(s => s.Height > 7 && s.Radius > 6 && s.Year == AfterTime.Years)
                .OrderByDescending(s => atlas.Land[s.Source].Wind * s.Height).First();
            var remote = survivors.OrderByDescending(s => s.At.Distance(exposed.At)).First();
            var ground = atlas.Land.Cells.ToArray();
            ground[exposed.Source].Wind = 0;
            var layer = new LayerMap<LandCell>(ground, atlas.Land.Sites.ToArray());
            var variant = AfterTime.Age(early.Settle(early.Site), layer, atlas.Plants, atlas.Animals,
                                        atlas.Ancients, default);
            SiteRecord Result(SiteRecord s) => variant.Sites.Single(x => x.Kind == s.Kind && x.Parent == s.Parent);
            var sheltered = Result(exposed);
            Require(sheltered.Height > exposed.Height && sheltered.Y == exposed.Y &&
                    Result(remote).Equals(remote) && atlas.Land[exposed.Source].Wind > 0,
                    "Shelter failed to spare local masonry or shifted distant stone");
            return sheltered.Height - exposed.Height;
        }

        static float CheckBasin(SurveyedIsland island, SurveyedIsland before, SiteRecord site)
        {
            Point at = Snap(island.Frame.ToWorld(site.At)), along = Cardinal(SiteAxis(island.Frame, site));
            float level = site.Y + site.Height;
            Require(site.From == Epoch.Land && site.Source == site.Cell && before.Sample(at).Depth == 0 &&
                    level > Harbor.Sea && level <= 160 && level * 100 <= AfterTime.HeadCm(island.Atlas.Land[site.Source]) + 1 &&
                    MathF.Abs(island.Sample(at).Depth - site.Height) < .001f &&
                    !island.Walls.Any(b => b.Contains(at - along * 6, Mechanics.SailorRadius)),
                    "Unsupported pool or blocked approach");
            float shallow = float.MaxValue;
            for (int i = -24; i <= 24; i++)
            {
                float d = i * .25f;
                foreach (var side in Axes)
                {
                    var rim = island.Sample(at + side * 6 + side.Right * d);
                    Require(rim.Depth == 0 && rim.Y > level, "Water escaping the rim");
                }
                Point p = at + along * d;
                var s = island.Sample(p);
                float bed = ((IIslandLevels)island).Elevation(p, out float water);
                Require(MathF.Abs(water - level) < .002f && s.Y == bed && s.Water == water &&
                        (i == -24 || MathF.Abs(island.Sample(p - along * .25f).Y - bed) <= .163f),
                        "Flood stage or walkable slope disagrees with the contact surface");
                float offset = i * (site.Radius - Mechanics.SailorRadius) / 24;
                shallow = MathF.Min(shallow, island.Sample(at + along.Right * offset).Depth);
            }
            Require(shallow > .01f, "Dry bypass beside the flooded room");
            return shallow;
        }

        static void CheckTrunk(SurveyedIsland island, SiteRecord site)
        {
            var atlas = island.Atlas;
            Require(site.From == Epoch.Plants && (uint)(site.Parent - 1) < atlas.Plants.Sites.Count,
                    "Unrooted fallen tree");
            var tree = atlas.Plants.Sites[site.Parent - 1];
            Point a = island.Frame.ToWorld(tree.At);
            Point b = island.Frame.ToWorld(site.At + site.Direction * site.Radius);
            Require(tree.Kind == Feature.Tree && tree.Cell == site.Source && tree.Subtype == site.Subtype &&
                    tree.At.Distance(site.At - site.Direction * site.Radius) < .002f &&
                    tree.Height >= a.Distance(b) && atlas.Regrowth[site.Source].Tree == 0 &&
                    island.Natural(a).Depth == 0 && island.Natural(b).Depth == 0,
                    "Trunk has moved, outgrown its tree or lacks two banks");
            float wet = 0;
            int steps = (int)MathF.Ceiling(a.Distance(b) * 4);
            for (int direction = -1; direction <= 1; direction += 2)
            {
                Point start = direction < 0 ? b : a;
                Point run = (b - a) * direction;
                float last = 0;
                for (int j = -3; j <= steps + 3; j++)
                {
                    Point p = start + run * (j / (float)steps);
                    var old = island.Natural(p);
                    var s = island.Sample(p);
                    if (old.Flow.Length > .15f) wet = MathF.Max(wet, old.Depth);
                    Require(s.Depth == 0 && s.Flow.Equals(old.Flow) &&
                            (j == -3 || MathF.Abs(s.Y - last) <= .65f * run.Length / steps),
                            $"Interrupted trunk at {p} on {island.Seed}");
                    last = s.Y;
                }
            }
            Require(wet > .18f, "Spanning trunk never crossed running water");
        }

        // An observer follows complete stretches of the surviving haulways,
        // never the builder's links or the weathering pass's bay search.
        static float CheckDiversion(SurveyedIsland island, SurveyedIsland before, SiteRecord site)
        {
            Point at = Snap(island.Frame.ToWorld(site.At)), along = Cardinal(SiteAxis(island.Frame, site));
            Point from = at - along.Right * 6, to = at + along.Right * 6;
            for (int j = -24; j <= 24; j++)
            {
                Point old = at + along.Right * (j * .25f), now = at + along * (j * .25f);
                Require(before.Sample(old).Depth == 0 && !before.Walls.Any(b => b.Contains(old, .8f)) &&
                        island.Walls.Any(b => b.Contains(now, Mechanics.SailorRadius)),
                        "Collapse missed a real dry passage or left a gap");
            }

            var links = new Dictionary<Point, List<Point>>();
            void Join(Point p, Point q)
            {
                if (!links.TryGetValue(p, out var list)) links.Add(p, list = new List<Point>());
                list.Add(q);
            }
            var solids = new List<Block>(island.Walls);
            foreach (var tree in island.Trees)
                if (tree.At.Squared < 155 * 155)
                    solids.Add(new Block(tree.At, new Point(.45f, .45f), tree.Height));
            bool Clear(Point a, Point b)
            {
                Point along = (b - a).Unit;
                int n = (int)MathF.Ceiling(a.Distance(b) * 2);
                float last = 0;
                for (int j = 0; j <= n; j++)
                {
                    Point p = a + (b - a) * (j / (float)n);
                    foreach (var block in solids) if (block.Contains(p, .81f)) return false;
                    var s = island.Sample(p);
                    if (s.Depth > .01f || j > 0 && MathF.Abs(s.Y - last) > .32f ||
                        island.Sample(p + along.Right * .8f).Depth > .01f ||
                        island.Sample(p - along.Right * .8f).Depth > .01f) return false;
                    last = s.Y;
                }
                return true;
            }
            foreach (var path in island.Atlas.Ancients.Sites)
            {
                if (path.Kind != Feature.Causeway && path.Kind != Feature.Stair) continue;
                Point v = path.Direction * path.Radius;
                Point a = Snap(island.Frame.ToWorld(path.At - v)), b = Snap(island.Frame.ToWorld(path.At + v));
                if (!Clear(a, b)) continue;
                Join(a, b); Join(b, a);
            }
            int Distance(Point a, Point b)
            {
                var queue = new Queue<Point>();
                queue.Enqueue(a);
                var seen = new Dictionary<Point, int> { [a] = 0 };
                while (queue.Count != 0)
                {
                    Point p = queue.Dequeue();
                    if (!links.TryGetValue(p, out var near)) continue;
                    foreach (var q in near)
                    {
                        if (!seen.TryAdd(q, seen[p] + 1)) continue;
                        if (q.Equals(b)) return seen[q] * Stonework.Bay;
                        queue.Enqueue(q);
                    }
                }
                return -1;
            }
            int length = Distance(from, to);
            Require(length > Stonework.Bay && length == Distance(to, from),
                    $"No two-way loaded diversion around {at} on {island.Seed}");
            return length;
        }
    }
}
