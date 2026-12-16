using System;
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
        // Read only the exact synthetic case produced by replay.py, never a
        // live profile or an arbitrary room file.
        static void CheckResidentPickup()
        {
            const string expected = "baff9704298213d1a5dc4a9e4db27c1dfd3e1ee821b2f40136299e5de20846c6";
            var raw = new byte[185523];
            using var input = Console.OpenStandardInput();
            input.ReadExactly(raw);
            Require(input.ReadByte() == -1 && Sha(raw) == expected, "different resident case");
            var source = new FixtureCharts();
            var state = CheckpointConverter.Decode(raw, source.Bind).Transfer;
            Require(state.Tick == 13185 && state.Crew[0].Ack == 12853 && state.Seed == 7 &&
                    state.Cargo.Grip == Grip.Resident && state.Cargo.Owner == 8, "unexpected pickup");
            RoomChart room = null;
            WithPrivateRoot(root => room = InstalledPair(root, 7));
            var target = new CheckpointImport(room, Convert.ToHexStringLower(room.Digest.Span),
                source.Bind(7).Sha256, () => new SurveyContacts());
            var bytes = target.ConvertState(raw, expected, source.Bind);
            var life = new VillageLife();
            using var game = target.Open(bytes, life);
            CheckImportedState(state, game, "resident");
            CheckImportedVillage(state, life.Village, "resident");
            var local = life.Village.Residents[8];
            Require(local.Load == Life.Goods.Tideglass && local.LoadKg == Harbor.CargoKg && !game.HeldBy(0) &&
                    game.PaidMask == 0 && game.Hold.Count == 0 && !game.Won, "resident cargo ownership");
            using var mirror = target.Open(bytes);
            for (int tick = 0; tick < Rules.Hz; tick++)
            {
                Require(game.Step(ReadOnlySpan<Command>.Empty) && mirror.Step(ReadOnlySpan<Command>.Empty),
                        "interrupted resident resume");
                Require(!game.Won && game.PaidMask == 0 && game.Hold.Count == 0, "non-ship payout");
            }
            Require(game.Checkpoint().AsSpan().SequenceEqual(mirror.Checkpoint()) &&
                    game.Grip == Grip.Resident && game.Carrier == 8, "resident resume diverged");
            Console.WriteLine("Resident 8 retained the 16 kg cargo on restore and for a full portable second.");
        }
    }
}
