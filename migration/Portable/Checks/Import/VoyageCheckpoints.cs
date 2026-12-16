using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Session;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Pull in the optional real voyage payloads from a local observer
        // capture. Verify the complete input set before mounting any one save.
        static void CheckVoyageImports(string capture)
        {
            var path = new DirectoryInfo(capture);
            Require(path.Exists && path.LinkTarget == null && path.Parent?.FullName == Path.GetFullPath(".local/reference"),
                    "expected a private voyage capture");
            using var voyage = JsonDocument.Parse(File.ReadAllBytes("migration/reference/voyage-v1.json"));
            var moments = voyage.RootElement.GetProperty("moments");
            Require(voyage.RootElement.GetProperty("base").GetString() == Base &&
                    moments.EnumerateObject().Count() == 27, "voyage history identity");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var samples = new Dictionary<string, byte[]>();
            foreach (var moment in moments.EnumerateObject().OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                string name = moment.Name;
                Require(name.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'z' or '-'), "bad moment name");
                var file = new FileInfo(Path.Combine(path.FullName, name + ".bin"));
                Require(file.Exists && file.LinkTarget == null && file.Length > 0 && file.Length <= Rules.SaveLimit,
                        "missing voyage checkpoint " + name);
                var bytes = new byte[file.Length];
                using var input = file.OpenRead();
                input.ReadExactly(bytes);
                Require(input.ReadByte() == -1, "changing voyage capture");
                hash.AppendData(Encoding.ASCII.GetBytes(name + "\0"));
                var size = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(size, bytes.Length);
                hash.AppendData(size);
                hash.AppendData(SHA256.HashData(bytes));
                samples.Add(name, bytes);
            }
            Require(Convert.ToHexStringLower(hash.GetHashAndReset()) ==
                    "d7da107ef13eae1d4e9e7690b8f2262781321bee3c74dc65fb3275e950120265",
                    "changed voyage checkpoint set");
            RoomChart room = null;
            WithPrivateRoot(root => room = InstalledPair(root, 7));
            var source = new FixtureCharts();
            var target = new CheckpointImport(room, Convert.ToHexStringLower(room.Digest.Span),
                source.Bind(7).Sha256, () => new SurveyContacts());
            var failures = new List<Exception>();
            foreach (var entry in samples)
            {
                string name = entry.Key;
                byte[] bytes = entry.Value;
                var moment = moments.GetProperty(name);
                try
                {
                    var state = CheckpointConverter.Decode(bytes, source.Bind).Transfer;
                    string sha = Sha(bytes);
                    bool paid = moment.GetProperty("won").GetBoolean();
                    uint count = moment.GetProperty("hold").GetUInt32();
                    var awards = new AwardLedger(sha, moment.GetProperty("run").GetUInt32(),
                        paid ? (byte)1 : (byte)0, new uint[] { count, 0, 0, 0 });
                    byte[] current = target.ConvertState(bytes, sha, source.Bind, awards: awards);
                    var life = new VillageLife();
                    using var game = target.Open(current, life);
                    CheckImportedState(state, game, name, awards);
                    CheckImportedVillage(state, life.Village, name);
                    var gate = moment.GetProperty("lock");
                    var drive = game[DoorId.Lock];
                    Require(game.Tick == moment.GetProperty("tick").GetUInt64() &&
                            game[0].Ack == moment.GetProperty("ack").GetUInt64() &&
                            game.Island.Seed == Rules.ParseSeed(moment.GetProperty("seed").GetString()) &&
                            game.PaidMask == awards.PaidMask && game.Won == paid && game.Hold.Count == count &&
                            drive.Load == gate.GetProperty("load").GetSingle() &&
                            game.Caught == gate.GetProperty("caught").GetBoolean() &&
                            MathF.Abs(drive.Lift - gate.GetProperty("lift").GetSingle()) < 0.00001f, "recorded lock or manifest");
                    if (name.EndsWith("-lifting", StringComparison.Ordinal) || name.EndsWith("-caught", StringComparison.Ordinal))
                    {
                        var joint = state.Mechanisms.Constraints.Single(c => c.Role == "shutter");
                        Require(drive.Speed == joint.Speed && drive.Stop == joint.Stop.Minimum &&
                            game[BodyId.Seat0].On(Simulation.Support.Pan), "moving catch state");
                    }
                    if (name.EndsWith("-offline", StringComparison.Ordinal))
                    {
                        Require(!game[0].Online && game[0].Occupied && !game.Step(ReadOnlySpan<Command>.Empty),
                                "advanced empty expedition");
                        var before = game[0];
                        game.Join(0);
                        Require(game[0].Position.Equals(before.Position) && game[0].Ack == before.Ack &&
                                game[0].Trophies == before.Trophies && game.Events.IsEmpty, "rejoin changed owner");
                    }
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine(name + " failed: " + e.Message);
                    failures.Add(new InvalidDataException(name, e));
                }
            }
            if (failures.Count != 0) throw new AggregateException("Voyage import failures", failures);
            Console.WriteLine($"Restored all {samples.Count} original checkpoints across two landfalls. " +
                              "Verified moving catches, reservations, clocks, cargo, display and payment state.");
        }
    }
}
