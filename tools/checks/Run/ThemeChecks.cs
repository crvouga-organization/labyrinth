using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Change one site measurement while keeping the same finished island.
        sealed class SurveyChange : ISettlement, ILayeredIsland, IIslandRelief, IStonework, IIslandLevels, IRockSurvey
        {
            readonly SettledIsland source;
            internal SurveyChange(IIsland island, Climate? climate = null, IslandAtlas atlas = null)
            {
                source = (SettledIsland)island;
                Climate = climate ?? source.Climate;
                Atlas = atlas ?? source.Atlas;
            }

            public Climate Climate { get; }
            public ulong Seed => source.Seed;
            public Geography Frame => source.Frame;
            public Port Port => source.Port;
            public Works Works => source.Works;
            public Farm Farm => source.Farm;
            public IReadOnlyList<Plot> Plots => source.Plots;
            public IReadOnlyList<Block> Walls => source.Walls;
            public IReadOnlyList<Block> FinishedWalls => source.FinishedWalls;
            public IReadOnlyList<Stem> Trees => source.Trees;
            public IReadOnlyList<Point> Road => source.Road;
            public Surface Sample(Point p) => source.Sample(p);
            public float Elevation(Point p, out float water) => ((IIslandLevels)source).Elevation(p, out water);
            public Bedrock RockAt(Point p) => ((IRockSurvey)source).RockAt(p);
            public Point PrevailingWind => ((IRockSurvey)source).PrevailingWind;
            public IslandRelief Relief => source.Relief;
            public MillDrive Drive => source.Drive;
            public IReadOnlyList<Residence> Homes => source.Homes;
            public int Attendant => source.Attendant;
            public IReadOnlyList<Point> ToCounter => source.ToCounter;
            public Point FarmTrailhead => source.FarmTrailhead;
            public IReadOnlyList<Point> Grazing => source.Grazing;
            public IslandAtlas Atlas { get; }
        }

        // Compare against the original draw stream, including every puzzle
        // symbol. A weighted choice must consume exactly one draw.
        static void CheckRunDraw(IIsland island, RunPlan plan)
        {
            var dice = new RunPlan.Dice(plan.Seed, 0x52554e);
            bool first = plan.Edition == RunPlan.First;
            var card = (Theme)dice.Below(first ? 3 : (int)Theme.Count);
            string at = $"island {island.Seed} run seed {plan.Seed} edition {plan.Edition}";
            if (first || !(island is ILayeredIsland layers) || layers.Atlas?.StandHistory != true)
                Require(card == plan.Theme, $"{at} no longer draws {card}");
            var curse = (Curse)dice.Below(first ? 4 : (int)Curse.Count);
            int weakness = dice.Below(3), decoy = (weakness + 1 + dice.Below(2)) % 3;
            bool truth = dice.Below(2) == 0;
            Require(plan.Curse == curse && plan.Weakness == weakness && plan.Decoy == decoy && plan.TrueFirst == truth,
                $"{at} moved the curse or keeper rolls");
            int a = dice.Below(4), b = dice.Below(4), c = dice.Below(4);
            if (a + b + c == 0) b = 2;
            Require(plan.Rune(0) == a && plan.Rune(1) == b && plan.Rune(2) == c, $"{at} moved the rune rolls");
            int last = -1;
            for (int i = 0; i < 4; i++)
            {
                int note = dice.Below(4);
                if (note == last) note = (note + 1) % 4;
                Require(plan.Chime(i) == note, $"{at} moved chime {i}");
                last = note;
            }
        }

        static void CheckColdSpell(IIsland island)
        {
            var c = island.Climate;
            var warm = new SurveyChange(island, new Climate(c.RainMm, c.Latitude, c.DaylightHours, c.Humidity, 24));
            var winter = RunPlan.For(island);
            var summer = RunPlan.For(warm);
            CheckRunDraw(island, winter);
            CheckRunDraw(warm, summer);
            Require(winter.Card.Cold && winter.Card.Snow == 1 && !summer.Card.Cold && summer.Card.Snow == 0 &&
                winter.Seed == summer.Seed && winter.Curse == summer.Curse && winter.Arena.Equals(summer.Arena),
                $"island {island.Seed} expected a winter brook and the same puzzle after warming");
            var stream = Waters.For(island);
            var thaw = Waters.For(warm);
            int banks = 0;
            foreach (var reach in stream.Brook.Reaches)
            foreach (var s in reach)
            {
                Point edge = s.At + s.Way.Right * (.84f * s.Right);
                var frozen = stream.At(edge, 0, 0, winter.Card.Cold);
                if (!frozen.Frozen || frozen.Depth < .16f) continue;
                var open = thaw.At(edge, 0, 0, summer.Card.Cold);
                Require(!open.Frozen && !frozen.Marine && open.Bed == frozen.Bed && open.Level == frozen.Level,
                    $"island {island.Seed} changed the bed or water line while thawing a brook");
                banks++;
            }
            Require(banks > 0 && !stream.At(island.Port.Harbor.Ship, 0, 0, winter.Card.Cold).Frozen,
                $"island {island.Seed} froze the harbor or left the entire brook open");
            Console.WriteLine($"seed {island.Seed} from {island.Climate.HeatC:F1} to {warm.Climate.HeatC:F1} C, " +
                $"{banks} bank samples thawed at the same water line, {winter.Theme} to {summer.Theme}, {winter.Curse} unchanged");
        }

        // Find a visit on the given page, never a replacement survey. Predict
        // the card alone so a rare outcome need not build hundreds of plans.
        static RunPlan ThemeVisit(IIsland island, RunClimate site, Theme wanted)
        {
            for (uint run = 0; run < 2048; run += 2)
            {
                ulong seed = run == 0 ? island.Seed : Rules.Stream(island.Seed, run >> 1);
                var dice = new RunPlan.Dice(seed, 0x52554e);
                if (site.Choose(island.Climate, dice.Below(RunClimate.Rolls)) != wanted) continue;
                var plan = RunPlan.For(island, run);
                Require(plan.Theme == wanted && plan.Seed == seed, $"seed {island.Seed} run {run} did not mount {wanted}");
                CheckRunDraw(island, plan);
                return plan;
            }
            throw new InvalidOperationException($"seed {island.Seed} never drew {wanted} in 1024 visits");
        }

        static void CheckThemeMap()
        {
            var reached = new HashSet<Theme>();
            foreach (ulong seed in new ulong[] { 7, 18, 32 })
            {
                var chart = Surveyor.Create(seed, null, CancellationToken.None);
                foreach (var island in new[] { chart.First, chart.Second })
                {
                    var site = new RunClimate(island);
                    int[] weights = new int[(int)Theme.Count];
                    for (Theme card = 0; card < Theme.Count; card++)
                    {
                        int weight = weights[(int)card] = site.Weight(card, island.Climate);
                        // Force the low ticket for each card, including those
                        // ruled out, without mutating a cached or live plan.
                        var forced = site.Choose(island.Climate, (int)card);
                        Require((forced == card) == (weight > 0), $"seed {island.Seed} allowed {forced} on a {card} ticket");
                        if (weight == 0 || !reached.Add(card)) continue;
                        CheckIsland(ThemeVisit(island, site, card));
                    }
                    var atlas = ((ILayeredIsland)island).Atlas;
                    bool erupted = atlas.Land.Cells.Any(c => (c.Form & Landform.Vent) != 0 &&
                        c.Height > Harbor.Sea && c.Depth == 0 && (c.Rock == Lithology.Tuff || c.Rock == Lithology.Basalt));
                    var homes = ((ISettlement)island).Homes.Where(h => !island.Port.Abandoned && h.Residents > 0);
                    Require(erupted == (weights[(int)Theme.Ashen] > 0) &&
                        homes.Any() == (weights[(int)Theme.Plague] > 0) &&
                        homes.Any(h => h.Work == Trade.Inn) == (weights[(int)Theme.Masked] > 0) &&
                        (island.Climate.HeatC < 15 || weights[(int)Theme.Frozen] == 0),
                        $"seed {island.Seed} contradicted its climate, geology or occupations");
                    var c = island.Climate;
                    var dry = new Climate(0, c.Latitude, c.DaylightHours, c.Humidity, c.HeatC);
                    Require(weights[(int)Theme.Flooded] > 0 && site.Weight(Theme.Flooded, dry) == 0 &&
                        weights[(int)Theme.Ashen] == site.Weight(Theme.Ashen, dry),
                        $"seed {island.Seed} changed its vent or kept its downpour after removing the rain");
                    foreach (uint visit in new uint[] { 0, 2, 16, 36 })
                    {
                        var plan = RunPlan.For(island, visit);
                        CheckRunDraw(island, plan);
                        Require(weights[(int)plan.Theme] > 0, $"seed {island.Seed} visit {visit} drew {plan.Theme} with zero chance");
                    }
                    if (island.Seed == 18) CheckColdSpell(island);
                    Console.WriteLine($"seed {island.Seed} heat {island.Climate.HeatC:F1} C, rain {island.Climate.RainMm:F1} mm, " +
                        $"{site.Vents} vents, {site.Shallows} shallows, {site.Houses} occupied, " +
                        string.Join(", ", weights.Select((n, i) => $"{(Theme)i} {n}")));
                }
            }
            Require(reached.Count == (int)Theme.Count, $"only saw {string.Join(", ", reached)}");
        }
    }
}
