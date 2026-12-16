using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Labyrinth.Checks.Journey;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // BLAKE3 in net/src/remote.rs and SHA-256 in RoomGuest, both over
        // wss://labyrinth.chrisvouga.dev:443/rooms/recovery-room/join\nplayer.
        const string PreviousKey = "52b95e2d64e63f778a60ba36feb3810c206b5902a6337649082ace09611d3fc9";
        const string HostedKey = "3d547d3d971f3d081be697d87835e76f017a6374f547d648c04081417d4c2676";

        static void CheckDesktopBatch(CheckpointImport target, RoomChart chart, Func<ulong, CheckpointChart> lookup,
                                      byte[] original, AuthorityBinding binding, byte[] raw = null, byte[] stamp = null)
        {
            WithPrivateRoot(source => WithPrivateRoot(output => {
                if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                byte[] state = JsonSerializer.SerializeToUtf8Bytes(new {
                    active = new { build = 11, profile = 3 }, previous = new { build = 9, profile = 1 },
                    testing = new { build = 12, profile = 4 }, staged = 12, blocked = (ulong?)null,
                    high = 12, digest = new string('a', 64), sequence = 4
                });
                File.WriteAllBytes(Path.Combine(source, "state.json"), state);
                byte[] seat = Encoding.ASCII.GetBytes(FormerPlayer.ToString(CultureInfo.InvariantCulture));
                string hash = Sha(state);
                string slots = Path.Combine(source, "saves");
                Directory.CreateDirectory(Path.Combine(slots, "1"));
                Directory.CreateDirectory(Path.Combine(slots, "4"));
                var homes = new List<ReviewedDestination>();
                foreach (ulong slot in new[] { 2UL, 3UL })
                {
                    string save = Path.Combine(slots, slot.ToString(CultureInfo.InvariantCulture));
                    if (binding.RequestedSeed.HasValue)
                    {
                        string seed = binding.RequestedSeed.Value.ToString(CultureInfo.InvariantCulture);
                        string survey = Path.Combine(source, "islands", seed, "cartography");
                        Directory.CreateDirectory(survey);
                        File.WriteAllBytes(Path.Combine(survey, "island.pack"), raw);
                        save = Path.Combine(save, "islands", seed);
                    }
                    Directory.CreateDirectory(save);
                    File.WriteAllBytes(Path.Combine(save, "island.save"), original);
                    File.WriteAllBytes(Path.Combine(save, "solo.ticket"), seat);
                    if (stamp != null) File.WriteAllBytes(Path.Combine(save, "chart.digest"), stamp);
                    var room = slot == 3 ? binding : binding with {
                        History = new Guid("00000000-1111-4222-8333-666666666666")
                    };
                    var profile = new ProfileBinding(room, new OriginalReceipt(state.Length, hash),
                        new OriginalReceipt(seat.Length, Sha(seat)), Sha(Array.Empty<byte>()), slot == 3 ? 11UL : 0UL,
                        slot, new Guid(slot == 3 ? "40000000-0000-4000-8000-000000000013" :
                                                "40000000-0000-4000-8000-000000000012"));
                    homes.Add(new ReviewedDestination(ReviewFixture(room, profile), target, chart, lookup));
                }

                const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                string remote = Path.Combine(source, "remote");
                Directory.CreateDirectory(remote, owner | UnixFileMode.UserExecute);
                string prior = Path.Combine(remote, PreviousKey + ".pending");
                byte[] data = new byte[48];
                Convert.FromHexString(PreviousKey).CopyTo(data, 0);
                BinaryPrimitives.WriteUInt128LittleEndian(data.AsSpan(32), NewPlayer);
                File.WriteAllBytes(prior, data);
                File.SetUnixFileMode(prior, owner);
                var ticket = new RemoteReservation("recovery-room", PreviousKey, HostedKey,
                    new Guid("00000000-1111-4222-8333-444444444444"), PlayerFingerprint(NewPlayer),
                    new OriginalReceipt(data.Length, Sha(data)));

                var heads = homes.Select(h => CheckpointImport.ReviewedHead(h.Review)).ToArray();
                var register = new RehearsalRegister(heads);
                DesktopRehearsal Coordinator(RemoteReservation mapped) =>
                    new DesktopRehearsal(output, register, homes, () => new SurveyContacts(), new[] { mapped });
                var callback = Coordinator(ticket);
                Func<string, string, ulong, ulong, string> prepare = callback.Prepare;
                string final = Path.Combine(output, CheckpointConverter.VerifiedDirectory);
                Reject(() => prepare(source, Fingerprint("wrong launcher"), 11, 3), "unverified starter snapshot");
                Reject(() => prepare(source, hash, 12, 4), "interrupted test slot as active");
                var missing = new DesktopRehearsal(output, register, homes.Skip(1).ToArray(),
                    () => new SurveyContacts(), new[] { ticket });
                Reject(() => missing.Prepare(source, hash, 11, 3), "omitted dormant slot");
                Reject(() => Coordinator(ticket with { Room = "foreign-room" }).Prepare(source, hash, 11, 3),
                       "redirected remote reservation");
                Reject(() => Coordinator(ticket with { PlayerSha256 = PlayerFingerprint(FormerPlayer) })
                    .Prepare(source, hash, 11, 3), "remote identity replacement");
                string stale = Path.Combine(slots, "1", "solo.ticket");
                File.WriteAllBytes(stale, seat);
                Reject(() => prepare(source, hash, 11, 3), "partial previous history");
                File.Delete(stale);
                string alias = Path.Combine(slots, "02");
                Directory.CreateSymbolicLink(alias, Path.Combine(slots, "2"));
                Reject(() => prepare(source, hash, 11, 3), "ambiguous profile path");
                Directory.Delete(alias);
                if (!binding.RequestedSeed.HasValue)
                {
                    string dormant = Path.Combine(slots, "2");
                    string detached = Path.Combine(source, "detached");
                    Directory.Move(dormant, detached);
                    Directory.CreateSymbolicLink(dormant, detached);
                    Reject(() => prepare(source, hash, 11, 3), "symlinked numeric slot");
                    Directory.Delete(dormant);
                    Directory.Move(detached, dormant);
                    string ready = Path.Combine(source, "ready");
                    Reject(() => callback.Prepare(source, hash, 11, 3, boundary => {
                        if (boundary == BatchBoundary.BeforeRename) File.WriteAllText(ready, "ready");
                    }), "changed readiness during conversion");
                    File.Delete(ready);
                }
                Require(!Directory.Exists(final), "visible partial profile batch");
                string digest = prepare(source, hash, 11, 3);
                Require(CheckpointConverter.Hex(digest, 64) && prepare(source, hash, 11, 3) == digest,
                        "non-idempotent starter receipt");
                // A cold verification cannot depend on the old tree remaining
                // mounted. Disconnect just this synthetic source for the read.
                string unavailable = Path.Combine(source, "held");
                Directory.Move(slots, unavailable);
                var batch = CheckpointConverter.ReopenBatch(output, digest, () => new SurveyContacts());
                Directory.Move(unavailable, slots);
                var selected = batch.Histories.Single(h => h.Profile.Resume);
                var inactive = batch.Histories.Single(h => !h.Profile.Resume);
                Require(batch.Installer.StateSha256 == hash && batch.Installer.Build == 11 &&
                        batch.Installer.Profile == 3 && selected.Profile.Role == InstallRole.Active &&
                        inactive.Profile.Role == InstallRole.Dormant &&
                        selected.Authority.Source.History != inactive.Authority.Source.History &&
                        selected.Profile.Source.Destination != inactive.Profile.Source.Destination,
                        "lost dormant slot or selected the wrong source");
                string id = selected.Profile.Source.Destination.ToString("D");
                Require(SoloProfile.List(Path.Combine(final, "profiles")).Single().Id == id &&
                        SoloProfile.List(Path.Combine(final, "inactive")).Single().Id != id,
                        "dormant profile exposed at startup");
                var hosted = batch.Returns.Single();
                var guest = new RoomGuest((_, _) => { }, _ => { },
                    loadTicket: key => Tickets.Load(Path.Combine(final, "rooms"), key),
                    saveTicket: (_, _) => throw new InvalidDataException("Replaced hosted ticket."));
                using var admission = new RoomGuest.Admission(guest,
                    RoomGuest.Scope(RoomClient.Resolve(ticket.Room)), ticket.History);
                Require(hosted.FromPending && hosted.TicketKey == HostedKey && !admission.Pending &&
                        admission.Ticket == CheckpointImport.ReturnTicket(NewPlayer) &&
                        File.ReadAllBytes(prior).AsSpan().SequenceEqual(data), "unrecoverable pending reservation");

                string active = Path.Combine(slots, "3");
                if (binding.RequestedSeed.HasValue)
                    active = Path.Combine(active, "islands", chart.Seed.ToString(CultureInfo.InvariantCulture));
                Require(File.ReadAllBytes(Path.Combine(active, "island.save")).AsSpan().SequenceEqual(original) &&
                        File.ReadAllBytes(Path.Combine(active, "solo.ticket")).AsSpan().SequenceEqual(seat) &&
                        Sha(File.ReadAllBytes(Path.Combine(source, "state.json"))) == hash, "modified old profile");
                string current = Path.Combine(final, "profiles", id, selected.Profile.TicketKey + ".ticket");
                File.WriteAllBytes(current, File.ReadAllBytes(Path.Combine(final, "rooms", HostedKey + ".ticket")));
                Reject(() => CheckpointConverter.ReopenBatch(output, digest, () => new SurveyContacts()),
                       "accepted unrelated ticket in a published profile");
            }));
        }
    }
}
