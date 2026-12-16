using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Bootstrap;
using static Labyrinth.Bootstrap.Wire;
using static Rehearsal.Example;
using static Rehearsal.Program;

namespace Rehearsal;

// Faults run in a separate short-lived bootstrap process. Exit without
// unwinding finally blocks, then reopen the same install from the parent.
internal static class Restart
{
    private sealed record Cut(byte[] PublicKey, Step Step, bool DiskPressure);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Limits(ulong Soft, ulong Hard);

    [DllImport("libc")]
    private static extern int setrlimit(int resource, in Limits limits);
    [DllImport("libc")]
    private static extern nint signal(int signum, nint handler);

    internal static int Worker(bool documents)
    {
        string root = Environment.CurrentDirectory;
        var sandbox = Directory.GetParent(root)!;
        Require(sandbox.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
            sandbox.Name.StartsWith("lab-ota-case-", StringComparison.Ordinal) &&
            File.Exists(Path.Combine(root, "fixture", "mode")), "Missing test root.");
        var feed = new Feed(Path.Combine(sandbox.FullName, "feed"));
        using var key = ECDsa.Create();
        if (documents)
        {
            // Leave stdin untouched for the signed helper. The outer launcher
            // passes that pipe through, then the helper creates the player's.
            key.ImportSubjectPublicKeyInfo(Disk.Read(Path.Combine(root, "fixture", "public"), 256), out _);
            var current = Installed.Open(root, new Verifier(key), initialize: false);
            return Installed.Run(current, feed, Startup.Parse(["--open-stream"]));
        }
        var cut = Receive<Cut>(Console.OpenStandardInput());
        key.ImportSubjectPublicKeyInfo(cut.PublicKey, out _);
        var install = new Install(root, new Verifier(key), step =>
        {
            if (!cut.DiskPressure && step == cut.Step) Environment.Exit(92);
        });
        if (cut.DiskPressure)
        {
            // POSIX SIGXFSZ = 25, SIG_IGN = 1, RLIMIT_FSIZE = 1 on these
            // two targets. Force an actual failed write, without filling a disk.
            Require((OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) &&
                signal(25, 1) != -1 && setrlimit(1, new Limits(65536, 65536)) == 0, "No test file limit.");
            try { install.Stage(feed); }
            catch (IOException) { return 93; }
            catch (ArgumentOutOfRangeException e) when (e.ParamName == "value") { return 93; }
        }
        else if (cut.Step == Step.PublishingVersion) install.Stage(feed);
        else if (cut.Step is Step.ReplacingBootstrap or Step.BootstrapReady)
            return Installed.Run(install, feed, Startup.Parse([]));
        else using (install.Launch(Selection.Update)) { }
        return 1;
    }

    private static int Run(Client client, string mode, Action<Stream> send)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            WorkingDirectory = client.Root, RedirectStandardInput = true, UseShellExecute = false
        };
        start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add(mode);
        using var child = Process.Start(start)!;
        send(child.StandardInput.BaseStream);
        child.StandardInput.Close();
        if (!child.WaitForExit(20000))
        {
            child.Kill(entireProcessTree: true);
            child.WaitForExit();
            throw new TimeoutException("Rehearsal supervisor did not exit.");
        }
        return child.ExitCode;
    }

    internal static void Documents(Client client)
    {
        string path = Path.Combine(client.Root, "Blue cove.labyrinth");
        client.Mode("commands");
        Store(client.Fixture("commands"), new Script([Client.Invite, path], [new("status", "")]));
        int result = Run(client, "--documents", stream =>
        {
            WriteFrame(stream, "https://labyrinth.chrisvouga.dev/#harbor"u8);
            WriteFrame(stream, Encoding.UTF8.GetBytes(path));
        });
        Check(result == 0 && Load<Reply[]>(client.Fixture("replies")) is
            [{ Command: "status", Accepted: true }], "Supervisor and helper delivered document frames independently of commands");
        client.Mode("exit");
    }

    internal static State At(Client client, byte[] publicKey, Step step, bool diskPressure = false)
    {
        int result = Run(client, "--interrupt", input => Send(input, new Cut(publicKey, step, diskPressure)));
        Check(result == (diskPressure ? 93 : 92), "Fault boundary reached");
        // The trial child sees EOF when the supervisor terminates. A restart
        // must wait for its actual lease release, even following a valid frame.
        Check(SpinWait.SpinUntil(() =>
        {
            try
            {
                using var closed = Disk.Lease(Path.Combine(client.Root, "player.lock"));
                using var idle = Disk.Lease(Path.Combine(client.Root, "helper.lock"));
                return true;
            }
            catch (IOException) { return false; }
        }, TimeSpan.FromSeconds(5)), "Interrupted trial process closed");
        return client.Open().Recover();
    }
}
