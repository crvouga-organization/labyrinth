using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Delivery;
using Labyrinth.Persistence;
using Labyrinth.Session;

namespace Labyrinth.Migration.Import
{
    // The fenced inventory supplies the history assignment once. Neither
    // the original room identity nor the user's seed choice can be inferred
    // from the simulation's currently occupied island.
    public sealed record AuthorityBinding(OriginalReceipt Original, ulong Generation, string SimulationSha256,
        Guid History, ulong? RequestedSeed, string RoomSha256);

    public sealed record AuthorityReceipt(AuthorityBinding Source, ulong Generation, uint Run, int Claims,
        int Bytes, string Sha256);

    // Two authorities can own byte-identical simulations but different
    // accounts. Reconciled totals apply to exactly one source generation.
    public sealed record AuthorityAwards(AuthorityBinding Source, AwardLedger Ledger);

    public sealed partial class CheckpointImport
    {
        // Prepare a candidate in memory only. No store callbacks, game ticks,
        // claim deliveries, identity allocation or changes to active saves.
        public byte[] PrepareAuthority(string privateRoot, AuthorityBinding binding, RoomChart room,
            Func<ulong, CheckpointChart> lookup, out AuthorityReceipt receipt, AuthorityAwards awards = null,
            int byteLimit = Rules.SaveLimit)
        {
            Require(binding != null && binding.History != Guid.Empty && binding.RoomSha256 == RoomSha256 &&
                    room != null && room.Seed == pair.First.Seed && room.Digest.Span.SequenceEqual(digest) &&
                    CheckpointConverter.Digest(room.Data) == binding.RoomSha256 &&
                    binding.RequestedSeed.HasValue == ArchivePair.Matches(room.Data) &&
                    (!binding.RequestedSeed.HasValue || binding.RequestedSeed.Value == room.Seed),
                    "unbound room identity");
            Require(byteLimit > 0 && byteLimit <= CheckpointConverter.LocalLimit &&
                    binding.Original != null && binding.Original.Bytes <= byteLimit, "authority budget");
            Require(awards == null || awards.Source == binding && awards.Ledger != null, "foreign room awards");
            var original = CheckpointConverter.Recover(privateRoot, binding.Original);
            var old = LegacyAuthority.Read(original, byteLimit);
            Require(old.Generation == binding.Generation && old.Generation < RoomLimits.LastGeneration,
                    "stale or exhausted generation");
            var conversion = CheckpointConverter.DecodeVerified(old.Checkpoint, binding.SimulationSha256,
                                                                 lookup, byteLimit);
            var state = conversion.Transfer;
            old.ValidateClaimRuns(state.Run);
            var next = new RoomSave {
                Generation = old.Generation, History = binding.History, Seed = room.Seed,
                Seeded = binding.RequestedSeed.HasValue, Digest = room.Digest.ToArray()
            };
            for (int i = 0; i < Rules.Crew; i++)
            {
                var account = old.Accounts[i];
                var seat = state.Crew[i];
                Require(seat.Id == i && (account.Ticket != 0 ||
                        (account.LeftUnixSeconds == 0 && !seat.Participated && !seat.Online && !seat.Trophy)),
                        "unowned crew history");
                next.Accounts[i] = new RoomSave.Account {
                    Ticket = ReturnTicket(account.Ticket), Left = account.LeftUnixSeconds
                };
            }
            // Never join the CLM1 queue to current seats. Only the original
            // (room, run, 16 ticket bytes) is an award's idempotency key.
            var deliveries = new Dictionary<uint, int>();
            foreach (var pending in old.Pending)
            {
                deliveries.TryGetValue(pending.Run, out int count);
                deliveries[pending.Run] = count + 1;
                Require(count < Rules.Crew && deliveries.Count <= state.Hold.Count &&
                        (pending.Run != state.Run || state.Cargo.Won), "claims without matching deposits");
                next.Pending.Add((pending.Run, ReturnTicket(pending.Ticket)));
            }
            byte[] payload = Compile(state, lookup, binding.SimulationSha256, awards?.Ledger);
            byte[] candidate = next.Encode(payload);
            var read = RoomSave.Decode(candidate);
            using var game = Open(read.Payload);
            Require(read.Generation == old.Generation + 1 && read.History == binding.History &&
                    read.Seeded == binding.RequestedSeed.HasValue && read.Seed == room.Seed &&
                    room.Digest.Span.SequenceEqual(read.Digest) && game.Run == state.Run &&
                    read.Payload.AsSpan().SequenceEqual(payload) && read.Pending.Count == old.Pending.Count,
                    "changed room projection");
            for (int i = 0; i < Rules.Crew; i++)
            {
                var account = read.Accounts[i];
                Require(account.Ticket == next.Accounts[i].Ticket && account.Left == old.Accounts[i].LeftUnixSeconds &&
                        (account.Ticket != Guid.Empty || !game[i].Occupied && !game[i].Online),
                        "changed seat assignment");
            }
            for (int i = 0; i < read.Pending.Count; i++)
                Require(read.Pending[i] == next.Pending[i], "changed claim queue");
            receipt = new AuthorityReceipt(binding, read.Generation, state.Run, read.Pending.Count,
                                             candidate.Length, CheckpointConverter.Digest(candidate));
            return candidate;
        }

        // The old bincode u128 and Worker claim body use little endian.
        // Keep Guid's byte-array representation. Never parse a formatted UUID.
        internal static Guid ReturnTicket(UInt128 original)
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteUInt128LittleEndian(bytes, original);
            return new Guid(bytes);
        }
    }
}
