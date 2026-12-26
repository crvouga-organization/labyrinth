using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntTrials
    {
        // Let the crew go on without them. One real set of bars lies
        // between the last footfall of the chase and each animal's den.
        internal void Retreat()
        {
            var plan = game.HuntPlan;
            if (plan.Edition < 3) return;
            var gate = plan.Bars[0];
            var edge = gate.Wall;
            Point across = edge.Normal;
            Point from = edge.At - across * 3, to = edge.At + across * 3;
            Program.Require(edge.At.Distance(game[0].Position) > RunRules.NearFoes + 8, "Retreat is still in sight of the crew");
            foreach (var kind in new[] { FoeKind.Briar, FoeKind.Crawler })
            {
                using var stage = Stage(kind);
                var card = Foes.Card(kind);
                ref Foe animal = ref stage.It;
                animal.At = from;
                animal.Y = chart.First.Sample(from).Y;
                animal.Home = (short)plan.Maze.Find(to);
                animal.Anchor = to;
                animal.State = kind == FoeKind.Crawler ? FoeState.Flee : FoeState.Chase;
                animal.Woken = false;
                animal.Timer = 2;
                stage.Run.Minds[stage.Foe] = default;
                Program.Require(animal.Home >= 0 && stage.Run.Barred(0), "The retreat needs a den and a closed grille");
                int slot = stage.Foe;
                void Step(Expedition visit)
                {
                    ref Foe f = ref visit.Hunt.Foes[slot];
                    Point last = f.At;
                    float y = f.Y;
                    Tick(visit);
                    Program.Require(f.Alive && f.At.Distance(last) <= card.Pace * Rules.Seconds + .001f &&
                        MathF.Abs(f.Y - y) <= .45f, $"{kind} jumped from {last} to {f.At} on the way home");
                }
                for (int i = 0; i < 4 * Rules.Hz; i++)
                {
                    Step(stage.Game);
                    Program.Require((animal.At - edge.At).Dot(across) < 0, $"{kind} passed through closed bars");
                }
                byte[] waiting = stage.Game.Checkpoint();
                byte[] AfterOpening(Expedition visit)
                {
                    // Only the clearance changes. The mechanism has its own trials.
                    var live = visit.Hunt.Puzzles[gate.Puzzle];
                    live.Solved = true;
                    live.Timer = PuzzleLive.Settling;
                    for (int i = 0; i < 12 * Rules.Hz; i++) Step(visit);
                    ref var arrived = ref visit.Hunt.Foes[slot];
                    bool clung = kind == FoeKind.Crawler;
                    float bed = chart.First.Sample(arrived.At).Y;
                    Program.Require(arrived.At.Distance(to) <= (clung ? .13f : 2 * card.Radius) &&
                        arrived.State == (clung ? FoeState.Cling : FoeState.Rest) &&
                        MathF.Abs(arrived.Y - bed - (clung ? FoeRules.Perch : 0)) < .02f,
                        $"{kind} did not reach its den at {to}: {arrived.At}, {arrived.State}, {arrived.Y - bed:F2} m up");
                    return visit.Checkpoint();
                }
                using var restored = Mount(waiting);
                Program.Require(AfterOpening(stage.Game).AsSpan().SequenceEqual(AfterOpening(restored)),
                    $"{kind} returned differently after loading the blocked retreat");
            }

            // A fallen partner is still on the ground after the last
            // sailor leaves. Its mate needs time and a clear reach.
            using var pair = Stage(FoeKind.Tethered);
            int partner = Friend(pair, FoeKind.Tethered, from + across.Right * 1.2f);
            ref var fallen = ref pair.It;
            fallen.State = FoeState.Fallen;
            fallen.Timer = FoeRules.Lying;
            fallen.Health = 1;
            fallen.At = from;
            fallen.Anchor = to;
            pair.Run.Foes[partner].Anchor = to + across.Right * 1.2f;
            fallen.Home = pair.Run.Foes[partner].Home = (short)plan.Maze.Find(to);
            fallen.Y = chart.First.Sample(from).Y;
            fallen.Woken = pair.Run.Foes[partner].Woken = false;
            pair.Run.Minds[pair.Foe] = new Mind { Mate = (byte)partner };
            pair.Run.Minds[partner].Mate = (byte)pair.Foe;
            for (int i = 0; i < FoeRules.Raising; i++)
            {
                Tick(pair.Game);
                Program.Require(fallen.State == FoeState.Fallen && fallen.At.Equals(from),
                    "Leaving the court moved the fallen partner or shortened the rescue");
            }
            Tick(pair.Game);
            Program.Require(fallen.Health > 0 && fallen.State == FoeState.Stunned,
                "The tethered stopped helping each other out of sight");

            // Stolen goods must remain recoverable even if nobody
            // stayed to watch the thief run back to its cache.
            using var thief = Stage(FoeKind.Pilferer);
            ref var runner = ref thief.It;
            runner.At = from;
            runner.Y = chart.First.Sample(from).Y;
            runner.Anchor = from + across.Right * 2;
            runner.Home = (short)plan.Maze.Find(runner.Anchor);
            runner.State = FoeState.Flee;
            runner.Woken = false;
            runner.Timer = 14 * Rules.Hz;
            thief.Run.Minds[thief.Foe] = new Mind { Loot = Ware.Bandage, Count = 1 };
            for (int i = 0; i < 6 * Rules.Hz; i++) Tick(thief.Game);
            Point cache = runner.Anchor;
            Program.Require(!thief.Run.Minds[thief.Foe].Laden && thief.Run.Piles.Exists(p =>
                p.Ware == Ware.Bandage && p.Count == 1 && p.At.Distance(cache) < 1.2f),
                "The stolen bandage did not reach the cache");
        }
    }
}
