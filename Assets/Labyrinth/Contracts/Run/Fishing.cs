using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A creel-maker at the end of a country path can only set a pot
    // where somebody can actually walk to the water and work the line.
    // Old spots, inventories and paths keep their indices.
    public sealed class Fishery
    {
        public const float Length = .76f, Radius = .15f, Reach = 1.55f;
        public const float Stake = .42f, Girth = .053f, Head = .94f;
        public const float BenchHook = 1.65f, PegHook = .78f;
        public static Point AtBenchHook(in Spot s) => s.At + s.Facing.Right * .408f - s.Facing * .266f;
        public readonly int Index;
        public readonly Point Bank, Wet, Out;
        public readonly float Foot, Bed, Water;
        public readonly bool Pair;
        public readonly Point[] Walk;
        public Point Peg => Bank + Out * Stake;
        public Point Loop => Peg - Out * .112f;
        public float Hook => Foot + PegHook;

        // Only a pair in slot A can be divided. A previous whole-lot
        // pickup or an overnight theft already accounts for both. Bits
        // 5 and 7 are unused by other actions at a place with stores.
        const byte AtBench = 32, AtPeg = 128, WholeLot = 1;
        public bool Available(RunState run, bool peg) => Pair &&
            !run.Has(Index, WholeLot) && !run.Has(Index, peg ? AtPeg : AtBench);

        public bool ByPeg(Point p) => (p - Loop).Squared <= Reach * Reach;

        public bool Take(RunState run, bool peg)
        {
            if (!Available(run, peg)) return false;
            run.Spots[Index] |= peg ? AtPeg : AtBench;
            if (!Available(run, !peg)) run.Spots[Index] |= WholeLot;
            return true;
        }

        Fishery(int index, Point bank, Point wet, float foot, float bed, float water, Point[] walk, bool pair)
        {
            Index = index; Bank = bank; Wet = wet; Out = (wet - bank).Unit;
            Foot = foot; Bed = bed; Water = water; Walk = walk; Pair = pair;
        }

        // At the mean sea level or inside a real pool or channel.
        // A surveyed depth can include gravel outside today's banks.
        internal static float Stage(IIsland island, Point at, in Surface sample)
        {
            if (sample.Depth <= 0) return sample.Y;
            if (sample.Water <= Harbor.Sea + .06f) return Harbor.Sea;
            if (sample.Flow.Squared > .01f && Brook.For(island).Channel(island, at, sample,
                out var run, out float across, out float level))
                return Abs(across) < .92f && run.White < .6f ? level : sample.Y;
            if (!(island is ILayeredIsland chart) || chart.Atlas?.Land == null) return sample.Y;
            int cell = SurveyGrid.Index(chart.Frame.ToGeographic(at));
            if ((uint)cell >= SurveyGrid.Count) return sample.Y;
            var ground = chart.Atlas.Land[cell];
            return (ground.Form & (Landform.Lake | Landform.Pond)) != 0 && ground.Depth > 0 ?
                ground.WaterCm * .01f : sample.Y;
        }

        // A sound bed under the hoops, enough water over the crown
        // and no drop or lip between the two ends of a basket.
        internal static bool Rest(IIsland island, Point at, Point outward, out float bed, out float water)
        {
            var here = island.Sample(at);
            bed = here.Y;
            water = Stage(island, at, here);
            if (water - bed < Radius * 2 || water - bed > .88f) return false;
            float low = bed, cover = water;
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                Point p = at + outward.Right * (i * Length * .5f) + outward * (j * Radius);
                var s = island.Sample(p);
                float stage = Stage(island, p, s);
                if (stage - s.Y < Radius * 1.8f || Abs(stage - water) > .07f) return false;
                low = Min(low, s.Y); bed = Max(bed, s.Y); cover = Min(cover, stage);
            }
            if (bed - low >= .16f || cover - bed < Radius * 2) return false;
            if (water > Harbor.Sea + .06f)
            {
                foreach (var stone in Brook.For(island).Stones)
                {
                    if (stone.Y + stone.Rise <= bed || stone.At.Distance(at) > stone.Radius + Length) continue;
                    Point local = stone.At - at;
                    if (Abs(local.Dot(outward)) < stone.Radius + Radius &&
                        Abs(local.Dot(outward.Right)) < stone.Radius + Length * .5f) return false;
                }
            }
            return true;
        }

        // The track arrives in front of the bench. If the water is
        // behind it, turn around the end, without cutting through it.
        static Point[] Approach(RunPlan plan, Pitches land, Point start, Point bank, Spot spot)
        {
            bool Open(Point a, Point b)
            {
                Point d = b - a;
                for (int j = 0; j < plan.Spots.Count; ++j)
                {
                    var other = plan.Spots[j];
                    if (other.Solid <= 0) continue;
                    float u = Rules.Clamp((other.At - a).Dot(d) / Max(.001f, d.Squared), 0, 1);
                    if (other.At.Distance(a + d * u) < other.Solid + .45f) return false;
                }
                // Service tracks may cross a wet flat, but the worker
                // should not have to wade on the way to the bank.
                int steps = (int)Ceiling(d.Length / .5f);
                for (int j = 1; j < steps; j++)
                    if (land.Depth(a + d * (j / (float)steps)) > .08f) return false;
                return true;
            }

            var route = land.Trail(start, bank);
            if (route != null && Open(start, route[1]) && (route.Length == 2 || Open(route[1], bank))) return route;
            for (int side = -1; side <= 1; side += 2)
            {
                Point right = spot.Facing.Right * (side * 1.65f);
                Point corner = spot.At + right + spot.Facing * .8f;
                Point rear = corner - spot.Facing * 1.65f;
                if (!Open(start, corner) || !land.Walk(start, corner)) continue;
                if (Open(corner, bank) && land.Walk(corner, bank)) return new[] { start, corner, bank };
                if (!Open(corner, rear) || !land.Walk(corner, rear)) continue;
                if (Open(rear, bank) && land.Walk(rear, bank)) return new[] { start, corner, rear, bank };
            }
            return null;
        }

        internal static IEnumerable<object> Fit(IIsland island, RunPlan plan, Pitches land, int index, Action<Fishery> install)
        {
            var spot = plan.Spots[index];
            Point start = spot.At + spot.Facing * (spot.Solid + .7f);
            float best = float.MaxValue;
            Fishery result = null;
            const int rays = 96, banks = 6;
            int searches = 0;
            var paths = new (bool Tried, Point At, Point[] Walk)[banks];
            for (int i = 0; i < rays; i++)
            {
                // A dry bank can cost all 125 depth samples on every
                // bearing. Keep the best price across the whole circle.
                if (i != 0 && i % 8 == 0) yield return null;
                Point outwards = Point.Forward(i * (2 * PI / rays));
                float dry = 0;
                for (int n = 4; n <= 128; n++)
                {
                    float metres = n * .5f;
                    if (metres > best + 5) break;
                    Point wet = spot.At + outwards * metres;
                    float depth = land.Depth(wet);
                    if (depth <= .01f) { dry = metres; continue; }
                    if (metres - dry > 5 || depth > .88f) break;
                    if (metres < 5 || depth < Radius * 2 || !Rest(island, wet, outwards, out float bed, out float water) ||
                        PlantSupport.OnTimber(island.Port.Harbor, wet, 1.2f) || !land.Free(wet, .55f)) continue;
                    for (int slot = 0; slot < banks; slot++)
                    {
                        float back = (slot + 1) * .5f;
                        if (metres - dry + back > 5.5f) break;
                        Point bank = spot.At + outwards * (dry - back);
                        if (bank.Distance(wet) > 5.501f || dry - back < 4.5f || !land.Clear(bank, .38f, false)) continue;
                        float foot = land.Level(bank, out float surface);
                        if (surface - foot > .01f) continue;
                        if (foot - water > 1.3f || water > foot + .04f) continue;
                        float bound = start.Distance(bank) + 1.65f * (metres - dry + back) + Abs(foot - water);
                        if (bound >= best) continue;
                        // No line may be drawn across the top of a bank or
                        // through a second lip of rock to reach deeper water.
                        bool clear = true;
                        for (int k = 1; k < 10 && clear; k++)
                        {
                            float t = k / 10f;
                            float y = land.Level(bank + (wet - bank) * t, out _);
                            clear = y < (foot + .63f) * (1 - t) + (water + .05f) * t;
                        }
                        if (!clear) continue;
                        // Several depths can reach the same bank. Test the
                        // line to the basket each time, but the walk from
                        // the bench and its obstructions have not changed.
                        if (!paths[slot].Tried || !paths[slot].At.Equals(bank))
                        {
                            if (++searches % 2 == 0) yield return null;
                            paths[slot] = (true, bank, Approach(plan, land, start, bank, spot));
                        }
                        var route = paths[slot].Walk;
                        if (route == null) continue;
                        float price = bound - start.Distance(bank);
                        for (int j = 1; j < route.Length; j++) price += route[j - 1].Distance(route[j]);
                        if (price >= best) continue;
                        best = price;
                        result = new Fishery(index, bank, wet, foot, bed, water, route,
                            spot.A.Ware == Ware.Snare && spot.A.Count == 2);
                    }
                }
            }
            if (result != null) install(result);
        }
    }

    public sealed partial class RunPlan
    {
        public Fishery Creel { get; private set; }

        IEnumerable<object> FitCreel(Pitches land)
        {
            if (Edition >= 3)
                foreach (var p in places)
                    if (p.Value == PlaceKind.Trap)
                        return Fishery.Fit(island, this, land, p.Key, Install);
            return Array.Empty<object>();

            void Install(Fishery fit)
            {
                Creel = fit;
                trails.Add(fit.Walk);
            }
        }
    }
}
