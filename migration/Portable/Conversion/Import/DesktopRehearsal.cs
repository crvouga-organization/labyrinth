using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Delivery;
using Labyrinth.Simulation;
using static Labyrinth.Migration.Import.CheckpointImport;

namespace Labyrinth.Migration.Import
{
    // The caller owns the original session.lock and a separately authenticated
    // inventory. This callback reads an offline snapshot and never opens the
    // launcher, changes state.json or selects a release.
    public sealed partial class DesktopRehearsal
    {
        readonly string destination;
        readonly RehearsalRegister register;
        readonly ReviewedDestination[] plans;
        readonly Func<IVoyageContacts> contacts;
        readonly RemoteReservation[] returns;

        public DesktopRehearsal(string privateRoot, RehearsalRegister register,
            IReadOnlyList<ReviewedDestination> plans, Func<IVoyageContacts> contacts,
            IReadOnlyList<RemoteReservation> returns = null)
        {
            Require(register != null && contacts != null && plans != null && plans.Count <= 128 &&
                    plans.All(p => p?.Review?.Profile != null) && (returns == null || returns.Count <= 128),
                    "desktop inventory");
            this.destination = Path.GetFullPath(privateRoot);
            this.register = register;
            this.plans = plans.ToArray();
            this.contacts = contacts;
            this.returns = returns?.ToArray() ?? Array.Empty<RemoteReservation>();
        }

        public string Prepare(string originalRoot, string stateSha256, ulong activeBuild, ulong activeProfile) =>
            Prepare(originalRoot, stateSha256, activeBuild, activeProfile, null);

        internal string Prepare(string originalRoot, string stateSha256, ulong activeBuild, ulong activeProfile,
                                Action<BatchBoundary> interrupt)
        {
            string root = Path.GetFullPath(originalRoot);
            Require(!Inside(root, destination) && !Inside(destination, root) && CheckpointConverter.Hex(stateSha256, 64),
                    "overlapping desktop roots or invalid snapshot");
            var first = Capture(root, stateSha256, activeBuild, activeProfile, true);
            void Recheck()
            {
                var last = Capture(root, stateSha256, activeBuild, activeProfile, false);
                Require(first.snapshot == last.snapshot, "changed desktop snapshot");
            }
            return CheckpointConverter.Rehearse(destination, register, first.jobs, contacts, first.snapshot,
                                                 Recheck, interrupt, first.remote);
        }

        static bool Inside(string parent, string child)
        {
            string path = Path.GetRelativePath(parent, child);
            return path != ".." && !path.StartsWith("../", StringComparison.Ordinal) && !Path.IsPathRooted(path);
        }

        static void DirectoryOnly(string path)
        {
            var info = new DirectoryInfo(path);
            Require(info.Exists && info.LinkTarget == null && (info.Attributes & FileAttributes.ReparsePoint) == 0,
                    "missing or linked profile directory");
        }

        static string[] Entries(string path)
        {
            DirectoryOnly(path);
            string[] entries = Directory.EnumerateFileSystemEntries(path).Take(257).ToArray();
            Require(entries.Length <= 256, "oversize profile directory");
            Array.Sort(entries, StringComparer.Ordinal);
            return entries;
        }

        static ulong Address(string path)
        {
            string name = Path.GetFileName(path);
            if (!ulong.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) ||
                name != value.ToString(CultureInfo.InvariantCulture))
                throw new InvalidDataException("Noncanonical save directory.");
            return value;
        }

