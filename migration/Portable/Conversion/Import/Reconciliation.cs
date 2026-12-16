using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Delivery;
using Labyrinth.Session;

namespace Labyrinth.Migration.Import
{
    // Independent inventory entries. The receipt for a player is the
    // Worker digest of the exact little-endian 16-byte account field.
    public sealed record Reservation(string PlayerSha256, ulong LeftUnixSeconds);
    public enum AwardCause { Unknown, Escape, Deposit }
    public sealed record Grant(uint Run, string PlayerSha256, AwardCause Cause, bool Recorded, bool Queued);
    public sealed record AccountReview(string ScopeSha256, string OwnerSha256, ulong Writer,
        AuthorityBinding Room, ProfileBinding Profile, Reservation[] Seats, Grant[] Awards);
    public sealed record SourceHead(string ScopeSha256, string OwnerSha256, ulong Writer, ulong Generation,
        string OriginalSha256, string InventorySha256, bool Deleted);

    // A fenced copy of the source inventory for the private rehearsal. It
    // cannot access a Worker, account service or installed profile store.
    public sealed class RehearsalRegister
    {
        readonly Dictionary<string, SourceHead> current = new(StringComparer.Ordinal);

        public RehearsalRegister(IEnumerable<SourceHead> sources)
        {
            foreach (var source in sources)
                if (source == null || !CheckpointConverter.Hex(source.ScopeSha256, 64) ||
                    !current.TryAdd(source.ScopeSha256, source) || current.Count > 128)
                    throw new InvalidDataException("Invalid or repeated source registration.");
        }

        // Exercise takeover, a later save or deletion without contacting an
        // actual owner. A deleted scope cannot accept a delayed write.
        public void Observe(SourceHead changed)
        {
            lock (current)
            {
                if (changed == null || !current.TryGetValue(changed.ScopeSha256, out var prior) ||
                    prior.Deleted || changed.Generation < prior.Generation || changed.Writer < prior.Writer)
                    throw new InvalidDataException("Stale source registration.");
                current[changed.ScopeSha256] = changed;
            }
        }

        internal void Confirm(SourceHead[] expected, Action commit = null)
        {
            lock (current)
            {
                if (current.Count != expected.Length || expected.Any(source =>
                    !current.TryGetValue(source.ScopeSha256, out var actual) || actual.Deleted || actual != source))
                    throw new InvalidDataException("Source ownership, inventory or generation changed.");
                commit?.Invoke();
            }
        }
    }

    // Inputs refer only to copies. Never persist a callback or private file
    // path in the rehearsal receipt.
    public sealed record ReviewedDestination(AccountReview Review, CheckpointImport Importer,
        RoomChart Chart, Func<ulong, CheckpointChart> Lookup);
    internal sealed record DesktopCopy(byte[] Installer, byte[] Ready, byte[] Ticket, byte[] OldChart, byte[] Stamp);
    internal sealed record RehearsalItem(AccountReview Review, string PrivateOriginal, CheckpointImport Importer,
        RoomChart Chart, Func<ulong, CheckpointChart> Lookup, DesktopCopy Desktop);

    public sealed partial class CheckpointImport
    {
        // Seal the independent review in the register before any conversion.
        // Use a canonical award order so each ledger has one representation.
        public static SourceHead ReviewedHead(AccountReview review)
        {
            Require(review?.Room?.Original != null && review.Room.History != Guid.Empty &&
                    CheckpointConverter.Hex(review.ScopeSha256, 64) && CheckpointConverter.Hex(review.OwnerSha256, 64) &&
                    review.Writer > 0 && review.Seats?.Length == Rules.Crew && review.Awards != null &&
                    review.Seats.All(s => s != null && (s.PlayerSha256 == null ||
                        CheckpointConverter.Hex(s.PlayerSha256, 64))) &&
                    review.Awards.Length <= Rules.SaveLimit / 20 && review.Awards.All(a =>
                        a != null && CheckpointConverter.Hex(a.PlayerSha256, 64)) &&
                    (review.Profile == null || review.Profile.Authority == review.Room), "invalid account inventory");
            var proof = CheckpointConverter.ReviewDigest(review);
            return new SourceHead(review.ScopeSha256, review.OwnerSha256, review.Writer, review.Room.Generation,
                                  review.Room.Original.Sha256, proof, false);
        }

        internal AuthorityAwards Reconcile(RehearsalItem item)
        {
            var review = item.Review;
            var room = review.Room;
            var source = CheckpointConverter.Recover(item.PrivateOriginal, room.Original);
            var old = LegacyAuthority.Read(source, review.Profile == null ? Rules.SaveLimit : CheckpointConverter.LocalLimit);
            var decoded = CheckpointConverter.DecodeVerified(old.Checkpoint, room.SimulationSha256, item.Lookup,
                                                            CheckpointConverter.LocalLimit);
            var state = decoded.Transfer;
            old.ValidateClaimRuns(state.Run);
            string Player(UInt128 ticket)
            {
                if (ticket == 0) return null;
                Span<byte> data = stackalloc byte[16];
                BinaryPrimitives.WriteUInt128LittleEndian(data, ticket);
                return CheckpointConverter.Digest(data);
            }
            for (int i = 0; i < Rules.Crew; i++)
            {
                var account = old.Accounts[i];
                Require(review.Seats[i] == new Reservation(Player(account.Ticket), account.LeftUnixSeconds),
                        "different account or departure");
            }

            var pending = new HashSet<(uint, string)>();
            foreach (var claim in old.Pending)
                Require(pending.Add((claim.Run, Player(claim.Ticket))), "duplicate pending recipient");
            var counts = new uint[Rules.Crew];
            byte paid = 0;
            Grant previous = null;
            int runs = 0, players = 0;
            foreach (var award in review.Awards)
            {
                Require(award != null && CheckpointConverter.Hex(award.PlayerSha256, 64) &&
                        award.Run <= state.Run && (award.Queued || award.Recorded), "unverified award");
                Require(previous == null || award.Run > previous.Run ||
                        award.Run == previous.Run && string.CompareOrdinal(award.PlayerSha256, previous.PlayerSha256) > 0,
                        "ambiguous or unordered grant key");
                // Old escape awards used the same Worker key. The simulation
                // subsequently reset won without changing run. Never infer
                // an award's cause from a D1 row or the CLM1 queue alone.
                Require(award.Cause == AwardCause.Deposit, "unresolved historical award");
                Require(award.Queued == pending.Remove((award.Run, award.PlayerSha256)),
                        "claim does not match the frozen recipient");
                if (previous == null || previous.Run != award.Run) { ++runs; players = 0; }
                Require(++players <= Rules.Crew && (award.Run < state.Run || state.Cargo.Won),
                        "unmatched physical award");
                int seat = Array.FindIndex(review.Seats, s => s.PlayerSha256 == award.PlayerSha256);
                if (seat >= 0)
                {
                    ++counts[seat];
                    if (award.Run == state.Run) paid |= (byte)(1 << seat);
                }
                previous = award;
            }
            Require(pending.Count == 0 && runs == state.Hold.Count, "incomplete award history");
            return new AuthorityAwards(room, new AwardLedger(room.SimulationSha256, state.Run, paid, counts));
        }
    }
}

namespace Labyrinth.Migration.Checkpoints
{
    public static partial class CheckpointConverter
    {
        internal static string ReviewDigest(Labyrinth.Migration.Import.AccountReview review) =>
            Digest(JsonSerializer.SerializeToUtf8Bytes(review, Format));
    }
}
