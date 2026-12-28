using System;
using System.IO;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static partial class RoomEvidence
        {
            internal static void Histories(string root)
            {
                var east = new Source(First);
                var west = new Source(First);
                string cache = Path.Combine(root, "shared-cache");
                var profile = new Profile(east, cache);
                using var a = new FileRoomStore(Path.Combine(root, "one"));
                using var b = new FileRoomStore(Path.Combine(root, "two"));
                using var first = east.Open(a);
                using var second = west.Open(b);
                using var source = Listen(first);
                using var other = Listen(second);
                Require(first.History != second.History && first.Chart.Digest.Span.SequenceEqual(second.Chart.Digest.Span)
                    && a.ReadChart().AsSpan().SequenceEqual(b.ReadChart()), "chart identity confused with room identity");

                using (var client = Join(first, source, profile))
                {
                    Drive(first, client.ExchangeAsync(new Command(17, default, 0, action: Verb.Call)));
                    client.CloseAsync().GetAwaiter().GetResult();
                }
                Until(first, () => source.Connections == 0 && east.Game.Online == 0);
                string file = Directory.GetFiles(cache).Single();
                Require(Path.GetFileName(file) == Convert.ToHexStringLower(first.Chart.Digest.Span) + ".chart",
                        "cache not bound to the digest");
                DateTime marker = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(file, marker);
                var previous = profile.Files.Single().Value;
                using (var client = Join(second, other, profile))
                {
                    Require(profile.Files.Count == 2 && client.Frame.Ack == 0 && west.Game.Accepted == 0 &&
                        east.Game.Accepted == 1 && File.GetLastWriteTimeUtc(file) == marker, "warm cache rewrote history");
                    var firstAccount = RoomSave.Decode(a.ReadCheckpoint()).Accounts[0];
                    var another = RoomSave.Decode(b.ReadCheckpoint()).Accounts[0];
                    Require(firstAccount.Ticket != another.Ticket, "same-seed rooms shared tickets");
                    Denied(() => second.Reserve(firstAccount.Ticket, false), RoomDenial.UnknownTicket);
                }
                Until(second, () => other.Connections == 0 && west.Game.Online == 0);
                var copied = new RoomGuest(east.Verify, _ => { }, loadTicket: _ => previous, saveTicket: (_, _) => { });
                Reject(() => RoomClient.ConnectLocal(second, copied), "ticket copied from another room");
                byte[] damage = File.ReadAllBytes(file);
                damage[31] ^= 1;
                File.WriteAllBytes(file, damage);
                using (var back = Join(first, source, profile))
                    Require(back.Frame.Ack == 17 && File.ReadAllBytes(file).AsSpan().SequenceEqual(east.Bytes),
                            "corrupt cache mounted or new history selected");
                Until(first, () => source.Connections == 0 && east.Game.Online == 0);
                string unavailable = Path.Combine(root, "unwritable-cache");
                File.WriteAllBytes(unavailable, new byte[] { 1 });
                using var transient = Join(first, source, new Profile(east, unavailable));
                Require(transient.Chart.Bytes.Span.SequenceEqual(east.Bytes), "unavailable cache prevented verified play");
                Console.WriteLine("Two same-seed rooms preserved separate histories, seats and acknowledgements. " +
                                  "Cold, cached, corrupt and unavailable caches passed.");
            }

            internal static void Damage(string root)
            {
                var seed = new Source(32);
                string directory = Path.Combine(root, "damage");
                using var store = new FileRoomStore(directory);
                Reject(() => RoomAuthority.Open(store, 32, _ => seed.Bytes,
                    (_, _) => throw new InvalidDataException("rejected chart"), seed.Mount), "unverified chart");
                Require(store.ReadChart() == null && store.ReadCheckpoint() == null, "premature publication");
                store.PublishChart(seed.Bytes); // interrupted between the two writes
                using (var recovery = seed.Open(store))
                    Require(recovery.Generation == 1 && seed.Creates == 0, "regenerated interrupted publication");
                var save = store.ReadCheckpoint();
                var record = RoomSave.Decode(save);
                var original = store.ReadChart();
                store.WriteCheckpoint(save);
                record.Generation = 0;
                Throws<IOException>(() => store.WriteCheckpoint(record.Encode(new byte[] { 9 })),
                                    "changed bytes at same generation");
                Reject(() => RoomAuthority.Open(store, 0, seed.Create, seed.Verify, seed.Mount), "wrong seed");
                Require(save.AsSpan().SequenceEqual(store.ReadCheckpoint()), "failed operation changed durable progress");
                var wrong = (byte[])original.Clone();
                wrong[0] ^= 1;
                Throws<IOException>(() => store.PublishChart(wrong), "replacement chart");
                string chart = Path.Combine(directory, "room.chart");
                File.WriteAllBytes(chart, wrong);
                Reject(() => seed.Open(store), "modified chart");
                File.Delete(chart);
                Reject(() => seed.Open(store), "missing original chart");
                File.WriteAllBytes(chart, original);
                foreach (var broken in new[] { save[..^1], save.Concat(new byte[] { 0 }).ToArray(), new byte[] { 1 } })
                    Reject(() => RoomSave.Decode(broken), "invalid room envelope");
                save[save.Length / 2] ^= 1;
                string path = Path.Combine(directory, "room.save");
                File.WriteAllBytes(path, save);
                Reject(() => seed.Open(store), "damaged checkpoint");
                Require(save.AsSpan().SequenceEqual(store.ReadCheckpoint()) && seed.Creates == 0,
                        "damaged history was overwritten");

                int overhead = record.Encode(new byte[1]).Length - 1;
                byte[] exact = record.Encode(new byte[Rules.SaveLimit - overhead]);
                Require(exact.Length == Rules.SaveLimit && RoomSave.Decode(exact).Payload.Length == Rules.SaveLimit - overhead,
                        "checkpoint ceiling");
                Reject(() => record.Encode(new byte[Rules.SaveLimit - overhead + 1]), "oversize checkpoint");
                record.Generation = RoomLimits.LastGeneration - 1;
                var maximum = RoomSave.Decode(record.Encode(new byte[] { 1 }));
                Require(maximum.Generation == RoomLimits.LastGeneration, "last exact JS generation");
                Reject(() => maximum.Encode(new byte[] { 1 }), "generation overflow");
                using (var file = File.Create(chart)) file.SetLength(Rules.ChartLimit + 1L);
                Reject(() => store.ReadChart(), "oversize chart");
                Console.WriteLine("Immutable publication, interrupted creation, corruption, generation and byte ceilings passed.");
            }

            internal static void BinaryBounds()
            {
                var c = new Command(ulong.MaxValue, new Point(0.6f, 0.8f), -2, 1.5f, Verb.ResetWeight, 3, 255);
                byte[] valid = RoomWire.Input(c);
                Require(RoomWire.ReadInput(valid).Equals(c), "command lost precision");
                // Preserve every bit of the original little-endian writer,
                // even where comparing float values would hide a difference.
                var edge = new Command(0x0807060504030201UL, new Point(-0f, float.Epsilon), 10000, -1.55f, Verb.Lamp, 2, 199);
                foreach (var input in new[] { default, c, edge })
                {
                    byte[] expected = RoomWire.Packet(w =>
                    {
                        w.Write(input.Sequence);
                        w.Write(input.Walk.X); w.Write(input.Walk.Z);
                        w.Write(input.Yaw); w.Write(input.Pitch);
                        w.Write((uint)input.Action); w.Write(input.Slot); w.Write(input.Loud);
                    });
                    Require(RoomWire.Input(input).AsSpan().SequenceEqual(expected), "changed room input bytes");
                }
                Require(RoomWire.ReadInput(valid).Equals(c), "later input overwrote a pending command");
                Reject(() => RoomWire.ReadInput(valid[..^1]), "truncated input");
                Reject(() => RoomWire.ReadInput(valid.Concat(new byte[1]).ToArray()), "input trailer");
                valid[25] = 1;
                Reject(() => RoomWire.ReadInput(valid), "truncated action enum");
                Reject(() => RoomWire.Input(new Command(1, default, float.NaN)), "nonfinite input");
                Reject(() => new RoomFrame(1, 1, 1, new byte[RoomLimits.Snapshot + 1]), "oversize snapshot");
                var source = new Source(33);
                var chart = new RoomChart(source.Seed, source.Bytes);
                var packed = RoomTransfer.Compress(chart);
                Reject(() => RoomTransfer.Expand(packed[..(packed.Length / 2)], chart.Seed, chart.Hash,
                                                chart.Bytes.Length), "short transfer");
                Reject(() => RoomTransfer.Expand(packed.Concat(new byte[1]).ToArray(), chart.Seed, chart.Hash,
                                                chart.Bytes.Length), "hidden chart trailer");
                Reject(() => RoomTransfer.Expand(packed[..^1], chart.Seed, chart.Hash, chart.Bytes.Length),
                       "missing final DEFLATE byte");
                Reject(() => RoomTransfer.Expand(packed, chart.Seed, chart.Hash, chart.Bytes.Length - 1), "inflation overflow");
                Reject(() => RoomTransfer.Expand(packed, chart.Seed, new byte[32], chart.Bytes.Length), "wrong digest");
                Reject(() => RoomTransfer.Expand(packed, chart.Seed, chart.Hash, Rules.ChartLimit + 1), "oversize expansion");
                foreach (int size in new[] { 1, 2, 8191, 8192, 8193, RoomLimits.Chunk, RoomLimits.Window * RoomLimits.Chunk })
                {
                    var data = new byte[size];
                    foreach (bool compressible in new[] { true, false })
                    {
                        if (!compressible) new Random(19).NextBytes(data);
                        var item = new RoomChart(0, data);
                        var transfer = RoomTransfer.Compress(item);
                        Require(RoomTransfer.Expand(transfer, item.Seed, item.Hash, data.Length).Bytes.Span.SequenceEqual(data),
                            "chunk boundary changed a chart");
                        Reject(() => RoomTransfer.Expand(transfer.Concat(new byte[1]).ToArray(), 0, item.Hash, size),
                            "chart trailer");
                        Reject(() => RoomTransfer.Expand(transfer[..^1], 0, item.Hash, size), "deflate truncation");
                    }
                }
                var guest = new RoomGuest(source.Verify, _ => { });
                foreach (string invalid in new[] { "", "0", "+1", "00", "3.5", " 1", "340282366920938463463374607431768211456" })
                    Reject(() => guest.UseReturnTicket("west", invalid), "noncanonical private import");
                guest.UseReturnTicket("west", "340282366920938463463374607431768211455");
                Guid id = Guid.NewGuid();
                Denied(() => new RoomGuest.Admission(guest, RoomGuest.Scope(RoomClient.Resolve("east")), id),
                       RoomDenial.WrongRoom);
                using var imported = new RoomGuest.Admission(guest, RoomGuest.Scope(RoomClient.Resolve("west")), id);
                Require(imported.Ticket.ToByteArray().All(x => x == 255), "lost decimal ticket precision");
                Reject(() => RoomWire.ValidateBuild(new PlayBuild(1, Build.Revision, 13, Build.Content, 2, 1), null),
                       "stale build metadata");
                Reject(() => RoomWire.ValidateBuild(Build, new byte[32]), "wrong build fingerprint");
            }
        }
    }
}
