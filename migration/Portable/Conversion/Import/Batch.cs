using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Import;
using Labyrinth.Session;
using Labyrinth.Simulation;
using static Labyrinth.Migration.Import.CheckpointImport;

namespace Labyrinth.Migration.Checkpoints
{
    public sealed record InstallSnapshot(string StateSha256, ulong Build, ulong Profile, string ContentsSha256);
    public sealed record VerifiedHistory(SourceHead Source, AuthorityReceipt Authority, ProfileReceipt Profile,
                                         int ChartBytes);
    public sealed record VerifiedBatch(int Schema, InstallSnapshot Installer, VerifiedHistory[] Histories,
                                       ReturnReceipt[] Returns);
    internal enum BatchBoundary { BeforeRename, AfterRename }

    public static partial class CheckpointConverter
    {
        // One private root per independently fenced batch. Only this directory
        // is visible to the recovery reader, never to the installed player.
        public const string VerifiedDirectory = "verified-v1";
        const string Manifest = "manifest.json";

        public static string PreserveAuthority(string privateRoot, string scopeSha256, ReadOnlyMemory<byte> original,
                                               OriginalReceipt expected)
        {
            if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            Require(Hex(scopeSha256, 64), "invalid source scope");
            string root = PrivateRoot(privateRoot);
            string parent = Path.Combine(root, "originals");
            Directory.CreateDirectory(parent, OwnerDirectory);
            string path = Path.Combine(PrivateRoot(parent), scopeSha256);
            Directory.CreateDirectory(path, OwnerDirectory);
            Preserve(path, original, expected);
            Sync(parent);
            Sync(root);
            return path;
        }

        public static string RehearseRooms(string privateRoot, RehearsalRegister register,
            IReadOnlyList<ReviewedDestination> rooms, Func<IVoyageContacts> contacts)
        {
            Require(rooms != null && rooms.Count is > 0 and <= 128 &&
                    rooms.All(r => r?.Review != null && r.Review.Profile == null), "room inventory");
            string snapshots = PrivateRoot(Path.Combine(PrivateRoot(privateRoot), "originals"));
            var jobs = rooms.Select(r => new RehearsalItem(r.Review,
                Path.Combine(snapshots, r.Review.ScopeSha256), r.Importer, r.Chart, r.Lookup, null));
            return Rehearse(privateRoot, register, jobs.ToArray(), contacts, null, null, null);
        }

