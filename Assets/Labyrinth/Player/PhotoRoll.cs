using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Labyrinth.Player
{
    // Reserve before end-of-frame capture. Exit waits for the entire interval
    // from the key edge through GPU readback, encoding, flush and atomic rename.
    internal sealed class PhotoRoll
    {
        readonly string folder;
        readonly ConcurrentQueue<bool> reports = new ConcurrentQueue<bool>();
        int pending;

        public PhotoRoll(string root) => folder = Path.Combine(root, "photos");
        public bool Pending => Volatile.Read(ref pending) != 0;
        public bool Result(out bool saved) => reports.TryDequeue(out saved);

        public bool Reserve()
        {
            if (Volatile.Read(ref pending) >= 2) return false;
            Interlocked.Increment(ref pending);
            return true;
        }

        public void Failed() => Finish(false);

        public Task Save(Func<byte[]> encode) => Task.Run(() =>
        {
            bool saved = false;
            try
            {
                byte[] png = encode();
                if (png == null || png.Length == 0) throw new InvalidDataException();
                Directory.CreateDirectory(folder);
                string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                string path = Path.Combine(folder, $"Labyrinth-{stamp}-{Guid.NewGuid():N}.png");
                string temp = path + ".part";
                try
                {
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        file.Write(png, 0, png.Length);
                        file.Flush(true);
                    }
                    File.Move(temp, path);
                    saved = true;
                }
                finally { File.Delete(temp); }
            }
            catch (Exception) { saved = false; }
            finally { Finish(saved); }
        });

        void Finish(bool saved)
        {
            reports.Enqueue(saved);
            Interlocked.Decrement(ref pending);
        }
    }
}
