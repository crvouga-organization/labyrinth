using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Rocks that stop people are the authority's. They stay off every way
        // that somebody needs, and only new runs know them. What the renderer
        // strews about by itself is nothing to climb over.
        static void CoverChecks(string[] args)
        {
            ulong first = 0; int count = 1; string charts = null; bool stream = false;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--stream": stream = true; break;
                    case "--charts": charts = args[++i]; break;
                    default: throw new ArgumentException("Use cover [--seed ID] [--count N] [--charts DIRECTORY] [--stream]");
                }
            CheckPlantMeshes();
            CheckRegionalCover();
            CheckSharedSums();
            CheckRoadRoughness();
            DistrictChecks.CheckTurningWear();
            DistrictChecks.CheckBrokenBed();
            CheckMeshesEnd();
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                CheckCover(chart.First, 0, stream);
                CheckCover(chart.Second, 1, stream);
                if (stream) CheckHoneyShelf(chart);
                DistrictChecks.CheckPollination(chart.First);
                DistrictChecks.CheckPollination(chart.Second);
            }
        }

        static void CheckRoadRoughness()
        {
            var shader = new ShaderSums(FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthGround.shader"));
            // On a level road, hold wheel traffic and slope fixed. The
            // damp bank carries a thicker fringe than bare stone. Only
            // a deep cut can expose a lip as tall as a loaded wheel rut.
            float Lip(float rock, float water, float cut = 0) => .05f * shader.Of("RootMat", rock, water, cut);
            float wet = Lip(.05f, .9f), dry = Lip(.05f, .2f), bank = Lip(.9f, .9f);
            Require(bank < dry && dry < wet && wet < .025f && Lip(.05f, .9f, 1) == .05f,
                    "sod depth ignored exposed rock, soil water or the cut");
            // Changing only the roots must leave the tyre contact
            // as deep as it was on the bare shoulder.
            float Relief(float roots, float rut, float use, float water) =>
                .05f * shader.Of("Relief", roots, 1, rut, use, water);
            float Rut(float roots) => Relief(roots, 0, 1, 1) - Relief(roots, 1, 1, 1);
            Require(MathF.Abs(Rut(wet / .05f) - .05f) < 1e-6f && Rut(0) == .05f &&
                    Relief(0, 1, 0, 1) == 0 && MathF.Abs(Relief(0, 1, 1, 0) + .017f) < 1e-6f,
                    "changing the turf or traffic moved the wheel contact");
            float Plate(float bare, float slope, float intact) => shader.Of("Plate",bare,slope,intact,0f);
            Require(Plate(.59f,.03f,.92f) > .92f && Plate(.59f,.03f,.12f) == 0 &&
                    Plate(.06f,.03f,.92f) == 0 && Plate(.59f,0,.92f) == 0,
                    "flat meadow, buried seam or loose talus shows an intact granite plate");
            float Screen(float turf, float standing, float glance) => shader.Of("ScreenedSoil",turf,standing,glance);
            Require(Screen(.8f,.8f,.12f) > .5f && Screen(.8f,.8f,.9f) == 0 &&
                    Screen(.8f,0,.12f) == 0 && Screen(.1f,.8f,.12f) == 0,
                    "the shallow view closed a grazed field or lost the screening blades");
            float Visible(float bare, float intact, float wear) => shader.Of("RoadStone",bare,intact,wear);
            float edgeRock = (GroundFacts.KeepStone + GroundFacts.StrikeStone) * .5f;
            Require(Visible(GroundFacts.KeepStone,1,1) == 0 && Visible(GroundFacts.StrikeStone,1,1) == 1 &&
                    MathF.Abs(Visible(edgeRock,1,1)-.5f) < 1e-5f &&
                    Visible(1,0,1) == 0 && Visible(1,1,0) == 0 && Visible(1,.8f,.42f) < Visible(1,.8f,.9f),
                    "tyre exposed a buried or absent bed, or missed rock already carrying the sole");
            float Gravel(float scree, float grain) => shader.Of("Gravel", scree, grain);
            Require(Gravel(0, .85f) == 0 && Gravel(1, -.85f) == 1 &&
                    Gravel(.4f, 0) > .1f && Gravel(.7f, 0) < .9f &&
                    Gravel(.5f, -.3f) < Gravel(.5f, .3f),
                    "the foot of a scree slope became a hard ledge or gravel crossed intact soil");
            // Exposed soil and grade come from the same occupied triangle.
            // A sheltered, worn path over loam keeps all of its fine tread.
            float Cut(float bare, float steep, float wear, float rut, float patch = .5f) =>
                shader.Of("RoadCut", bare, steep, wear, rut, patch);
            float climb = Cut(.92f, .74f, .86f, 0), wheel = Cut(.92f, .74f, .86f, 1);
            Require(Cut(0, 1, 1, 1, 1) == 0 && Cut(.18f, .74f, .86f, 0) == 0 &&
                    climb > Cut(.92f, 0, .86f, 0) && climb > Cut(.92f, .74f, .22f, 0),
                    "worn loam turned to stone or a thin, steep road lost its exposed bed");
            Require(wheel > climb && wheel <= Cut(1, 1, 1, 1, 1) && Cut(1, 1, 1, 1, 1) < .70f,
                    "the loaded rut lost its ledge or the whole wearing course was stripped");
            // Median of the path scan. Check a dry bank before the next
            // pass adds the reflection of rainwater sitting on the surface.
            const float scan = .545f;
            float Road(float tread, float rut, float soak) => shader.Of("RoadRoughness", scan, tread, rut, soak);
            float loose = Road(1, 0, 0), rolled = Road(1, 1, 0), damp = Road(1, 1, .5f);
            // In Shine(), a roughness of .70 gathers the whole sky.
            Require(loose > rolled && rolled > .70f && rolled > damp && damp > scan, "dry lane, pressed rut and damp earth lost their distinct highlights");
            Require(Road(0, 1, 0) == scan && Road(1, 0, 1) == scan && Road(1, 1, 1) == scan, "road dust spread beyond the lane or stayed after soaking");
            float edge = Road(.5f, 0, 0);
            Require(edge > scan && edge < loose && shader.Of("RoadRoughness", .90f, 1f, 0f, 0f) == .90f, "dust sharpened a rough stone or missed a broken edge");
        }

        // A mesh may only leave out blades that the shader has laid down by the
        // time its tiles begin, or grass blinks out as somebody walks.
        static void CheckMeshesEnd()
        {
            var shader = new ShaderSums(FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthCover.shader"));
            float Height(float sand, float shoot) => shader.Of("MarramHeight", sand, shoot, .5f);
            Require(Height(.2f,.5f) < .28f && Height(.9f,.5f) > .45f &&
                    Height(.9f,.9f) > 1.7f * Height(.9f,.1f) && Height(1,1) <= 1,
                    "New runners and mature marram reached the same height");
            // The shader gives a blade up by how far off it is over the ground,
            // which is never further than it is from the eye.
            for (float away = 0; away < 60; away += .25f)
                foreach (string shares in new[] { "StandingAt", "RanksAt" })
                    Require(shader.Of(shares, away + .25f) <= shader.Of(shares, away) + 1e-5f, $"{shares} rises again at {away:F1} m");
            float corner = CoverBlades.Tile * MathF.Sqrt(.5f) + .25f;
            for (int level = 1; level <= CoverBlades.Levels; level++)
            {
                float nearest = CoverBlades.Reach[level - 1] - corner;
                int blades = level < CoverBlades.Levels ? CoverBlades.Blades[level] : 0, tufts = level < CoverBlades.TuftLevels ? CoverBlades.Tufts[level] : 0;
                for (float away = nearest; away < nearest + 30; away += .25f)
                {
                    Require(shader.Of("StandingAt", away) * CoverBlades.Blades[0] < blades + 8, $"blades end at {nearest:F1} m, before they are laid down");
                    Require(shader.Of("RanksAt", away) * CoverBlades.Tufts[0] < tufts + 2, $"tufts end at {nearest:F1} m, before they are laid down");
                }
            }
        }

        // The ground paints its turf by LabyrinthLand.hlsl, and the map that
        // the blades take root by is filled in C#. Both have to say the same
        // of any place, or grass stands on sand and turf lies bare.
        static void CheckSharedSums()
        {
            var shader = new ShaderSums(FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthLand.hlsl"));
            // Blades and pigment both omit the clump outside the open
            // transition. Crossing that boundary must not change the soil.
            float Sod(float turf, float clump) => shader.Of("Torn", turf, clump);
            Require(Sod(.03f, 2) == 0 && Sod(.97f, -2) == 1 &&
                    Sod(.5f, -.4f) < .1f && Sod(.5f, .4f) > .9f &&
                    MathF.Abs(Sod(.5f, 0) - .5f) < .0001f,
                    "a clump left a step in the fully closed or trodden margin");
            CheckTrailByte(shader);
            // The fine map ends after 46 m. The same ground corner
            // must still respect hoof pressure and the working field.
            var tuft = new Dictionary<string,float> { ["wide"] = .68f, ["mid"] = .74f };
            float Stems(float tag, float tilled, float wear) =>
                shader.Of("StandingGrass",shader.Of("HerbCover",tag / 255),tilled,wear,tuft);
            Require(Stems(255,0,0) > .95f && Stems(7,0,0) == 0 && Stems(8,0,0) == 0 &&
                    Stems(255,1,0) == 0 && Stems(255,0,.50f) == 0,
                    "Distant grass lost an open plot or returned to an old chart, field or track");
            for (int i = 0; i <= 10; i++)
            {
                float hoof = i * .1f;
                Require(Stems(255,.35f*(1-hoof),hoof) == 0, "Tall grass returned under grazing stock");
            }
            float Width(float metres) => shader.Of("Wheel", metres / RoadBed.Span * 3, .5f, .5f);
            Require(Width(0) == 0 && Width(RunPlan.AxleHalf) == 1 && Width(1.1f) == 0 &&
                    Width(RunPlan.AxleHalf - .18f) > .2f && Width(RunPlan.AxleHalf + .18f) > .2f,
                    "wheel marks missed their axle or merged across the crown");
            float widest = 0;
            for (int i = 0; i < 8000; i++)
            {
                float Draw(int n) => Rules.Unit(0x7475726673756d73, (ulong)(16 * i + n));
                var mottle = new LandMottle(new Point(400 * Draw(1) - 200, 400 * Draw(2) - 200));
                var m = new Dictionary<string, float> { ["wide"] = mottle.Wide, ["mid"] = mottle.Mid, ["fine"] = mottle.Fine, ["all"] = mottle.All };
                var spot = new CoverSpot
                {
                    Height = Harbor.Sea + 5 * Draw(3), Wear = Draw(4), Sand = Draw(5) < .5f ? 0 : Draw(6),
                    Litter = Draw(7) < .5f ? 0 : Draw(8), Moisture = Draw(9), Lane = 9
                };
                float slope = .7f * Draw(10) * Draw(10), above = spot.Height - Harbor.Sea;
                float edge = shader.Of("ShoreEdge", spot.Sand, above, m);
                Same(edge, mottle.Edge(spot), "the edge of the beach");
                float rock = Draw(14) < .5f ? 0 : Draw(15);
                float loss = shader.Of("TurfLoss", rock, spot.Moisture);
                Same(loss, RegionalCover.TurfLoss(rock, spot.Moisture), "rooting loss");
                Same(shader.Of("TurfShare", spot.Wear, 0f, spot.Litter, edge, slope, loss, m), mottle.Turf(spot, slope, rock), "turf off the road");
                // The ground darkens where the scatter lays the weed.
                var beach = new Point(300 * Draw(12) - 150, 300 * Draw(13) - 150);
                var p = new Dictionary<string, float> { ["x"] = beach.X, ["y"] = beach.Z };
                Same(shader.Of("HeapAt", p), LandMottle.Heap(beach), "how much weed came ashore");
                Same(shader.Of("TideMark", p, above, 1f), spot.Height - LandMottle.Tide(beach), "the last high water");
                Same(shader.Of("RoughGrass", m), RegionalCover.Rough(mottle), "standing tufts");
                Same(shader.Of("Lushness", spot.Moisture, m), mottle.Lush(spot.Moisture), "how lush the grass is");

                // The fitted corner and the blade map now use the same
                // pressure before either clips the cover to a unit fraction.
                spot.Lane = RoadBed.Span * Draw(11); spot.Sand = 0; spot.Litter *= .4f;
                float full = mottle.Turf(spot, 0, rock);
                float painted = shader.Of("TurfShare", spot.Wear, 0f, spot.Litter,
                    shader.Of("ShoreEdge", 0f, above, m), 0f, loss, m);
                widest = MathF.Max(widest, MathF.Abs(full - painted));
            }
            Require(widest < .0002f, $"blades and ground disagree by {widest:F5} on the cart road");
            Console.WriteLine($"ground and blades grow the same turf, within {widest:F5} between the wheels");

            static void Same(float shader, float code, string what) =>
                Require(MathF.Abs(shader - code) < 2e-4f, $"{what} is {shader:F4} in the shader and {code:F4} in the map");
        }

        static void CheckPlantMeshes()
        {
            for (int k = 0; k < CoverPlants.Count; k++)
            {
                var kind = (PlantKind)k;
                ref readonly var card = ref CoverPlants.At(kind);
                int before = int.MaxValue;
                for (int level = 0; level < CoverPlants.Levels; level++)
                {
                    CoverPlants.Build(kind, level, out var corners, out var faces);
                    CoverPlants.Build(kind, level, out var again, out _);
                    Require(corners.SequenceEqual(again), $"{kind} differs from one build to the next");
                    Require(faces.Length % 3 == 0 && faces.Length / 3 < before && faces.All(f => f < corners.Length), $"{kind} {level} is no coarser than the level before");
                    before = faces.Length / 3;
                    float tall = corners.Max(c => c.Y) / 32767f * PlantCorner.Metres;
                    Require(corners.Min(c => c.Y) > -.12f / PlantCorner.Metres * 32767, $"{kind} {level} grows downwards");
                    Require(MathF.Abs(tall / card.Height - 1) < .35f && card.Radius < 1.6f, $"{kind} {level} is {tall:F2} m tall, close to {card.Height:F2} m");
                    if (kind is >= PlantKind.Broadleaf and <= PlantKind.Berry) CheckSprays(kind,corners);
                    if (kind is >= PlantKind.Rosette and <= PlantKind.Saltwort) CheckSucculent(kind,corners,faces);
                }
                Require(before <= 48, $"{kind} costs {before} triangles from afar");
            }
        }

        static void CheckStoneContacts(IIsland island, RunPlan plan, Stones stones)
        {
            var found = new StoneBody[stones.Bodies.Count];
            var first = new StoneBody[1];
            var expected = new HashSet<Point>();
            float[] offsets = { -.01f, .01f };
            const float reach = 1.5f;
            foreach (var rock in stones.Bodies)
            foreach (var way in Maze.Ways)
            foreach (float offset in offsets)
            {
                // Approach from either side of the contact circle. A
                // tile without a rock can still reach the one next door.
                var p = rock.At + way * (rock.Radius + reach + offset);
                float feet = rock.Top - Stones.Knee;
                bool blocked = false;
                expected.Clear();
                foreach (var body in stones.Bodies)
                {
                    if (body.Top <= feet + Stones.Knee * .5f) continue;
                    float radius = body.Radius + reach;
                    float distance = (p - body.At).Squared;
                    if (distance > radius * radius) continue;
                    blocked |= distance < radius * radius;
                    if (feet + 1.7f >= body.Y) expected.Add(body.At);
                }
                int n = stones.Around(p, feet, reach, found);
                Require(blocked == stones.Blocked(p, feet, reach) && n == expected.Count,
                    "a rock disappeared at the edge of its tile");
                for (int i = 0; i < n; i++)
                    Require(expected.Remove(found[i].At), "a stone contact was duplicated or misplaced");
                Require(stones.Around(p, feet, reach, first) == Math.Min(1, n) && (n == 0 || first[0].At.Equals(found[0].At)),
                    "a smaller contact buffer changed the first obstacle");
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++) Require(Stones.For(island, plan) == stones, "the cached rocks changed");
            Require(GC.GetAllocatedBytesForCurrentThread() == bytes, "looking up the fitted rocks allocated");
        }

        static void CheckCover(IIsland island, int page, bool stream)
        {
            var plan = RunPlan.For(island, 0);
            CheckApiary(island, plan);
            var stones = Stones.For(island, plan);
            Require(stones == Stones.For(island, plan), "a run laid its rocks twice");
            CheckStoneContacts(island, plan, stones);
            foreach (var body in stones.Bodies)
            {
                Require(body.Radius > .1f && body.Radius < 3.5f && body.Top > body.Y, "a rock without a size");
                foreach (var spot in plan.Spots) Require(spot.At.Distance(body.At) > spot.Solid + body.Radius + .5f, $"a rock lies on {spot.Kind}");
                foreach (var trail in plan.Trails)
                    for (int i = 1; i < trail.Length; i++) Require(Gap(body.At, trail[i - 1], trail[i]) > body.Radius + .5f, "a rock lies on a path");
                for (int i = 1; i < island.Road.Count; i++) Require(Gap(body.At, island.Road[i - 1], island.Road[i]) > body.Radius + .7f, "a rock lies on the road");
                Require(!Woods.For(island, plan).Meets(body.At, body.At, body.Radius + .3f, out _), "a rock and a tree close a gap");
                // Inspect the actual contact circles. A long scan can
                // have three, each offset from the survey point.
                if (plan.Edition >= 3)
                    Require(!plan.Built.Occupied(body.At, body.Y, body.Top, body.Radius + .5f),
                        $"On {island.Seed} a stone at {body.At} closes a passage beside the masonry");
            }

            CheckOutdoorSteps(island, plan);
            if (stream) CheckCoverStream(island, plan, stones);

            // Everywhere a player may look: the port, the road and the shore.
            var survey = new CoverSurvey(island, plan);
            if (survey.Regional) CheckRoadShoulders(island, survey);
            CheckDrills(island, survey);
            var scatter = new CoverScatter(island, survey, stones);
            var eyes = new List<Point> { island.Port.Landing, island.Port.Bridge.Center, island.Road[island.Road.Count / 2] };
            var sorted = Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
            int most = 0; long worst = 0; int draws = 0;
            foreach (var at in eyes)
            {
                // Use the actual frame budget. A survey alone can use it up.
                int frames = 0;
                while (!scatter.Follow(at, 96))
                    Require(++frames < 350,$"Ground cover stalled on {island.Seed} at {at}");
                scatter.Choose(new V(at.X, survey.Level(at) + 1.6f, at.Z), (_, _) => true, sorted);
                most = Math.Max(most, sorted.Sum(l => l.Count)); draws = Math.Max(draws, sorted.Count(l => l.Count > 0));
                long faces = 0;
                for (int k = 0; k < sorted.Length; k++)
                {
                    if (sorted[k].Count == 0) continue;
                    if (k / 3 < Scans.Count) { faces += sorted[k].Count * (long)Scans.At(k / 3).Triangles(k % 3); continue; }
                    CoverPlants.Build((PlantKind)(k / 3 - Scans.Count), k % 3, out _, out var f); faces += sorted[k].Count * (long)f.Length / 3;
                }
                worst = Math.Max(worst, faces);
            }
            var solid = new HashSet<(float, float)>(stones.All.Select(s => (s.At.X, s.At.Z)));
            foreach (var t in scatter.All)
            {
                if (t.Planted || solid.Contains((t.At.X, t.At.Z))) continue;
                ref readonly var part = ref Scans.At(t.Part);
                if (part.Name.StartsWith("stone-", StringComparison.Ordinal))
                {
                    float ground = survey.Level(new Point(t.At.X,t.At.Z));
                    float high = t.At.Y + t.Size * part.MaxY - ground;
                    float size = t.Size * (part.MaxY - part.MinY);
                    Require(high >= size / 3 - .0001f && high <= .5f * size + .0001f,
                            $"A loose stone stood {high:F3} m proud of {ground:F2} m ground on {island.Seed}");
                }
                Require(Scans.At(t.Part).Height * t.Size < Stones.Knee * 1.05f || Scans.At(t.Part).Kind == ScanKind.Seaweed,
                    $"{Scans.At(t.Part).Name} is {Scans.At(t.Part).Height * t.Size:F2} m high and nobody but the renderer knows");
            }
            foreach (var t in scatter.All)
            {
                var p = new Point(t.At.X, t.At.Z);
                if (!t.Planted || t.Visited) continue;
                var kind = (PlantKind)(t.Part - Scans.Count);
                var bed = survey.At(p);
                Require(!CoverScatter.Brackish(p, bed, kind), $"a {kind} stands in the sea at {p.X:F0},{p.Z:F0} on {island.Seed}");
                if (survey.Regional && kind != PlantKind.Wrack)
                {
                    Require(bed.Room > .25f, $"a {kind} grows through a clearance at {p} on {island.Seed}");
                    if (kind is >= PlantKind.Rosette and <= PlantKind.Saltwort)
                    {
                        int cell = SurveyGrid.Index(island.Frame.ToGeographic(p));
                        byte species = (byte)(71 + (kind - PlantKind.Rosette));
                        Require(RegionalCover.Succulent(species) == kind &&
                                RegionalCover.TakesRoot(((ILayeredIsland)island).Atlas,cell,bed,species),
                                $"A {kind} runner left its habitat at {p} on {island.Seed}");
                    }
                    if (kind is not (PlantKind.Reed or PlantKind.Rush or PlantKind.Saltwort))
                        Require(island.Sample(p).Depth == 0,
                                $"a {kind} grows in {island.Sample(p).Depth:F3} m of water at {p} on {island.Seed}");
                }
            }
            CheckSeedHeads(island,survey,scatter);
            int green = CheckCourts(plan, survey);
            CheckFloors(island, plan);
            Console.WriteLine($"island {island.Seed} page {page}: {stones.All.Count} rocks, {scatter.All.Count()} things laid, up to {most} within reach all round, {worst} triangles, {draws} draws, {green}% of the open courts is soil");
        }

        static void CheckDrills(IIsland island, CoverSurvey survey)
        {
            var farm = island.Farm;
            var field = new Farmstead(island).Field;
            Point axis = farm.Far - farm.Near;
            if (axis.Squared < 1) return;
            Point row = axis.Unit;
            for (float along = .5f; along < axis.Length; along += .5f)
            for (float offset = -3; offset <= 3; offset += .25f)
            {
                Point p = farm.Near + row * along + row.Right * offset;
                float metres = Farmstead.Sown(farm,p);
                var spot = survey.At(p);
                if (field == null || metres <= 0)
                {
                    Require(spot.Grain == 0, $"Grain outside a working drill on {island.Seed}");
                    continue;
                }
                Require(spot.Room == 0, $"Walking grass took a planted furrow at {p} on {island.Seed}");
                GroundFacts.GrainGrowth(island,field,p,island.Sample(p),out float growth);
                Require(MathF.Abs(spot.Grain - Rules.Ease(metres * 3) * growth) < .0001f,
                        $"The field lost the colour of its grain at {p} on {island.Seed}");
            }
        }

        // Grass comes up between the slabs of the open courts. No floor, slab
        // or trap has any, so what bites can be seen.
        static int CheckCourts(RunPlan plan, CoverSurvey survey)
        {
            foreach (var s in plan.Spikes) Require(survey.At(s.At).Room == 0, "grass hides the spikes");
            foreach (var h in plan.Hazards) Require(survey.At(h.At).Room == 0, $"grass hides the {h.Kind}");
            foreach (var s in plan.Spots) Require(survey.At(s.At).Room == 0, $"grass grows through a {s.Kind}");
            int soil = 0, all = 0;
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var area = plan.AreaOf(i);
                if (area == AreaKind.None) continue;
                bool open = area is AreaKind.Hedges or AreaKind.Garden or AreaKind.Ruins;
                for (int k = 0; k < 36; k++)
                {
                    Point p = plan.Maze.Bays[i].At + new Point(k % 6 * 1.7f - 4.2f, k / 6 * 1.7f - 4.2f);
                    float room = survey.At(p).Room;
                    if (!open) { Require(room == 0 || area == AreaKind.Alleys && room < .3f, $"grass grows on the floor of the {area}"); continue; }
                    all++;
                    if (room > .4f) { soil++; Require(!Fittings.Laid(plan, i, p), "grass grows through a slab"); }
                }
            }
            Require(all == 0 || soil > all / 10, $"only {soil} of {all} places in the open courts grow anything");
            return 100 * soil / Math.Max(1, all);
        }

        static float Gap(Point p, Point a, Point b)
        {
            Point ab = b - a, d = p - a;
            return (d - ab * Rules.Clamp(d.Dot(ab) / MathF.Max(1e-5f, ab.Squared), 0, 1)).Length;
        }
    }

    internal static partial class DistrictChecks
    {
        // Same two six-metre legs and the same old wheel marks. Only
        // change the support in the middle of the shorter pedestrian line.
        sealed class FreightBend : Yard, IIsland
        {
            readonly float pool, shelf;
            readonly Point[] road;
            public FreightBend(float pool = 0, float shelf = 0)
            {
                this.pool = pool;
                this.shelf = shelf;
                road = new[] { Port.Exit, Port.Exit + new Point(6, 0), Port.Exit + new Point(6, 6) };
            }

            public Point Inside => road[1] + new Point(-1, 1) * Rules.FreightRadius;
            IReadOnlyList<Point> IIsland.Road => road;
            Surface IIsland.Sample(Point p)
            {
                bool centre = p.Distance(Inside) < .25f;
                return new Surface(3 + (centre ? shelf : 0), 3 + (centre ? pool : 0),
                                   .4f, .6f, 0, .5f, .98f, default);
            }
        }

        // Hold the same seam, wear and grade. Only a local recorded fall
        // makes the granite loose. Farm and water occupy their own bytes.
        sealed class BrokenBank : Yard, ILayeredIsland
        {
            public IslandAtlas Atlas { get; }

            public BrokenBank(bool fallen, bool fitted = true)
            {
                var cells = new LandCell[SurveyGrid.Count];
                cells[SurveyGrid.Index(default)] = new LandCell
                {
                    Rock = Lithology.Granite, SoilCm = 15, Resistance = 233, Moisture = 52,
                    Form = fallen ? Landform.Talus : Landform.None
                };
                Atlas = new IslandAtlas(new LayerMap<LandCell>(cells),null,null,
                    new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]),null,null,null,
                    new LayerMap<TownCell>(new TownCell[SurveyGrid.Count]),standHistory:fitted);
            }
        }

        internal static void CheckBrokenBed()
        {
            var intact = new BrokenBank(false);
            var loose = new BrokenBank(true);
            var old = new BrokenBank(false,false);
            DistrictCorner Upload(BrokenBank hill, int blue) => new DistrictCorner(
                new Vertex(new V(0,24,0),V.Normalize(new V(.23f,1,0)),0x209c00 | blue,7),null,0,false,water:hill);
            var solid = Upload(intact,0);
            var fallen = Upload(loose,0);
            var prior = Upload(old,0);
            int granite = 96 + 16*(int)Lithology.Granite;
            Program.Require(solid.B > granite && solid.B < granite+16 && fallen.B == granite &&
                    solid.PaintBlue == fallen.PaintBlue && prior.B == 0 && solid.PaintBlue == prior.B &&
                    solid.R == fallen.R && solid.G == fallen.G && solid.Detail == fallen.Detail &&
                    solid.Detail == prior.Detail && solid.LeafFlex == prior.LeafFlex &&
                    Upload(intact,89).B == 89 && Upload(intact,255).B == 255,
                    "fall did not release the measured seam or changed an old field, water or wear");
            for (int blue = 1; blue <= 255; blue++)
            {
                var clipped = Upload(intact,blue);
                Program.Require(clipped.PaintBlue == blue && clipped.B == blue,
                        "clipped edge of a field was mistaken for rock");
            }
        }

        internal static void CheckTurningWear()
        {
            var dry = new FreightBend();
            var flooded = new FreightBend(pool: .15f);
            var steep = new FreightBend(shelf: .40f);

            float Print(IIsland bend, Point p)
            {
                var road = RoadBed.For(bend);
                float lane = road.Lane(p, out float cut);
                Program.Require(MathF.Abs(lane - Rules.FreightRadius) < .0001f,
                                "cutting a bend on foot moved the cart road");
                return road.Pressure(p, bend.Sample(p), lane, cut);
            }

            Point inside = dry.Inside;
            Point outside = inside - new Point(0, 2 * Rules.FreightRadius);
            Program.Require(Print(dry, inside) > Print(flooded, inside) &&
                            Print(steep, inside) == Print(flooded, inside) &&
                            Print(dry, outside) == Print(flooded, outside) &&
                            Print(steep, outside) == Print(dry, outside),
                            "a shortcut ignored water or grade, or altered the far shoulder");
        }
    }
}
