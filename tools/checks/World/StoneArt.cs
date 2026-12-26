using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Checks.Journey;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckStoneArt(SurveyedIsland island)
        {
            var atlas = island.Atlas;
            var sites = atlas.Ruins.Sites.ToArray();
            var walls = island.FinishedWalls.ToArray();
            var first = StoneMesh(island, out var ground);
            long size = first.Vertices.Length * 40L + first.Indices.Length * 4L;
            Require(first.Indices.Length / 3 <= 215000 && size <= 21 * 1024 * 1024,
                    $"Stone batch over budget on {island.Seed}, {first.Indices.Length / 3} triangles {size} bytes");
            var proof = new StoneFit(island, ground, first);
            proof.Verify();
            CheckStoneFinish(island, first);
            CheckOuterWorks(island, first);
            // Before changing one fracture, prove that the unmodified
            // trial preserves the source survey down to the fitted normals.
            var unchanged = new StoneTrial(island, atlas.Ruins);
            var again = StoneMesh(unchanged, out _);
            Require(first.Indices.AsSpan().SequenceEqual(again.Indices) &&
                    MemoryMarshal.AsBytes(first.Vertices.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(again.Vertices.AsSpan())),
                    "Identical survey fitted different masonry");
            CheckAbutments(island, unchanged);

            // Change just a wet wall cell, without rerolling the island,
            // recomputing exposure or changing a single contact.
            int cell = sites.First(s => s.Kind == Feature.Ruin).Cell;
            var altered = atlas.Ruins.Cells.ToArray();
            altered[cell].Damp = altered[cell].Damp < 128 ? byte.MaxValue : (byte)0;
            var changed = StoneMesh(new StoneTrial(island, new LayerMap<RuinCell>(altered, sites)), out _);
            Point dampAt = island.Frame.ToWorld(SurveyGrid.At(cell));
            int dyed = 0, remote = 0;
            Require(first.Indices.Length == changed.Indices.Length, "Wetness changed the course count");
            for (int i = 0; i < first.Indices.Length; ++i)
            {
                // A pigment change can split or weld otherwise equal corners.
                ref readonly var a = ref first.Vertices[first.Indices[i]];
                ref readonly var b = ref changed.Vertices[changed.Indices[i]];
                Require(a.X == b.X && a.Y == b.Y && a.Z == b.Z && a.NX == b.NX &&
                        a.NY == b.NY && a.NZ == b.NZ && a.Material == b.Material, "Damp altered a fitted face");
                bool different = a.R != b.R || a.G != b.G || a.B != b.B;
                float distance = dampAt.Distance(new Point(a.X, a.Z));
                if (different && distance < 5) dyed++;
                if (distance < 24) continue;
                Require(!different, "Damp changed distant masonry");
                remote++;
            }
            Require(dyed > 0 && remote > 0, "No local wash or no distant control");
            SiteRecord roof = sites.FirstOrDefault(s => s.Kind == Feature.Roof);
            if (roof.Kind == Feature.Roof)
            {
                var rest = sites.Where(s => s.Kind != Feature.Roof || s.Parent != roof.Parent).ToArray();
                var open = StoneMesh(new StoneTrial(island, new LayerMap<RuinCell>(atlas.Ruins.Cells.ToArray(), rest)), out _);
                var plate = new HistoricalSlab(roof, island.Frame);
                Require(StoneFit.Covered(first, plate) && !StoneFit.Covered(open, plate),
                        "A lost roof still shades the passage");
            }
            Require(atlas.Ruins.Sites.SequenceEqual(sites) && island.FinishedWalls.SequenceEqual(walls) &&
                    atlas.Ruins[cell].Damp != altered[cell].Damp, "Stone fit modified the survey");
            Console.WriteLine($"Stone {island.Seed} {walls.Length} walls, {proof.Roofs} supported roofs, " +
                $"{proof.Spans} crossings, {dyed} damp corners, {first.Indices.Length / 3} triangles, {size} bytes");
        }

        static void CheckAbutments(SurveyedIsland island, StoneTrial unchanged)
        {
            var raw = island.Walls;
            var fitted = island.FinishedWalls;
            for (int i = 0; i < fitted.Count; ++i)
            {
                var crown = fitted.Profile(i);
                if (crown.Stepped && crown.Bed.Top == raw[i].Top)
                    Require(MathF.Abs(crown.Upper.Top - raw[i].Top - Stonework.Thickness) < .001f,
                            "A single return holds more than one new course above the existing bed");
            }
            CheckRetreat(island);
            var first = new StoneTrial(island, island.Atlas.Ruins, bare: true);
            Require(Woods.For(first).Trunks.SequenceEqual(Woods.For(unchanged).Trunks),
                    "Fitting a surviving upper course changed the earlier fall of rubble");
            foreach (var tree in Woods.For(island).Trunks)
                for (int i = 0; i < fitted.Count; ++i)
                    Require(!fitted[i].Contains(tree.At, tree.Radius), "A tree rooted through standing stone");

            // Drop only the transverse support to the original jamb level.
            // A higher cheek must come down with it. Neither its foot, the
            // opening nor the distant returns can have moved.
            foreach (var gate in new[] { island.Works.Lock, island.Works.Shortcut })
            foreach (int side in new[] { -1, 1 })
            {
                Point along = gate.Outward.Right * side;
                Point joint = gate.Center + along * (Stonework.Bay / 2);
                Point edge = gate.Center + along * (gate.HalfWidth + .1f);
                int j = 0;
                while (j < raw.Count && (!raw[j].Contains(edge) || !raw[j].Contains(joint))) ++j;
                if (j == raw.Count || raw[j].Top == fitted[j].Top) continue;
                var lowered = raw.ToArray();
                for (int k = 0; k < lowered.Length; ++k)
                {
                    var arm = lowered[k];
                    if (arm.Top > raw[j].Top && arm.Contains(joint) &&
                        Abs(arm.Half.Dot(gate.Outward)) > Abs(arm.Half.Dot(along)))
                        lowered[k] = new Block(arm.Center, arm.Half, raw[j].Top);
                }
                var weaker = new StoneTrial(island, island.Atlas.Ruins, lowered);
                var refit = weaker.FinishedWalls;
                Require(refit[j].Equals(raw[j]) && fitted[j].Center.Equals(raw[j].Center) &&
                        fitted[j].Half.Equals(raw[j].Half) && fitted[j].Top > raw[j].Top,
                        $"A grille pier lost its transverse bearing at {joint}");
                for (int k = 0; k < raw.Count; ++k)
                    if (raw[k].Center.Distance(joint) > Stonework.Bay * 2)
                        Require(fitted.Profile(k).Equals(refit.Profile(k)), "A distant pier changed its head");
            }
        }

        // A fall of less than a full course cannot, on its own,
        // take the head off a wall. Heal that crack at the same
        // age and slope and keep a control outside its cell.
        static void CheckRetreat(SurveyedIsland island)
        {
            var walls = island.FinishedWalls;
            var ruin = island.Atlas.Ruins;
            int first = 0;
            while (first < ruin.Sites.Count && ruin.Sites[first].Kind != Feature.Ruin) ++first;
            for (int i = 0; i < walls.Count; ++i)
            {
                var wall = walls[i];
                if (walls.Profile(i).Bed.Top >= island.Walls[i].Top) continue;
                Point axis = wall.Half.X > wall.Half.Z ? new Point(1, 0) : new Point(0, 1);
                Point end = axis * (Stonework.Bay / 2);
                float a = island.Sample(wall.Center - end).Y, b = island.Sample(wall.Center + end).Y;
                if (Max(Max(a, b), island.Sample(wall.Center).Y) - Min(a, b) >= Stonework.Thickness) continue;
                int cell = ruin.Sites[first + i].Cell;
                var joints = ruin.Cells.ToArray();
                joints[cell].Fracture = 0;
                var intact = new LayerMap<RuinCell>(joints, ruin.Sites.ToArray());
                var refit = new StoneTrial(island, intact, island.Walls).FinishedWalls;
                Require(!refit.Profile(i).Stepped && refit.SequenceEqual(walls),
                        $"A sound end came down without a full drop at {wall.Center} on {island.Seed}");
                for (int j = 0; j < walls.Count; ++j)
                    if (wall.Center.Distance(walls[j].Center) > Stonework.Bay * 2)
                        Require(refit.Profile(j).Equals(walls.Profile(j)), "One fracture moved a distant bearing");
                return;
            }
        }

        static Chunk StoneMesh(IIsland island, out Chunk ground)
        {
            var shop = new Workshop(island);
            ground = shop.Landscape().First();
            shop.Masonry();
            var result = shop.Take();
            result.Flagstones = shop.Flagstones;
            return result;
        }

        sealed class StoneTrial : IIsland, IIslandLevels, IRockSurvey, IStonework, ILayeredIsland, IIslandRelief
        {
            readonly SurveyedIsland source;
            public IslandAtlas Atlas { get; }
            public IslandRelief Relief { get; }
            public StoneTrial(SurveyedIsland island, LayerMap<RuinCell> ruins,
                              IReadOnlyList<Block> walls = null, bool bare = false)
            {
                source = island;
                var a = island.Atlas;
                Atlas = new IslandAtlas(a.Land, a.Plants, a.Animals, a.Ancients, ruins,
                                        a.Regrowth, a.Wildlife, a.Town,
                                        a.JointedRock, a.BeddedRock, a.RegionalFlora, a.StandHistory);
                Relief = new IslandRelief(Atlas, Frame, Sample);
                Walls = walls ?? island.Walls;
                FinishedWalls = bare ? Walls : walls == null ? island.FinishedWalls : Stonework.Fit(this);
            }
            public ulong Seed => source.Seed;
            public Geography Frame => source.Frame;
            public Climate Climate => source.Climate;
            public Port Port => source.Port;
            public Works Works => source.Works;
            public Farm Farm => source.Farm;
            public IReadOnlyList<Plot> Plots => source.Plots;
            public IReadOnlyList<Block> Walls { get; }
            public IReadOnlyList<Block> FinishedWalls { get; }
            public IReadOnlyList<Stem> Trees => source.Trees;
            public IReadOnlyList<Point> Road => source.Road;
            public Surface Sample(Point p) => source.Sample(p);
            public float Elevation(Point p, out float water) => ((IIslandLevels)source).Elevation(p, out water);
            public Bedrock RockAt(Point p) => ((IRockSurvey)source).RockAt(p);
            public Point PrevailingWind => ((IRockSurvey)source).PrevailingWind;
        }

        // Independently recover the rendered ground, rather than treating
        // a chart sample as proof that the art is touching the same plane.
        sealed class StoneFit
        {
            readonly SurveyedIsland island;
            readonly Chunk ground, mesh;
            readonly Dictionary<(int, int), List<int>> triangles = new(), points = new();
            public int Roofs, Spans;

            static int Tile(float x) => (int)Floor(x * .25f);
            static Point At(Vertex a) => new Point(a.X, a.Z);
            static V Position(Vertex a) => new V(a.X, a.Y, a.Z);
            static V Normal(Vertex a) => new V(a.NX, a.NY, a.NZ);
            static void Add(Dictionary<(int, int), List<int>> grid, int x, int z, int id)
            {
                if (!grid.TryGetValue((x, z), out var group)) grid.Add((x, z), group = new List<int>());
                group.Add(id);
            }
            Vertex FloorAt(int i) => ground.Vertices[ground.Indices[i]];
            public StoneFit(SurveyedIsland island, Chunk ground, Chunk mesh)
            {
                this.island = island; this.ground = ground; this.mesh = mesh;
                for (int i = 0; i < ground.Indices.Length; i += 3)
                {
                    var a = FloorAt(i); var b = FloorAt(i + 1); var c = FloorAt(i + 2);
                    int x0 = Tile(Min(a.X, Min(b.X, c.X))), x1 = Tile(Max(a.X, Max(b.X, c.X)));
                    int z0 = Tile(Min(a.Z, Min(b.Z, c.Z))), z1 = Tile(Max(a.Z, Max(b.Z, c.Z)));
                    for (int z = z0; z <= z1; ++z)
                    for (int x = x0; x <= x1; ++x) Add(triangles, x, z, i);
                }
                for (int i = 0; i < mesh.Vertices.Length; ++i)
                {
                    var v = mesh.Vertices[i];
                    Require(Rules.Finite(Position(v).LengthSquared()) && Abs(Normal(v).LengthSquared() - 1) < .0001f &&
                            v.Material is 0 or 1 or 2, "Moving or invalid stone corner");
                    Add(points, Tile(v.X), Tile(v.Z), i);
                }
            }

            float Bed(Point p)
            {
                if (triangles.TryGetValue((Tile(p.X), Tile(p.Z)), out var list))
                foreach (int i in list)
                {
                    V a = Position(FloorAt(i)), b = Position(FloorAt(i + 1)), c = Position(FloorAt(i + 2));
                    V n = V.Cross(b - a, c - a);
                    if (n.Y <= 0) continue;
                    V delta = new V(p.X, 0, p.Z) - a;
                    float u = V.Cross(delta, c - a).Y / n.Y, v = V.Cross(b - a, delta).Y / n.Y;
                    if (Min(u, v) >= -.0001f && u + v <= 1.0001f)
                        return a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y);
                }
                throw new InvalidOperationException($"No ground under masonry at {p.X}, {p.Z}");
            }

            IEnumerable<int> CloseIds(Point center, Point half)
            {
                for (int z = Tile(center.Z - half.Z); z <= Tile(center.Z + half.Z); ++z)
                for (int x = Tile(center.X - half.X); x <= Tile(center.X + half.X); ++x)
                {
                    if (!points.TryGetValue((x, z), out var list)) continue;
                    foreach (int i in list)
                    {
                        var v = mesh.Vertices[i];
                        if (Abs(v.X - center.X) <= half.X && Abs(v.Z - center.Z) <= half.Z) yield return i;
                    }
                }
            }

            IEnumerable<Vertex> Near(Point center, Point half) =>
                CloseIds(center, half).Select(i => mesh.Vertices[i]);

            void Clearances()
            {
                var solid = new bool[mesh.Vertices.Length];
                var epsilon = new Point(.001f, .001f);
                foreach (var (wall, bottom) in island.WallContacts())
                foreach (int i in CloseIds(wall.Center, wall.Half + epsilon))
                {
                    float y = mesh.Vertices[i].Y;
                    if (y <= wall.Top + .001f && (!bottom.HasValue || y >= bottom.Value - .001f)) solid[i] = true;
                }
                foreach (var slab in island.Relief.Masonry)
                foreach (int i in CloseIds(slab.Center, slab.Bounds + epsilon))
                {
                    var v = mesh.Vertices[i];
                    if (slab.Contains(At(v), .001f) && v.Y <= slab.Top + .001f && v.Y >= slab.Bottom - .001f)
                        solid[i] = true;
                }
                foreach (var log in island.Relief.Timber)
                foreach (int i in CloseIds(log.Center, log.Bounds + new Point(.035f, .035f)))
                {
                    var v = mesh.Vertices[i];
                    // Allow the shallow split in the skin. The ground
                    // test below still applies to the entire root fan.
                    if (v.Material == 1 && log.Blocks(At(v), v.Y - .035f, At(v), v.Y + .035f, .035f, 0))
                        solid[i] = true;
                }
                var w = island.Works;
                float gap = 0, middle = 0;
                V at = default, worst = default;
                int count = 0;
                bool Latch(Point p) => p.Distance(w.Latch) < .68f;
                for (int i = 0; i < mesh.Vertices.Length; ++i)
                {
                    if (solid[i]) continue;
                    var v = mesh.Vertices[i];
                    if (Latch(At(v))) continue;
                    float h = v.Y - Bed(At(v));
                    if (h > gap) { gap = h; at = Position(v); }
                }
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    int a = mesh.Indices[i], b = mesh.Indices[i + 1], c = mesh.Indices[i + 2];
                    if (solid[a] || solid[b] || solid[c]) continue;
                    V p = (Position(mesh.Vertices[a]) + Position(mesh.Vertices[b]) + Position(mesh.Vertices[c])) / 3;
                    var point = new Point(p.X, p.Z);
                    if (Latch(point)) continue;
                    float h = p.Y - Bed(point);
                    if (h > .05f) ++count;
                    if (h > middle) { middle = h; worst = p; }
                }
                Require(gap <= .05f && count == 0,
                        $"Outside the contact bank on {island.Seed}, corner +{gap:F4} m at {at}, " +
                        $"{count} faces to +{middle:F4} m near {worst}");
            }

            public static bool Covered(Chunk chunk, HistoricalSlab roof)
            {
                // The centre may fall exactly between two boards. Test
                // whole triangles so a roof without a central vertex counts.
                Point probe = roof.Center + new Point(.17f, .31f);
                for (int k = 0; k < chunk.Indices.Length; k += 3)
                {
                    ref readonly var v = ref chunk.Vertices[chunk.Indices[k]];
                    if (v.Y < roof.Bottom - .001f || v.Y > roof.Top + .001f || v.NY > -.75f ||
                        !roof.Contains(At(v), .001f)) continue;
                    Point a = At(v), b = At(chunk.Vertices[chunk.Indices[k + 1]]);
                    Point c = At(chunk.Vertices[chunk.Indices[k + 2]]);
                    float Side(Point x, Point y) => (probe - x).Dot((y - x).Right);
                    if (Max(Side(a, b), Max(Side(b, c), Side(c, a))) <= .0001f) return true;
                }
                return false;
            }

            void Surfaces()
            {
                bool Worn(Point point, float margin)
                {
                    foreach (var v in Near(point, new Point(margin, margin)))
                    {
                        if (v.Material != 0 || v.NY <= .55f) continue;
                        float height = v.Y - Bed(At(v));
                        if (height > .002f && height < .05f) return true;
                    }
                    return false;
                }
                // A dressed slab can be missing on a bend, but an entire
                // kind of road must not disappear into the soil.
                var lanes = island.Atlas.Ruins.Sites.Where(s =>
                    s.Kind is Feature.Causeway or Feature.Stair or Feature.Road);
                foreach (var kind in lanes.GroupBy(s => s.Kind))
                    Require(kind.Any(s => Worn(island.Frame.ToWorld(s.At), .79f)), $"No visible {kind.Key} tread");
                foreach (var s in island.Atlas.Ancients.Sites)
                {
                    if (s.Kind != Feature.Cistern && s.Kind != Feature.Canal &&
                        !(s.Kind == Feature.Terrace && s.Why == Cause.Water)) continue;
                    Point p = island.Frame.ToWorld(s.At);
                    Require(Worn(p, .04f), $"Missing dressed bed of the {s.Kind}");
                }
            }

            // Test the exposed shelf and its neighbouring bay centre at
            // the same elevation, exactly between their two upper beds.
            void Crowns()
            {
                var fitted = island.FinishedWalls;
                if (!Enumerable.Range(0, fitted.Count).Any(i => fitted.Profile(i).Stepped)) return;
                using var contacts = new SurveyContacts();
                contacts.Bind(island, new MotionFrame());
                var ground = new Ground(island, false);
                for (int i = 0; i < fitted.Count; i++)
                {
                    var crown = fitted.Profile(i);
                    if (!crown.Stepped) continue;
                    var wall = fitted[i];
                    var axis = wall.Half.X > wall.Half.Z ? new Point(1, 0) : new Point(0, 1);
                    Point side = axis * System.Math.Sign(crown.Retreat);
                    float end = wall.Half.Dot(axis) - Stonework.Thickness;
                    if (crown.Bed.Top < island.Walls[i].Top)
                    {
                        // A retreat on a downhill end may cut the survey
                        // but never the retained bed or a ladder seat.
                        Require(crown.Upper.Top == island.Walls[i].Top &&
                                crown.Head(wall.Center + side * 2.6f) == crown.Upper.Top,
                            $"Lost a central bearing on {island.Seed} at {wall.Center}");
                        for (int j = 0; j <= 28; j++)
                        for (int lane = -2; lane <= 2; lane++)
                        {
                            Point contact = wall.Center + side * (.25f * j) + axis.Right * (.5f * lane);
                            Require(crown.Bed.Top - island.Sample(contact).Y + .001f >= Stonework.Bearing,
                                $"Undercut the bearing on {island.Seed} at {contact}");
                        }
                    }
                    void Screen(Point at, float y, bool clear)
                    {
                        Point a = at - axis.Right, b = at + axis.Right;
                        var call = new SoundContact(Cue.Bird, b, y).Screened(island, new AcousticScene(a, y, 0));
                        Require(contacts.Clear(a, y, b, y) == clear && ground.Visible(b, y, a, y) == clear &&
                                (call.Obstruction == 0) == clear,
                                $"Contact above {at} at {y} disagrees with the standing masonry on {island.Seed}");
                    }
                    for (int k = 1; k <= crown.Steps; ++k)
                    {
                        var course = crown.Course(k);
                        float below = crown.Course(k - 1).Top;
                        float cut = (course.Center - wall.Center).Dot(side) + course.Half.Dot(axis);
                        Point shelf = wall.Center + side * ((cut + end) * .5f);
                        Require(Near(shelf, new Point(.08f, .08f)).Any(v => Abs(v.Y - below) < .001f),
                                $"Missing the crest of {i} step {k} on {island.Seed}");
                        Screen(shelf, below + .5f, true);
                        Screen(shelf, below - .5f, false);
                        Screen(wall.Center, below + .5f, false);
                        end = cut;
                    }
                }
            }

            public void Verify()
            {
                Crowns();
                Clearances();
                Surfaces();
                Require(mesh.Group == 0 && mesh.CastsShadow && mesh.LeafFlex.Length == 0 &&
                        mesh.Indices.Length % 3 == 0, "Stone escaped its fixed batch");
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    var a = mesh.Vertices[mesh.Indices[i]]; var b = mesh.Vertices[mesh.Indices[i + 1]];
                    var c = mesh.Vertices[mesh.Indices[i + 2]];
                    V n = V.Cross(Position(b) - Position(a), Position(c) - Position(a));
                    if (V.Dot(n, Normal(a)) <= 0 || V.Dot(n, Normal(b)) <= 0 || V.Dot(n, Normal(c)) <= 0 ||
                        a.Material != b.Material || a.Material != c.Material)
                        throw new InvalidOperationException($"Invalid stone face {i / 3} at {Position(a)}, {Position(b)}, {Position(c)}");
                }
                foreach (var wall in island.FinishedWalls)
                {
                    if (!CheckReturnCrest(island, mesh, wall))
                        Require(Near(wall.Center, new Point(.4f, .4f)).Any(v => Abs(v.Y - wall.Top) < .001f),
                                "Missing fitted wall or rubble crest");
                    Require(Near(wall.Center, wall.Half + new Point(.001f, .001f))
                        .Any(v => Abs(v.NY) < .85f && v.Y < Bed(At(v)) - .02f), "Unseated masonry");
                }
                var w = island.Works;
                foreach (var gate in new[] { w.Entrance, w.Lock, w.Shortcut, w.Sluice })
                {
                    int rails = 0;
                    foreach (var v in Near(gate.Center, new Point(3, 3)))
                    {
                        Point offset = At(v) - gate.Center;
                        float width = offset.Dot(gate.Outward.Right);
                        if (Abs(offset.Dot(gate.Outward)) > 1.15f || v.Y < gate.Base - .1f) continue;
                        Require(Abs(width) >= gate.HalfWidth - .0001f, "Fitted stone encroached on the shutter");
                        if (v.Material == 2 && Abs(width) < gate.HalfWidth + .1f)
                            rails |= width < 0 ? 1 : 2;
                    }
                    Require(rails == 3, $"Missing guide at gate {gate.Center.X}, {gate.Center.Z}");
                }
                foreach (var slab in island.Relief.Masonry)
                {
                    var vertices = Near(slab.Center, slab.Bounds + new Point(.001f, .001f))
                        .Where(v => slab.Contains(At(v), .001f)).ToArray();
                    Require(vertices.Any(v => Abs(v.Y - slab.Top) < .001f) &&
                            vertices.Any(v => Abs(v.Y - slab.Bottom) < .001f), "Missing top or underside of " + slab.Kind);
                    if (slab.Pier)
                    {
                        foreach (int a in new[] { -1, 1 })
                        foreach (int b in new[] { -1, 1 })
                        {
                            Point p = slab.Center + new Point(slab.Half.X * a, slab.Half.Z * b);
                            Require(slab.Bottom - island.Sample(p).Y < .002f && slab.Bottom - Bed(p) < .035f,
                                    "Undercut plinth of " + slab.Kind);
                        }
                    }
                    else if (slab.Kind == Feature.Bridge)
                    {
                        Spans++;
                        foreach (int side in new[] { -1, 1 })
                        {
                            float gap = float.NegativeInfinity;
                            for (int j = -15; j <= 15; j++)
                            {
                                Point p = slab.Center + slab.Along * (slab.Half.X * side) +
                                          slab.Along.Right * (slab.Half.Z * j / 15);
                                gap = Max(gap, slab.Bottom - Min(island.Sample(p).Y, Bed(p)));
                            }
                            Require(gap < 0, $"Unseated bridge end on {island.Seed}, gap {gap:F3} m");
                        }
                    }
                    else
                    {
                        Roofs++;
                        Require(Covered(mesh, slab), "Open surviving roof");
                    }
                }
                foreach (var log in island.Relief.Timber)
                {
                    // Recover both rims of every section independently.
                    // A ribbon painted on the ground has no lower face.
                    for (int i = 0; i <= LogCrossing.Runs; ++i)
                    for (int j = 0; j < LogCrossing.Sides; ++j)
                    {
                        Point corner = log.Corner(i, j, out float y);
                        Require(Near(corner, new Point(.001f, .001f)).Any(v =>
                            v.Material == 1 && Abs(v.Y - y) < .001f), "Open timber section");
                        if (i == 0 || i == LogCrossing.Runs)
                            Require(log.Bottom(log.Station(i)) < Bed(corner), "Floating trunk end");
                    }
                }
                foreach (var s in island.Atlas.Ruins.Sites)
                {
                    if (s.Kind != Feature.FallenTree) continue;
                    Spans++;
                    Point p = island.Frame.ToWorld(s.At);
                    Require(Near(p, new Point(.05f, .05f)).Any(v => v.Material == 1 &&
                            Abs(v.Y - s.Y - s.Height) <= .04f), "Missing tread on fallen trunk");
                }
            }
        }
    }
}
