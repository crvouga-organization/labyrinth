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
            int shoulders = 0;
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
                if (cave.Bedded && Shoulder(cave)) shoulders++;
            }
            if (shoulders > 0) Console.WriteLine($"Covered Tideglass shoulders {island.Seed}  {shoulders}");

            bool Shoulder(Cavern cave)
            {
                // A horizontal load must clear the uphill edge as well
                // as its centre. The numerical escape threshold follows
                // the bed below that centre, even on the inclined floor.
                const float r = Harbor.CargoRadius, height = 2 * Harbor.CargoHalfHeight;
                for (int step = 17; step >= 9; step--)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float depth = cave.Depth*step/20;
                    float width = cave.Reach(depth,sign > 0,r)-.02f;
                    Point p = cave.Mouth+cave.Inward*depth+cave.Inward.Right*(sign*width);
                    float bank = island.Sample(p).Y;
                    float centre = cave.FloorAt(p,bank), support = cave.FloorAt(p,bank,r);
                    if (centre <= cave.Floor+.015f || bank <= support+1.5f ||
                        !cave.Open(p,support,r,height,bank)) continue;
                    Require(support > centre && !cave.Open(p,centre,r,height,bank),
                            "Tideglass intersected a raised shoulder");
                    input.At = p;
                    Trial(support, false);
                    Trial(centre - 1.49f, false);
                    Trial(centre - 1.51f, true);
                    return true;
                }
                return false;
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
