using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal enum Decision { Continue, Closed, Previous }

// Runs beside a committed player. Checking may stage a whole release but
// cannot activate it. Only the outer launcher owns a closed-process switch.
internal sealed class SessionControl : IDisposable
{
    private readonly Install install;
    private readonly Player player;
    private readonly IChannel source;
    private readonly Pending? owner;
    private readonly CancellationTokenSource stop = new();
    private readonly object gate = new();
    private Task? polling, download;
    private bool joining;
    private Status progress;
    internal Status Snapshot { get { lock (gate) return progress; } }

    internal SessionControl(Install install, Player player, IChannel source, Pending? owner = null)
    {
        this.player = player;
        this.source = source;
        this.owner = owner;
        this.install = install.Watch(Observe, Count);
        progress = new Status("status", "", true, "checking", install.Read().High!.Id, 0, 0);
    }

    internal void Start(TimeSpan interval)
    {
        Check();
        polling = Poll(interval);
    }

    private async Task Poll(TimeSpan interval)
    {
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stop.Token)) Check();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    private void Observe(Step step)
    {
        if (step != Step.Downloading) return;
        ulong id = install.Read().High!.Id;
        lock (gate) progress = progress with { State = "downloading", Id = id };
    }

    private void Count(long downloaded, long total)
    {
        lock (gate) progress = progress with { Downloaded = downloaded, Total = total };
    }

    private void Result(string? failure = null)
    {
        try
        {
            var state = install.Read();
            string outcome = state.Blocked ? "blocked" : failure ??
                (state.Staged != null ? "staged" : state.Active?.App.Key == state.High ? "current" : "failed");
            lock (gate) progress = progress with { State = outcome, Id = state.High!.Id };
        }
        catch (Exception) { lock (gate) progress = progress with { State = "failed" }; }
    }

    internal bool Check(bool retry = false)
    {
        lock (gate)
        {
            if (stop.IsCancellationRequested || joining || download is { IsCompleted: false }) return false;
            progress = progress with { State = "checking", Downloaded = 0, Total = 0 };
            download = Task.Run(() =>
            {
                try
                {
                    install.Stage(source, retry);
                    Result();
                }
                catch (ChannelUnavailable) { Result("offline"); }
                catch (Exception) { Result("failed"); }
            });
            return true;
        }
    }

    private bool Join()
    {
        lock (gate)
        {
            if (download is { IsCompleted: false } || stop.IsCancellationRequested) return false;
            joining = true;
        }
        bool current;
        try
        {
            current = install.Admit(player, source);
            Result();
        }
        catch (ChannelUnavailable) { Result("offline"); return false; }
        catch (Exception) { Result("failed"); return false; }
        finally { lock (gate) joining = false; }
        if (!current) Check();
        return current;
    }

    internal Decision Next()
    {
        try
        {
            var request = player.Next();
            bool accepted = false;
            try
            {
                if (player.Matches(request) && player.OwnsLease &&
                    (request.Profile == null || request.Command == "profile"))
                {
                    if (request.Command == "status")
                    {
                        player.Report(Snapshot with { Nonce = request.Nonce });
                        return Decision.Continue;
                    }
                    accepted = request.Command switch
                    {
                        "join" => Join(),
                        "retry" => Check(retry: true),
                        "profile" => install.Select(player, request.Profile),
                        "previous" => install.CanRestore(player, owner),
                        _ => false
                    };
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or
                NotSupportedException or System.ComponentModel.Win32Exception)
            {
                // Keep a healthy local session available when recovery fails.
                accepted = false;
            }
            player.Reply(request, accepted);
            if (!accepted || request.Command != "previous") return Decision.Continue;
            return player.CleanExit() ? Decision.Previous : Decision.Closed;
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return Decision.Closed;
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        if (source is DesktopChannel channel) channel.Cancel();
        polling?.GetAwaiter().GetResult();
        download?.GetAwaiter().GetResult();
        stop.Dispose();
    }
}
