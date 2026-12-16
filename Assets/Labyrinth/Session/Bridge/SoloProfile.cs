#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // The checkpoint is the publication record. A new slot has no visible
    // history until its chart, private seat and first seated save are complete.
    internal sealed class SoloProfile : IRoomStore, IDisposable
    {
        readonly FileRoomStore files;
        readonly string directory;
        readonly bool creating;
        readonly string id;
        byte[] checkpoint, chart;
        bool committed;

        internal Task Writing { get; private set; } = Task.CompletedTask;
        internal ulong? Seed { get; private set; }
        internal string Id => id;

        static bool ProfileId(string id) => Guid.TryParseExact(id, "D", out var key) &&
            key != Guid.Empty && key.ToString("D") == id;

        internal static void CheckPath(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Unexpected link in game data.");
        }

        internal static IReadOnlyList<PlayProfile> List(string root)
        {
            var profiles = new List<(DateTime time, PlayProfile profile)>();
            if (!Directory.Exists(root)) return Array.Empty<PlayProfile>();
            foreach (string directory in Directory.EnumerateDirectories(root))
            {
                string id = Path.GetFileName(directory);
                if (!ProfileId(id)) continue;
                string path = Path.Combine(directory, "room.save");
                if (!File.Exists(path)) continue;
                ulong? seed = null;
                DateTime modified = DateTime.MinValue;
                string label;
                try
                {
                    CheckPath(directory);
                    CheckPath(path);
                    modified = File.GetLastWriteTimeUtc(path);
                    var saved = RoomSave.Decode(RoomFiles.Read(path, Rules.SaveLimit));
                    if (saved.Seeded) seed = saved.Seed;
                    label = seed.HasValue ? "Island " + seed.Value.ToString(CultureInfo.InvariantCulture) : "Fleet voyage";
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)
                {
                    // A damaged history must remain identifiable and must never become a new game.
                    label = "Unreadable voyage";
                }
                profiles.Add((modified, new PlayProfile(id, label + " · " + id.Substring(0, 8), seed)));
            }

            profiles.Sort((a, b) => a.time == b.time ? string.CompareOrdinal(a.profile.Id, b.profile.Id)
                                                      : b.time.CompareTo(a.time));
            return profiles.ConvertAll(item => item.profile).AsReadOnly();
        }

        internal SoloProfile(string root, PlayRequest request)
        {
            creating = request.Mode == PlayMode.Create;
            id = creating ? Guid.NewGuid().ToString("D") : request.ProfileId;
            if (!ProfileId(id)) throw new PlayException("Select a saved voyage.");
            var parent = new DirectoryInfo(root);
            directory = Path.Combine(parent.FullName, id);
            if (creating)
            {
                if (Directory.Exists(directory)) throw new IOException("The voyage directory is in use.");
            }
            else
            {
                CheckPath(directory);
                CheckPath(Path.Combine(directory, "room.save"));
            }

            // Keep the writer lease out of the files cloned and fingerprinted
            // during an installed update. Only the directory GUID names a slot.
            string leases = Path.Combine(parent.Parent.FullName, parent.Name + ".leases");
            files = new FileRoomStore(directory, Path.Combine(leases, id + ".lock"));
            try
            {
                if (creating) Seed = request.Seed;
                else
                {
                    checkpoint = files.ReadCheckpoint() ?? throw new InvalidDataException("Missing voyage.");
                    var save = RoomSave.Decode(checkpoint);
                    if (save.Seeded)
                    {
                        Seed = save.Seed;
                        CheckPath(Path.Combine(directory, "room.chart"));
                        chart = files.ReadChart() ?? throw new InvalidDataException("Missing island.");
                    }
                }
            }
            catch { files.Dispose(); throw; }
        }

        internal byte[] ReadTicket(string key)
        {
            if (creating) return null;
            // A missing solo ticket cannot silently create a second sailor.
            return Tickets.Load(directory, key) ?? throw new InvalidDataException("Missing private seat.");
        }

        internal void WriteTicket(string key, byte[] bytes)
        {
            if (!creating) throw new InvalidDataException("Unconfirmed saved seat.");
            Tickets.Save(directory, key, bytes);
        }

        public byte[] ReadCheckpoint() => checkpoint;
        public byte[] ReadChart() => chart;
        public void PublishChart(byte[] bytes)
        {
            if (!creating || committed || chart != null) throw new InvalidOperationException();
            chart = bytes;
        }

        public void WriteCheckpoint(byte[] bytes)
        {
            if (!committed) { checkpoint = bytes; return; }
            // Advance submits a write. The next tick waits outside simulation
            // until it succeeds. Never reorder saves or retry a failed writer.
            if (!Writing.IsCompleted) throw new InvalidOperationException("A save is already in progress.");
            Writing.GetAwaiter().GetResult();
            Writing = Task.Run(() => files.WriteCheckpoint(bytes));
        }

        internal void Publish(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (creating) files.PublishChart(chart);
            token.ThrowIfCancellationRequested();
            files.WriteCheckpoint(checkpoint);
            committed = true;
            chart = checkpoint = null;
        }

        public void Dispose()
        {
            try { Writing.GetAwaiter().GetResult(); }
            finally
            {
                files.Dispose();
                if (!committed && creating && Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }
    }

    internal static class Tickets
    {
        // RoomGuest supplies the digest of the resolved invitation and profile.
        internal static byte[] Load(string directory, string key)
        {
            string path = Path.Combine(directory, key + ".ticket");
            try
            {
                SoloProfile.CheckPath(path);
                return RoomFiles.Read(path, 256);
            }
            catch (FileNotFoundException) { return null; }
        }

        internal static void Save(string directory, string key, byte[] bytes)
        {
            string path = Path.Combine(directory, key + ".ticket");
            bool exists = File.Exists(path);
            if (exists) SoloProfile.CheckPath(path);
            RoomFiles.Publish(path, bytes, exists);
        }
    }
}
#endif
