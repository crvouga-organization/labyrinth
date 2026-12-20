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
            // Repeat the early fit with only the original position and compass.
            var inlet = new Offer(island.Frame, default, default, default, 0, 0, 0, 0, 0, 0);
            var early = new Plan(island.Land, island.Region, inlet, 0, new List<string>());
            var untouched = BeforeTime.Raise(early, atlas.Land, atlas.Plants, atlas.Animals, default);
            var asBuilt = new SurveyedIsland(early);
            var plan = early.Settle(inlet);
            var again = AfterTime.Age(plan, atlas.Land, atlas.Plants, atlas.Animals, untouched, default);
            Require(untouched.Sites.SequenceEqual(original.Sites) && untouched.Cells.SequenceEqual(original.Cells),
                    "Abandonment changed the builders' survey");
            Require(ruins.Cells.SequenceEqual(again.Cells) && ruins.Sites.SequenceEqual(again.Sites) &&
                    plan.Walls.SequenceEqual(island.Walls), "A second pass changed the ruins or their supports");

            CheckEarthworks(early, plan, ruins);
            var fitted = new Plan(island.Land, island.Region, inlet, 0, new List<string>(), island.Ground);
            Require(AfterTime.CrossingsHold(plan, ruins), $"Unstable recorded crossing on {island.Seed}");
            Require(AfterTime.CrossingsHold(fitted, ruins), $"A ground cut displaced a trunk on {island.Seed}");
            int wall = 0, blocked = 0, spans = 0, roofs = 0, road = 0, lost = 0;
            float gap = 0, depth = 0;
            foreach (var site in ruins.Sites)
            {
                Require(site.Year > 0 && site.Year <= AfterTime.Years && site.Height > 0 &&
                        MathF.Abs(site.Direction.Squared - 1) < .001f && SurveyGrid.Owner(site.At) >= 0 &&
                        (uint)site.Source < SurveyGrid.Count, "Invalid support or date in ruins");
                if (site.Kind == Feature.FallenTree)
                {
                    CheckTrunk(island, plan, site);
                    if (spans == 0) Undercut(plan, ruins, site);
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
            CheckRootSource(early, atlas);
            CheckTrail(early, atlas);
            CheckRecharge(early, atlas);
            var route = Proof.Verify(island, default);
            Walks.District(island);
            string state = depth > Mechanics.SwimDraft ? "swim" : depth > 0 ? "wade" : "dry";
            Console.WriteLine($"Ruins {island.Seed} · {lost}/{wall} lowered · blockages {blocked} · {gap:F0} m detour " +
                $"· {depth:F2} m across room ({state}) · logs {spans} · roofs {roofs} · worn runs {road} " +
                $"· shelter saved {saved:F2} m · return {route.Long}/{route.Short} m");
        }

        // Audit the whole sparse edit bank, including rejected basin sites.
        // Earlier headwater and pavement changes are already in the baseline.
        static void CheckEarthworks(Plan early, Plan aged, LayerMap<RuinCell> ruins)
        {
            var frame = early.Site.Frame;
            var pools = ruins.Sites.Where(s => s.Kind == Feature.Flood)
                .Select(s => Snap(frame.ToWorld(s.At))).ToArray();
            var logs = ruins.Sites.Where(s => s.Kind == Feature.FallenTree).Select(s =>
                (A: frame.ToWorld(s.At - s.Direction * s.Radius),
                 B: frame.ToWorld(s.At + s.Direction * s.Radius), R: s.Height / 2)).ToArray();
            foreach (var tile in aged.Ground.Tiles)
            {
                early.Ground.Tiles.TryGetValue(tile.Key, out var before);
                int x = ((tile.Key & 255) - 128) * Occupation.Edge;
                int z = ((tile.Key >> 8) - 128) * Occupation.Edge;
                for (int n = 0; n < Occupation.TileArea; n++)
                {
                    Change a = before == null ? default : before[n], b = tile.Value[n];
                    if (a.Rise == b.Rise && a.WaterRise == b.WaterRise && a.Clear == b.Clear) continue;
                    var p = new Point(x + n % Occupation.Edge, z + n / Occupation.Edge);
                    if (pools.Any(c => MathF.Max(MathF.Abs(p.X - c.X), MathF.Abs(p.Z - c.Z)) <= Stonework.Bay / 2))
                        Require(b.WaterRise > a.WaterRise && b.Rise <= a.Rise, "Raised floor or drained pool");
                    else
                        Require(b.WaterRise == a.WaterRise && b.Rise >= a.Rise &&
                                logs.Any(log => Segment(p, log.A, log.B) <= log.R + .841f),
                                $"Unexplained earthwork at {p}");
                }
            }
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

        static void CheckRootSource(Plan early, IslandAtlas atlas)
        {
            // On a court where one shrub is the only local woody source,
            // remove just that source. A barren island has no such comparison.
            int cell = -1;
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                var r = atlas.Ruins[i];
                if (r.WallCm != 0 || r.Roots == 0 || atlas.Ancients[i].Floor == 0) continue;
                var p = atlas.Plants[i];
                if (p.Tree == 0 && p.Shrub != 0 && p.Climber == 0 &&
                    (cell < 0 || r.Roots > atlas.Ruins[cell].Roots)) cell = i;
            }
            if (cell < 0) return;
            var plants = atlas.Plants.Cells.ToArray();
            plants[cell].Shrub = 0;
            var source = new LayerMap<PlantCell>(plants, atlas.Plants.Sites.ToArray());
            var changed = AfterTime.Age(early.Settle(early.Site), atlas.Land, source, atlas.Animals,
                                         atlas.Ancients, default);
            // Neighbouring wall height, shade and damp can all respond. The
            // opposite end of the district supplies an independent control.
            var old = atlas.Ruins[cell];
            var remote = DistantWall(atlas, cell);
            Require(changed[cell].Roots == 0 && changed[cell].Fracture <= old.Fracture &&
                    changed.Sites.Contains(remote) && atlas.Plants[cell].Shrub != 0,
                    $"Removing shrub {cell} left root damage or shifted distant masonry");
        }

        static SiteRecord DistantWall(IslandAtlas atlas, int cell) =>
            atlas.Ruins.Sites.Where(s => s.Kind == Feature.Ruin)
                .OrderByDescending(s => s.At.Distance(SurveyGrid.At(cell))).First();

        static void CheckTrail(Plan early, IslandAtlas atlas)
        {
            // Hooves suppress woody regrowth in a cracked bed. Test a
            // real track with enough pressure to resolve one byte of roots.
            int cell = -1, strongest = 0;
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                var r = atlas.Ruins[i];
                if (r.WallCm != 0 || atlas.Ancients[i].Floor == 0) continue;
                int pressure = atlas.Animals.Map[i].Trail * r.Roots;
                if (pressure <= strongest) continue;
                strongest = pressure;
                cell = i;
            }
            if (strongest < 600) return;
            var tracks = atlas.Animals.Map.Cells.ToArray();
            tracks[cell].Trail = 0;
            var map = new LayerMap<AnimalCell>(tracks, atlas.Animals.Map.Sites.ToArray());
            var quiet = new AnimalMap(map, atlas.Animals.Homes.ToArray());
            var changed = AfterTime.Age(early.Settle(early.Site), atlas.Land, atlas.Plants, quiet,
                                         atlas.Ancients, default);
            Require(changed[cell].Roots > atlas.Ruins[cell].Roots &&
                    changed.Sites.Contains(DistantWall(atlas, cell)) && atlas.Animals.Map[cell].Trail > 0,
                    $"Removing animal traffic at {cell} failed to release roots or moved distant masonry");
        }

        static void CheckRecharge(Plan early, IslandAtlas atlas)
        {
            foreach (var pool in atlas.Ruins.Sites)
            {
                if (pool.Kind != Feature.Flood) continue;
                var ground = atlas.Land.Cells.ToArray();
                ground[pool.Source].Moisture = 0;
                var dry = early.Settle(early.Site);
                AfterTime.Age(dry, new LayerMap<LandCell>(ground, atlas.Land.Sites.ToArray()), atlas.Plants,
                              atlas.Animals, atlas.Ancients, default);
                Point p = Snap(early.Site.Frame.ToWorld(pool.At));
                Require(dry.Sample(p).Depth == 0 && dry.Sample(p).Y == early.Sample(p).Y &&
                        dry.Natural(p).Y == early.Natural(p).Y && atlas.Land[pool.Source].Moisture > 0,
                        "Removing recharge left the same inundation or changed the rock");
            }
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
                if (i <= 0) CheckClearance(island, p, s.Y);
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

        static void CheckClearance(SurveyedIsland island, Point p, float y)
        {
            Require(!island.Relief.InsideRock(p, y, Mechanics.SailorRadius) &&
                    !island.Relief.Blocked(p, y, p, y, Mechanics.SailorRadius, Mechanics.SailorHeight),
                    "Stone obstructs a water crossing");
        }

        static void Undercut(Plan plan, LayerMap<RuinCell> ruins, SiteRecord site)
        {
            var cut = plan.Settle(plan.Site);
            Point p = cut.Site.Frame.ToWorld(site.At);
            int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
            for (int a = 0; a <= 1; a++)
            for (int b = 0; b <= 1; b++) cut.Ground.Edit(x + a, z + b).Rise -= 80;
            Require(!AfterTime.CrossingsHold(cut, ruins) && cut.Natural(p).Y == plan.Natural(p).Y,
                    "An unsupported trunk passed, or a ground cut changed the stream bed");
        }

        static void CheckTrunk(SurveyedIsland island, Plan aged, SiteRecord site)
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
            Point centre = island.Frame.ToWorld(site.At);
            Require(MathF.Abs(aged.Sample(centre).Y - island.Sample(centre).Y) < .002f &&
                    MathF.Abs(island.Sample(centre).Y - site.Y - site.Height) < .002f,
                    $"Missing log support at {centre} on {island.Seed}");
            // Sweep the portable sailor through the actual plots, standing
            // timber and rock, with no gaps between successive drives.
            Point berth = new Harbor(island.Port.Landing).Berth;
            var frame = new MotionFrame { Boat = berth, BoatTo = berth };
            var sled = new Body(island.Works.Ballast, island.Works.Lock.Base);
            frame.Bodies[(int)BodyId.Ballast] = new BodyDrive(sled, Mechanics.BallastKg,
                Mechanics.BallastHalf, 1, default, 0, fixedBody: true);
            for (int d = 0; d < (int)DoorId.Count; d++)
                frame.Guides[d] = Mechanics.Drive((DoorId)d, island.Works, default, false, false, false);
            using var contacts = new Journey.SurveyContacts();
            contacts.Bind(island, frame);
            var report = new ContactReport();
            float wet = 0;
            const int stride = 16;
            int steps = (int)MathF.Ceiling(a.Distance(b) * stride);
            for (int direction = -1; direction <= 1; direction += 2)
            {
                Point start = direction < 0 ? b : a;
                Point run = (b - a) * direction;
                Body sailor = default;
                for (int j = -12; j <= steps + 12; j++)
                {
                    Point p = start + run * (j / (float)steps);
                    var old = island.Natural(p);
                    var s = island.Sample(p);
                    if (old.Flow.Length > .15f) wet = MathF.Max(wet, old.Depth);
                    if (j == -12) sailor = new Body(p, s.Y, support: Support.Ground);
                    if (s.Depth != 0 || !s.Flow.Equals(old.Flow) ||
                        MathF.Abs(s.Y - sailor.Y) > .65f * run.Length / steps + .001f)
                        throw new System.IO.InvalidDataException($"Interrupted trunk at {p} on {island.Seed}");
                    frame.Bodies[0] = new BodyDrive(sailor, Mechanics.SailorKg, Mechanics.SailorRadius,
                        Mechanics.SailorHeight, (p - sailor.Position) * Rules.Hz, (s.Y - sailor.Y) * Rules.Hz);
                    report.Begin();
                    contacts.Solve(frame, report);
                    sailor = report.Read(BodyId.Seat0, frame.Bodies[0]);
                    if (!sailor.On(Support.Ground) || sailor.Position.Distance(p) > .001f ||
                        MathF.Abs(sailor.Y - s.Y) > .001f)
                        throw new System.IO.InvalidDataException($"Blocked trunk at {p} on {island.Seed}");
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
            // The diversion must work even if every shutter is down.
            for (int d = 0; d < (int)DoorId.Count; d++)
            {
                Guide g = Mechanics.Drive((DoorId)d, island.Works, default, false, false, false);
                var o = g.Opening;
                Point half = o.Outward.X == 0 ? new Point(o.HalfWidth, g.Depth / 2) :
                                                 new Point(g.Depth / 2, o.HalfWidth);
                solids.Add(new Block(o.Center, half, o.Base + g.Height));
            }
            foreach (var tree in island.Trees)
                if (tree.At.Squared < 155 * 155)
                {
                    float r = Rules.Clamp(tree.Height * .028f, .08f, .55f);
                    solids.Add(new Block(tree.At, new Point(r, r), tree.Height));
                }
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
                    if (island.Relief.InsideRock(p, s.Y, .81f) ||
                        island.Relief.Blocked(p, s.Y, p, s.Y, .81f, Mechanics.SailorHeight) ||
                        s.Depth > .01f || j > 0 && MathF.Abs(s.Y - last) > .32f ||
                        island.Sample(p + along.Right * .8f).Depth > .01f ||
                        island.Sample(p - along.Right * .8f).Depth > .01f) return false;
                    last = s.Y;
                }
                return true;
            }
            bool wasOpen = false;
            foreach (var path in island.Atlas.Ancients.Sites)
            {
                if (path.Kind != Feature.Causeway && path.Kind != Feature.Stair) continue;
                Point v = path.Direction * path.Radius;
                Point a = Snap(island.Frame.ToWorld(path.At - v)), b = Snap(island.Frame.ToWorld(path.At + v));
                if (a.Equals(from) && b.Equals(to) || a.Equals(to) && b.Equals(from)) wasOpen = true;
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
            Require(wasOpen && length > Stonework.Bay && length == Distance(to, from),
                    $"No two-way loaded diversion around {at} on {island.Seed}");
            return length;
        }
    }
}
