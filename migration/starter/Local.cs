using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Labyrinth.Migration.Starter;

// This adapter uses the Linux statx ABI and the starter's whole-file flock.
// Never create a missing lock, repair a path, or open a FIFO as a record.
internal static class Local
{
    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException("Unowned or incomplete desktop recovery.");
    }

    internal static ulong Number(string text)
    {
        Require(ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
                text == value.ToString(CultureInfo.InvariantCulture));
        return value;
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static bool Digest(string? value) => value?.Length == 64 && value.All(char.IsAsciiHexDigitLower);

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Status
    {
        [FieldOffset(0)] internal uint Mask;
        [FieldOffset(16)] internal uint Links;
        [FieldOffset(20)] internal uint Uid;
        [FieldOffset(28)] internal ushort Mode;
        [FieldOffset(32)] internal ulong Inode;
        [FieldOffset(40)] internal ulong Length;
        [FieldOffset(136)] internal ulong Device;
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int statx(int fd, string path, int flags, uint mask, out Status status);
    [DllImport("libc", SetLastError = true)]
    private static extern int open(string path, int flags);
    [DllImport("libc", SetLastError = true)]
    private static extern int flock(int fd, int operation);
    [DllImport("libc")]
    private static extern uint geteuid();
    [DllImport("libc")]
    internal static extern int getppid();

    private static Status Inspect(string path, int fd = -100)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        // AT_FDCWD, AT_SYMLINK_NOFOLLOW or AT_EMPTY_PATH. Request type, mode,
        // link count, UID, inode and size. Missing fields cannot establish ownership.
        const uint mask = 0x30f;
        if (statx(fd, path, fd == -100 ? 0x100 : 0x1000, mask, out var status) != 0)
        {
            if (Marshal.GetLastPInvokeError() == 2) throw new FileNotFoundException();
            throw new IOException("Cannot inspect private desktop entry.");
        }
        Require((status.Mask & mask) == mask);
        return status;
    }

    internal static void Absent(string path)
    {
        try { Inspect(path); }
        catch (FileNotFoundException) { return; }
        throw new InvalidDataException("Unexpected desktop entry.");
    }

    internal static void DirectoryTree(string path, bool privateRoot = false)
    {
        Require(Path.IsPathFullyQualified(path) && Path.GetFullPath(path) == path);
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
        {
            var info = Inspect(dir.FullName);
            Require((info.Mode & 0xf000) == 0x4000);
            Absent(Path.Combine(dir.FullName, ".git"));
            if (dir.FullName == path)
                Require(info.Uid == geteuid() && (!privateRoot || (info.Mode & 0x1ff) == 0x1c0));
        }
    }

    private static void Regular(Status info) =>
        Require((info.Mode & 0xf000) == 0x8000 && info.Links == 1 && info.Uid == geteuid());

    internal static void Executable(string path)
    {
        var info = Inspect(path);
        Regular(info);
        Require((info.Mode & 0x40) != 0); // owner execute bit
    }

    private static SafeFileHandle Open(string path, bool write = false)
    {
        var before = Inspect(path);
        Regular(before);
        // O_CLOEXEC | O_NOFOLLOW | O_NONBLOCK. No create and no truncate.
        int fd = open(path, 0x80000 | 0x20000 | 0x800 | (write ? 1 : 0));
        if (fd < 0) throw new IOException("Cannot open desktop record.");
        var handle = new SafeFileHandle(fd, true);
        try
        {
            var after = Inspect("", fd);
            Regular(after);
            Require(before.Device == after.Device && before.Inode == after.Inode);
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    internal static byte[] Read(string path, int maximum)
    {
        using var handle = Open(path);
        using var input = new FileStream(handle, FileAccess.Read);
        Require(input.Length is > 0 && input.Length <= maximum);
        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        Require(input.ReadByte() == -1);
        return bytes;
    }

    internal static void SameLock(string path, SafeFileHandle handle)
    {
        var named = Inspect(path);
        var held = Inspect("", handle.DangerousGetHandle().ToInt32());
        Regular(named);
        Require(named.Device == held.Device && named.Inode == held.Inode);
    }

    internal static SafeFileHandle Session(string path, bool delegated)
    {
        var handle = Open(path, write: true);
        try
        {
            bool acquired = flock(handle.DangerousGetHandle().ToInt32(), 2 | 4) == 0; // LOCK_EX | LOCK_NB
            Require(delegated ? acquired : !acquired && Marshal.GetLastPInvokeError() == 11);
            SameLock(path, handle);
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }
}
