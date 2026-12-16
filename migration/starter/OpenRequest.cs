using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using static Labyrinth.Migration.Starter.Local;

namespace Labyrinth.Migration.Starter;

internal sealed record OpenRequest(string? Invitation = null, string? Document = null)
{
    internal static void Room(string room) =>
        Require(room.Length is >= 1 and <= 32 &&
            room.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '-'));

    internal static OpenRequest Parse(string[] args)
    {
        if (args.Length == 0) return new();
        Require(args.Length == 1 && args[0].Length is > 0 and <= 8192);
        string raw = args[0];
        if (raw.StartsWith("file:", StringComparison.Ordinal))
        {
            var uri = new Uri(raw, UriKind.Absolute);
            Require(uri.IsFile && uri.Host.Length == 0 && uri.Fragment.Length == 0 &&
                    uri.Query.Length == 0 && uri.UserInfo.Length == 0);
            raw = uri.LocalPath;
            Require(raw.EndsWith(".labyrinth", StringComparison.Ordinal));
        }
        if (raw.EndsWith(".labyrinth", StringComparison.Ordinal))
        {
            Require(raw.StartsWith('/') && !raw.StartsWith("//", StringComparison.Ordinal) &&
                    !raw.Contains('\\') && !raw.Any(char.IsControl) && Path.GetFullPath(raw) == raw &&
                    Encoding.UTF8.GetByteCount(raw) <= 8192);
            // Only the new, verified document handler may decide to open it.
            return new(Document: raw);
        }

        const string deep = "labyrinth://join/", web = "https://labyrinth.chrisvouga.dev/#";
        string text = raw.Trim();
        string room = text.StartsWith(deep, StringComparison.Ordinal) ? text[deep.Length..]
                    : text.StartsWith(web, StringComparison.Ordinal) ? text[web.Length..] : text;
        Room(room);
        return new(Invitation: deep + room);
    }

    internal ProcessStartInfo Command(VerifiedInstaller current, string original)
    {
        string parent = current.Directory;
        DirectoryTree(parent, privateRoot: true);
        Require(parent != original && !parent.StartsWith(original + "/", StringComparison.Ordinal) &&
                !original.StartsWith(parent + "/", StringComparison.Ordinal));
        string exe = current.Executable;
        Require(Path.IsPathFullyQualified(exe) && Path.GetFullPath(exe) == exe &&
                exe.StartsWith(parent + "/", StringComparison.Ordinal));
        DirectoryTree(Path.GetDirectoryName(exe)!);
        Executable(exe);
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = parent, UseShellExecute = false, RedirectStandardInput = true
        };
        start.Environment.Clear();
        if (Invitation != null)
        {
            start.ArgumentList.Add("--join");
            start.ArgumentList.Add(Invitation);
        }
        if (Document != null) start.ArgumentList.Add("--open-stream");
        return start;
    }

    internal byte[] DocumentFrame()
    {
        if (Document == null) return [];
        byte[] text = Encoding.UTF8.GetBytes(Document);
        byte[] frame = new byte[text.Length + 4];
        BinaryPrimitives.WriteInt32LittleEndian(frame, text.Length);
        text.CopyTo(frame.AsSpan(4));
        return frame;
    }
}
