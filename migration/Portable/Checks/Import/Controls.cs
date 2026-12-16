using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Import;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Change one input to the same synthetic record. These controls test
        // ownership and rejection only. They are not gameplay route evidence.
        static void CheckImportControls(JsonElement cases, string name, byte[] original, FixtureCharts chart,
                                        CheckpointImport target, Expedition unmodified)
        {
            int At(string field) => Start(cases, name, field);
            Expedition Read(byte[] raw) => target.Open(target.ConvertState(raw, Sha(raw), chart.Bind));
            const int actor = 18, seat = actor + 1 + 4 + 8 + 4 + 3 + 4;
            int first = At("view") + 12;
            if (name == "passenger")
            {
                var water = original.ToArray();
                BinaryPrimitives.WriteSingleLittleEndian(water.AsSpan(first + seat + 8), Harbor.Sea - 0.7f);
                using var swimmer = Read(water);
                Point swimmerStart = swimmer[1].Position;
                Require(!swimmer[BodyId.Seat1].On(Support.Boat) && swimmer[BodyId.Seat0].On(Support.Boat) &&
                        swimmer.Phase == unmodified.Phase, "submerged berth reservation");
                Require(swimmer.Step(ReadOnlySpan<Command>.Empty) && swimmer[1].Position.Equals(swimmerStart),
                        "submerged reservation drift");
                return;
            }

            var bought = original.ToArray();
            int crossing = At("crossing");
            bought[crossing + 3]--;
            bought[crossing + 4] = 94;
            bought[crossing + 8] = 2;
            bought[At("spent")] = 21;
            using var customer = Read(bought);
            Require(customer.Stock + 1 == unmodified.Stock && customer[0].Provisions == 94 &&
                    customer[0].Purse == 2 && customer[0].WorkTicks == 21 &&
                    customer[1].Purse == unmodified[1].Purse && customer.Tick == unmodified.Tick,
                    "changed provision ownership");

            var injury = original.ToArray();
            injury[first + actor + 1] = (byte)Condition.Down;
            BinaryPrimitives.WriteUInt16LittleEndian(injury.AsSpan(At("crop_fear_bleed") + 4), 27);
            using var injured = Read(injury);
            Require(injured.Seat(0).BleedTicks == 27 && injured[0].Life == Condition.Down &&
                    injured[0].Position.Equals(unmodified[0].Position) && injured.Stock == unmodified.Stock &&
                    injured[0].Ack == unmodified[0].Ack && injured[1].Life == unmodified[1].Life,
                    "changed rescue state");
            injury[first + actor + 1] = (byte)Condition.Awake;
            Reject(() => Read(injury), "bleeding awake sailor");

            var carrying = original.ToArray();
            int slot = first + actor + 1 + 4 + 8 + 2;
            carrying[slot] = 1;
            Reject(() => Read(carrying), "duplicated fruit in world and pack");
            int fruit = first + 4 * seat + 9 + actor + 1;
            carrying[fruit] = 0;
            carrying = carrying[..(fruit + 1)].Concat(carrying[(fruit + 9)..]).ToArray();
            using var packed = Read(carrying);
            Require(packed.Fruit == null && packed[0].Items == 4 && unmodified.Fruit.HasValue &&
                    packed.Hold.Count == unmodified.Hold.Count && packed.Tick == unmodified.Tick,
                    "changed inventory ownership");
        }
    }
}
