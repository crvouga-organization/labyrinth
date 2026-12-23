using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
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
            ulong first = 0; int count = 1; string charts = null;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    default: throw new ArgumentException("Use cover [--seed ID] [--count N] [--charts DIRECTORY]");
                }
            CheckPlantMeshes();
            CheckSharedSums();
            CheckMeshesEnd();
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                CheckCover(chart.First, 0);
                CheckCover(chart.Second, 1);
                DistrictChecks.CheckPollination(chart.First);
                DistrictChecks.CheckPollination(chart.Second);
            }
        }

        // A mesh may only leave out blades that the shader has laid down by the
        // time its tiles begin, or grass blinks out as somebody walks.
        static void CheckMeshesEnd()
        {
            var shader = new ShaderSums(FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthCover.shader"));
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
            float widest = 0; int strips = 0;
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
                Same(shader.Of("TurfShare", spot.Wear, 0f, spot.Litter, edge, slope, m), mottle.Turf(spot, slope), "turf off the road");
                // The ground darkens where the scatter lays the weed.
                var beach = new Point(300 * Draw(12) - 150, 300 * Draw(13) - 150);
                var p = new Dictionary<string, float> { ["x"] = beach.X, ["y"] = beach.Z };
                Same(shader.Of("HeapAt", p), LandMottle.Heap(beach), "how much weed came ashore");
                Same(shader.Of("TideMark", p, above, 1f), spot.Height - LandMottle.Tide(beach), "the last high water");
                Same(shader.Of("Lushness", spot.Moisture, m), mottle.Lush(spot.Moisture), "how lush the grass is");

                // On a cart road the map holds more, and the shader takes it
                // off again. What is left has to be what the ground paints.
                spot.Lane = 1.6f * Draw(11); spot.Sand = 0; spot.Litter *= .4f;
                spot.Wear = .84f * Rules.Ease((1.94f - spot.Lane) * .79f);
                float strip = shader.Of("Strip", spot.Lane), hump = shader.Of("HumpAt", spot.Lane, m), full = mottle.Turf(spot, 0);
                if (full <= 0 || full >= 1) continue;
                float stands = Math.Clamp(full - strip * (1 - hump), 0, 1);
                float painted = shader.Of("TurfShare", shader.Of("WornAt", spot.Wear, spot.Lane, m), 0f, spot.Litter, shader.Of("ShoreEdge", 0f, above, m), 0f, m);
                widest = MathF.Max(widest, MathF.Abs(stands - painted)); strips++;
            }
            Require(strips > 2000 && widest < .12f, $"blades and ground disagree by {widest:F2} on the strip between the wheels, in {strips} places");
            Console.WriteLine($"ground and blades grow the same turf, within {widest:F3} between the wheels");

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
                }
                Require(before <= 48, $"{kind} costs {before} triangles from afar");
            }
        }

        static void CheckCover(IIsland island, int page)
        {
            var plan = RunPlan.For(island, 0);
            var stones = Stones.For(island, plan);
            Require(stones == Stones.For(island, plan), "a run laid its rocks twice");
            foreach (var body in stones.Bodies)
            {
                Require(body.Radius > .1f && body.Radius < 3.5f && body.Top > body.Y, "a rock without a size");
                foreach (var spot in plan.Spots) Require(spot.At.Distance(body.At) > spot.Solid + body.Radius + .5f, $"a rock lies on {spot.Kind}");
                foreach (var trail in plan.Trails)
                    for (int i = 1; i < trail.Length; i++) Require(Gap(body.At, trail[i - 1], trail[i]) > body.Radius + .5f, "a rock lies on a path");
                for (int i = 1; i < island.Road.Count; i++) Require(Gap(body.At, island.Road[i - 1], island.Road[i]) > body.Radius + .7f, "a rock lies on the road");
                Require(!Woods.For(island, plan).Meets(body.At, body.At, body.Radius + .3f, out _), "a rock and a tree close a gap");
            }

            // Everywhere a player may look: the port, the road and the shore.
            var survey = new CoverSurvey(island, plan);
            var scatter = new CoverScatter(island, survey, stones);
            var eyes = new List<Point> { island.Port.Landing, island.Port.Bridge.Center, island.Road[island.Road.Count / 2] };
            var sorted = Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
            int most = 0; long worst = 0; int draws = 0;
            foreach (var at in eyes)
            {
                while (!scatter.Follow(at, 4096)) { }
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
            CheckBeds(island, survey, stones, eyes[^1]);
            var solid = new HashSet<(float, float)>(stones.All.Select(s => (s.At.X, s.At.Z)));
            foreach (var t in scatter.All)
            {
                if (t.Planted || solid.Contains((t.At.X, t.At.Z))) continue;
                Require(Scans.At(t.Part).Height * t.Size < Stones.Knee * 1.05f || Scans.At(t.Part).Kind == ScanKind.Seaweed,
                    $"{Scans.At(t.Part).Name} is {Scans.At(t.Part).Height * t.Size:F2} m high and nobody but the renderer knows");
            }
            foreach (var t in scatter.All)
            {
                var p = new Point(t.At.X, t.At.Z);
                if (!t.Planted || t.Visited) continue;
                var kind = (PlantKind)(t.Part - Scans.Count);
                Require(!CoverScatter.Brackish(p, survey.At(p), kind), $"a {kind} stands in the sea at {p.X:F0},{p.Z:F0} on {island.Seed}");
                ref readonly var card = ref CoverPlants.At(kind);
                Require(card.Height * t.Size <= CoverScatter.Knee || plan.Maze.Contains(p) || survey.Aside(p, card.Radius * t.Size), $"a {kind} leans over a path or a doorstep at {p.X:F1},{p.Z:F1} on {island.Seed}");
            }
            int green = CheckCourts(plan, survey);
            CheckFloors(island, plan);
            Console.WriteLine($"island {island.Seed} page {page}: {stones.All.Count} rocks, {scatter.All.Count()} things laid, up to {most} within reach all round, {worst} triangles, {draws} draws, {green}% of the open courts is soil");
        }

        // The game lays a little each frame and these checks lay all at once. Both
        // have to end, with the same things, each of them once. The game once
        // planted the first bed again in every frame and never reached a second.
        static void CheckBeds(IIsland island, CoverSurvey survey, Stones stones, Point at)
        {
            var slow = new CoverScatter(island, survey, stones);
            var quick = new CoverScatter(island, survey, stones);
            while (!quick.Follow(at, 4096)) { }
            static (short, float, float, float, float, float)[] Listed(IEnumerable<Strewn> things) =>
                things.Select(t => (t.Part, t.At.X, t.At.Y, t.At.Z, t.Yaw, t.Size)).OrderBy(t => t).ToArray();
            var sorted = Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
            (short, float, float, float, float, float)[] Shown(CoverScatter scatter)
            {
                scatter.Choose(new V(at.X, survey.Level(at) + 1.6f, at.Z), (_, _) => true, sorted);
                return Listed(sorted.SelectMany(l => l));
            }
            // A bed shows once all of it lies there, so what is seen grows no more than 25 times.
            int frames = 1, shown = 0, grown = 0;
            void Look()
            {
                int now = Shown(slow).Length;
                Require(now >= shown, "undergrowth in reach disappeared");
                if (now > shown) grown++;
                shown = now;
            }
            for (; !slow.Follow(at, CoverScatter.AFrame); frames++) { Require(frames < 3000, "the game never finishes laying the undergrowth"); Look(); }
            Look();
            Require(grown <= 25, $"25 beds came into view in {grown} pieces");
            var once = Listed(quick.All);
            var often = Listed(slow.All);
            Require(once.Length > 0 && once.SequenceEqual(often), $"frame by frame {often.Length} things are laid, all at once {once.Length}");
            // Somebody leaves while a bed is half planted, next door or to the far side, and comes back.
            foreach (float away in new[] { SurveyGrid.Chunk, 6f * SurveyGrid.Chunk })
            foreach (int left in new[] { 1, 3, 9 })
            {
                var lost = new CoverScatter(island, survey, stones);
                for (int i = 0; i < left; i++) lost.Follow(at, CoverScatter.AFrame);
                for (int i = 0; i < 7; i++) lost.Follow(at + new Point(away, 0), CoverScatter.AFrame);
                if (left == 9) while (!lost.Follow(at + new Point(away, 0), 4096)) { }
                while (!lost.Follow(at, 4096)) { }
                Require(Shown(lost).SequenceEqual(Shown(quick)), $"a bed left half planted after {left} frames was finished differently");
            }
            CheckFirstView(island, survey, stones, at);
            CheckFirstView(island, survey, stones, new Harbor(island.Port.Landing).Ship);
            CheckPace(island, survey, stones, at);
        }

        static readonly List<Strewn>[] seen = Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
        static (short, float, float)[] Seen(CoverScatter scatter, CoverSurvey survey, Point eye, Func<Point, bool> view)
        {
            scatter.Choose(new V(eye.X, MathF.Max(survey.Level(eye), Harbor.Deck) + 1.6f, eye.Z), (p, _) => view(new Point(p.X, p.Z) - eye), seen);
            return seen.SelectMany(l => l).Select(t => (t.Part, t.At.X, t.At.Z)).OrderBy(t => t).ToArray();
        }

        // The loading page opens on a land where all stands that the first view
        // can show, whichever way it looks, and whatever is near on every side.
        // Off the coast there is nothing to wait for.
        static void CheckFirstView(IIsland island, CoverSurvey survey, Stones stones, Point eye)
        {
            var whole = new CoverScatter(island, survey, stones);
            while (!whole.Follow(eye, 4096)) { }
            for (int k = 0; k < 4; k++)
            {
                Point ahead = Point.Forward(.3f + k * MathF.PI / 2);
                var first = new CoverScatter(island, survey, stones);
                int beds = first.Fill(eye, ahead).Count();
                bool View(Point off) => off.Length < 52 || off.Dot(ahead) > .5f * off.Length;
                int there = Seen(first, survey, eye, View).Length, all = Seen(whole, survey, eye, View).Length;
                Require(there == all, $"the page opens on {there} of {all} things at {eye.X:F0},{eye.Z:F0} on {island.Seed}");
                Require(beds <= 20, $"{beds} beds are laid behind the loading page");
                while (!first.Follow(eye)) { }
                Require(Seen(first, survey, eye, _ => true).SequenceEqual(Seen(whole, survey, eye, _ => true)), "what the loading page began was finished differently");
            }
            for (int far = 200; far <= 700; far += 100)
            {
                Point sea = eye - new Point(0, far);
                if (!survey.Ashore(sea, 230, 1.5f))
                    Require(!new CoverScatter(island, survey, stones).Fill(sea, new Point(0, 1)).Any(), "the page waits for undergrowth on the open sea");
            }
        }

        // Nobody on foot meets bare ground or a long frame. Somebody set down far away has
        // the land about him within a second, however the bed under him was left.
        static void CheckPace(IIsland island, CoverSurvey survey, Stones stones, Point at)
        {
            foreach (float yaw in new[] { .4f, 2.5f })
            {
                var walked = new CoverScatter(island, survey, stones);
                foreach (bool _ in walked.Fill(at, Point.Forward(yaw))) { }
                for (int frame = 0; frame < 2400; frame++)
                {
                    Point here = at + Point.Forward(yaw) * (.1f * frame);
                    Require(!walked.Bare(here), $"a runner comes to a bare bed after {.1f * frame:F0} m");
                    walked.Follow(here);
                }
            }
            var carried = new CoverScatter(island, survey, stones);
            for (int i = 0; i < 40; i++) carried.Follow(at + new Point(6f * SurveyGrid.Chunk, 0));
            Require(carried.Bare(at), "beds that were never laid pass for whole");
            int frames = 0;
            while (carried.Bare(at)) { carried.Follow(at); Require(++frames <= 60, "the land about a rescued player stays bare for more than a second"); }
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
}
