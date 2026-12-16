using System;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Persistence;
using Labyrinth.Session;
using Labyrinth.Simulation;

namespace Labyrinth.Migration.Import
{
    // Supplied only after an external validator correlates account identity
    // and claims. Pending deliveries alone do not prove lifetime totals.
    public sealed record AwardLedger(string SourceSha256, uint Run, byte PaidMask, uint[] Trophies);

    // No access to a running room or to player storage. A caller supplies the
    // verified old chart and its exact converted pair. Never survey by seed.
    public sealed partial class CheckpointImport
    {
        readonly RoomCharts pair;
        readonly byte[] digest;
        readonly string chart;
        readonly Func<IVoyageContacts> createContacts;
        public string RoomSha256 => Convert.ToHexStringLower(digest);

        public CheckpointImport(RoomChart room, string expectedRoomSha256, string sourceChartSha256,
                                Func<IVoyageContacts> contacts)
        {
            ArgumentNullException.ThrowIfNull(room);
            Require(CheckpointConverter.Hex(sourceChartSha256, 64), "invalid source chart digest");
            var bytes = room.Bytes.ToArray();
            digest = SHA256.HashData(bytes);
            Require(digest.AsSpan().SequenceEqual(room.Digest.Span) &&
                    Convert.ToHexStringLower(digest) == expectedRoomSha256, "changed destination chart");
            bool roomPair = ArchivePair.Matches(bytes);
            pair = RoomCharts.Read(room.Seed, bytes, installed: !roomPair);
            Require(pair.First is IArchivedSurvey a && pair.Second is IArchivedSurvey b &&
                    a.SourceSha256 == b.SourceSha256 && (!roomPair || a.SourceSha256 == sourceChartSha256),
                    "unverified historical survey");
            chart = sourceChartSha256;
            createContacts = contacts ?? throw new ArgumentNullException(nameof(contacts));
        }

        public byte[] ConvertState(ReadOnlyMemory<byte> source, string originalSha256,
                                   Func<ulong, CheckpointChart> lookup, int byteLimit = Rules.SaveLimit,
                                   AwardLedger awards = null)
        {
            var original = CheckpointConverter.DecodeVerified(source, originalSha256, lookup, byteLimit);
            return Compile(original.Transfer, lookup, originalSha256, awards);
        }

        byte[] Compile(CheckpointTransfer state, Func<ulong, CheckpointChart> lookup,
                       string sourceSha256, AwardLedger awards)
        {
            var island = pair.Island(state.Run);
            Require(state.ChartSha256 == chart && island.Seed == state.Seed, "unpaired source chart");
            var binding = lookup(state.Seed);
            Require(binding != null && binding.Seed == island.Seed && binding.Sha256 == chart &&
                    At(binding.Landing).Equals(island.Port.Landing) && At(binding.Market).Equals(island.Port.Market) &&
                    binding.InitialStores == island.Port.Stock, "changed survey sites");

            var village = new VillageLife();
            using var fresh = new Expedition(pair.First, pair.Second, createContacts(), village, chartDigest: digest);
            fresh.ImportState(state, village, ResolveAwards(state, sourceSha256, awards));
            var bytes = fresh.Checkpoint();
            using var restored = Open(bytes);
            Require(bytes.AsSpan().SequenceEqual(restored.Checkpoint()), "unstable checkpoint");
            return bytes;
        }

        internal static AwardLedger ResolveAwards(CheckpointTransfer state, string digest, AwardLedger ledger)
        {
            var r = state.Reconstruction;
            Require(r.FormerVictory != true && r.FormerSeal != true, "prior seal has no physical display ledger");
            uint[] counts = new uint[Rules.Crew];
            byte mask = 0;
            if (ledger != null)
            {
                Require(ledger.SourceSha256 == digest && ledger.Run == state.Run &&
                        ledger.Trophies?.Length == Rules.Crew && ledger.PaidMask < 1 << Rules.Crew,
                        "foreign award ledger");
                mask = ledger.PaidMask;
                ledger.Trophies.CopyTo(counts, 0);
            }
            foreach (var seat in state.Crew)
            {
                int i = seat.Id;
                if (ledger == null && seat.Trophy)
                {
                    Require(state.Run == 0 && state.Hold.Count == 1 && state.Cargo.Won,
                            "lifetime trophy bit requires independent award records");
                    mask |= (byte)(1 << i);
                    counts[i] = 1;
                }
                Require((counts[i] > 0) == seat.Trophy && counts[i] <= state.Hold.Count &&
                        ((mask & (1 << i)) == 0 || seat.Participated && counts[i] != 0), "unmatched award");
            }
            Require(state.Cargo.Won == (mask != 0), "missing or premature award");
            return new AwardLedger(digest, state.Run, mask, counts);
        }

        public Expedition Open(byte[] bytes) => Open(bytes, new VillageLife());

        internal Expedition Open(byte[] bytes, VillageLife village) =>
            Expedition.Restore(bytes, pair.First, pair.Second, createContacts(), village, chartDigest: digest);

        internal static Point At(Xz p) => new Point(p.X, p.Z);
        internal static Point At(Xyz p) => new Point(p.X, p.Z);
        internal static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException("Checkpoint import refused: " + reason);
        }
    }
}
