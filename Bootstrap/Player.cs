using System.Diagnostics;
using System.IO.Pipes;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

// The bootstrap serializes launches. The child also holds player.lock until
// exit, so losing the supervisor cannot allow another switch during play.
internal sealed class Player : IDisposable
{
    private readonly AnonymousPipeServerStream input = new(PipeDirection.In, HandleInheritability.Inheritable);
    private readonly AnonymousPipeServerStream output = new(PipeDirection.Out, HandleInheritability.Inheritable);
    private readonly Process? child;
    private readonly Challenge request;
    internal string Data => request.Data;

    internal static void CheckInvitation(string invitation)
    {
        const string prefix = "labyrinth://join/";
        Require(invitation.StartsWith(prefix, StringComparison.Ordinal) &&
            invitation.Length - prefix.Length is >= 1 and <= 32 &&
            invitation[prefix.Length..].All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_'),
            "Invalid room invitation.");
    }

    internal Player(string app, Challenge request, string? invitation)
    {
        this.request = request;
        var start = new ProcessStartInfo(Path.Combine(app, Channel.Player))
            { WorkingDirectory = app, UseShellExecute = false };
        foreach (string key in start.Environment.Keys.ToArray())
            if (key.StartsWith("LAB_", StringComparison.Ordinal) || key.StartsWith("LABYRINTH_", StringComparison.Ordinal))
                start.Environment.Remove(key);
        start.Environment[ToPlayer] = output.GetClientHandleAsString();
        start.Environment[FromPlayer] = input.GetClientHandleAsString();
        try
        {
            if (invitation != null)
            {
                start.ArgumentList.Add("--join");
                start.ArgumentList.Add(invitation);
            }
            child = Process.Start(start) ?? throw new IOException("Player could not start.");
            input.DisposeLocalCopyOfClientHandle();
            output.DisposeLocalCopyOfClientHandle();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            Send(output, request);
            var ready = Receive<Ready>(input, timeout.Token);
            Require(ready.Nonce == request.Nonce && ready.Profile == request.Profile &&
                ready.Running == request.Build && ready.Hosted == request.Hosted,
                "Unexpected player or stale trial response.");
            Require(ready.Authority == request.Build, "Authority missing or incompatible.");
            Require(ready.Frame > 0, "No rendered frame.");
            Require(ready.Progress != null && ready.Progress == Disk.Fingerprint(request.Data),
                "Progress missing, unreadable or changed.");
            Require(!child.HasExited && HasLease(request.Lease), "Player exited or lost its lease.");
        }
        catch { Dispose(); throw; }
    }

    private static bool HasLease(string lease)
    {
        Disk.Check(lease);
        try { using var file = Disk.Lease(lease); return false; }
        catch (IOException) { return true; }
    }

    internal void Commit() => Send(output, true);

    internal bool PreviousRequested(Func<bool> available)
    {
        try
        {
            var message = Receive<Request>(input);
            bool accepted = message == new Request("previous", request.Nonce) && available();
            Send(output, new Acknowledgement("previous", request.Nonce, accepted));
            return accepted && child!.WaitForExit(15000) && child.ExitCode == 0;
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            // Ordinary player exit closes the pipe without requesting recovery.
            return false;
        }
    }

    public void Dispose()
    {
        output.Dispose();
        input.Dispose();
        if (child == null) return;
        try
        {
            if (!child.WaitForExit(5000))
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit();
            }
        }
        finally { child.Dispose(); }
    }
}
