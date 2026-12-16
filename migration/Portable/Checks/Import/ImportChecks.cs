using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Checks.Journey;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Persistence;
using Labyrinth.Session;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        public static void ImportChecks(string[] args)
        {
            if (args.Length == 3 && args[1] == "--seeded")
            {
                CheckSeededProfile(Rules.ParseSeed(args[2]));
                return;
            }
            if (args.Length == 2 && args[1] == "--resident")
            {
                CheckResidentPickup();
                return;
            }
            if (args.Length == 3 && args[1] == "--voyage")
            {
                CheckVoyageImports(args[2]);
                return;
            }
            Require(args.Length == 1 || args.Length == 2 && args[1] == "--v7-survey", "unexpected import options");
            using var doc = JsonDocument.Parse(File.ReadAllBytes(History));
            var index = doc.RootElement;
            Require(index.GetProperty("schema").GetInt32() == 1 && index.GetProperty("base").GetString() == Base,
                    "checkpoint provenance");
            string directory = ExtractHistory();
            try { WithPrivateRoot(root => CheckImportedHistory(index.GetProperty("cases"), directory, root, args.Length == 2)); }
            finally { Directory.Delete(directory, recursive: true); }
        }

        static void CheckImportedHistory(JsonElement cases, string source, string root, bool survey)
        {
            var chart = new FixtureCharts();
            var targets = new Dictionary<ulong, CheckpointImport>();
            var failures = new List<Exception>();
            int passed = 0, refused = 0;
            foreach (var test in cases.EnumerateObject())
            {
                string name = test.Name;
                string path = Path.Combine(source, name + ".bin");
                byte[] bytes = File.ReadAllBytes(path);
                string expected = test.Value.GetProperty("sha256").GetString();
                Require(Sha(bytes) == expected && bytes.Length == test.Value.GetProperty("bytes").GetInt32(),
                        "damaged fixture " + name);
                var saved = CheckpointConverter.Decode(bytes, chart.Bind).Transfer;
                if (name == "historical" && survey) CheckV7Survey(saved);
                if (!targets.TryGetValue(saved.Seed, out var target))
                {
                    var room = InstalledPair(root, saved.Seed);
                    string digest = Convert.ToHexStringLower(room.Digest.Span);
                    if (saved.Seed == 7) CheckCatalogueMembership(room);
                    target = new CheckpointImport(room, digest, chart.Bind(saved.Seed).Sha256, () => new SurveyContacts());
                    targets.Add(saved.Seed, target);
                }
                string blocker = name switch
                {
                    "historical" => "incompatible landfall or perimeter drives",
                    "synthetic-07" => "prior seal has no physical display ledger",
                    _ => null
                };
                try
                {
                    byte[] converted = null;
                    WithPrivateRoot(stage => {
                        var original = blocker == null ? null : PreserveV7(stage, name, bytes, expected);
                        try
                        {
                            CurrentReceipt receipt = target.Stage(bytes, expected, chart.Bind, stage,
                                state => Require(state.Run == saved.Run && state.Seed == saved.Seed, "source binding"));
                            converted = target.Read(stage, receipt);
                            Require(Sha(converted) == receipt.Sha256 && receipt.RoomSha256 == target.RoomSha256,
                                    "current receipt " + name);
                        }
                        catch (InvalidDataException) when (blocker != null)
                        {
                            Require(!Directory.Exists(Path.Combine(stage, CheckpointConverter.CurrentDirectory)),
                                    "published blocked save " + name);
                            var sourceReceipt = CheckpointConverter.Stage(bytes, expected, chart.Bind, stage, _ => { });
                            var retained = CheckpointConverter.Reopen(stage, sourceReceipt);
                            Require(CheckpointConverter.Encode(retained).AsSpan().SequenceEqual(CheckpointConverter.Encode(saved)),
                                    "changed recovery record " + name);
                            CheckV7Recovery(stage, original, sourceReceipt, retained, chart, target, bytes, name);
                            throw;
                        }
                    });
                    Require(blocker == null, "unexpectedly accepted " + name);
                    var life = new VillageLife();
                    using var game = target.Open(converted, life);
                    CheckImportedState(saved, game, name);
                    CheckImportedVillage(saved, life.Village, name);
                    if (name == "banked") CheckDurableState(target, bytes, expected, chart, converted, saved);
                    if (name is "synthetic-13" or "passenger")
                        CheckImportControls(cases, name, bytes, chart, target, game);
                    if (name is "stowing" or "banked" or "paid-12" or "passenger")
                        ContinueImport(target, game, converted, name);
                    passed++;
                }
                catch (InvalidDataException e) when (blocker != null &&
                    e.Message == "Checkpoint import refused: " + blocker)
                {
                    Console.WriteLine(name + " retained for recovery: " + blocker);
                    refused++;
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine(name + " failed: " + e.Message);
                    failures.Add(new InvalidDataException(name, e));
                }
                Require(Sha(File.ReadAllBytes(path)) == expected, "changed original " + name);
            }
            if (failures.Count != 0) throw new AggregateException("Unexpected checkpoint failures", failures);
            Require(passed == 18 && refused == 2, "unexpected import coverage");
            CheckThirdLandfall(chart, root);
            Console.WriteLine($"{passed} production restores, {refused} explicit recovery holds. Portable survey contacts only.");
        }

        static RoomChart InstalledPair(string root, ulong seed)
        {
            string pin = File.ReadAllText("migration/catalogue/islands.sha256").Trim();
            byte[] bytes = File.ReadAllBytes(Path.Combine("content", "islands", pin, "islands.index"));
            Require(Sha(bytes) == pin, "unexpected island collection");
            var index = IslandIndex.Read(bytes);
            File.WriteAllBytes(Path.Combine(root, "islands.index"), bytes);
            foreach (ulong id in new[] { seed, index.Next(seed, 0) })
                File.WriteAllBytes(Path.Combine(root, id + ".island"), IslandArchive.Write(LegacyIsland.Study(id)));
            return RoomCharts.Installed(root, seed, pin);
        }

        static void CheckImportedState(CheckpointTransfer old, Expedition game, string name, AwardLedger awards = null)
        {
            Require(game.Island.Seed == old.Seed && game.Tick == old.Tick && game.Clock == old.Clock &&
                    game.Run == old.Run && game.Won == old.Cargo.Won && game.Grip == old.Cargo.Grip &&
                    game.Found == old.Cargo.Found && game.Hold.Count == old.Hold.Count &&
                    game.Wipe == old.District.Wipe && game.Lid == old.Crossing.Lid && game.Stock == old.Crossing.Stores &&
                    game.Latched == old.District.Latched && game.Feeding == old.District.Feeding &&
                    game.Scared == old.District.Scared && game.Carrier == (old.Cargo.Owner is byte c ? c : -1) &&
                    game.Holder == (old.District.BarrelHolder is byte b ? b : -1) &&
                    (old.Reconstruction.RebindSites || game.Phase == old.Crossing.Phase) && game.Events.IsEmpty,
                    "expedition " + name);
            for (int i = 0; i < old.Hold.Recent.Length; i++)
                Require(game.Hold[i] == old.Hold.Recent[i], "trophy " + name);
            foreach (var seat in old.Crew)
            {
                Sailor person = game[seat.Id];
                int items = 0;
                for (int j = 0; j < seat.Slots.Length; j++) if (seat.Slots[j]) items |= 1 << j;
                Require(person.Occupied == seat.Participated && person.Online == seat.Online &&
                    person.Ack == seat.Ack && person.Life == seat.Fate &&
                    person.Trophies == (awards?.Trophies[seat.Id] ?? (seat.Trophy ? 1u : 0u)) &&
                    person.Items == items && person.Selected == seat.Selected && person.Voice == seat.Voice &&
                    person.Position.X == seat.Actor.Position.X && person.Position.Z == seat.Actor.Position.Z &&
                    person.Y == seat.Actor.Y && person.Yaw == seat.Actor.Yaw && person.Pitch == seat.Pitch &&
                    person.Purse == seat.Purse && person.Provisions == seat.Provisions && person.WorkTicks == seat.Spent &&
                    game.Seat(seat.Id).BleedTicks == seat.Bleed, "seat " + seat.Id + " of " + name);
            }
            if (!old.Reconstruction.InitializePrize)
            {
                var body = old.Mechanisms.Bodies.Single(b => b.Role == "tideglass");
                var item = game[BodyId.Tideglass];
                var pose = body.Pose.Position;
                var velocity = body.Velocity.Linear;
                Require(item.Position.Equals(new Point(pose.X, pose.Z)) && item.Y == pose.Y - Harbor.CargoHalfHeight &&
                        item.Velocity.Equals(new Point(velocity.X, velocity.Z)) && item.Vertical == velocity.Y &&
                        (!game.Won || item.On(Simulation.Support.Cradle)), "moved cargo " + name);
            }
            if (name == "passenger") Require(!game[1].Online && game[1].Occupied && game[1].Ack == 169 &&
                game[BodyId.Seat1].On(Simulation.Support.Boat), "disconnected passenger reservation");
            if (name == "stowing") Require(game.HeldBy(0) && game.PaidMask == 0 && game.Hold.Count == 0 &&
                game[BodyId.Tideglass].Velocity.Length > 0, "unpaid moving cargo");
            if (name is "banked" or "paid-12") Require(game.PaidMask == 1 && game.Phase == 0 &&
                game[BodyId.Tideglass].On(Simulation.Support.Cradle) && game.Hold.Count == 1, "secured award");
        }
    }
}