        internal static string Rehearse(string privateRoot, RehearsalRegister register, RehearsalItem[] jobs,
            Func<IVoyageContacts> contacts, InstallSnapshot installer, Action recheck, Action<BatchBoundary> interrupt,
            RemoteCopy[] remote = null)
        {
            if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            string root = PrivateRoot(privateRoot);
            using var lease = Fence(root);
            Require(register != null && contacts != null && jobs.Length <= 128 &&
                    (jobs.Length != 0 || installer != null) &&
                    jobs.All(j => j?.Review != null && j.Chart != null && j.Importer != null && j.Lookup != null &&
                        (j.Review.Profile != null) == (installer != null) && (j.Desktop != null) == (installer != null)),
                    "incomplete batch");
            var ordered = jobs.OrderBy(j => j.Review.ScopeSha256, StringComparer.Ordinal).ToArray();
            var heads = ordered.Select(j => ReviewedHead(j.Review)).ToArray();
            Require(heads.Select(h => h.ScopeSha256).Distinct().Count() == jobs.Length &&
                    ordered.Select(j => j.Review.Room.History).Distinct().Count() == jobs.Length &&
                    (installer == null || ordered.Select(j => j.Review.Profile.Destination).Distinct().Count() == jobs.Length),
                    "repeated origin or destination");
            register.Confirm(heads);
            string ready = Path.Combine(root, VerifiedDirectory);
            string stage = Path.Combine(root, ".batch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage, OwnerDirectory);
            try
            {
                var histories = new VerifiedHistory[ordered.Length];
                for (int i = 0; i < ordered.Length; i++)
                {
                    histories[i] = PrepareHistory(stage, ordered[i], heads[i]);
                    Require(heads[i] == ReviewedHead(ordered[i].Review), "changed source review");
                }
                remote ??= Array.Empty<RemoteCopy>();
                if (remote.Length != 0)
                {
                    string tickets = Path.Combine(stage, "rooms");
                    Directory.CreateDirectory(tickets, OwnerDirectory);
                    foreach (var copy in remote) Write(tickets, copy.Receipt.TicketKey + ".ticket", copy.Bytes);
                }
                foreach (string group in Directory.EnumerateDirectories(stage)) Sync(group);
                var batch = new VerifiedBatch(1, installer, histories, remote.Select(r => r.Receipt).ToArray());
                byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(batch, Format);
                Require(manifest.Length <= Rules.SaveLimit, "oversize batch receipt");
                string seal = Digest(manifest);
                Write(stage, Manifest, manifest);
                VerifyBatch(stage, seal, contacts);
                Sync(stage);
                bool retry = Directory.Exists(ready);
                if (retry) VerifyBatch(ready, seal, contacts);
                else Require(!File.Exists(ready) && new DirectoryInfo(ready).LinkTarget == null, "occupied batch name");
                interrupt?.Invoke(BatchBoundary.BeforeRename);
                recheck?.Invoke();
                for (int i = 0; i < ordered.Length; i++)
                {
                    var job = ordered[i];
                    Require(ReviewedHead(job.Review) == heads[i], "revised ownership before publication");
                    Recover(job.PrivateOriginal, job.Review.Room.Original);
                }
                register.Confirm(heads, () => {
                    if (!retry) Directory.Move(stage, ready);
                    interrupt?.Invoke(BatchBoundary.AfterRename);
                    Sync(root);
                });
                VerifyBatch(ready, seal, contacts);
                return seal;
            }
            finally
            {
                // Only our unpublished random directory can be removed.
                if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            }
        }

        [UnsupportedOSPlatform("windows")]
        static VerifiedHistory PrepareHistory(string stage, RehearsalItem item, SourceHead head)
        {
            var importer = item.Importer;
            var review = item.Review;
            var awards = importer.Reconcile(item);
            var bytes = importer.PrepareAuthority(item.PrivateOriginal, review.Room, item.Chart, item.Lookup,
                out var authority, awards, item.Desktop == null ? Rules.SaveLimit : LocalLimit);
            byte[] seat = null;
            ProfileReceipt profile = null;
            if (item.Desktop is DesktopCopy source)
                seat = importer.PrepareSoloTicket(review.Profile, source.Installer, source.Ready, source.Ticket,
                    authority, bytes, out profile, source.OldChart, source.Stamp);

            var entry = new VerifiedHistory(head, authority, profile, item.Chart.Bytes.Length);
            string group = Path.Combine(stage, Group(entry));
            Directory.CreateDirectory(group, OwnerDirectory);
            string folder = Path.Combine(group, Id(entry));
            Directory.CreateDirectory(folder, OwnerDirectory);
            Write(folder, ChartFile(entry), item.Chart.Data);
            if (profile != null) Write(folder, profile.TicketKey + ".ticket", seat);
            Write(folder, "room.save", bytes);
            Sync(folder);
            return entry;
        }

        static string Group(VerifiedHistory entry) => entry.Profile == null ? "rooms" :
            entry.Profile.Resume ? "profiles" : "inactive";
        static string Id(VerifiedHistory entry) =>
            (entry.Profile?.Source.Destination ?? entry.Authority.Source.History).ToString("D");
        static string ChartFile(VerifiedHistory entry) =>
            entry.Authority.Source.RequestedSeed.HasValue ? "room.chart" : "catalogue.chart";

        // The independent receipt authenticates the manifest before parsing.
        // No original source, old chart resolver or account service is needed.
        public static VerifiedBatch ReopenBatch(string privateRoot, string expectedSha256, Func<IVoyageContacts> contacts)
            => VerifyBatch(Path.Combine(PrivateRoot(privateRoot), VerifiedDirectory), expectedSha256, contacts);

        static VerifiedBatch VerifyBatch(string directory, string expected, Func<IVoyageContacts> contacts)
        {
            string folder = PrivateRoot(directory);
            var file = new FileInfo(Path.Combine(folder, Manifest));
            Require(Hex(expected, 64) && file.Exists && file.LinkTarget == null &&
                    file.Length is > 0 and <= Rules.SaveLimit, "missing batch manifest");
            byte[] record = ReadFile(folder, Manifest, (int)file.Length);
            Require(Digest(record) == expected, "conflicting batch receipt");
            var batch = JsonSerializer.Deserialize<VerifiedBatch>(record, Format);
            Require(batch?.Schema == 1 && batch.Histories?.Length <= 128 && batch.Returns?.Length <= 128 &&
                    (batch.Installer != null || batch.Returns.Length == 0) && contacts != null &&
                    record.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(batch, Format)),
                    "invalid batch projection");
            var groups = batch.Histories.GroupBy(Group).ToArray();
            var names = groups.Select(g => g.Key).Append(Manifest).ToList();
            if (batch.Returns.Length != 0)
            {
                names.Add("rooms");
                string tickets = PrivateRoot(Path.Combine(folder, "rooms"));
                CheckContents(tickets, batch.Returns.Select(t => t.TicketKey + ".ticket"));
                foreach (var ticket in batch.Returns)
                {
                    Require(Hex(ticket.TicketKey, 64), "invalid hosted ticket name");
                    var data = ReadFile(tickets, ticket.TicketKey + ".ticket", 97);
                    Require(Digest(data) == ticket.TicketSha256 &&
                            data.AsSpan(0, 32).SequenceEqual(Convert.FromHexString(ticket.TicketKey)) &&
                            new Guid(data.AsSpan(32, 16)) == ticket.History && data[64] == 0 &&
                            data.AsSpan(65).SequenceEqual(RoomBytes.Hash(data, 65)), "damaged hosted ticket");
                }
            }
            CheckContents(folder, names);
            foreach (var group in groups)
            {
                string path = PrivateRoot(Path.Combine(folder, group.Key));
                CheckContents(path, group.Select(Id));
                foreach (var entry in group)
                    VerifyHistory(PrivateRoot(Path.Combine(path, Id(entry))), entry, contacts);
            }
            return batch;
        }

