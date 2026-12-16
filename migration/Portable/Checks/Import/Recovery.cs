using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Delivery;
using Labyrinth.Migration.Import;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static OriginalReceipt PreserveV7(string root, string name, byte[] simulation, string sha)
        {
            byte[] source = simulation;
            var pin = new OriginalReceipt(simulation.Length, sha);
            if (name == "historical")
            {
                // Independently recorded full authority in delivery/baseline-v1.json.
                pin = new OriginalReceipt(174371, "f19a5694ba3b6a6a074831525b35b7fb44667453b0cd80a96be922bf76559c00");
                using var file = File.OpenRead("tools/fixtures/authority-v7.gz");
                using var gzip = new GZipStream(file, CompressionMode.Decompress);
                source = new byte[pin.Bytes];
                gzip.ReadExactly(source);
                Require(gzip.ReadByte() < 0, "unexpected authority extension");
            }
            // Both the raw simulation and the authority must survive before
            // any chart or projection is needed. No envelope for synthetic-07.
            var changed = source.ToArray();
            changed[^1] ^= 1;
            Reject(() => CheckpointConverter.Preserve(root, changed, pin), "changed original");
            foreach (bool after in new[] { false, true })
            {
                try
                {
                    CheckpointConverter.Preserve(root, source, pin, moved => {
                        if (moved == after) throw new OperationCanceledException();
                    });
                    throw new InvalidDataException("Missed original interruption.");
                }
                catch (OperationCanceledException) { }
                Require(File.Exists(Path.Combine(root, CheckpointConverter.OriginalFile)) == after,
                        "partial original publication");
            }
            CheckpointConverter.Preserve(root, source, pin);
            var rival = pin with { Sha256 = Sha(changed) };
            Reject(() => CheckpointConverter.Preserve(root, changed, rival), "superseded original");
            Reject(() => CheckpointConverter.Recover(root, rival), "wrong original receipt");
            Require(CheckpointConverter.Recover(root, pin).AsSpan().SequenceEqual(source), "original not reversible");
            return pin;
        }

        static void CheckV7Recovery(string root, OriginalReceipt pin, Receipt receipt, CheckpointTransfer state,
                                    FixtureCharts charts, CheckpointImport target, byte[] expected, string name)
        {
            byte[] source = CheckpointConverter.Recover(root, pin);
            ReadOnlyMemory<byte> simulation = source;
            var r = state.Reconstruction;
            int drives = state.Mechanisms.Constraints.Count(c => c.Role.StartsWith("perimeter/", StringComparison.Ordinal));
            Require(receipt.SourceVersion == 7 && receipt.SavedSignature == null && state.Seed == 7 &&
                    state.Run == 0 && !state.Cargo.Won && !state.Cargo.Found && state.Hold.Count == 0 &&
                    state.Hold.Recent.Length == 0, "unattested original ship or payment");
            if (name == "historical")
            {
                var authority = LegacyAuthority.Read(source);
                authority.ValidateClaimRuns(state.Run);
                Require(authority.Generation == 2 && authority.Pending.Count == 0 && state.Tick == 18 &&
                        drives == 6 && r.LandingShift == new Xz(78, -63) &&
                        r.FormerVictory == false && r.FormerSeal == false &&
                        state.Crew.All(s => s.Participated && !s.Online && !s.Trophy &&
                            authority.Accounts[s.Id].Ticket == (UInt128)(s.Id + 1) &&
                            authority.Accounts[s.Id].LeftUnixSeconds == 0), "lost original reservations");
                simulation = authority.Checkpoint;
            }
            else
            {
                Require(name == "synthetic-07" && receipt.Draw == 39 && state.Tick == 95 && drives == 1 &&
                        r.LandingShift == new Xz(0, 0) && r.FormerSeal == true && r.FormerVictory == true &&
                        state.Crew.Single(s => s.Trophy).Id == 0, "lost pre-ship achievement");
                var fabricated = new AwardLedger(receipt.SourceSha256, 0, 1, new uint[] { 1, 0, 0, 0 });
                Reject(() => target.ConvertState(simulation, receipt.SourceSha256, charts.Bind, awards: fabricated),
                       "turned an old achievement into a physical deposit");
            }
            Require(simulation.Span.SequenceEqual(expected), "original simulation changed");
            var decoded = CheckpointConverter.DecodeVerified(simulation, receipt.SourceSha256, charts.Bind,
                                                              CheckpointConverter.LocalLimit);
            Require(CheckpointConverter.Encode(decoded.Transfer).AsSpan().SequenceEqual(CheckpointConverter.Encode(state)),
                    "recreated a different recovery state");
            Require(!Directory.Exists(Path.Combine(root, CheckpointConverter.CurrentDirectory)),
                    "activated an unconverted source");
            // Damage only the disposable projection and recover without it.
            File.Delete(Path.Combine(root, CheckpointConverter.Published, CheckpointConverter.StateFile));
            Reject(() => CheckpointConverter.Reopen(root, receipt), "torn projection");
            Require(CheckpointConverter.Recover(root, pin).AsSpan().SequenceEqual(source), "projection lost original");
            // A damaged private copy may never be silently replaced on retry.
            string path = Path.Combine(root, CheckpointConverter.OriginalFile);
            var damaged = source.ToArray();
            damaged[0] ^= 1;
            File.WriteAllBytes(path, damaged);
            Reject(() => CheckpointConverter.Recover(root, pin), "damaged original");
            Reject(() => CheckpointConverter.Preserve(root, source, pin), "destructive recovery retry");
            Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(damaged), "overwrote failed recovery");
        }
    }
}
