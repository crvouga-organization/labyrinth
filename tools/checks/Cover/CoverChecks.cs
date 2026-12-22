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
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var chart = saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                CheckCover(chart.First, 0);
                CheckCover(chart.Second, 1);
            }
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
            var solid = new HashSet<(float, float)>(stones.All.Select(s => (s.At.X, s.At.Z)));
            foreach (var t in scatter.All)
            {
                if (t.Planted || solid.Contains((t.At.X, t.At.Z))) continue;
                Require(Scans.At(t.Part).Height * t.Size < Stones.Knee * 1.05f || Scans.At(t.Part).Kind == ScanKind.Seaweed,
                    $"{Scans.At(t.Part).Name} is {Scans.At(t.Part).Height * t.Size:F2} m high and nobody but the renderer knows");
            }
            Console.WriteLine($"island {island.Seed} page {page}: {stones.All.Count} rocks, {scatter.All.Count()} things laid, up to {most} within reach all round, {worst} triangles, {draws} draws");
        }

        static float Gap(Point p, Point a, Point b)
        {
            Point ab = b - a, d = p - a;
            return (d - ab * Rules.Clamp(d.Dot(ab) / MathF.Max(1e-5f, ab.Squared), 0, 1)).Length;
        }
    }
}
