using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Persistence;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The account wrapper and times are synthetic. The simulation bytes
        // and replacement branch come from the independent replay.py witness.
        static readonly UInt128 FormerPlayer = (UInt128)0xfedcba9876543210UL << 64 | 0x0123456789abcdefUL;
        static readonly UInt128 NewPlayer = FormerPlayer - 1;

        static byte[] AuthorityFixture(byte[] simulation, bool replaced)
        {
            using var data = new MemoryStream();
            using var w = new BinaryWriter(data);
            void Ticket(UInt128 id) { w.Write((ulong)id); w.Write((ulong)(id >> 64)); }
            w.Write(41UL);
            Ticket(replaced ? NewPlayer : FormerPlayer);
            w.Write(0UL);
            for (int i = 1; i < Rules.Crew; i++)
            {
                Ticket(replaced ? (UInt128)i : 0);
                w.Write(replaced ? (ulong)(700 + i) : 0);
            }
            w.Write((ulong)simulation.Length);
            w.Write(simulation);
            if (replaced)
            {
                w.Write(new byte[] { 67, 76, 77, 49 }); // CLM1
                w.Write(2UL);
                for (uint run = 0; run < 2; run++) { w.Write(run); Ticket(FormerPlayer); }
            }
            return data.ToArray();
        }

        static void CheckImportedAuthorities(CheckpointImport target, RoomChart chart, FixtureCharts charts,
                                             byte[] original, AwardLedger awards)
        {
            const string changed = "8469ada535d10b579678139fa52c274a82d819dd84126a4a9e7e7a746ef6888d";
            // Exact three-byte difference to the pinned replay, measured after
            // the former recipient relinquished a paid seat and another joined.
            var replacement = original.ToArray();
            replacement[97956] = 1;
            replacement[97957] = replacement[97969] = 0;
            Require(Sha(replacement) == changed, "wrong replacement history");

            foreach (bool replaced in new[] { false, true })
            {
                byte[] outer = AuthorityFixture(replaced ? replacement : original, replaced);
                var receipt = new OriginalReceipt(outer.Length, Sha(outer));
                Guid history = replaced ? new Guid("00000000-1111-4222-8333-444444444444") :
                                          new Guid("00000000-1111-4222-8333-555555555555");
                var pin = new AuthorityBinding(receipt, 41, replaced ? changed : awards.SourceSha256,
                                               history, null, target.RoomSha256);
                var ledger = replaced ? null : new AuthorityAwards(pin, awards);
                WithPrivateRoot(root => {
                    CheckpointConverter.Preserve(root, outer, receipt);
                    void Refuse(AuthorityBinding rival, string reason) =>
                        Reject(() => target.PrepareAuthority(root, rival, chart, charts.Bind, out _,
                            replaced ? null : ledger with { Source = rival }), reason);
                    Refuse(pin with { Generation = 42 }, "stale generation");
                    Refuse(pin with { History = Guid.Empty }, "unassigned history");
                    Refuse(pin with { RequestedSeed = chart.Seed }, "collection as player-selected seed");
                    Refuse(pin with { RoomSha256 = new string('f', 64) }, "wrong chart");
                    Refuse(pin with { SimulationSha256 = Sha(outer) }, "wrong payload");
                    if (!replaced)
                        Reject(() => target.PrepareAuthority(root, pin with { History = Guid.NewGuid() },
                            chart, charts.Bind, out _, ledger), "same payload in a different room");
                    var candidate = target.PrepareAuthority(root, pin, chart, charts.Bind, out var current, ledger);
                    var retry = target.PrepareAuthority(root, pin, chart, charts.Bind, out var again, ledger);
                    Require(current == again && current.Sha256 == Sha(candidate) && current.Run == 2 &&
                            current.Generation == 42 && current.Claims == (replaced ? 2 : 0) &&
                            candidate.AsSpan().SequenceEqual(retry), "non-repeatable conversion");
                    var next = RoomSave.Decode(candidate);
                    using var game = target.Open(next.Payload);
                    Require(next.History == history && !next.Seeded && next.Seed == 0 &&
                            !game.Won && game.PaidMask == 0 && game.Hold.Count == 2 &&
                            game.Hold[0] == 7 && game.Hold[1] == 12 &&
                            game[0].Trophies == (replaced ? 0u : 2u), "changed room or recipient");
                    if (replaced)
                    {
                        CheckClaimRecovery(chart, candidate, current);
                        CheckHostedBatch(target, chart, charts, outer, pin);
                    }
                    else
                    {
                        CheckSoloProfile(target, chart, candidate, current);
                        CheckDesktopBatch(target, chart, charts.Bind, outer, pin);
                    }
                    Require(CheckpointConverter.Recover(root, receipt).AsSpan().SequenceEqual(outer),
                            "modified authority input");
                });
            }

            var broken = AuthorityFixture(replacement, true);
            // Re-pin the changed fixture so the named inner validation runs.
            void InvalidEnvelope(string label)
            {
                WithPrivateRoot(root => {
                    var pin = new OriginalReceipt(broken.Length, Sha(broken));
                    CheckpointConverter.Preserve(root, broken, pin);
                    var source = new AuthorityBinding(pin, 41, changed, Guid.NewGuid(), null, target.RoomSha256);
                    Reject(() => target.PrepareAuthority(root, source, chart, charts.Bind, out _), label);
                    Require(CheckpointConverter.Recover(root, pin).AsSpan().SequenceEqual(broken),
                            "invalid authority was lost");
                });
            }
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(^20), 3);
            InvalidEnvelope("future claim");
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(^20), 2);
            InvalidEnvelope("claim on unpaid expedition");
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(^20), 0);
            InvalidEnvelope("duplicate claim");
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(^20), 1);
            broken.AsSpan(8, 16).Clear();
            InvalidEnvelope("participating seat missing account");
        }

        // Simulates a prior ledger success and a lost acknowledgement at the
        // real claim interface. Never writes an account or opens a socket.
        sealed class ImportStore : IRoomStore, IRoomClaims
        {
            public byte[] Bytes;
            public readonly HashSet<(uint Run, string Player)> Recorded = new();
            public readonly List<(uint Run, string Player)> Requests = new();
            public byte[] ReadCheckpoint() => Bytes.ToArray();
            public byte[] ReadChart() => throw new InvalidOperationException("Unexpected seeded chart.");
            public void PublishChart(byte[] bytes) => throw new InvalidOperationException("Replaced chart.");
            public void WriteCheckpoint(byte[] bytes)
            {
                Require(RoomSave.Decode(bytes).Generation == RoomSave.Decode(Bytes).Generation + 1,
                        "skipped publication generation");
                Bytes = bytes.ToArray();
            }
            public bool Claim(uint run, byte[] ticket)
            {
                var key = (run, Sha(ticket));
                Requests.Add(key);
                Recorded.Add(key);
                return Requests.Count > 1;
            }
        }

        static void MountImportedRoom(IRoomStore store, RoomChart chart, Action<RoomAuthority, VoyageGame> check)
        {
            bool seeded = ArchivePair.Matches(chart.Data);
            var pages = RoomCharts.Read(chart.Seed, chart.Bytes.ToArray(), installed: !seeded);
            void Verify(ulong seed, byte[] bytes) =>
                Require(seed == chart.Seed && chart.Bytes.Span.SequenceEqual(bytes), "changed imported geography");
            VoyageGame game = null;
            try
            {
                using var room = RoomAuthority.Open(store, seeded ? chart.Seed : null, null, Verify,
                    (_, saved) => game = new VoyageGame(pages, chart.Digest.ToArray(), saved, _ => new SurveyContacts()),
                    bundled: seed => seed == chart.Seed ? chart : throw new InvalidDataException("Unbound collection."),
                    clock: () => 800);
                check(room, game);
            }
            finally { game?.Dispose(); }
        }

        static void CheckClaimRecovery(RoomChart chart, byte[] candidate, AuthorityReceipt current)
        {
            var store = new ImportStore { Bytes = candidate };
            var before = RoomSave.Decode(candidate);
            // The Worker hashes the original little-endian ticket, including
            // the eight high bytes. Check this independently of Guid conversion.
            byte[] owner = Convert.FromHexString("efcdab89674523011032547698badcfe");
            string player = Sha(owner);
            Require(before.Accounts[0].Ticket == CheckpointImport.ReturnTicket(NewPlayer) &&
                    before.Accounts[3].Left == 703 && before.Pending.Count == 2 &&
                    before.Pending.All(c => c.Ticket.ToByteArray().AsSpan().SequenceEqual(owner)),
                    "changed authority identities");
            store.Recorded.Add((0, player));
            MountImportedRoom(store, chart, (room, game) => {
                Require(room.PendingClaims == 2 && room.History == current.Source.History &&
                        room.Generation == current.Generation + 1 && !game.Player(0).Online &&
                        store.Requests.SequenceEqual(new[] { (1u, player) }), "lost acknowledgement");
            });
            Require(RoomSave.Decode(store.Bytes).Pending.Count == 2, "premature claim retirement");
            MountImportedRoom(store, chart, (room, game) => {
                Require(room.PendingClaims == 0 &&
                        store.Requests.SequenceEqual(new[] { (1u, player), (1u, player), (0u, player) }) &&
                        store.Recorded.SetEquals(new[] { (0u, player), (1u, player) }), "duplicate or misdirected claim");
                try
                {
                    using var stale = room.Reserve(new Guid(owner), pending: false);
                    throw new InvalidDataException("Former recipient claimed a replacement seat.");
                }
                catch (RoomDeniedException e) when (e.Reason == RoomDenial.UnknownTicket) { }
                using var held = room.Reserve(before.Accounts[0].Ticket, pending: false);
                var initial = room.JoinLocal(held);
                Require(initial.Ack == 1 && initial.Run == 2 && held.Seat == 0 &&
                        game.Player(0).Trophies == 0, "new arrival inherited the old award");
                CheckRecoveredDelta(initial, held.ExchangeLocal(new Command(2, default, 0)));
            });
            Require(RoomSave.Decode(store.Bytes).Pending.Count == 0, "claim queue did not retire");
            MountImportedRoom(store, chart, (room, game) =>
                Require(room.PendingClaims == 0 && store.Requests.Count == 3 && game.Player(0).Trophies == 0 &&
                        !game.Won && game.Run == 2, "replayed a retired claim"));
            Require(Sha(candidate) == current.Sha256, "changed candidate after restart");
        }

        static void CheckRecoveredDelta(RoomFrame initial, RoomFrame next)
        {
            var codec = new RoomDelta();
            var change = codec.Encode(initial, next);
            Require(next.Ack == initial.Ack + 1 && next.Tick == initial.Tick + 1 &&
                    change[RoomDelta.Header] == 1 && !RoomDelta.TryRead(change, default, out _),
                    "delta accepted without an imported baseline");
            Reject(() => RoomDelta.TryRead(change, initial, out _, requireFull: true), "delta during recovery");
            Require(RoomDelta.TryRead(RoomDelta.Full(initial), default, out var basis, requireFull: true) &&
                    RoomDelta.TryRead(change, basis, out var frame) && frame.Ack == next.Ack &&
                    frame.Tick == next.Tick && frame.Run == next.Run && frame.Bytes.AsSpan().SequenceEqual(next.Bytes),
                    "restored snapshot delta");
        }
    }
}
