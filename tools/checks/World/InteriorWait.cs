using System;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Fork the actual first departure at the elbow of the loaded
        // walk. The second crew member stays on the sill for five seconds.
        // Reopen that delay, remove the obstruction and follow both runs.
        internal static void BlockDoor(IIsland island)
        {
            var ordinary = new Village(island);
            if (ordinary.Residents.Length == 0) return;
            if (island is ISettlement town)
                foreach (var resident in ordinary.Residents) CheckRestObservation(town, resident);
            var crew = new[] { LifeWitness(island, island.Port.Harbor.Seat(0)) };
            int id = -1;
            do
            {
                LifeTick(island, ordinary, crew);
                foreach (var r in ordinary.Residents)
                    if (r.Errand == Errand.Leave && r.Position.Distance(r.Home.Turn) < .069f)
                    {
                        id = r.Id;
                        break;
                    }
            } while (id < 0 && ordinary.Tick < 45 * Rules.Hz);
            Require(id >= 0, $"No resident reached the turn on {island.Seed}");
            var home = ordinary.Residents[id].Home;
            var waiting = Reload(island, ordinary);
            var visitor = LifeWitness(island, home.Door);
            visitor.Y = home.Sill;
            var blocked = new[] { crew[0], visitor };
            int start = (int)ordinary.Tick, first = 0, second = 0;
            float clearance = float.PositiveInfinity, aside = 0;
            Village replay = null;
            for (int i = 1; i <= Rules.Hz * 15; ++i)
            {
                bool hold = i <= 5 * Rules.Hz;
                var witness = hold ? blocked : crew;
                LifeTick(island, ordinary, crew);
                LifeTick(island, waiting, witness);
                if (replay != null)
                {
                    LifeTick(island, replay, witness);
                    SameLifeEvents(waiting, replay);
                }
                else if (i == Rules.Hz * 4) replay = Reload(island, waiting);
                var a = ordinary.Residents[id];
                var b = waiting.Residents[id];
                if (first == 0 && !home.Inside(a.Position)) first = i;
                if (second == 0 && !home.Inside(b.Position)) second = i;
                if (hold)
                {
                    clearance = MathF.Min(clearance, b.Position.Distance(home.Door));
                    aside = MathF.Max(aside, MathF.Abs((b.Position - home.Door).Dot(home.Outward.Right)));
                }
                if (second > 0 && b.Position.Distance(home.Approach) < .05f) break;
            }
            Require(first > 0 && second > first && second > Rules.Hz * 5 && clearance > .56f &&
                    waiting.Residents[id].Position.Distance(home.Approach) < .05f && replay != null &&
                    waiting.Save().AsSpan().SequenceEqual(replay.Save()),
                    $"Door replay {island.Seed} resident {id}, departed {first}/{second}, " +
                    $"gap {clearance} final {waiting.Residents[id].Position.Distance(home.Approach)}");
            if (Interior.TryGet(island, id, out var room) && room.HalfWidth >= 4.5f)
                Require(aside > .75f, $"No passing room at {home.Door}, resident {id} on {island.Seed}");
            Console.WriteLine($"Door replay {island.Seed} resident {id} at {start}, " +
                              $"departure {first}/{second} ticks, {clearance:F3} m gap, {aside:F3} m aside");
        }
    }
}
