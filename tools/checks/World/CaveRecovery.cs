using System;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Inspect the support decoded by Restore, including on voyages with wildlife.
        internal bool AlternateFruitBed => alternateFruitBed;
    }
}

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
            public Body? Footing;
            public void Bind(IIsland island, MotionFrame start) { }
            public void Dispose() { }
            public HistoricalSlab? Deck;
            public bool Clear(Point a, float yA, Point b, float yB, float radius = 0) =>
                !(Deck?.Blocks(a, yA - radius, b, yB - radius, radius, 2 * radius) ?? false);
            public void Solve(MotionFrame frame, ContactReport report)
            {
                for (BodyId id = 0; id < BodyId.Count; id++)
                {
                    Body b = frame[id].Start;
                    if (id == BodyId.Seat0 && Footing is Body feet)
                        report.Resolve(id, feet.Position, feet.Y, default, 0);
                    else if (id == BodyId.Tideglass && !Footing.HasValue) report.Resolve(id, At, Bottom, default, 0);
                    else report.Resolve(id, b.Position, b.Y, default, 0);
                }
                for (DoorId id = 0; id < DoorId.Count; id++)
                    report.Resolve(id, frame[id].Lift, 0);
            }
        }

        // Change only the release height at one address. A single flat
        // floor cannot give a correct drop and regrip on both journeys.
        static void CheckFruitSupport(SurveyedIsland island, IIsland other, Point target, Point forward, float? deck = null)
        {
            float yaw = MathF.Atan2(forward.X, forward.Z);
            Point start = target - Point.Forward(yaw) * Mechanics.FruitDrop;
            target = start + Point.Forward(yaw) * Mechanics.FruitDrop;
            float bank = island.Sample(target).Y;
            if (deck.HasValue) Drop(deck.Value, false);
            else if (island.Relief.Cut(target, out var cave))
            {
                bool roof = cave.Along(target) >= 0 && bank > cave.Roof(target);
                Drop(cave.FloorAt(target, bank, Mechanics.FruitRadius), roof);
                if (roof) Drop(bank, false);
            }
            else if (island.Relief.OnTimber(target, out float top) && top > bank)
            {
                Drop(top, true);
                if (!island.Relief.TimberBlocks(target, bank, target, bank, Mechanics.FruitRadius, Mechanics.FruitHeight))
                    Drop(bank, false);
            }
            else
            {
                foreach (var slab in island.Relief.Masonry)
                {
                    if (slab.Kind != Feature.Bridge || !slab.Contains(target)) continue;
                    Drop(slab.Top, true);
                    if (bank + Mechanics.FruitHeight < slab.Bottom) Drop(bank, false, slab);
                    return;
                }
                throw new InvalidOperationException("Missing raised support at " + target);
            }

            void Drop(float surface, bool alternate, HistoricalSlab? span = null)
            {
                var input = new CargoResult();
                using var voyage = new Expedition(island, other, input, new BenchVillage());
                voyage.Join(0);
                input.Footing = new Body(island.Works.Fruit, voyage.FruitBottom);
                Require(voyage.Step(ReadOnlySpan<Command>.Empty) && voyage.Hint(0).Action == UseAction.TakeFruit,
                        "missing provision");
                input.Footing = new Body(start, surface);
                Require(voyage.Step(new[] { new Command(1, default, yaw, 0, Verb.Use) }) &&
                        voyage[0].Items == 1 && voyage.CanDrop(0), $"cannot place fruit at {target}, y={surface:F3}");
                Require(voyage.Step(new[] { new Command(2, default, yaw, 0, Verb.Drop) }) &&
                        voyage.Fruit is Point at && at.Equals(target) && voyage.FruitBottom == surface &&
                        voyage[0].Items == 0, $"apple off support at {target}, y={surface:F3}");
                byte[] saved = voyage.Checkpoint();
                if (span is HistoricalSlab bridge && bridge.Top - surface < 2.05f)
                {
                    // Same plan position, same range, opposite side of the
                    // deck. A low bridge exposes a ray aimed above the fruit.
                    var above = new CargoResult { Footing = new Body(target, bridge.Top), Deck = bridge };
                    using var crossing = Expedition.Restore(saved, island, other, above, new BenchVillage());
                    Require(crossing.Step(ReadOnlySpan<Command>.Empty) &&
                            crossing.Hint(0).Action != UseAction.TakeFruit &&
                            crossing.Step(new[] { new Command(3, default, yaw, 0, Verb.Use) }) &&
                            crossing.Fruit.HasValue && crossing[0].Items == 0, "took fruit through a bridge");
                }
                using var back = Expedition.Restore(saved, island, other, input, new BenchVillage());
                Require(back.AlternateFruitBed == alternate && back.FruitBottom == surface &&
                        saved.AsSpan().SequenceEqual(back.Checkpoint()) && back.Hint(0).Action == UseAction.TakeFruit,
                        $"fruit recovery at {target}, alternate {back.AlternateFruitBed}/{alternate}, " +
                        $"bottom {back.FruitBottom:R}/{surface:R}, same bytes {saved.AsSpan().SequenceEqual(back.Checkpoint())}, " +
                        $"action {back.Hint(0).Action}");
                Require(back.Step(new[] { new Command(3, default, yaw, 0, Verb.Use) }) &&
                        back.Fruit == null && back[0].Items == 1, "lost a provision on the return");
                using var taken = Expedition.Restore(back.Checkpoint(), island, other,
                                               new CargoResult(), new BenchVillage());
                Require(!taken.AlternateFruitBed && taken.Fruit == null && taken[0].Items == 1,
                        $"fruit support or inventory changed after picking up the provision at {target}");
            }
        }

        static void CheckCaveRecovery(SurveyedIsland island)
        {
            var other = new MeasuredIsland(Rules.Successor(island.Seed), default, Supplier.Shop);
            if (island is ISettlement town)
                for (int i = 0; i < town.Homes.Count; i++)
                {
                    if (!Interior.TryGet(island, i, out var room)) continue;
                    CheckFruitSupport(island, other, room.Boards.Center, -room.Outward, room.Floor);
                    CheckFruitSupport(island, other, room.Threshold.Center, -room.Outward, room.Sill);
                    CheckFruitSupport(island, other, room.Bed, room.Headward, room.MatY);
                }
            foreach (var slab in island.Relief.Masonry)
                if (slab.Kind == Feature.Bridge && slab.Top > island.Sample(slab.Center).Y)
                    CheckFruitSupport(island, other, slab.Center, slab.Along);
            if (island.Relief.Caves.Count == 0 && island.Relief.Timber.Count == 0) return;
            foreach (var log in island.Relief.Timber)
                CheckFruitSupport(island, other, log.Center, log.Along);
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
                CheckFruitSupport(island, other, input.At, cave.Inward);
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