        (InstallSnapshot snapshot, RehearsalItem[] jobs, RemoteCopy[] remote) Capture(
            string root, string expected, ulong build, ulong profile, bool preserve)
        {
            DirectoryOnly(root);
            var jobs = new List<RehearsalItem>();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long bytes = 0;
            void Mark(string path, string digest) =>
                hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root, path) + "\0" + digest + "\n"));

            byte[] Read(string path, int limit)
            {
                var file = new FileInfo(path);
                Require(file.Exists && file.LinkTarget == null && (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        file.Length >= 0 && file.Length <= limit && (bytes += file.Length) <= 512L << 20,
                        "missing, linked or oversized desktop source");
                using var stream = file.OpenRead();
                var data = new byte[(int)file.Length];
                stream.ReadExactly(data);
                Require(stream.ReadByte() < 0, "changed source length");
                Mark(path, CheckpointConverter.Digest(data));
                return data;
            }

            byte[] state = Read(Path.Combine(root, "state.json"), 4096);
            Require(CheckpointConverter.Digest(state) == expected, "stale launcher state");
            var installer = LegacyProfiles.ReadState(state);
            string marker = Path.Combine(root, "ready");
            Require(!Directory.Exists(marker) && new FileInfo(marker).LinkTarget == null, "invalid readiness marker");
            byte[] ready = File.Exists(marker) ? Read(marker, 256) : Array.Empty<byte>();
            var resume = installer.Resume(ready);
            Require(resume?.Build == build && resume.Profile == profile, "wrong eligible build or profile");

            var inventory = new Dictionary<(ulong, ulong?), ReviewedDestination>();
            foreach (var plan in plans)
            {
                ReviewedHead(plan.Review);
                var source = plan.Review.Profile;
                Require(inventory.TryAdd((source.Slot, source.Authority.RequestedSeed), plan), "duplicate old profile");
            }
            void Visit(string path, ulong slot, ulong? seed)
            {
                Mark(path, "slot");
                var names = Entries(path).Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
                bool nested = !seed.HasValue && names.Remove("islands");
                if (names.Count != 0 || seed.HasValue)
                {
                    Require(names.SetEquals(seed.HasValue ? new[] { "island.save", "solo.ticket", "chart.digest" }
                        : new[] { "island.save", "solo.ticket" }), "partial or unknown profile");
                    if (!inventory.Remove((slot, seed), out var plan))
                        throw new InvalidDataException("Unreviewed desktop history.");
                    var review = plan.Review;
                    var original = Read(Path.Combine(path, "island.save"), CheckpointConverter.LocalLimit);
                    Require(review.Room.Original.Bytes == original.Length &&
                            review.Room.Original.Sha256 == CheckpointConverter.Digest(original), "changed profile authority");
                    byte[] seat = Read(Path.Combine(path, "solo.ticket"), 256);
                    byte[] pack = null, stamp = null;
                    if (seed.HasValue)
                    {
                        string islands = Path.Combine(root, "islands");
                        string chart = Path.Combine(islands, seed.Value.ToString(CultureInfo.InvariantCulture));
                        string survey = Path.Combine(chart, "cartography");
                        DirectoryOnly(islands);
                        DirectoryOnly(chart);
                        DirectoryOnly(survey);
                        pack = Read(Path.Combine(survey, "island.pack"), Contracts.Rules.ChartLimit);
                        stamp = Read(Path.Combine(path, "chart.digest"), 32);
                    }
                    if (preserve)
                    {
                        string backup = CheckpointConverter.PreserveAuthority(destination, review.ScopeSha256,
                                                                             original, review.Room.Original);
                        jobs.Add(new RehearsalItem(review, backup, plan.Importer, plan.Chart, plan.Lookup,
                                                   new DesktopCopy(state, ready, seat, pack, stamp)));
                    }
                }
                if (nested)
                    foreach (var entry in Entries(Path.Combine(path, "islands")))
                        Visit(entry, slot, Address(entry));
            }

            var slots = new HashSet<ulong>();
            foreach (string path in Entries(Path.Combine(root, "saves")))
            {
                ulong id = Address(path);
                Require(id > 0 && id <= installer.Sequence && slots.Add(id), "ambiguous source slot");
                Visit(path, id, null);
            }
            foreach (var pointer in new[] { installer.Active, installer.Previous, installer.Testing })
                Require(pointer == null || slots.Contains(pointer.Profile), "missing installation slot");
            Require(inventory.Count == 0, "missing reviewed history");
            var remote = RemoteCopies(root, Read);
            var snapshot = new InstallSnapshot(expected, build, profile, Convert.ToHexStringLower(hash.GetHashAndReset()));
            return (snapshot, jobs.ToArray(), remote);
        }
    }
}
