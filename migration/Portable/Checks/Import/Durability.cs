using System;
using System.IO;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckDurableState(CheckpointImport target, byte[] source, string sha, FixtureCharts charts,
                                      byte[] expected, CheckpointTransfer state)
        {
            var wrong = new string('0', 64);
            var ledger = new AwardLedger(sha, state.Run, 1, new uint[] { 1, 0, 0, 0 });
            var known = target.ConvertState(source, sha, charts.Bind, awards: ledger);
            Require(known.AsSpan().SequenceEqual(expected), "independent payout reconciliation");
            Reject(() => target.ConvertState(source, wrong, _ =>
                throw new InvalidOperationException("Resolved an unverified chart")), "unverified original");
            Reject(() => target.ConvertState(source, sha, charts.Bind, awards: ledger with { PaidMask = 3 }),
                   "claim for an empty seat");
            Reject(() => target.ConvertState(source, sha, charts.Bind, awards: ledger with { SourceSha256 = wrong }),
                   "foreign award receipt");
            Reject(() => target.ConvertState(source, sha, charts.Bind, awards: ledger with { Run = 1 }),
                   "wrong run ledger");
            Reject(() => target.Open(expected[..^1]), "truncated production checkpoint");
            var damaged = expected.ToArray();
            damaged[50] ^= 1;
            Reject(() => target.Open(damaged), "changed production checkpoint");
            WithPrivateRoot(root => {
                Reject(() => target.Stage(source, sha, charts.Bind, root,
                       _ => throw new InvalidDataException("conflicting account")), "claim rejection");
                Require(!Directory.EnumerateFileSystemEntries(root).Any(), "published a rejected claim");
                void Interrupt(bool after)
                {
                    try
                    {
                        target.Publish(source, sha, charts.Bind, root, _ => { }, Rules.SaveLimit,
                            moved => { if (moved == after) throw new OperationCanceledException(); });
                        throw new InvalidDataException("Missed import interruption");
                    }
                    catch (OperationCanceledException) { }
                    Require(Directory.Exists(Path.Combine(root, CheckpointConverter.CurrentDirectory)) == after,
                            "non-atomic current checkpoint");
                }
                Interrupt(false);
                Interrupt(true);
                var receipt = target.Stage(source, sha, charts.Bind, root, _ => { });
                Require(receipt == target.Stage(source, sha, charts.Bind, root, _ => { }) &&
                        target.Read(root, receipt).AsSpan().SequenceEqual(expected), "interrupted retry");
                Reject(() => target.Read(root, receipt with { RoomSha256 = wrong }), "wrong ordered chart");
                Reject(() => target.Read(root, receipt with { Sha256 = wrong }), "untrusted current digest");
                string path = Path.Combine(root, CheckpointConverter.CurrentDirectory, "expedition.save");
                File.WriteAllBytes(path, damaged);
                Reject(() => target.Read(root, receipt), "damaged staged save");
                Reject(() => target.Stage(source, sha, charts.Bind, root, _ => { }), "destructive retry");
                Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(damaged), "replaced damaged save");
            });
        }

        static void ContinueImport(CheckpointImport target, Expedition game, byte[] saved, string name)
        {
            using var replay = target.Open(saved);
            int banks = 0, payments = 0;
            for (int i = 0; i < Rules.Hz; i++)
            {
                Require(game.Step(ReadOnlySpan<Command>.Empty) && replay.Step(ReadOnlySpan<Command>.Empty),
                        "resume " + name);
                foreach (ref readonly var e in game.Events)
                {
                    if (e.Kind == VoyageEventKind.Banked) banks++;
                    if (e.Kind == VoyageEventKind.Paid) payments++;
                }
            }
            Require(game.Checkpoint().AsSpan().SequenceEqual(replay.Checkpoint()), "divergent resume " + name);
            using var again = target.Open(game.Checkpoint());
            if (name == "passenger")
            {
                Point seat = again[1].Position;
                Require(again.Phase == 90 + Rules.Hz && !again[1].Online && again.Harbor.OnBoat(seat, again.Phase),
                        "lost reservation");
                again.Join(1);
                Require(again[1].Position.Equals(seat) && again[1].Ack == 169, "re-seated passenger");
            }
            if (name == "stowing")
                Require(banks == 1 && payments == 1 && again.Won && again.Hold.Count == 1 && again[0].Trophies == 1,
                        "stowing resume");
            else Require(banks == 0 && payments == 0, "duplicate bank or payout " + name);
        }
    }
}
