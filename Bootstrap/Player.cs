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
    private readonly Stream? documents;
    private readonly CancellationTokenSource stop = new();
    internal string Data => request.Data;
    internal Artifact App { get; }
    internal bool OwnsLease => child is { HasExited: false } && Disk.Leased(request.Lease);

    internal Player(string app, Artifact artifact, Challenge request, string? invitation, Stream? documents)
    {
        App = artifact;
        this.request = request;
        this.documents = documents;
        try
        {
            var start = DesktopLaunch.Child(Path.Combine(app, Channel.Player), app);
            start.RedirectStandardInput = true;
            start.Environment[ToPlayer] = output.GetClientHandleAsString();
            start.Environment[FromPlayer] = input.GetClientHandleAsString();
            if (documents != null) start.Environment[OpenStream] = "1";
            if (invitation != null)
            {
                start.ArgumentList.Add("--join");
                start.ArgumentList.Add(invitation);
            }
            child = Process.Start(start) ?? throw new IOException("Player could not start.");
            if (documents == null) child.StandardInput.Close();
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
            Require(OwnsLease, "Player exited or lost its lease.");
        }
        catch { Dispose(); throw; }
    }

    internal void Commit()
    {
        Require(OwnsLease, "Player exited or lost its lease.");
        Send(output, true);
        if (documents == null) return;
        var destination = child!.StandardInput.BaseStream;
        var token = stop.Token;
        _ = Task.Run(() =>
        {
            using (destination)
            {
                try { DesktopLaunch.Forward(documents, destination, token); }
                catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or
                    ObjectDisposedException or OperationCanceledException)
                { /* A failed document stream cannot select a build or end play. */ }
            }
        });
    }

    internal Request Next() => Receive<Request>(input);
    internal bool Matches(Request message) => message.Nonce == request.Nonce;
    internal void Reply(Request message, bool accepted) =>
        Send(output, new Acknowledgement(message.Command, message.Nonce, accepted));
    internal void Report(Status status) => Send(output, status);
    internal bool CleanExit() => child!.WaitForExit(15000) && child.ExitCode == 0;
    internal int Wait()
    {
        child!.WaitForExit();
        return child.ExitCode;
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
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
