using System.Runtime.InteropServices;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

// All mutable paths are beneath one private local root. Files become visible
// through same-directory rename after their contents have reached storage.
internal static class Disk
{
    internal const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    internal const UnixFileMode Runnable = Private | UnixFileMode.UserExecute;

    [DllImport("libc", SetLastError = true)]
    private static extern int open(string name, int flags);
    [DllImport("libc", SetLastError = true)]
    private static extern int fsync(int fd);
    [DllImport("libc")]
    private static extern int close(int fd);
    [DllImport("libc", SetLastError = true)]
    private static extern int flock(int fd, int operation);

    internal static bool Leased(string path)
    {
        Check(path);
        int fd = open(path, 1); // O_WRONLY, without create or truncate
        if (fd < 0) throw new IOException("Cannot inspect the process lease.");
        try
        {
            if (flock(fd, 2 | 4) == 0) return false; // LOCK_EX | LOCK_NB
            int error = Marshal.GetLastPInvokeError();
            if (error == (OperatingSystem.IsMacOS() ? 35 : 11)) return true; // EWOULDBLOCK
            throw new IOException("Cannot confirm the process lease.");
        }
        finally { close(fd); }
    }

    internal static void Sync(string directory)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        int fd = open(directory, 0);
        if (fd < 0) throw new IOException("Cannot open directory for sync.");
        try
        {
            if (fsync(fd) != 0) throw new IOException("Cannot sync directory.");
        }
        finally { close(fd); }
    }

    internal static void Check(string path, bool directory = false)
    {
        var type = File.GetAttributes(path);
        Require((type & (FileAttributes.ReparsePoint | FileAttributes.Device | FileAttributes.Directory)) ==
            (directory ? FileAttributes.Directory : 0), "Unexpected link or file type.");
    }

    internal static bool Exists(string path)
    {
        try { Check(path); return true; }
        catch (FileNotFoundException) { return false; }
    }

    internal static void OutsideCheckout(string root)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Require(Path.IsPathFullyQualified(root) && Path.GetFullPath(root) == root,
            "A canonical local directory is required.");
        for (var parent = new DirectoryInfo(root); parent != null; parent = parent.Parent)
        {
            Check(parent.FullName, true);
            var git = Path.Combine(parent.FullName, ".git");
            Require(!Path.Exists(git), "Never update a development checkout.");
        }
    }

    internal static void CheckContext()
    {
        OutsideCheckout(Environment.CurrentDirectory);
        OutsideCheckout(AppContext.BaseDirectory);
        OutsideCheckout(Path.GetDirectoryName(Environment.ProcessPath!)!);
    }

    internal static void CheckRoot(string root)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        CheckContext();
        OutsideCheckout(root);
        Require(File.GetUnixFileMode(root) == Runnable, "Installation must be private.");
    }

    internal static void Create(string path)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Directory.CreateDirectory(path, Runnable);
        Check(path, true);
    }

    internal static FileStream Write(string path, FileMode mode = FileMode.CreateNew)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (mode != FileMode.CreateNew) Exists(path);
        return new FileStream(path, new FileStreamOptions
        {
            Access = FileAccess.Write, Mode = mode, Share = FileShare.None, UnixCreateMode = Private
        });
    }

    internal static FileStream Lease(string path)
    {
        Check(path);
        return new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
    }

    internal static byte[] Read(string path, int limit)
    {
        Check(path);
        using var file = File.OpenRead(path);
        Require(file.Length <= limit, "Oversize local record.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        Require(file.ReadByte() == -1, "Local record changed.");
        return bytes;
    }

    internal static void Publish(string path, byte[] bytes)
    {
        string parent = Path.GetDirectoryName(path)!;
        string staging = Path.Combine(parent, $".write-{Guid.NewGuid():N}");
        try
        {
            using (var file = Write(staging))
            {
                file.Write(bytes);
                file.Flush(true);
            }
            File.Move(staging, path, true);
            Sync(parent);
        }
        finally { File.Delete(staging); }
    }

    internal static IEnumerable<string> Files(string root, string relative = "")
    {
        string directory = Path.Combine(root, relative);
        Check(directory, true);
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            string name = Path.Combine(relative, Path.GetFileName(entry));
            Require(Channel.SafeName(name), "Unsupported local path.");
            if (Directory.Exists(entry))
            {
                foreach (string nested in Files(root, name)) yield return nested;
            }
            else
            {
                Check(entry);
                yield return name;
            }
        }
    }

    // Called only on fresh, single-writer trees after link checks.
    internal static void Seal(string directory, bool flushFiles = false)
    {
        Check(directory, true);
        if (flushFiles)
            foreach (string path in Directory.EnumerateFiles(directory))
            {
                Check(path);
                using var file = File.OpenHandle(path);
                RandomAccess.FlushToDisk(file);
            }
        foreach (string child in Directory.EnumerateDirectories(directory)) Seal(child, flushFiles);
        Sync(directory);
    }

    internal static void Space(string root, long bytes)
    {
        var volume = DriveInfo.GetDrives().Where(d => root.StartsWith(d.Name.TrimEnd('/') + "/",
            StringComparison.Ordinal)).MaxBy(d => d.Name.Length);
        if (volume == null || volume.AvailableFreeSpace < bytes)
            throw new IOException("Insufficient space for a separate verified copy.");
    }

    internal static string Fingerprint(string data) => Progress(Files(data), data);

    internal static void CopyProfile(string source, string destination, string[] names)
    {
        Space(destination, names.Sum(name => new FileInfo(Path.Combine(source, name)).Length));
        string before = Progress(names, source);
        foreach (string name in names)
        {
            string path = Path.Combine(destination, name);
            Create(Path.GetDirectoryName(path)!);
            using var input = File.OpenRead(Path.Combine(source, name));
            using var output = Write(path);
            input.CopyTo(output);
            output.Flush(true);
        }
        Require(before == Fingerprint(destination) && before == Fingerprint(source),
            "Profile changed during copy.");
    }
}
