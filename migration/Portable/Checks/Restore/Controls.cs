using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using static Labyrinth.Migration.Checkpoints.CheckpointConverter;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Only the test editor uses measured boundaries. Production has no
        // sample names, hashes, fixture ranges or reference dependency.
        private static int Start(JsonElement cases, string sample, string field) =>
            cases.GetProperty(sample).GetProperty("ranges").GetProperty(field)[0].GetInt32();

        private static void ChangedInputs(JsonElement cases, Dictionary<string, byte[]> samples, FixtureCharts charts)
        {
            CheckpointTransfer Read(byte[] bytes) => Decode(bytes, charts.Bind).Transfer;
            byte[] victory = samples["synthetic-05"].ToArray();
            victory[Start(cases, "synthetic-05", "crop_fear_bleed") - 8] = 1;
            var completed = Read(victory);
            byte[] seal = samples["synthetic-07"].ToArray();
            seal[Start(cases, "synthetic-07", "won")] = 0;
            var unlocked = Read(seal);
            Require(completed.Reconstruction is { FormerVictory: true, FormerSeal: null } &&
                    unlocked.Reconstruction is { FormerVictory: false, FormerSeal: true } &&
                    !completed.Cargo.Won && !unlocked.Cargo.Found && completed.Hold.Count == 0 &&
                    unlocked.Hold.Count == 0, "victory, seal and prize ownership");
            foreach (string name in new[] { "synthetic-11", "synthetic-12" })
            {
                byte[] changed = samples[name].ToArray();
                foreach (ulong draw in new ulong[] { 0, 32, 1, 33, 16662648413935325156UL })
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(changed.AsSpan(Start(cases, name, "layout")), draw);
                    var transfer = Read(changed);
                    Require(transfer.Seed == (name == "synthetic-11" ? draw % 32 : draw),
                        "catalogue boundary");
                }
            }
            // Move the saved inlet and one local resident together. Their
            // offset from the market and the weather phase must be invariant.
            const string inlet = "synthetic-11";
            var shifted = samples[inlet].ToArray();
            var coast = Read(shifted);
            BinaryPrimitives.WriteSingleLittleEndian(shifted.AsSpan(Start(cases, inlet, "rules") - 28),
                coast.Layout.Refuge.X + 2);
            BinaryPrimitives.WriteSingleLittleEndian(shifted.AsSpan(Start(cases, inlet, "village") + 1),
                coast.Village.Residents[0].Body.Position.X + 2);
            var moved = Read(shifted);
            Require(moved.Reconstruction.TownShift.X == coast.Reconstruction.TownShift.X - 2 &&
                    Site(moved, "resident/0") == Site(coast, "resident/0") && moved.Weather == coast.Weather,
                    "double town displacement");
            const string source = "synthetic-13";
            int At(string field) => Start(cases, source, field);
            byte[] original = samples[source];
            var baseline = Read(original);
            var changedClock = original.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(changedClock.AsSpan(At("crop_fear_bleed") - 6), 19);
            var next = Read(changedClock);
            Require(next.Run == 19 && next.Weather != baseline.Weather && next.Seed == baseline.Seed &&
                    next.Clock == baseline.Clock && next.Tick == baseline.Tick && next.District == baseline.District,
                    "new almanac disturbed the district");

            const int actor = 18, player = actor + 1 + 4 + 8 + 4 + 3 + 4;
            int lead = At("view") + 12, barrelHolder = lead + 4 * player + 9 + actor;
            var carrying = original.ToArray();
            carrying[lead + actor + 1 + 4 + 8 + 2] = 1; // inventory slot 2
            carrying[barrelHolder + 1] = 0;
            carrying = carrying[..(barrelHolder + 2)].Concat(carrying[(barrelHolder + 10)..]).ToArray();
            var packed = Read(carrying);
            Require(packed.Crew[0].Slots[2] && packed.District.Fruit == null &&
                    packed.Flock.Birds[0] == baseline.Flock.Birds[0], "carried fruit changed bird history");

            var provisioned = original.ToArray();
            int crossing = At("crossing");
            provisioned[crossing + 3]--;
            provisioned[crossing + 4] = 94;
            provisioned[crossing + 8] = 2;
            provisioned[At("spent")] = 21;
            var buyer = Read(provisioned);
            Require(buyer.Crossing.Stores + 1 == baseline.Crossing.Stores &&
                    buyer.Crew[0] is { Provisions: 94, Purse: 2, Spent: 21 } &&
                    buyer.Crew[1].Purse == 5 && buyer.Weather == baseline.Weather, "trade ownership");

            byte[] injured = samples["historical"].ToArray();
            int first = Start(cases, "historical", "view") + 12;
            int clocks = Start(cases, "historical", "crop_fear_bleed");
            for (byte i = 0; i < Rules.Crew; ++i) injured[first + player * i + actor + 1] = i;
            injured[clocks + 6] = 27;
            injured[clocks + 2] = 41;
            var fates = Read(injured);
            Require(fates.Crew.Select(p => p.Fate).SequenceEqual(Enum.GetValues<Condition>()) &&
                    fates.Crew[1].Bleed == 27 && fates.District.FearTicks == 41 && !fates.District.Wipe,
                    "reserved fates and timers");

            var history = original.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(history.AsSpan(At("hold")), 9);
            ulong[] display = { 0, 32, 1, 33, ulong.MaxValue };
            for (int i = 0; i < display.Length; ++i)
                BinaryPrimitives.WriteUInt64LittleEndian(history.AsSpan(At("hold") + 4 + i * 8), display[i]);
            WithPrivateRoot(root =>
            {
                var receipt = Stage(history, Sha(history), charts.Bind, root, s => Require(s.Run == 0, "run"));
                var t = Reopen(root, receipt);
                Require(t.Hold.Count == 9 && t.Hold.Recent.SequenceEqual(display) && !t.Cargo.Won,
                    "full-width prior mounts");
            });

            var deserted = original.ToArray();
            for (int i = 0; i < 12; i++) deserted[At("village") + i * 28 + 17] = 0;
            var empty = Read(deserted[..At("stock")].Append((byte)0).Concat(deserted[At("spent")..]).ToArray());
            Require(empty.Herd == null && !empty.Reconstruction.InitializeHerd &&
                    empty.Village.Residents.All(r => !r.Body.Alive), "vacant village repopulated");

            var grip = samples["stowing"].ToArray();
            int owner = Start(cases, "stowing", "grip");
            grip[owner] = 1;
            Require(Read(grip).Cargo == new Cargo(Grip.Player, 0, true, false), "player grip");
            grip[owner] = 2;
            int resident = Start(cases, "stowing", "village") + 1;
            int sailor = Start(cases, "stowing", "view") + 12;
            grip.AsSpan(sailor, 12).CopyTo(grip.AsSpan(resident));
            var local = Read(grip);
            Require(local.Cargo == new Cargo(Grip.Resident, 0, true, false) &&
                    Site(local, "tideglass").Origin == Origin.Carrier && local.Hold.Count == 0, "resident grip");
            grip[owner + 4] = 12;
            Reject(() => Read(grip), "unknown resident");

            byte[] submerged = samples["passenger"].ToArray();
            int reserved = Start(cases, "passenger", "view") + 12 + player;
            BinaryPrimitives.WriteSingleLittleEndian(submerged.AsSpan(reserved + 8), Harbor.Sea - 0.7f);
            var swimmer = Read(submerged);
            Require(Site(swimmer, "seat/1").Origin == Origin.Water &&
                    Site(swimmer, "seat/0").Origin == Origin.Launch, "swimmer drifted with launch");

            var field = original.ToArray();
            int leg = At("village") + 12 * 28;
            field = field[..leg].Concat(new byte[] { 1, 1, 0, 0, 0, 3, 0 }).Concat(field[(leg + 1)..]).ToArray();
            var carrier = Read(field);
            Require(carrier.Village.Residents[0].Needs.Trip == new Trip(Errand.Out, 3, null) &&
                    Site(carrier, "resident/0").Origin == Origin.Field &&
                    Site(carrier, "resident/1").Origin == Origin.Market, "field carrier left the track");
        }

        private static void DamagedInputs(JsonElement cases, Dictionary<string, byte[]> samples, FixtureCharts charts)
        {
            const string modern = "synthetic-13";
            void Fail(byte[] bytes, string what) => Reject(() => Decode(bytes, charts.Bind), what);
            void Corrupt(string name, string field, int index, byte value)
            {
                byte[] bytes = samples[name].ToArray();
                bytes[Start(cases, name, field) + index] = value;
                Fail(bytes, $"{name} {field} {index}");
            }

            byte[] original = samples[modern];
            Fail(Array.Empty<byte>(), "empty input");
            Fail(new byte[Rules.SaveLimit + 1], "hosted limit");
            Reject(() => Decode(original, charts.Bind, original.Length - 1), "input allocation limit");
            Reject(() => Decode(original, charts.Bind, LocalLimit + 1), "unbounded local budget");
            Reject(() => Decode(original, _ => null), "unknown chart");
            Reject(() => Decode(original, seed => charts.Bind(seed) with { Seed = seed + 1 }), "misbound chart");
            Reject(() => Decode(original, seed => charts.Bind(seed) with { Signature = new string('0', 176) }),
                "changed geometry signature");
            Corrupt(modern, "revision", 0, 0);
            Corrupt(modern, "revision", 0, 14);
            Corrupt(modern, "revision", 0, 12);
            Corrupt(modern, "layout", 27, 255); // high word of blocks length
            Corrupt(modern, "physics", 7, 255); // high word of active body vector
            Corrupt(modern, "physics", -1, 255); // non-finite rule
            Corrupt(modern, "view", -1, 255); // generation of hunter handle
            Corrupt(modern, "view", 11, 255); // clock
            Corrupt(modern, "view", 12 + 19, 4); // fate
            Corrupt(modern, "view", 12 + 35, 4); // selected slot
            Corrupt(modern, "occupied", 0, 2);
            Corrupt(modern, "occupied", 0, 0);
            Corrupt(modern, "village", 0, 8);
            Corrupt(modern, "village", 12 * 28, 2); // trip option
            Corrupt("synthetic-09", "village", 12 * 28, 21); // goal
            Corrupt(modern, "flock", 24, 5); // flying flag
            Corrupt(modern, "grip", 0, 5);
            Corrupt("stowing", "grip", 4, 1); // not a participant
            Corrupt("stowing", "grip", 4, 4);
            Corrupt("stowing", "won", 0, 1);
            Corrupt("banked", "won", 0, 0);
            Corrupt("banked", "hold", 4 + 4 * 8, 9); // last trophy
            Corrupt(modern, "crossing", 1, 3); // phase
            Corrupt(modern, "crossing", 2, 38);
            Corrupt(modern, "crossing", 2, 23); // plausible tick, inconsistent hinge
            Corrupt(modern, "crossing", 4, 121);
            Corrupt(modern, "crossing", 8, 6);
            Corrupt(modern, "stock", 0, 2);
            Corrupt(modern, "stock", 1 + 12, 8); // sheep posture
            Corrupt(modern, "spent", 0, 30);
            Corrupt(modern, "view", 12 + 4 * 42 + 7, 63); // clearance without lift
            Corrupt(modern, "rules", -67, 118); // displaced plate
            var pin = samples["banked"].ToArray();
            int stop = PhysicsTag(pin, 0x4849474801) - (6 * 12 + 6 * 28 + 5);
            Require(BinaryPrimitives.ReadSingleLittleEndian(pin.AsSpan(stop)) == 4, "shutter stop test");
            BinaryPrimitives.WriteSingleLittleEndian(pin.AsSpan(stop), 0);
            Fail(pin, "released shortcut without caught shutter");
            var speed = samples["stowing"].ToArray();
            int velocity = PhysicsTag(speed, 0x52454c4943) - (24 + 8 + 52 + 14 + 28 + 16 + 17 + 18);
            Require(BinaryPrimitives.ReadSingleLittleEndian(speed.AsSpan(velocity)) == 7.056482f, "cargo speed test");
            BinaryPrimitives.WriteSingleLittleEndian(speed.AsSpan(velocity), float.NaN);
            Fail(speed, "nonfinite cargo velocity");
            var archived = samples["outcrop"];
            foreach (int i in new[] { 8, 9, 10, 11, 12, 13, 14 }) Fail(archived[..i], "short terrain run");
            var rock = archived.ToArray();
            rock[8]++;
            Fail(rock, "different outcrop scale");
            rock[9] = 8;
            Fail(rock, "unknown rock form");
            rock = archived.ToArray();
            rock[13] = 255;
            Fail(rock, "oversize literal");
            rock = archived.ToArray();
            rock[10]--;
            Fail(rock, "rock outside shape slot");
            Reject(() => Decode(archived, seed => charts.Bind(seed) with { MatchesRock = r => false }),
                "unknown chart placement");
            byte[] full = samples["synthetic-04"], early = samples["early-04"];
            Require(full.AsSpan(0, early.Length).SequenceEqual(early), "v4 fixture boundary");
            foreach (int size in new[] { 1, 2, 24, 170, 349 })
                Fail(full[..(early.Length + size)], "partial v4 flock");
        }

        private static int PhysicsTag(byte[] bytes, ulong value)
        {
            byte[] tag = new byte[16];
            BinaryPrimitives.WriteUInt64LittleEndian(tag, value);
            int index = bytes.AsSpan().LastIndexOf(tag);
            Require(index >= 0, "missing test tag");
            return index;
        }
    }
}
