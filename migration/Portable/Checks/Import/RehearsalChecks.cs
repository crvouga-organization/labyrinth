using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static string Fingerprint(string label) => Sha(Encoding.UTF8.GetBytes(label));

        static string PlayerFingerprint(UInt128 value)
        {
            if (value == 0) return null;
            byte[] raw = new byte[16];
            BinaryPrimitives.WriteUInt128LittleEndian(raw, value);
            return Sha(raw);
        }

        static AccountReview ReviewFixture(AuthorityBinding source, ProfileBinding profile)
        {
            bool hosted = profile == null;
            var seats = new Reservation[Rules.Crew];
            seats[0] = new Reservation(PlayerFingerprint(hosted ? NewPlayer : FormerPlayer), 0);
            for (int i = 1; i < Rules.Crew; ++i)
                seats[i] = new Reservation(hosted ? PlayerFingerprint((UInt128)i) : null,
                                           hosted ? (ulong)(700 + i) : 0);
            // The legal replay independently observed deposits on runs 0
            // and 1. A just-created generated room has made neither deposit.
            var grants = source.RequestedSeed.HasValue ? Array.Empty<Grant>() : new[] {
                new Grant(0, PlayerFingerprint(FormerPlayer), AwardCause.Deposit, true, hosted),
                new Grant(1, PlayerFingerprint(FormerPlayer), AwardCause.Deposit, !hosted, hosted)
            };
            return new AccountReview(Fingerprint("scope-" + source.History.ToString("N")),
                                     Fingerprint("private fixture owner"), 9, source, profile, seats, grants);
        }

        static void CheckHostedBatch(CheckpointImport target, RoomChart chart, FixtureCharts charts, byte[] original,
                                     AuthorityBinding binding)
        {
            var review = ReviewFixture(binding, null);
            var head = CheckpointImport.ReviewedHead(review);
            WithPrivateRoot(root => {
                string backup = CheckpointConverter.PreserveAuthority(root, head.ScopeSha256, original, binding.Original);
                var source = new ReviewedDestination(review, target, chart, charts.Bind);
                var job = new RehearsalItem(review, backup, target, chart, charts.Bind, null);
                string ready = Path.Combine(root, CheckpointConverter.VerifiedDirectory);
                string Publish(RehearsalRegister registered, ReviewedDestination item) =>
                    CheckpointConverter.RehearseRooms(root, registered, new[] { item }, () => new SurveyContacts());
                RehearsalRegister Register(AccountReview record) => new(new[] { CheckpointImport.ReviewedHead(record) });

                void Impostor(AccountReview rival, string label)
                {
                    // Pin the altered review independently to exercise
                    // reconciliation against the original bytes as well.
                    Reject(() => Publish(Register(rival), source with { Review = rival }), label);
                    Require(!Directory.Exists(ready), "published rejected custody");
                }
                var wrong = review.Seats.ToArray();
                wrong[0] = wrong[0] with { PlayerSha256 = PlayerFingerprint(FormerPlayer) };
                Impostor(review with { Seats = wrong }, "former winner as replacement owner");
                var first = review.Awards[0];
                var second = review.Awards[1];
                Impostor(review with { Awards = new[] { first } }, "missing pending award");
                Impostor(review with { Awards = new[] { first, second with { PlayerSha256 = PlayerFingerprint(NewPlayer) } } },
                         "new occupant as former recipient");
                Impostor(review with { Awards = new[] { first, second with { Cause = AwardCause.Escape } } },
                         "pre-ship award credited to a physical voyage");
                Impostor(review with { Awards = new[] { first with { Cause = AwardCause.Unknown }, second } },
                         "unclassified old ledger");
                Impostor(review with { Awards = new[] { first, first with { Cause = AwardCause.Escape }, second } },
                         "two meanings of one grant key");

                foreach (var changed in new[] {
                    head with { OwnerSha256 = Fingerprint("different owner") }, head with { Deleted = true },
                    head with { Writer = 10 }, head with { Generation = 42 },
                    head with { InventorySha256 = Fingerprint("reconciled later") }
                })
                {
                    var live = Register(review);
                    Reject(() => CheckpointConverter.Rehearse(root, live, new[] { job }, () => new SurveyContacts(),
                        null, null, boundary => {
                            if (boundary == BatchBoundary.BeforeRename) live.Observe(changed);
                        }), "changed source during read-back");
                    Require(!Directory.Exists(ready), "exposed a late batch");
                    if (changed.Deleted) Reject(() => live.Observe(head), "resurrected a deleted room");
                }
                var register = Register(review);
                Reject(() => CheckpointConverter.RehearseRooms(root, register, new[] { source, source },
                           () => new SurveyContacts()), "one source listed twice");
                Reject(() => Publish(new RehearsalRegister(new[] {
                    head, head with { ScopeSha256 = Fingerprint("inactive room") }
                }), source), "inactive source omitted from batch");
                bool denied = false;
                foreach (var stop in new[] { BatchBoundary.BeforeRename, BatchBoundary.AfterRename })
                {
                    try
                    {
                        CheckpointConverter.Rehearse(root, register, new[] { job }, () => new SurveyContacts(),
                            null, null, boundary => {
                                if (boundary != stop) return;
                                if (stop == BatchBoundary.BeforeRename)
                                {
                                    try { Publish(register, source); }
                                    catch (IOException) { denied = true; }
                                }
                                throw new OperationCanceledException();
                            });
                        throw new InvalidDataException("Missed batch interruption.");
                    }
                    catch (OperationCanceledException) { }
                    Require(Directory.Exists(ready) == (stop == BatchBoundary.AfterRename),
                            "non-atomic verified generation");
                    Require(CheckpointConverter.Recover(backup, binding.Original).AsSpan().SequenceEqual(original),
                            "lost original generation");
                }
                Require(denied, "second batch writer");
                string receipt = Publish(register, source);
                var accepted = CheckpointConverter.ReopenBatch(root, receipt, () => new SurveyContacts());
                var record = accepted.Histories.Single();
                Require(record.Source == head && record.Authority.Generation == 42 && record.Authority.Claims == 2 &&
                        record.Profile == null && accepted.Installer == null, "hosted batch identity");
                Reject(() => CheckpointConverter.ReopenBatch(root, Fingerprint("wrong manifest"), () => new SurveyContacts()),
                       "untrusted receipt");
                string path = Path.Combine(ready, "rooms", binding.History.ToString("D"), "room.save");
                var bytes = File.ReadAllBytes(path);
                bytes[^1] ^= 1;
                File.WriteAllBytes(path, bytes);
                Reject(() => Publish(register, source), "repair by overwriting a damaged generation");
                Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes), "destroyed failed room candidate");
            });
        }
    }
}
