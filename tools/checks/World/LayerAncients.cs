using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckAncients(SurveyedIsland island)
        {
            CheckGateWatch(island);
            // Strip the landing offer down to its natural compass and origin.
            // A later town, a different bank on the same bearing or damage to
            // the surviving walls must not rewrite the intact construction.
            IslandAtlas atlas = island.Atlas;
            var empty = new Offer(island.Frame, default, default, default, 0, 0, 0, 0, 0, 0);
            Plan Blank(Terrain land) => new Plan(land, island.Region, empty, 0, new List<string>());
            var plan = Blank(island.Land);
            var intact = BeforeTime.Raise(plan, atlas.Land, atlas.Plants, atlas.Animals, CancellationToken.None);
            Require(atlas.Ancients.Sites.SequenceEqual(intact.Sites), "Ancient sites depend on later occupation");
            var built = new SurveyedIsland(plan);
            int low = int.MaxValue, high = int.MinValue, tied = 0;
            var zones = new HashSet<Precinct>();
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                var a = intact[i];
                var b = atlas.Ancients[i];
                Require(a.Zone == b.Zone && a.LevelCm == b.LevelCm && a.WallCm == b.WallCm &&
                        a.Floor == b.Floor && a.Traffic == b.Traffic && a.Bond == b.Bond,
                        "Changed ancient footprint");
                if (a.Zone == Precinct.Wild) continue;
                zones.Add(a.Zone);
                low = Math.Min(low, a.LevelCm);
                high = Math.Max(high, a.LevelCm);
                var floor = built.Sample(island.Frame.ToWorld(SurveyGrid.At(i)));
                int support = Geometry.Fraction(BeforeTime.Bearing(atlas.Land[i]));
                if (a.Bond > support) tied++;
                Require(a.WallCm < Geometry.Round(100 * Stonework.Thickness) ?
                        a.Bond == support : a.Bond >= support, "Bond disagrees with the measured foundation");
                Require(a.Floor > 0 && a.Bond > 0 && (a.Zone == Precinct.Bridge ||
                        MathF.Abs(floor.Y - a.LevelCm * 0.01f) <= 0.0051f), "Unsupported ancient floor");
            }
            Require(tied > 0, "No transverse courses carry any load");
            Require(zones.IsSupersetOf(new[] { Precinct.Road, Precinct.Gate, Precinct.Cistern, Precinct.Court,
                Precinct.Sanctuary, Precinct.Tower, Precinct.Shrine, Precinct.Gallery }), "Missing occupied precinct");
            foreach (var site in intact.Sites)
            {
                Require(site.Kind != Feature.Door && site.Kind != Feature.None && site.Why != Cause.None &&
                        site.From < Epoch.Ancients && (uint)site.Source < SurveyGrid.Count &&
                        SurveyGrid.Owner(site.At) >= 0 && site.Height > 0 && site.Radius > 0 &&
                        MathF.Abs(site.Direction.Squared - 1) < 0.001f, "Untraced work or false opening");
                if (site.Kind is Feature.Bridge or Feature.Roof or Feature.Watchtower or Feature.Shrine or Feature.Quarry) continue;
                var ground = built.Sample(built.Frame.ToWorld(site.At));
                Require(MathF.Abs(site.Y - ground.Y) < 0.015f, $"Floating {site.Kind} at {site.At} on {island.Seed}");
            }
            CheckAncientFabric(built, intact);
            CheckWaterCourt(island);
            CheckAncientContacts(island, built, intact);
            CheckOffering(island, intact);
            CheckAncientQuarry(Blank(island.Land), atlas, intact);
            float roads = CheckAncientRoutes(built, intact, atlas.Land);

            // Halve the collector's rainfall on a copy. Keep river stages,
            // soil, plant cover and traffic fixed to isolate the catchment.
            var c = island.Climate;
            var climate = new Climate(c.RainMm / 2, c.Latitude, c.DaylightHours, c.Humidity, c.HeatC);
            var drought = new Terrain(island.Seed, island.Land.Scale, climate, island.Land.Wind);
            Array.Copy(island.Land.Cells, drought.Cells, Terrain.Length);
            // The bank diagonal is part of the bearing under the wall.
            // Copy the receiver map too, or the control changes its footing.
            if (island.Land.ChannelBanks) drought.FitBanks(atlas.Land.Cells.ToArray());
            var dry = Blank(drought);
            var reduced = BeforeTime.Raise(dry, atlas.Land, atlas.Plants, atlas.Animals, CancellationToken.None);
            float depth = CheckAncientSupply(built, intact, atlas.Land);
            float less = CheckAncientSupply(new SurveyedIsland(dry), reduced, atlas.Land);
            Require(less < depth, $"Rainfall did not reduce stored water on {island.Seed} ({depth} to {less} m)");
            Require(plan.Walls.SequenceEqual(dry.Walls) && plan.Works.Equals(dry.Works),
                    $"Changing catchment rainfall moved a wall or mechanism on {island.Seed}");

            // Check the actual occupied and weathered collision map separately.
            var walk = Proof.Verify(island, CancellationToken.None);
            int gained = Walks.District(island);
            var view = new Approach(island, Woods.For(island)).Walk();
            int spans = intact.Sites.Count(s => s.Kind == Feature.Bridge);
            int quarried = intact.Sites.Count(s => s.Kind == Feature.Quarry);
            Console.WriteLine($"Ancients {island.Seed} sites={intact.Sites.Count} zones={zones.Count} " +
                $"relief={(high - low) * 0.01f:F1}m cuts={quarried} roads={roads:F1}m spans={spans} tank={depth:F2}/{less:F2}m " +
                $"floor={walk.Added}/{gained}m² passages={walk.Long}/{walk.Short}m eye={view.Confirmed}");
        }

        // A dry site need not naturally have a projecting block. Add
        // one at the outlying tower on a copy. The builders must remove
        // that particular block and leave the remote district alone.
        static void CheckAncientQuarry(Plan copy, IslandAtlas atlas, LayerMap<AncientCell> intact)
        {
            var tower = intact.Sites.Single(s => s.Kind == Feature.Watchtower);
            var block = new SiteRecord
            {
                At = tower.At, Y = atlas.Land[tower.Cell].Height, Direction = tower.Direction,
                Radius = 0.45f, Height = 0.8f, Kind = Feature.Boulder, Why = Cause.Rockfall,
                Subtype = (byte)atlas.Land[tower.Cell].Rock, Source = tower.Cell, From = Epoch.Land
            };
            var land = atlas.Land.AppendSites(new[] { block });
            var revised = BeforeTime.Raise(copy, land, atlas.Plants, atlas.Animals, CancellationToken.None);
            bool Added(SiteRecord s) => s.Kind == Feature.Quarry && s.Parent == land.Sites.Count;
            var cut = revised.Sites.Single(Added);
            Require(cut.Why == Cause.Foundation && cut.From == Epoch.Land && cut.Source == block.Cell &&
                    cut.At.Equals(block.At) && cut.Direction.Equals(block.Direction) && cut.Y == block.Y &&
                    cut.Subtype == block.Subtype && cut.Radius == block.Radius && cut.Height == block.Height &&
                    revised.Sites.Where(s => !Added(s)).SequenceEqual(intact.Sites),
                    "An obstruction at the tower moved the district or lost its quarry record");
        }

        static void CheckAncientFabric(SurveyedIsland built, LayerMap<AncientCell> map)
        {
            var walls = map.Sites.Where(s => s.Kind == Feature.Wall).ToArray();
            Require(walls.Length == built.Walls.Count, "Wall count changed at ancient handoff");
            Point Local(Point axis) => built.Frame.North.Right * axis.X + built.Frame.North * axis.Z;
            for (int i = 0; i < walls.Length; i++)
            {
                var s = walls[i];
                var wall = built.Walls[i];
                Point half = Local(s.Direction) * s.Radius;
                Require(s.At.Equals(built.Frame.ToGeographic(wall.Center)) &&
                        MathF.Abs(s.Y + s.Height - wall.Top) < 0.001f &&
                        MathF.Abs(wall.Half.Dot(half.Unit) - s.Radius) < 0.001f &&
                        map[s.Cell].WallCm >= Geometry.Round(100 * s.Height),
                        $"Wall {i} lost centre, course or bearing");
            }
            foreach (var roof in map.Sites.Where(s => s.Kind == Feature.Roof))
            {
                foreach (int side in new[] { -1, 1 })
                {
                    Point seat = built.Frame.ToWorld(roof.At + roof.Direction.Right * (roof.Radius * side));
                    Require(built.Walls.Any(w => w.Center.Distance(seat) < 0.001f &&
                               w.Top >= roof.Y + roof.Height), "Gallery spans an unsupported end");
                }
            }
            var w = built.Works;
            Portal[] doors = { w.Entrance, w.Lock, w.Shortcut, w.Sluice };
            GateSize[] sizes = { GateSize.Outer, GateSize.Grille, GateSize.Grille, GateSize.Sluice };
            var gates = map.Sites.Where(s => s.Kind == Feature.Gate).OrderBy(s => s.Subtype).ToArray();
            Require(gates.Length == doors.Length, "Missing or duplicate aperture");
            for (int j = 0; j < doors.Length; j++)
            {
                var gate = gates[j];
                var d = doors[j];
                Require(gate.Subtype == j && gate.At.Equals(built.Frame.ToGeographic(d.Center)) &&
                        Local(gate.Direction).Distance(d.Outward) < 0.001f && gate.Y == d.Base &&
                        gate.Radius == d.HalfWidth && gate.Height == sizes[j].Height, "Mismatched shutter");
            }
            var fittings = map.Sites.Where(s => s.Kind == Feature.Mechanism).OrderBy(s => s.Subtype).ToArray();
            Point[] controls = { w.Pan, w.Ballast, w.Plate, w.Barrel, w.Latch };
            Require(fittings.Length == controls.Length, "Control count");
            for (int j = 0; j < controls.Length; j++)
                Require(fittings[j].Subtype == j + 1 && fittings[j].At.Equals(built.Frame.ToGeographic(controls[j])),
                        "Lost physical control");
            Require(map.Sites.Single(s => s.Kind == Feature.Treasure).At.Equals(built.Frame.ToGeographic(w.Chest)),
                    "Coffer in the wrong chamber");
            foreach (var kind in new[] { Feature.Shrine, Feature.Guardian })
            {
                Point inner = built.Frame.ToWorld(map.Sites.Single(s => s.Kind == kind && s.Subtype == 1).At);
                Point outer = built.Frame.ToWorld(map.Sites.Single(s => s.Kind == kind && s.Subtype == 2).At);
                Require(built.Walls.Any(wall => wall.Contains(inner, 7)) &&
                        !built.Walls.Any(wall => wall.Contains(outer, 1.6f)) &&
                        built.Sample(inner).Depth == 0 && built.Sample(outer).Depth == 0,
                        $"Unsupported {kind} inside or outside");
            }
        }

        static void CheckAncientContacts(SurveyedIsland island, SurveyedIsland built, LayerMap<AncientCell> map)
        {
            var piers = new List<HistoricalSlab>();
            var cuts = new HashSet<int>();
            // A perimeter wall extends beyond the last occupied bay.
            // Even the outer half must be clear of unquarried projections.
            foreach (var rock in island.Relief.Rocks)
                Require(!built.Walls.Any(w => BeforeTime.Intersects(rock, w.Center, Geometry.East, w.Half.X, w.Half.Z)),
                        $"Rock under a wall on {built.Seed} at {rock.Center}");
            foreach (var s in map.Sites)
            {
                if (s.Kind == Feature.Quarry)
                {
                    var original = island.Atlas.Land.Sites[s.Parent - 1];
                    Require(cuts.Add(s.Parent) && !island.Atlas.Exposed(s.Parent - 1) &&
                            original.Kind is Feature.Boulder or Feature.Outcrop && s.Source == original.Cell &&
                            s.At.Equals(original.At) && s.Direction.Equals(original.Direction) && s.Y == original.Y &&
                            s.Radius == original.Radius && s.Height == original.Height && s.Subtype == original.Subtype,
                            "Quarry lost its geological parent");
                }
                if (s.Kind is not (Feature.Watchtower or Feature.Shrine or Feature.Roof or Feature.Bridge)) continue;
                var solid = new HistoricalSlab(s, built.Frame);
                if (s.Kind == Feature.Roof)
                {
                    for (int x = -5; x <= 5; x += 2)
                    for (int z = -5; z <= 5; z += 2)
                    {
                        var floor = built.Sample(solid.Center + new Point(x, z));
                        Require(solid.Bottom - floor.Y > 2.4f, "Roof blocks the loaded walk");
                    }
                    continue;
                }
                Require(island.Relief.Masonry.Any(m => m.Kind == s.Kind && m.Center.Equals(solid.Center) &&
                        m.Half.Equals(solid.Half) && m.Top == solid.Top && m.Bottom == solid.Bottom),
                        "Mount lost a freestanding contact");
                if (solid.Pier) piers.Add(solid);
                else
                {
                    // The channel can regrow a trunk through an intact
                    // deck. Cross both ways with the live stem inventory,
                    // including the metre of dry bank beyond either end.
                    var ground = new Ground(island, !island.Port.Abandoned);
                    Point run = solid.Along * (solid.Half.X + 1);
                    const float body = 0.3149f;
                    for (int lane = -6; lane <= 6; lane++)
                    {
                        Point at = solid.Center + solid.Along.Right * ((solid.Half.Z - body) * lane / 6);
                        Require(ground.Clear(at - run, at + run, body) && ground.Clear(at + run, at - run, body),
                                $"Blocked ancient span on {built.Seed} at {at}");
                    }
                }
                // Scan both bridge ends and all four sides of the square
                // plinths every decimetre, including the oblique corners.
                int samples = (int)MathF.Ceiling(solid.Half.Z * 20);
                for (int i = 0; i <= samples; i++)
                foreach (int side in new[] { -1, 1 })
                {
                    float offset = (2f * i / samples - 1) * solid.Half.Z;
                    Point a = solid.Along * (side * solid.Half.X);
                    Point b = solid.Along.Right * offset;
                    void Seat(Point p)
                    {
                        var floor = island.Sample(p);
                        Require(floor.Depth < 0.01f && solid.Bottom <= floor.Y &&
                                (solid.Pier || MathF.Abs(solid.Top - floor.Y) < 0.1f),
                                $"Unsupported {s.Kind} on {built.Seed} at {p} ({solid.Bottom - floor.Y:F3} m)");
                    }
                    Seat(solid.Center + a + b);
                    if (solid.Pier) Seat(solid.Center + (a + b).Right);
                }
            }
            foreach (var s in map.Sites)
            {
                if (s.Kind is not (Feature.Road or Feature.Bridge or Feature.Stair or Feature.Causeway)) continue;
                var a = built.Frame.ToWorld(s.At - s.Direction * s.Radius);
                var b = built.Frame.ToWorld(s.At + s.Direction * s.Radius);
                foreach (var pier in piers)
                    Require(!pier.Blocks(a, pier.Bottom, b, pier.Bottom, 0.81f, 2),
                            $"Ancient {s.Kind} intersects {pier.Kind} on {built.Seed}");
            }
        }

        // The offering is around a short screen. Walk both returns after
        // weathering with the altar, trees and overhead contacts in place.
        static void CheckOffering(SurveyedIsland island, LayerMap<AncientCell> map)
        {
            var altar = map.Sites.Single(s => s.Kind == Feature.Shrine && s.Subtype == 1);
            Point foot = island.Frame.ToWorld(altar.At);
            Point axis = (island.Frame.ToWorld(altar.At + altar.Direction) - foot).Unit;
            Point entry = foot + axis * 6;
            Require(island.Walls.Any(w => w.Contains(foot + axis * 3)), "Missing offering screen");
            foreach (int sign in new[] { -1, 1 })
            {
                Point side = axis.Right * sign;
                Point last = entry;
                foreach (Point end in new[] { entry + side * 4, foot + side * 4, foot + side * 2 })
                {
                    int steps = (int)MathF.Ceiling(last.Distance(end) * 2);
                    Point start = last;
                    float y = island.Sample(last).Y;
                    for (int i = 1; i <= steps; i++)
                    {
                        Point p = start + (end - start) * (i / (float)steps);
                        var floor = island.Sample(p);
                        Require(floor.Depth <= 0.01f && MathF.Abs(floor.Y - y) <= 0.58f * last.Distance(p) + 0.055f &&
                                !island.Relief.Blocked(last, y, p, floor.Y, 0.81f, 2) &&
                                !island.Walls.Any(w => w.Contains(p, 0.81f)) &&
                                !island.Trees.Any(t => p.Distance(t.At) < 1.25f),
                                $"Obstructed offering on {island.Seed} at {p} ({floor.Y - y:F3} m)");
                        last = p;
                        y = floor.Y;
                    }
                }
            }
        }

        static float CheckAncientRoutes(SurveyedIsland built, LayerMap<AncientCell> map, LayerMap<LandCell> land)
        {
            var connected = new List<Point> { built.Frame.ToGeographic(built.Works.Entrance.Center) };
            bool Reached(Point p) => connected.Any(q => p.Distance(q) < 0.002f);
            var roads = new List<(Point A, Point B)>();
            float metres = 0;
            foreach (var s in map.Sites)
            {
                if (s.Kind is not (Feature.Road or Feature.Stair or Feature.Causeway or Feature.Bridge)) continue;
                Point a = s.At - s.Direction * s.Radius;
                Point b = s.At + s.Direction * s.Radius;
                if (s.Kind == Feature.Bridge)
                {
                    LandCell gap = land[s.Source];
                    Require(land[SurveyGrid.Index(a)].Depth == 0 && land[SurveyGrid.Index(b)].Depth == 0 &&
                            s.Y - s.Height > Math.Max(gap.BedCm, gap.WaterCm) * 0.01f &&
                            (gap.Depth >= 0.15f || (gap.Form & (Landform.Ravine | Landform.Canyon)) != 0) &&
                            map[s.Cell].Zone == Precinct.Bridge, "Span without two banks and a clear gap");
                }
                else
                {
                    var first = built.Sample(built.Frame.ToWorld(a));
                    var last = built.Sample(built.Frame.ToWorld(b));
                    float grade = (last.Y - first.Y) / (2 * s.Radius);
                    Require(MathF.Abs(grade - s.Subtype / 200f) <= 0.003f, "Route grade disagrees with the floor");
                    // A grade between the ends can hide a step at the join
                    // with a rigid bed. Test each shoulder at walking scale.
                    int steps = (int)MathF.Ceiling(4 * s.Radius);
                    float run = 2 * s.Radius / steps;
                    for (int side = -1; side <= 1; side++)
                    {
                        Point edge = a + s.Direction.Right * (0.72f * side);
                        float y = built.Sample(built.Frame.ToWorld(edge)).Y;
                        for (int n = 1; n <= steps; n++)
                        {
                            Point p = built.Frame.ToWorld(edge + s.Direction * (n * run));
                            var floor = built.Sample(p);
                            Require(floor.Depth <= 0.01f, $"Wet {s.Kind} on {built.Seed} at {p} ({floor.Depth:F3} m)");
                            Require(MathF.Abs(floor.Y - y) <= 0.58f * run + 0.055f,
                                    $"Broken {s.Kind} on {built.Seed}, side {side} at {p} ({floor.Y - y:F3} m over {run:F3} m)");
                            y = floor.Y;
                        }
                    }
                }
                if (s.Kind is not (Feature.Road or Feature.Bridge)) continue;
                roads.Add((a, b));
                metres += 2 * s.Radius;
            }
            while (roads.Count > 0)
            {
                int before = roads.Count;
                for (int i = roads.Count - 1; i >= 0; i--)
                {
                    var (a, b) = roads[i];
                    if (!Reached(a) && !Reached(b)) continue;
                    connected.Add(a);
                    connected.Add(b);
                    roads.RemoveAt(i);
                }
                Require(roads.Count < before, "Disconnected service road");
            }
            bool Served(SiteRecord s) => connected.Any(p => MathF.Abs(s.At.Distance(p) - s.Radius - 1.2f) < 0.001f);
            Require(Served(map.Sites.Single(s => s.Kind == Feature.Watchtower)) &&
                    Served(map.Sites.Single(s => s.Kind == Feature.Shrine && s.Subtype == 2)),
                    "Unserved lookout or shrine");
            return metres;
        }

        static float CheckAncientSupply(SurveyedIsland built, LayerMap<AncientCell> map, LayerMap<LandCell> land)
        {
            var collector = map.Sites.Single(s => s.Kind == Feature.Terrace && s.Why == Cause.Water);
            var channel = map.Sites.Single(s => s.Kind == Feature.Canal);
            var tank = map.Sites.Single(s => s.Kind == Feature.Cistern);
            var head = built.Sample(built.Frame.ToWorld(channel.At - channel.Direction * channel.Radius));
            var toe = built.Sample(built.Frame.ToWorld(channel.At + channel.Direction * channel.Radius));
            var middle = built.Sample(built.Frame.ToWorld(channel.At));
            var storage = built.Sample(built.Frame.ToWorld(tank.At));
            float fall = channel.Subtype * 0.001f * channel.Radius;
            Require(middle.Depth > 0 && MathF.Abs(head.Water - middle.Water - fall) < 0.011f &&
                    MathF.Abs(middle.Water - toe.Water - fall) < 0.011f,
                    $"Broken collector gradient on {built.Seed}");
            float area = (collector.Radius * 2) * collector.Subtype;
            float yield = built.Climate.RainMm * 0.001f * area * (0.55f + 0.25f * land[tank.Source].Resistance / 255f);
            float depth = yield / (4 * tank.Radius * tank.Radius);
            Require(tank.Source == collector.Cell && channel.Source == collector.Cell &&
                    collector.Y > head.Water && head.Water > toe.Water && toe.Y > storage.Water &&
                    head.Depth > 0 && toe.Depth > 0 && MathF.Abs(storage.Depth - tank.Height) < 0.011f &&
                    MathF.Abs(tank.Height - MathF.Min(0.85f, depth)) <= 0.0051f,
                    $"Unsupported catchment, gradient or storage on {built.Seed}");
            return tank.Height;
        }
    }
}
