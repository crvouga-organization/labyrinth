using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckCrownSpacing(Woods woods)
        {
            // Move one 3 m crown from 6.5 m to 13 m away. Older surveys
            // saw that same gap as 1.3 m. The new one must be out of reach.
            Require(Woods.NeighbourCover(0, 650, 300, true) == 67 &&
                    Woods.NeighbourCover(-500, 1200, 300, true) == 0 &&
                    Woods.NeighbourCover(-500, 1200, 300, false) == 89,
                    "Crown shade lost its 13 m falloff");
            if (!woods.StandHistory) return;
            // Check against independent distances in metres, all the way
            // across the edge of a bin. The survey rounds both centres to
            // the nearest cm, so bound the answer on either side of it.
            for (int i = 0; i < woods.Count; i++)
            {
                ref readonly var tree = ref woods[i];
                int low = 0, high = 0;
                foreach (int j in woods.Around(tree.At, 13.02f))
                {
                    if (i == j) continue;
                    ref readonly var other = ref woods[j];
                    float gap = tree.At.Distance(other.At);
                    int cm = (int)Math.Round(other.Crown * 100d);
                    int share = cm * cm / 1000;
                    int At(float metres) => (int)(share * Math.Max(0, 1 - metres * metres / 169d));
                    low += At(gap + .02f);
                    high += At(Math.Max(0, gap - .02f));
                }
                Require(tree.Closed >= Math.Min(255, low * 255 / 700) &&
                        tree.Closed <= Math.Min(255, high * 255 / 700),
                        $"Tree at {tree.At} reads {tree.Closed} canopy, expected {Math.Min(255, low * 255 / 700)}–{Math.Min(255, high * 255 / 700)}");
            }
        }

        // Compare a moving box against a plain list, including its order.
        // The first bole met and the product of overlapping shade both
        // depend on visiting the same stems in the same order.
        static void CheckTreeRows(Woods woods)
        {
            static int Bin(float x) => (int)MathF.Floor(x / 8);
            var order = Enumerable.Range(0, woods.Count)
                .OrderBy(i => Bin(woods[i].At.Z)).ThenBy(i => Bin(woods[i].At.X)).ToArray();

            void Box(Point a, Point b, float reach)
            {
                int west = Bin(MathF.Min(a.X, b.X) - reach), east = Bin(MathF.Max(a.X, b.X) + reach);
                int south = Bin(MathF.Min(a.Z, b.Z) - reach), north = Bin(MathF.Max(a.Z, b.Z) + reach);
                var walk = woods.Along(a, b, reach);
                float open = 1;
                foreach (int i in order)
                {
                    ref readonly var tree = ref woods[i];
                    int x = Bin(tree.At.X), z = Bin(tree.At.Z);
                    if (x < west || x > east || z < south || z > north) continue;
                    Require(walk.MoveNext() && walk.Current == i, "A row lost or reordered a trunk");
                    float r = tree.Crown * 1.12f, far = (tree.At - a).Squared / (r * r);
                    if (far < 1) open *= 1 - woods.Interception(tree) * (1 - far * far);
                }
                Require(!walk.MoveNext(), "A tree outside the requested bins appeared");
                if (reach == Woods.Widest) Require(woods.Canopy(a) == 1 - open, "Canopy interception changed");
            }

            Box(new Point(2100, 2100), new Point(-2100, -2100), 0);
            Box(new Point(-2100, -8), new Point(-2080, 8), 1);
            Box(new Point(-8, -8), new Point(8, 0), 0);
            for (int i = 0; i < woods.Count; i += Math.Max(1, woods.Count / 16))
            {
                Point at = woods[i].At;
                Box(at, at, Woods.Widest);
                Box(at + new Point(33, -7), at - new Point(8, 11), Woods.Stoutest);
            }
        }

        static void CheckTreeSteps(Chart chart)
        {
            var copy = Surveyor.Islands(chart.Encode(), chart.First.Seed);

            // Cancel after the clearings, then try the same island again.
            using (var abandoned = Woods.Steps(copy.First).GetEnumerator())
                for (int i = 0; i < 12; i++)
                    Require(abandoned.MoveNext(), "no pause during the first forest survey");
            int steps = Woods.Steps(copy.First).Count();
            Require(steps > 12 && !Woods.Steps(copy.First).Any(), "a partial stand was retained or a complete one lost");

            // A contact query can require the answer while drawing is paused.
            // The late completion must leave that same stand mounted.
            using (var late = Woods.Steps(copy.Second).GetEnumerator())
            {
                Require(late.MoveNext(), "no pause on the second landfall");
                var ready = Woods.For(copy.Second);
                while (late.MoveNext()) { }
                Require(Woods.For(copy.Second) == ready, "a late forest replaced the mounted trees");
            }
            Require(Woods.For(copy.First).Trunks.SequenceEqual(Woods.For(chart.First).Trunks) &&
                    Woods.For(copy.Second).Trunks.SequenceEqual(Woods.For(chart.Second).Trunks),
                    "pausing changed a tree, its shade or its place in the stand");
        }

        // The return voyage may find different clearings. It must recognise
        // the same species and the same bole in every surviving crown.
        static void CheckClimate(Chart chart)
        {
            CheckTreeSteps(chart);
            foreach (var island in new[] { chart.First, chart.Second })
            {
                var atlas = ((ILayeredIsland)island).Atlas;
                CheckCrownSpacing(Woods.For(island));
                CheckTreeRows(Woods.For(island));
                var whole = Woods.For(island).Trunks.ToDictionary(t => (t.At.X, t.At.Z));
                // Consecutive landfalls on this same bank. A tropical
                // island need never draw a wintry theme.
                foreach (uint run in new[] { 0u, 2u })
                {
                    var plan = RunPlan.For(island, run);
                    string at = $"seed {island.Seed} ({plan.Card.Name})";
                    // Hold every clearing fixed and change only the frost.
                    var other = Woods.Cleared(island, plan, !plan.Card.Cold);
                    Require(other.Count == plan.Woods.Count, $"{at} changed the clearings in a cold spell");
                    for (int i = 0; i < plan.Woods.Count; ++i)
                    {
                        ref readonly var t = ref plan.Woods[i];
                        ref readonly var changed = ref other[i];
                        Require(whole.TryGetValue((t.At.X, t.At.Z), out var old) && old.Radius == t.Radius && old.Young == t.Young,
                            $"{at} moved or thickened the tree at {t.At}");
                        Require(t.At.Equals(changed.At) && t.Radius == changed.Radius,
                            $"{at} lost the same passage during frost at {t.At}");
                        // The survey knows trees of up to 32 m, and Standing lets them
                        // grow by 1.28. The others keep to what their kind can reach.
                        // Wind and flocks press some to a shrub.
                        Require(t.Height > 0 && t.Height < (t.Surveyed ? 41 : 28) && t.Crown > 0 && t.Crown <= Woods.Widest, $"{at} grew a {t.Kind} of {t.Height:F1} m at {t.At}");
                        if (atlas.RegionalFlora)
                            Require(old.Species == t.Species && old.Kind == t.Kind && old.Height == t.Height && old.Crown == t.Crown &&
                                    changed.Species == t.Species && changed.Kind == t.Kind && changed.Height == t.Height && changed.Crown == t.Crown,
                                $"{at} changed the standing tree at {t.At} between voyages");
                        else
                        {
                            var frozen = plan.Card.Cold ? t : changed;
                            Require(frozen.Kind is Timber.Pine or Timber.Fir or Timber.Snag || FieldGuide.Plant(frozen.Species).Name == "Knee pine",
                                $"{at} has a {frozen.Kind} in the snow at {frozen.At}");
                        }
                        int cell = SurveyGrid.Index(island.Frame.ToGeographic(t.At));
                        Require(t.Kind != Timber.Palm || cell < 0 || atlas.Land[cell].Temperature10 >= 190, $"{at} has a palm in the cold at {t.At}");
                    }
                }
            }
        }

        // Nobody steps out of a door into a tree. Names every stem of the
        // island that a run has to fell for that.
        static void CheckDoors(IIsland island)
        {
            var plan = RunPlan.For(island);
            Require(plan != null, $"seed {island.Seed} has no run to walk");
            int doors = 0, felled = 0;
            float nearest = float.MaxValue;
            foreach (var (sill, outward) in Woods.Doors(island))
            {
                Point step = sill + outward * Woods.DoorStep;
                doors++;
                foreach (var t in Woods.For(island).Trunks)
                {
                    if (!Woods.Reaches(t, sill, step, Woods.DoorRoom)) continue;
                    felled++;
                    Console.WriteLine($"  seed {island.Seed}: {(t.Surveyed ? "surveyed" : "grown")} {t.Kind} of {t.Height:F0} m, {200 * t.Radius:F0} cm thick, {(t.At - sill).Dot(outward) - t.Radius:F1} m before the door at {sill}");
                }
                foreach (var t in plan.Woods.Trunks)
                {
                    Require(!Woods.Reaches(t, sill, step, Woods.DoorRoom), $"seed {island.Seed}: a {t.Kind} stands in the door at {sill}");
                    nearest = MathF.Min(nearest, t.At.Distance(sill) - t.Radius);
                }
            }
            Console.WriteLine($"Seed {island.Seed}: {doors} doors, {felled} trees felled before them, the nearest left stands {nearest:F1} m from a sill");
        }
    }
}
