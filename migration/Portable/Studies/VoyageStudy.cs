using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    // Offline first-leg replay. The input recording drives the real room view,
    // including restorations. A recorded pose is a check, never a world edit.
    public static class VoyageStudy
    {
        static void Match(PlaySnapshot view, JsonElement expected)
        {
            var eye = expected.GetProperty("eye");
            var sailor = view.Crew[0];
            void Check(bool ok, string fact) =>
                Program.Require(ok, $"Trace diverges at tick {view.Tick}, {fact}");
            bool Same(float a, JsonElement p, string name) => MathF.Abs(a - p.GetProperty(name).GetSingle()) < 0.0001f;
            Check(Same(sailor.Position.X, eye, "x") && Same(sailor.Position.Z, eye, "z") &&
                  Same(sailor.Y + 1.6f, eye, "y") && Same(sailor.Yaw, eye, "yaw") &&
                  Same(sailor.Pitch, eye, "pitch"), "eye");
            Check(view.Phase == expected.GetProperty("phase").GetInt32() &&
                  view.Clock == expected.GetProperty("clock").GetInt32(), "time and boat");
            Check(view.LidTicks == expected.GetProperty("lid").GetInt32() &&
                  Same(view.Entrance, expected, "entrance") && Same(view.Gate, expected, "gate") &&
                  Same(view.Shortcut, expected, "shortcut") && Same(view.Sluice, expected, "sluice"), "mechanisms");
            Check(view.Grip.ToString() == expected.GetProperty("grip").GetString() &&
                  view.Holder == expected.GetProperty("carrier").GetInt32() &&
                  view.Won == expected.GetProperty("won").GetBoolean(), "cargo grip or award");
            if (view.Cargo.Visible)
            {
                var cargo = expected.GetProperty("cargo");
                Check(Same(view.Cargo.At.X, cargo, "x") && Same(view.Cargo.At.Z, cargo, "z") &&
                      Same(view.Cargo.Bottom, cargo, "y") && Same(view.Cargo.Yaw, cargo, "yaw"),
                    $"cargo pose {view.Cargo.At} bottom {view.Cargo.Bottom} yaw {view.Cargo.Yaw}, expected {cargo}");
            }
        }

        public static void Write(string directory, string chartPath, string tracePath)
        {
            byte[] recording = File.ReadAllBytes(tracePath);
            using var document = JsonDocument.Parse(recording);
            var trace = document.RootElement;
            var seed = Rules.ParseSeed(trace.GetProperty("seed").GetString());
            byte[] bytes = File.ReadAllBytes(chartPath);
            byte[] digest = SHA256.HashData(bytes);
            string hash = Convert.ToHexStringLower(digest);
            Program.Require(trace.GetProperty("schema").GetInt32() == 1 &&
                trace.GetProperty("hz").GetInt32() == Rules.Hz && trace.GetProperty("eyeHeight").GetSingle() == 1.6f &&
                trace.GetProperty("contacts").GetString() == "portable" && trace.GetProperty("complete").GetBoolean() &&
                trace.GetProperty("chartSha256").GetString() == hash, "Need a complete matching portable journey");
            var charts = RoomCharts.Read(seed, bytes);
            var harbor = new Harbor(charts.First.Port.Landing);
            Program.Require(charts.Second.Seed == Rules.ParseSeed(trace.GetProperty("successor").GetString()),
                "Journey successor changed");
            string At(string path) => Path.Combine(directory, path);
            Directory.CreateDirectory(directory);
            string receipt = At("voyage.json");
            Program.Require(!File.Exists(receipt), "Choose a fresh voyage study directory");
            var parts = new VoyageFittings(charts.First, At("fittings.mesh"));
            int length = 0;
            foreach (var f in trace.GetProperty("frames").EnumerateArray())
            {
                if (f.GetProperty("run").GetUInt32() != 0) break;
                if (f.GetProperty("op").GetString() == "step") length++;
            }
            Program.Require(length > 0 && length < 3 * Rules.Day, "Invalid first voyage duration");
            var mix = new VoyageMix(charts.First, length);
            int ticks = 0, reloads = 0;
            var offers = new PlayOffer[Rules.Crew][];
            var inputs = new Command[Rules.Crew];
            VoyageGame Load(byte[] save) => new VoyageGame(charts, digest, save, life => new SurveyContacts());
            var game = Load(null);
            bool banked = false;
            try
            {
                using var output = File.Create(At("poses.json"));
                using var poses = new Utf8JsonWriter(output);
                using var stream = new BinaryWriter(File.Create(At("fittings.bin")));
                poses.WriteStartArray();
                foreach (var frame in trace.GetProperty("frames").EnumerateArray())
                {
                    if (frame.GetProperty("run").GetUInt32() != 0) break;
                    var op = frame.GetProperty("op").GetString();
                    int seat = frame.GetProperty("seat").GetInt32();
                    switch (op)
                    {
                        case "join": game.Join(seat); break;
                        case "leave": game.Leave(seat); break;
                        case "reload":
                            byte[] checkpoint = game.Checkpoint();
                            game.Dispose();
                            game = Load(checkpoint);
                            Program.Require(game.Checkpoint().AsSpan().SequenceEqual(checkpoint), "Study reload changed state");
                            reloads++;
                            break;
                        case "step":
                            Array.Clear(inputs);
                            foreach (var command in frame.GetProperty("commands").EnumerateArray())
                            {
                                int id = command.GetProperty("seat").GetInt32();
                                Program.Require(inputs[id].Sequence == 0, "Repeated crew command");
                                inputs[id] = Program.ReadCommand(command);
                            }
                            game.Step(inputs);
                            break;
                        default: throw new InvalidDataException("Unknown journey operation");
                    }
                    Program.Require(game.Run == 0 && game.Tick == frame.GetProperty("tick").GetUInt64() &&
                        seed == Rules.ParseSeed(frame.GetProperty("seed").GetString()), "Journey tick or island drifted");
                    if (op != "step") continue;
                    var message = new RoomFrame(game.Tick, game.Player(0).Ack, game.Run, game.Snapshot());
                    var view = SnapshotCodec.Read(message, charts, offers);
                    Match(view, frame);
                    var eye = view.Crew[0];
                    Point boat = harbor.Boat(view.Phase);
                    Program.Require(game.Tick == (ulong)++ticks, "Expected consecutive step observations");
                    JsonSerializer.Serialize(poses, new
                    {
                        tick = game.Tick, x = eye.Position.X, y = eye.Y + 1.6f, z = eye.Position.Z,
                        yaw = eye.Yaw, pitch = eye.Pitch, boat_x = boat.X, boat_z = boat.Z,
                        stage = frame.GetProperty("stage").GetString(), grip = view.Grip.ToString(),
                        gate = view.Gate, shortcut = view.Shortcut, sluice = view.Sluice,
                        lid = view.LidTicks, visible = view.Cargo.Visible, won = view.Won
                    });
                    parts.Record(stream, view);
                    mix.Record(view);
                    banked = view.Won;
                }
                poses.WriteEndArray();
                Program.Require(ticks > 0 && banked, "Expected the first voyage through securing aboard");
            }
            finally { game.Dispose(); }
            mix.Finish(At("voyage.wav"), At("contacts.json"));
            MeshExport.Write(charts.First, At("district.mesh"));
            string Sum(string file) => CrossingStudy.Digest(At(file));
            File.WriteAllBytes(receipt, JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1, seed = trace.GetProperty("seed").GetString(), ticks, reloads, hz = Rules.Hz,
                chart_sha256 = hash, trace_sha256 = Convert.ToHexStringLower(SHA256.HashData(recording)),
                audio_sha256 = Sum("voyage.wav"), contacts_sha256 = Sum("contacts.json"),
                mesh_sha256 = Sum("district.mesh"), wheel_sha256 = Sum("district.wheel.json"),
                route_sha256 = Sum("poses.json"), fittings_sha256 = Sum("fittings.mesh"),
                motion_sha256 = Sum("fittings.bin")
            }));
            Console.WriteLine($"Verified voyage {seed} on {hash}, {ticks} snapshots, {reloads} reloads and secured cargo");
        }
    }
}
