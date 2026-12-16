using System.Diagnostics;
using System.Text;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal static class DesktopLaunch
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static ProcessStartInfo Child(string executable, string workingDirectory)
    {
        Disk.OutsideCheckout(workingDirectory);
        Disk.OutsideCheckout(Path.GetDirectoryName(executable)!);
        Disk.Check(executable);
        var start = new ProcessStartInfo(executable)
            { WorkingDirectory = workingDirectory, UseShellExecute = false };
        foreach (string key in start.Environment.Keys.ToArray())
            if (key.StartsWith("LAB_", StringComparison.Ordinal) || key.StartsWith("LABYRINTH_", StringComparison.Ordinal) ||
                key.StartsWith("DYLD_", StringComparison.Ordinal) || key.StartsWith("LD_", StringComparison.Ordinal) ||
                key.StartsWith("CORECLR_", StringComparison.Ordinal) || key.StartsWith("COR_", StringComparison.Ordinal) ||
                key is "DOTNET_STARTUP_HOOKS" or "DOTNET_ADDITIONAL_DEPS" or "DOTNET_SHARED_STORE" or
                    "DOTNET_SYSTEM_IO_DISABLEFILELOCKING")
                start.Environment.Remove(key);
        return start;
    }

    internal static string CheckInvitation(string invitation)
    {
        const string deep = "labyrinth://join/";
        const string site = "https://labyrinth.chrisvouga.dev/#";
        string prefix = invitation.StartsWith(deep, StringComparison.Ordinal) ? deep : site;
        Require(invitation.StartsWith(prefix, StringComparison.Ordinal) &&
            invitation.Length - prefix.Length is >= 1 and <= 32 &&
            invitation[prefix.Length..].All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_'),
            "Invalid room invitation.");
        return deep + invitation[prefix.Length..];
    }

    // This pipe carries OS document notifications only. The player decides
    // whether it is safe to open a document and owns all parsing of its data.
    internal static void Forward(Stream source, Stream destination, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            byte[] frame = ReadFrame(source, stop);
            string value = Utf8.GetString(frame);
            if (value.StartsWith('/'))
                Require(value.EndsWith(".labyrinth", StringComparison.Ordinal) &&
                    !value.Contains('\\') && !value.Any(char.IsControl) &&
                    Path.GetFullPath(value) == value && !value.StartsWith("//", StringComparison.Ordinal),
                    "Invalid local document.");
            else frame = Utf8.GetBytes(CheckInvitation(value));
            WriteFrame(destination, frame);
        }
    }
}
