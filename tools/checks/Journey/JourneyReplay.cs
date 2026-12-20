using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks.Journey
{
    // Reopen the original chart in a new authority. No route search, steering,
    // position correction or clock changes are allowed during playback.
    internal static class JourneyReplay
    {
        internal static Expedition Open(Chart chart, byte[] hash, byte[] saved = null) => saved == null
            ? new Expedition(chart.First, chart.Second, new SurveyContacts(), new VillageLife(), chartDigest: hash)
            : Expedition.Restore(saved, chart.First, chart.Second, new SurveyContacts(), new VillageLife(),
                                 chartDigest: hash);

        internal static void Check(Chart chart, string trace, string actions, Func<JsonElement, Command> read)
        {
            byte[] bytes = chart.Encode();
            byte[] hash = SHA256.HashData(bytes);
            var mounted = Surveyor.Read(bytes, chart.First.Seed);
            using var file = File.OpenRead(trace);
            using var document = JsonDocument.Parse(file);
            var root = document.RootElement;
            Require(root.GetProperty("schema").GetInt32() == 1 && root.GetProperty("complete").GetBoolean() &&
                root.GetProperty("contacts").GetString() == "portable" &&
                root.GetProperty("hz").GetInt32() == Rules.Hz &&
                root.GetProperty("generator").GetUInt32() == Rules.Generator &&
                Rules.ParseSeed(root.GetProperty("seed").GetString()) == chart.First.Seed &&
                Rules.ParseSeed(root.GetProperty("successor").GetString()) == chart.Second.Seed &&
                Convert.FromHexString(root.GetProperty("chartSha256").GetString()).AsSpan().SequenceEqual(hash),
                "Wrong journey receipt");
            int steps = 0, draws = 0;
            bool passed = false;
            var inputs = new Command[2];
            var game = Open(mounted, hash);
            try
            {
                foreach (JsonElement frame in root.GetProperty("frames").EnumerateArray())
                {
                    int seat = frame.GetProperty("seat").GetInt32();
                    switch (frame.GetProperty("op").GetString())
                    {
                        case "join": game.Join(seat); break;
                        case "leave": game.Leave(seat); break;
                        case "reload":
                            byte[] saved = game.Checkpoint();
                            game.Dispose();
                            game = Open(mounted, hash, saved);
                            break;
                        case "step":
                            Array.Clear(inputs, 0, inputs.Length);
                            foreach (JsonElement row in frame.GetProperty("commands").EnumerateArray())
                            {
                                int i = row.GetProperty("seat").GetInt32();
                                Require(inputs[i].Sequence == 0, "Duplicate seat input");
                                inputs[i] = read(row);
                                Require(inputs[i].Valid && inputs[i].Sequence > 0, "Invalid recorded command");
                            }
                            int lid = game.Lid, from = game.Carrier;
                            int receiving = game.ReachingSeat, reachTicks = game.ReachTicks;
                            bool carried = game.Grip == Grip.Player;
                            bool found = game.Found;
                            Body cargoBefore = game[BodyId.Tideglass];
                            Body expected = carried && receiving >= 0 && reachTicks == Harbor.ReachDuration - 1
                                ? WithoutHandoff(mounted, hash, game, inputs) : cargoBefore;
                            Require(game.Step(inputs), "Replay stopped");
                            if (passed)
                            {
                                // The recipient is stationary during each pier transfer.
                                float speed = game[BodyId.Tideglass].Position.Distance(cargoBefore.Position) * Rules.Hz;
                                Require(game.HeldBy(from) && speed > 0 && speed < 1.21f, "unbounded or late handoff draw");
                                Console.WriteLine($"Island {game.Island.Seed} tick {game.Tick} first handoff draw {speed:F3} m/s");
                                draws++;
                            }
                            passed = carried && game.Grip == Grip.Player && game.Carrier != from;
                            if (passed || !found && game.Found)
                                Require(receiving == game.Carrier && reachTicks == Harbor.ReachDuration - 1 &&
                                        game.ReachingSeat == -1 && game.ReachTicks == 0 &&
                                        game[BodyId.Tideglass].Equals(expected),
                                        "missing approach or premature drive on contact");
                            if (lid < Harbor.Open && game.Lid == Harbor.Open)
                            {
                                // Replay the former attempt from the latch before
                                // walking closer. Leave the recorded inputs intact.
                                using var far = Open(mounted, hash, game.Checkpoint());
                                Sailor s = far[0];
                                var use = new Command(s.Ack + 1, default, s.Yaw, s.Pitch, Verb.Use, s.Selected);
                                Require(far.Hint(0).Action != UseAction.Lift && far.Step(new[] { use }) &&
                                        far[0].Ack == use.Sequence && !far.Found && far.ReachingSeat == -1 &&
                                        far.Grip == Grip.Free &&
                                        far[BodyId.Tideglass].Equals(game[BodyId.Tideglass]),
                                        "distant use offered or moved the load at the open coffer");
                            }
                            if (!found && game.Found) CheckPickup(game, cargoBefore);
                            steps++;
                            break;
                        default: throw new InvalidDataException("Unknown journey operation");
                    }
                    JsonElement eye = frame.GetProperty("eye");
                    Sailor p = game[0];
                    JsonElement cargo = frame.GetProperty("cargo");
                    Body body = game[BodyId.Tideglass];
                    if (body.Position.X != cargo.GetProperty("x").GetSingle() ||
                        body.Position.Z != cargo.GetProperty("z").GetSingle() ||
                        body.Y != cargo.GetProperty("y").GetSingle() || body.Yaw != cargo.GetProperty("yaw").GetSingle())
                        throw new InvalidDataException($"Cargo diverged at step {steps}, island {game.Island.Seed}, " +
                            $"tick {game.Tick}, observed {body.Position} at {body.Y:R} m");
                    if (game.Run != frame.GetProperty("run").GetUInt32() ||
                        game.Tick != frame.GetProperty("tick").GetUInt64() ||
                        game.Island.Seed != Rules.ParseSeed(frame.GetProperty("seed").GetString()) ||
                        game.Clock != frame.GetProperty("clock").GetInt32() ||
                        game.Phase != frame.GetProperty("phase").GetInt32() ||
                        game.Lid != frame.GetProperty("lid").GetInt32() ||
                        game.Won != frame.GetProperty("won").GetBoolean() ||
                        game.Found != frame.GetProperty("found").GetBoolean() ||
                        game.PaidMask != frame.GetProperty("paidMask").GetByte() ||
                        game.Carrier != frame.GetProperty("carrier").GetInt32() ||
                        game.Grip.ToString() != frame.GetProperty("grip").GetString() ||
                        p.Position.X != eye.GetProperty("x").GetSingle() || p.Position.Z != eye.GetProperty("z").GetSingle() ||
                        p.Y + 1.6f != eye.GetProperty("y").GetSingle() || p.Yaw != eye.GetProperty("yaw").GetSingle() ||
                        p.Pitch != eye.GetProperty("pitch").GetSingle())
                        throw new InvalidDataException($"Replay diverged at step {steps}, island {game.Island.Seed}");
                }
                Require(draws == 2 && !passed, "missing pier handoff");
                Require(steps == root.GetProperty("steps").GetInt32() &&
                    SHA256.HashData(game.Checkpoint()).AsSpan().SequenceEqual(
                        Convert.FromHexString(root.GetProperty("lastCheckpointSha256").GetString())),
                    "Final journey checkpoint changed on replay");
            }
            finally { game.Dispose(); }
            Console.WriteLine($"Replayed {steps} fixed steps with matching eyes, cargo, possession and checkpoint.");
            if (actions != null) CheckActions(mounted, hash, actions, steps);
        }

        // The old carrier can still be moving on the contact tick. Solve the
        // same tick with only the receiver declining. The whole vessel state
        // must match, including any residual motion of the original grip.
        static Body WithoutHandoff(Chart chart, byte[] hash, Expedition game, Command[] inputs)
        {
            using var held = Open(chart, hash, game.Checkpoint());
            int receiver = held.ReachingSeat;
            Sailor s = held[receiver];
            var other = (Command[])inputs.Clone();
            Command c = other[receiver];
            other[receiver] = c.Sequence > s.Ack
                ? new Command(c.Sequence, c.Walk, c.Yaw, c.Pitch, Verb.Drop, c.Slot, c.Loud)
                : new Command(s.Ack + 1, default, s.Yaw, s.Pitch, Verb.Drop, s.Selected, s.Voice);
            Require(held.Step(other) && held.ReachingSeat == -1 && held.HeldBy(game.Carrier) &&
                    held[receiver].Ack == other[receiver].Sequence, "declining a pass changed the old grip");
            return held[BodyId.Tideglass];
        }

        static void CheckPickup(Expedition game, Body rest)
        {
            Require(game.HeldBy(0) && rest.On(Support.Chest) && game[BodyId.Tideglass].Equals(rest),
                    "cargo moved on the grip transition");
            var reach = new CrewReach(0);
            Sailor who = game[0];
            Point facing = Point.Forward(who.Yaw);
            float Span(int side)
            {
                Point shoulder = reach.LowShoulder(who.Position, who.Y, facing, side, out float y);
                Point handle = rest.Position + Harbor.RailOffset(facing, side);
                float dy = rest.Y + Harbor.CargoHalfHeight - y;
                return MathF.Sqrt((handle - shoulder).Squared + dy * dy);
            }
            float left = Span(-1), right = Span(1);
            Require(MathF.Max(left, right) <= reach.ArmReach, "unreachable coffer grip");
            Console.WriteLine($"Island {game.Island.Seed} tick {game.Tick} lift at {who.Position.Distance(rest.Position):F4} m, " +
                $"feet {who.Y - game.Island.Sample(game.Island.Works.Chest).Y:F4} m above coffer floor, " +
                $"arms {left * 1000:F2}/{right * 1000:F2} mm of {reach.ArmReach * 1000:F2} mm");
        }

        // The launcher has no leave, join, restore or sequence columns. Replay
        // its sparse rows independently, with both seats continuously online.
        static void CheckActions(Chart chart, byte[] hash, string path, int steps)
        {
            using var game = Open(chart, hash);
            game.Join(0);
            game.Join(1);
            ReadActions(path, chart.First.Seed, 2, steps, inputs => Require(game.Step(inputs), "Continuous crew stopped"));
            Require(game.Run == 1 && game.Won && game.PaidMask == 3 &&
                game.Hold.Count == 2 && game.Hold[0] == chart.First.Seed && game.Hold[1] == chart.Second.Seed &&
                game[0].Trophies == 2 && game[1].Trophies == 2, "Action stream lost a voyage");
            Console.WriteLine("Sparse action replay paid both continuously connected sailors twice in two voyages.");
        }

        // The player observes one island and waits for the last input. Copy
        // the exact sparse prefix, ending before the departure changes seeds.
        internal static void ExportReview(Chart chart, string pair, JourneyReport first, bool replay)
        {
            int steps = checked((int)first.EndTick);
            Require(first.EndTick >= first.BankTick + 6 * Rules.Hz && steps <= 3600 * Rules.Hz,
                "First voyage lacks a review tail or exceeds the input limit");
            string path = Path.Combine(Path.GetDirectoryName(pair), $"journey-{first.Seed}-crew2-v1.csv");
            string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var source = File.OpenText(pair))
                using (var output = File.CreateText(pending))
                {
                    output.WriteLine(source.ReadLine());
                    output.WriteLine(source.ReadLine());
                    while (true)
                    {
                        string line = source.ReadLine() ?? throw new InvalidDataException("Missing island transfer");
                        int tick = int.Parse(line.AsSpan(0, line.IndexOf(',')), CultureInfo.InvariantCulture);
                        if (tick >= steps)
                        {
                            string[] row = line.Split(',');
                            Require(tick == steps && row.Length == 9 && row[1] == "0" && row[6] == "New",
                                "Unexpected departure command");
                            break;
                        }
                        output.WriteLine(line);
                    }
                }
                if (replay) CheckReview(chart, pending, steps);
                File.Move(pending, path, true);
                Console.WriteLine($"Two-seat review input {path} ({steps} steps)");
            }
            finally { File.Delete(pending); }
        }

        static void CheckReview(Chart chart, string path, int steps)
        {
            byte[] bytes = chart.Encode(), hash = SHA256.HashData(bytes);
            var mounted = Surveyor.Read(bytes, chart.First.Seed);
            using var game = Open(mounted, hash);
            game.Join(0);
            game.Join(1);
            ulong bank = 0;
            ReadActions(path, chart.First.Seed, 2, steps, inputs =>
            {
                // Match ReviewInput.Next for gaps while both sailors stay online.
                for (int i = 0; i < inputs.Length; ++i)
                {
                    Sailor p = game[i];
                    if (inputs[i].Sequence == 0)
                        inputs[i] = new Command(game.Tick + 1, default, p.Yaw, p.Pitch, Verb.None, p.Selected);
                }
                Require(game.Step(inputs) && game.Run == 0 && game[0].Ack == game.Tick && game[1].Ack == game.Tick,
                    "Review lost a seat or changed islands");
                if (game.Won && bank == 0) bank = game.Tick;
            });
            using var restored = Open(mounted, hash, game.Checkpoint());
            Require(bank > 0 && restored.Tick >= bank + 6 * Rules.Hz && restored.Won && restored.PaidMask == 3 &&
                restored.Hold.Count == 1 && restored.Hold[0] == chart.First.Seed &&
                restored[0].Trophies == 1 && restored[1].Trophies == 1, "Review lost the return or its rewards");
            Console.WriteLine($"Replayed two-seat review, banked at tick {bank}, {restored.Tick - bank} ticks after banking.");
        }

        internal static void ReadActions(string path, ulong seed, int crew, int steps, Action<Command[]> advance)
        {
            using var file = File.OpenText(path);
            Require(file.ReadLine() == $"Labyrinth,1,{seed},{crew}" &&
                file.ReadLine() == "tick,seat,x,z,yaw,pitch,verb,slot,loud", "Invalid action header");
            var inputs = new Command[crew];
            var culture = CultureInfo.InvariantCulture;
            int at = -1, lastSeat = -1;
            void Advance()
            {
                advance(inputs);
                Array.Clear(inputs, 0, inputs.Length);
            }
            string line;
            while ((line = file.ReadLine()) != null)
            {
                string[] fields = line.Split(',');
                Require(fields.Length == 9, "Bad action row width");
                int tick = int.Parse(fields[0], culture), seat = int.Parse(fields[1], culture);
                Require(tick >= 0 && tick < steps && seat >= 0 && seat < inputs.Length &&
                    (tick > at || tick == at && seat > lastSeat), "Duplicate or unordered action row");
                while (at < tick)
                {
                    if (at >= 0) Advance();
                    at++;
                }
                lastSeat = seat;
                float Number(int index) => float.Parse(fields[index], NumberStyles.Float, culture);
                inputs[seat] = new Command((ulong)tick + 1, new Point(Number(2), Number(3)), Number(4), Number(5),
                    Enum.Parse<Verb>(fields[6]), byte.Parse(fields[7], culture), byte.Parse(fields[8], culture));
                Require(inputs[seat].Valid, "Invalid action command");
            }
            Require(at == steps - 1, "Missing quiet tail");
            Advance();
        }
    }
}
