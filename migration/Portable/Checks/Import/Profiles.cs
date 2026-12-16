using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckSoloProfile(CheckpointImport target, RoomChart chart, byte[] candidate, AuthorityReceipt current,
                                     byte[] oldChart = null, byte[] oldStamp = null)
        {
            var installer = JsonSerializer.SerializeToUtf8Bytes(new {
                active = new { build = 10, profile = 2 }, previous = new { build = 9, profile = 1 },
                testing = new { build = 11, profile = 3 }, staged = 11, blocked = (ulong?)null,
                high = 11, digest = new string('a', 64), sequence = 3
            });
            var ready = Encoding.ASCII.GetBytes("ready");
            var ticket = Encoding.ASCII.GetBytes(FormerPlayer.ToString(CultureInfo.InvariantCulture));
            var pin = new ProfileBinding(current.Source, new OriginalReceipt(installer.Length, Sha(installer)),
                new OriginalReceipt(ticket.Length, Sha(ticket)), Sha(ready), 11, 3,
                new Guid("40000000-0000-4000-8000-000000000009"));
            bool seeded = current.Source.RequestedSeed.HasValue;
            var seat = target.PrepareSoloTicket(pin, installer, ready, ticket, current, candidate, out var profile,
                                                oldChart, oldStamp);
            Require(profile.Seat == 0 && profile.Resume && profile.Role == InstallRole.Testing &&
                    Sha(seat) == profile.TicketSha256, "installer selected wrong trial");
            var pending = pin with { ReadySha256 = Sha(Array.Empty<byte>()) };
            var copy = target.PrepareSoloTicket(pending, installer, default, ticket, current, candidate, out var inactive,
                                                oldChart, oldStamp);
            Require(!inactive.Resume && inactive.Role == InstallRole.Testing && seat.AsSpan().SequenceEqual(copy),
                    "interrupted trial discarded a reservation");
            Reject(() => target.PrepareSoloTicket(pin, installer, default, ticket, current, candidate, out _),
                   "changed readiness after inventory");
            Reject(() => target.PrepareSoloTicket(pin with { Build = 9 }, installer, ready, ticket, current, candidate, out _),
                   "misplaced profile slot");
            var wrong = Encoding.ASCII.GetBytes(NewPlayer.ToString(CultureInfo.InvariantCulture));
            var rival = pin with { SoloTicket = new OriginalReceipt(wrong.Length, Sha(wrong)) };
            Reject(() => target.PrepareSoloTicket(rival, installer, ready, wrong, current, candidate, out _, oldChart, oldStamp),
                   "orphan solo ticket became a new player");
            if (seeded)
            {
                Reject(() => target.PrepareSoloTicket(pin, installer, ready, ticket, current, candidate, out _),
                       "absent generated chart");
                Reject(() => target.PrepareSoloTicket(pin, installer, ready, ticket, current, candidate, out _,
                                                       oldChart, new byte[32]), "mismatched saved chart stamp");
                var changed = oldChart.ToArray();
                changed[22] ^= 1;
                Reject(() => target.PrepareSoloTicket(pin, installer, ready, ticket, current, candidate, out _,
                                                       changed, oldStamp), "changed chart with original footer");
            }
            else Reject(() => target.PrepareSoloTicket(pin, installer, ready, ticket, current, candidate, out _,
                                                        new byte[32]), "unseeded profile acquired a chart");

            WithPrivateRoot(root => {
                string directory = Path.Combine(root, "profiles");
                string id = pin.Destination.ToString("D");
                string folder = Path.Combine(directory, id);
                Directory.CreateDirectory(folder);
                Tickets.Save(folder, profile.TicketKey, seat);
                Require(SoloProfile.List(directory).Count == 0, "partial profile exposed");
                using (var files = new FileRoomStore(folder))
                {
                    if (seeded) files.PublishChart(chart.Bytes.ToArray());
                    files.WriteCheckpoint(candidate);
                }
                var listing = SoloProfile.List(directory).Single();
                Require(listing.Id == id && listing.Seed == current.Source.RequestedSeed, "profile changed identity");
                ulong expected = RoomSave.Decode(candidate).Generation;
                for (int reopen = 0; reopen < 2; reopen++)
                {
                    using var saved = new SoloProfile(directory, PlayRequest.Continue(id));
                    Require(RoomSave.Decode(saved.ReadCheckpoint()).Generation == expected, "stale profile generation");
                    MountImportedRoom(saved, chart, (room, game) => {
                        var guest = new RoomGuest((seed, bytes) =>
                            Require(seed == chart.Seed && bytes.AsSpan().SequenceEqual(chart.Bytes.Span), "profile chart"),
                            _ => { }, profile: id, loadTicket: saved.ReadTicket, saveTicket: saved.WriteTicket);
                        using var client = RoomClient.ConnectLocal(room, guest);
                        Require(client.Seat == 0 && game.Player(0).Trophies == (seeded ? 0u : 2u) && game.Run == current.Run &&
                                !game.Won && room.PendingClaims == 0, "changed solo progress");
                        var initial = client.Frame;
                        CheckRecoveredDelta(initial, client.ExchangeLocal(new Command(initial.Ack + 1, default, 0)));
                    });
                    saved.Publish(CancellationToken.None);
                    var next = RoomSave.Decode(File.ReadAllBytes(Path.Combine(folder, "room.save")));
                    Require(next.Generation > expected && next.History == pin.Authority.History &&
                            next.Pending.Count == 0 && Tickets.Load(folder, profile.TicketKey).AsSpan().SequenceEqual(seat) &&
                            (!seeded || File.ReadAllBytes(Path.Combine(folder, "room.chart")).AsSpan().SequenceEqual(chart.Bytes.Span)),
                            "profile restart replaced its history");
                    expected = next.Generation;
                }
            });
        }
    }
}
