using System;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // Supply the private room directory, not the seed or a path from a guest.
    // The lease is separate from the files replaced during publication.
    public sealed class FileRoomStore : IRoomStore, IDisposable
    {
        readonly string chart, checkpoint;
        readonly FileStream lease;
        bool disposed;

        // Pass a stable path outside the profile when the running installation
        // verifies every profile file. All openers must use the same lease.
        public FileRoomStore(string directory, string leasePath = null)
        {
            string path = Directory.CreateDirectory(directory).FullName;
            chart = Path.Combine(path, "room.chart");
            checkpoint = Path.Combine(path, "room.save");
            string lockFile = leasePath == null ? Path.Combine(path, "room.lease") : Path.GetFullPath(leasePath);
            if (string.Equals(lockFile, chart, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(lockFile, checkpoint, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a separate room lease.");
            Directory.CreateDirectory(Path.GetDirectoryName(lockFile));
            lease = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        byte[] Read(string path, int limit)
        {
            if (disposed) throw new ObjectDisposedException(nameof(FileRoomStore));
            try { return RoomFiles.Read(path, limit); }
            catch (FileNotFoundException) { return null; }
        }

        public byte[] ReadChart() => Read(chart, Rules.ChartLimit);
        public byte[] ReadCheckpoint() => Read(checkpoint, Rules.SaveLimit);

        public void PublishChart(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > Rules.ChartLimit)
                throw new InvalidDataException("Invalid chart size.");
            byte[] previous = ReadChart();
            if (previous == null) RoomFiles.Publish(chart, bytes, false);
            else if (!previous.AsSpan().SequenceEqual(bytes))
                throw new IOException("Cannot replace the room's chart.");
        }

        public void WriteCheckpoint(byte[] bytes)
        {
            var next = RoomSave.Decode(bytes);
            byte[] previous = ReadCheckpoint();
            if (previous != null)
            {
                if (previous.AsSpan().SequenceEqual(bytes)) return;
                var old = RoomSave.Decode(previous);
                if (old.Generation >= next.Generation || old.History != next.History ||
                    old.Seeded != next.Seeded || old.Seed != next.Seed ||
                    !old.Digest.AsSpan().SequenceEqual(next.Digest))
                    throw new IOException("Conflicting room checkpoint.");
            }
            else if (next.Seeded && !File.Exists(chart))
                throw new IOException("Publish the chart before the checkpoint.");
            RoomFiles.Publish(checkpoint, bytes, previous != null);
        }

        public void Dispose()
        {
            disposed = true;
            lease.Dispose();
        }
    }

    internal static class RoomFiles
    {
        internal static byte[] Read(string path, int limit)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            long length = file.Length;
            if (length <= 0 || length > limit) throw new InvalidDataException("Invalid room file length.");
            byte[] bytes = new byte[(int)length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int read = file.Read(bytes, offset, bytes.Length - offset);
                if (read == 0) throw new EndOfStreamException();
                offset += read;
            }
            if (file.ReadByte() != -1) throw new InvalidDataException("Room file changed during read.");
            return bytes;
        }

        internal static void Publish(string path, byte[] bytes, bool replace)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".partial";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                if (replace) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }
    }
}
