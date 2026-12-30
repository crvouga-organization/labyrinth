using System;
using System.Linq;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckFishing(Chart chart) => CheckFishing(chart.First, chart.Second);

        static void CheckFishing(IIsland island, IIsland next)
        {
            using var start = new Expedition(island, next, new SurveyContacts(), new VillageLife(), hunt: true);
            start.Join(0);
            var plan = start.HuntPlan;
            int index = Enumerable.Range(0, plan.Spots.Count).FirstOrDefault(i => plan.Place(i) == PlaceKind.Trap, -1);
            var set = plan.Creel;
            if (index < 0 || plan.Edition < 3) { Require(set == null, "Unclaimed fishing gear"); return; }
            string name = $"{island.Seed} {plan.Called(index)}";
            var spot = plan.Spots[index];
            // Include dry bearings and the rejected sites farther along
            // each line, even when a pair of pots has already fitted.
            var land = new Pitches(island);
            for (int ray = 0; ray < 96; ray++)
            {
                Point along = Point.Forward(ray * (2 * MathF.PI / 96));
                for (int step = 4; step <= 128; step++)
                {
                    Point p = spot.At + along * (.5f * step);
                    Require(land.Depth(p) == island.Sample(p).Depth, "a bank changed depth in the fishing survey");
                }
            }
            if (set == null)
            {
                Require(plan.Called(index).Contains("bench"), $"{name} still claims a dry trap is fishing");
                Console.WriteLine($"{name}, repairs only");
                return;
            }

            Require(index == set.Index && plan.Walks.Contains(set.Walk) && island.Sample(set.Bank).Depth == 0 &&
                set.Bank.Distance(set.Wet) <= 5.501f && MathF.Abs(set.Water - Fishery.Stage(island, set.Wet, island.Sample(set.Wet))) < .001f &&
                set.Water - set.Bed >= 2 * Fishery.Radius, $"{name} lacks a dry bank or an immersed pot");
            var from = set.Walk[0];
            Require((spot.At + spot.Facing * (spot.Solid + .7f)).Distance(from) < .01f &&
                set.Walk[^1].Equals(set.Bank), $"{name} path does not reach both ends");
            if (!set.Pair) return;

            // Isolate the stock and round trip. A stolen or previously
            // collected pair stays gone even on a newly fitted bank.
            start.Calm();
            start.Hunt.Spots[index] |= RunState.Cut;
            Require(start.Stands(0, from, island.Sample(from).Y, spot.At), $"{name} obstructed approach");
            var input = new Command[1];
            void Tick(Expedition g, Point target, Verb use = Verb.None, bool walk = false)
            {
                var p = g[0];
                Point aim = target - p.Position;
                input[0] = new Command(p.Ack + 1, walk ? aim.Unit * MathF.Min(1, aim.Length * 4) : default,
                    aim.Yaw, -.35f, use, p.Selected);
                g.Step(input);
            }
            void Visit(Expedition g, Point to)
            {
                for (int i = 0; i < 650 && g[0].Position.Distance(to) > .12f; i++) Tick(g, to, walk: true);
                Require(g[0].Position.Distance(to) < .22f, $"{name} stopped at {g[0].Position} on way to {to}");
            }
            int Snares(Expedition g, int seat = 0)
            {
                var v = g.Hunt.Crew[seat];
                int count = 0;
                for (int i = 0; i < v.Pocket.Length; i++) if (v.Pocket[i] == Ware.Snare) count += v.Count[i];
                return count;
            }
            Expedition Load(byte[] save) => Expedition.Restore(save, island, next, new SurveyContacts(), new VillageLife());
            void Take(Expedition g, bool peg)
            {
                Point where = peg ? set.Loop : Fishery.AtBenchHook(spot);
                float height = peg ? set.Hook : spot.Y + Fishery.BenchHook;
                for (int n = 0; n < 7; n++) Tick(g, where);
                var v = g.Hunt.Crew[0];
                Require(v.Hint == RunHint.Search && v.HintArg == index, $"{name} cannot reach {(peg ? "peg" : "bench")} at {g[0].Position}, got {v.Hint}");
                var before = g.Checkpoint();
                using var replay = Load(before);
                using var quiet = Load(before);
                int had = Snares(g), gains = 0;
                using var full = Load(before);
                var pockets = full.Hunt.Crew[0];
                Array.Fill(pockets.Pocket, Ware.Bread);
                Array.Fill(pockets.Count, (byte)Wares.Card(Ware.Bread).Stack);
                Tick(full, where);
                Require(pockets.Hint == RunHint.Full, $"{name} no warning for a full pack");
                Tick(full, where, Verb.Use);
                Require(set.Available(full.Hunt, peg) && Snares(full) == 0, $"{name} full pack lost gear");
                for (int n = 0; n < 22; n++)
                {
                    var action = n == 0 ? Verb.Use : Verb.None;
                    Tick(g, where, action); Tick(replay, where, action); Tick(quiet, where);
                    foreach (ref readonly var e in g.Events)
                    {
                        if (e.Kind != VoyageEventKind.Gained || e.Seat != 0) continue;
                        Require(e.At.Distance(where) < .01f && MathF.Abs(e.Y - height) < .01f, $"{name} distant pickup");
                        gains++;
                    }
                }
                Require(gains == 1 && Snares(g) == had + 1 && Snares(quiet) == had && set.Available(quiet.Hunt, peg) &&
                    !set.Available(g.Hunt, peg) && g.Checkpoint().SequenceEqual(replay.Checkpoint()),
                    $"{name} wrong stock or replay mismatch after pickup");
            }

            var initial = start.Checkpoint();
            using var away = Load(initial);
            for (int i = 0; i < 15; i++) Tick(away, from + spot.Facing);
            Require(away.Hunt.Crew[0].Hint != RunHint.Search, $"{name} snare offered behind sailor");
            // Both actions can arrive on one host tick. Each hand
            // reaches its own hook and nobody receives the whole lot.
            using (var pair = Load(initial))
            {
                pair.Join(1);
                Require(pair.Stands(1, set.Bank, set.Foot, set.Loop), $"{name} blocked second sailor");
                var commands = new Command[2];
                for (int k = 0; k < 13; k++)
                {
                    for (int seat = 0; seat < commands.Length; seat++)
                    {
                        var sailor = pair[seat];
                        commands[seat] = new Command(sailor.Ack + 1, default, sailor.Yaw, -.32f,
                            k == 8 ? Verb.Use : Verb.None, sailor.Selected);
                    }
                    pair.Step(commands);
                }
                using var both = Load(pair.Checkpoint());
                Require(both.Hunt.Has(index, 1) && Snares(both) == Snares(start) + 1 &&
                    Snares(both, 1) == 1, $"{name} two hands collected the same snare");
            }
            using var earlier = Load(initial);
            earlier.Hunt.Spots[index] |= RunState.Opened | 1;
            Require(!set.Available(earlier.Hunt, false) && !set.Available(earlier.Hunt, true),
                $"{name} offered an already taken pair");
            for (int n = 0; n < 2; n++)
            {
                using var game = Load(initial);
                if (n == 0) Take(game, false);
                for (int j = 1; j < set.Walk.Length; j++) Visit(game, set.Walk[j]);
                using var beside = Load(game.Checkpoint());
                Take(beside, true);
                using (var pushing = Load(beside.Checkpoint()))
                {
                    for (int k = 0; k < 12; k++)
                    {
                        Tick(pushing, set.Peg, walk: true);
                        Require(pushing[0].Position.Distance(set.Peg) >= Fishery.Girth + Mechanics.SailorRadius - .015f,
                            $"{name} walked through a stake");
                    }
                }
                for (int j = set.Walk.Length - 2; j >= 0; j--) Visit(beside, set.Walk[j]);
                if (n == 1) Take(beside, false);
                using var end = Load(beside.Checkpoint());
                Require(Snares(end) == Snares(start) + 2 && end.Hunt.Has(index, 1) &&
                    !set.Available(end.Hunt, false) && !set.Available(end.Hunt, true),
                    $"{name} duplicated a snare");
            }
            Console.WriteLine($"{name}, both ways, two snares, {set.Bank.Distance(set.Wet):F2} m line, {set.Water-set.Bed:F2} m water");
        }
    }
}
