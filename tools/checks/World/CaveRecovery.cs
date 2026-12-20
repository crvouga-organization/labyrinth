using System;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Hold the other contacts fixed and give the authority a solved
        // Tideglass pose. This isolates the numerical-escape decision from
        // the separate collision and loaded-passage checks.
        sealed class CargoResult : IVoyageContacts
        {
            public Point At;
            public float Bottom;
            public void Bind(IIsland island, MotionFrame start) { }
            public void Dispose() { }
            public bool Clear(Point a, float yA, Point b, float yB, float radius = 0) => true;
            public void Solve(MotionFrame frame, ContactReport report)
            {
                for (BodyId id = 0; id < BodyId.Count; id++)
                {
                    Body b = frame[id].Start;
                    if (id == BodyId.Tideglass) report.Resolve(id, At, Bottom, default, 0);
                    else report.Resolve(id, b.Position, b.Y, default, 0);
                }
                for (DoorId id = 0; id < DoorId.Count; id++)
                    report.Resolve(id, frame[id].Lift, 0);
            }
        }

        static void CheckCaveRecovery(SurveyedIsland island)
        {
            if (island.Relief.Caves.Count == 0) return;
            var other = new MeasuredIsland(Rules.Successor(island.Seed), default, Supplier.Shop);
            var input = new CargoResult();
            using var game = new Expedition(island, other, input, new BenchVillage());
            game.Join(0);
            foreach (var cave in island.Relief.Caves)
            {
                input.At = cave.Rear - cave.Inward * .54f;
                float bank = island.Sample(input.At).Y;
                float floor = cave.FloorAt(input.At, bank);
                Require(cave.Open(input.At, floor, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight) &&
                        bank > floor + 1.5f, "Missing covered resting place for the Tideglass");
                Trial(bank, false);
                Trial(floor + Harbor.GripHeight, false);
                Trial(floor, false);
                Trial(floor - 1.49f, false);
                Trial(floor - 1.51f, true);
            }

            void Trial(float bottom, bool escaped)
            {
                input.Bottom = bottom;
                Require(game.Step(ReadOnlySpan<Command>.Empty), "Missing recovery observation");
                int recoveries = 0;
                foreach (var note in game.Events)
                    if (note.Kind == VoyageEventKind.Recovered) recoveries++;
                Body glass = game[BodyId.Tideglass];
                Require(recoveries == (escaped ? 1 : 0) && !game.Won && game.Grip == Grip.Free &&
                        (escaped ? glass.Position.Equals(island.Works.Chest) :
                            glass.Position.Equals(input.At) && glass.Y == bottom),
                    $"Wrong Tideglass recovery at {input.At} y={bottom:F3}, escaped={escaped}");
            }
        }
    }
}
