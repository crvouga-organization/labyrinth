using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Delivery;
using Labyrinth.Session;
using static Labyrinth.Migration.Import.CheckpointImport;

namespace Labyrinth.Migration.Import
{
    // Obtain the canonical endpoint/key pair and actual history from the
    // independently verified account inventory. A filename alone proves neither.
    public sealed record RemoteReservation(string Room, string OldKey, string ConfirmedKey, Guid History,
        string PlayerSha256, OriginalReceipt Original);

    public sealed record ReturnReceipt(string OriginalSha256, bool FromPending, string TicketKey,
                                       string TicketSha256, Guid History);
    internal sealed record RemoteCopy(ReturnReceipt Receipt, byte[] Bytes);

    public sealed partial class DesktopRehearsal
    {
        RemoteCopy[] RemoteCopies(string root, Func<string, int, byte[]> read)
        {
            string directory = Path.Combine(root, "remote");
            var sources = new Dictionary<string, RemoteReservation>(StringComparer.Ordinal);
            foreach (var item in returns)
                Require(item != null && item.History != Guid.Empty && CheckpointConverter.Hex(item.OldKey, 64) &&
                        CheckpointConverter.Hex(item.PlayerSha256, 64) && item.Original?.Bytes == 48 &&
                        sources.TryAdd(item.OldKey, item), "ambiguous remote inventory");
            if (!Directory.Exists(directory))
            {
                Require(!File.Exists(directory) && new DirectoryInfo(directory).LinkTarget == null &&
                        sources.Count == 0, "missing remote directory");
                return Array.Empty<RemoteCopy>();
            }
            DirectoryOnly(directory);
            var copies = new List<RemoteCopy>();
            var keys = new HashSet<string>();
            const UnixFileMode shared = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
                                        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
            Require(!OperatingSystem.IsWindows() && (File.GetUnixFileMode(directory) & shared) == 0,
                    "remote directory is not private");
            foreach (var path in Entries(directory))
            {
                Require(new FileInfo(path).LinkTarget == null && !OperatingSystem.IsWindows() &&
                        (File.GetUnixFileMode(path) & shared) == 0, "nonprivate remote reservation");
                string key = Path.GetFileNameWithoutExtension(path);
                string extension = Path.GetExtension(path);
                Require(CheckpointConverter.Hex(key, 64), "invalid remote file key");
                if (extension == ".lease")
                {
                    Require(read(path, 0).Length == 0, "unexpected lease data");
                    continue;
                }
                if (extension is not (".ticket" or ".pending") || !sources.Remove(key, out var source))
                    throw new InvalidDataException("Unresolved or partial remote reservation.");
                byte[] bytes = read(path, 48);
                Require(CheckpointConverter.Digest(bytes) == source.Original.Sha256 && bytes.Length == 48 &&
                        CheckpointConverter.Digest(bytes.AsSpan(32)) == source.PlayerSha256,
                        "changed remote account");
                var ticket = LegacyProfiles.ReadRemoteTicket(bytes, Convert.FromHexString(source.OldKey));
                string endpoint = RoomGuest.Scope(RoomClient.Resolve(source.Room));
                Require(endpoint != null, "unverified hosted invitation");
                string name = null;
                byte[] data = null;
                var guest = new RoomGuest((_, _) => { }, _ => { },
                    loadTicket: _ => null, saveTicket: (k, b) => { name = k; data = b; });
                guest.UseReturnTicket(source.Room, ticket.ToString(CultureInfo.InvariantCulture));
                using (var admission = new RoomGuest.Admission(guest, endpoint, source.History))
                {
                    Require(admission.Ticket == ReturnTicket(ticket) && !admission.Pending, "changed return account");
                    admission.Commit();
                }
                Require(data?.Length == 97 && CheckpointConverter.Hex(name, 64) && name == source.ConfirmedKey && keys.Add(name),
                        "conflicting hosted destination");
                copies.Add(new RemoteCopy(new ReturnReceipt(source.Original.Sha256, extension == ".pending",
                    name, CheckpointConverter.Digest(data), source.History), data));
            }
            Require(sources.Count == 0, "missing registered remote account");
            return copies.ToArray();
        }
    }
}