        static void CheckContents(string folder, IEnumerable<string> allowed)
        {
            var entries = new HashSet<string>(allowed, StringComparer.Ordinal);
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
                Require(entries.Remove(Path.GetFileName(path)), "unexpected batch content");
            Require(entries.Count == 0, "incomplete batch content");
        }

        static void VerifyHistory(string folder, VerifiedHistory entry, Func<IVoyageContacts> contacts)
        {
            var proof = entry.Authority;
            Require(proof.Bytes is > 0 and <= Rules.SaveLimit && entry.ChartBytes is > 0 and <= Rules.ChartLimit &&
                    entry.Source.Generation + 1 == proof.Generation && !entry.Source.Deleted &&
                    proof.Source.Original.Sha256 == entry.Source.OriginalSha256, "invalid batch history");
            var names = new List<string> { "room.save", ChartFile(entry) };
            if (entry.Profile != null)
            {
                Require(Hex(entry.Profile.TicketKey, 64), "invalid ticket key");
                names.Add(entry.Profile.TicketKey + ".ticket");
            }
            CheckContents(folder, names);
            var bytes = ReadFile(folder, "room.save", proof.Bytes);
            var chart = ReadFile(folder, ChartFile(entry), entry.ChartBytes);
            Require(Digest(bytes) == proof.Sha256 && Digest(chart) == proof.Source.RoomSha256, "damaged batch item");
            var saved = RoomSave.Decode(bytes);
            Require(saved.Generation == proof.Generation && saved.History == proof.Source.History &&
                    saved.Pending.Count == proof.Claims && saved.Seeded == proof.Source.RequestedSeed.HasValue &&
                    (!saved.Seeded || saved.Seed == proof.Source.RequestedSeed.Value) &&
                    Convert.ToHexStringLower(saved.Digest) == proof.Source.RoomSha256, "changed authority identity");
            var pair = RoomCharts.Read(saved.Seed, chart, installed: !saved.Seeded);
            using var game = Expedition.Restore(saved.Payload, pair.First, pair.Second, contacts(), new VillageLife(),
                                                chartDigest: saved.Digest);
            Require(game.Run == proof.Run && saved.Payload.AsSpan().SequenceEqual(game.Checkpoint()),
                    "unstable batch expedition");
            if (entry.Profile is not ProfileReceipt profile) return;
            var ticket = ReadFile(folder, profile.TicketKey + ".ticket", 97);
            Require(profile.Authority == proof && profile.Source.Authority == proof.Source &&
                    profile.Seat is >= 0 and < Rules.Crew && Digest(ticket) == profile.TicketSha256,
                    "changed profile receipt");
            var guest = new RoomGuest((_, _) => { }, _ => { }, profile: Id(entry),
                loadTicket: key => key == profile.TicketKey ? ticket : null,
                saveTicket: (_, _) => throw new InvalidDataException("Unexpected new ticket."));
            using var admission = new RoomGuest.Admission(guest, null, saved.History);
            Require(!admission.Pending && admission.Ticket != Guid.Empty &&
                    admission.Ticket == saved.Accounts[profile.Seat].Ticket, "different recovered owner");
        }
    }
}
