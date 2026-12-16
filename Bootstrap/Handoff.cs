using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

// The launcher's durable intent names exactly one verified helper. No path,
// secret, credential or network location comes back from the child.
internal sealed record Pending(Selection Selection, Artifact App, Guid? Active, string Nonce, int Parent,
    bool Hosted, bool Open);
internal sealed record Offer(Pending Pending, int Child, string? Invitation);
internal sealed record HelperReply(string Phase, string Nonce, VersionKey Key, int Child, Guid? Generation = null);

internal sealed partial class Install
{
    private string SupervisorLock => Path.Combine(root, "supervisor.lock");
    private string WorkerLock => Path.Combine(root, "helper.lock");

    internal FileStream Supervise()
    {
        Disk.CheckRoot(root);
        var supervisor = Disk.Lease(SupervisorLock);
        try
        {
            using var idle = Disk.Lease(WorkerLock);
            return supervisor;
        }
        catch { supervisor.Dispose(); throw; }
    }

    internal (Pending Claim, string Directory) Reserve(Selection selection, bool hosted, bool open, Guid? expected)
    {
        Disk.CheckRoot(root);
        using var download = Disk.Lease(downloadLock);
        using var writer = Disk.Lease(writerLock);
        using var closed = Disk.Lease(playerLock);
        using var idle = Disk.Lease(WorkerLock);
        var state = Read();
        Require(state.Active?.Generation == expected && state.Trial == null && state.Pending == null,
            "Stale or unfinished handoff.");
        var app = state.Eligible(selection) ?? throw new InvalidDataException("No eligible desktop application.");
        Require(!hosted || selection != Selection.Previous && state.High == app.Key, "Update required before hosted join.");
        packages.Installed(app);
        var claim = new Pending(selection, app, expected, NewNonce(), Environment.ProcessId, hosted, open);
        Save(state with { Pending = claim });
        report(Step.ReplacingBootstrap);
        return (claim, packages.App(app));
    }

    internal FileStream Claim(Offer offer)
    {
        Disk.CheckRoot(root);
        var worker = Disk.Lease(WorkerLock);
        try
        {
            using var writer = Disk.Lease(writerLock);
            using var closed = Disk.Lease(playerLock);
            var state = Read();
            Require(Disk.Leased(SupervisorLock) && offer.Pending == state.Pending &&
                offer.Pending.Parent == ParentProcess() && offer.Child == Environment.ProcessId &&
                offer.Pending.Hosted == (offer.Invitation != null), "Unowned bootstrap handoff.");
            if (offer.Invitation != null) DesktopLaunch.CheckInvitation(offer.Invitation);
            string path = Path.Combine(packages.App(offer.Pending.App), Channel.Helper);
            Require(Environment.ProcessPath == path && Environment.CurrentDirectory == packages.App(offer.Pending.App),
                "Incorrect bootstrap executable.");
            packages.Installed(offer.Pending.App);
            return worker;
        }
        catch { worker.Dispose(); throw; }
    }

    [DllImport("libc", EntryPoint = "getppid")]
    private static extern int ParentProcess();

    internal void HelperReady() => report(Step.BootstrapReady);
}

internal static class Handoff
{
    private const string ToHelper = "LABYRINTH_HELPER_IN", FromHelper = "LABYRINTH_HELPER_OUT";

    internal static HelperReply Message(Offer offer, string phase, Guid? generation = null) =>
        new(phase, offer.Pending.Nonce, offer.Pending.App.Key, offer.Child, generation);

    internal static void Confirm(HelperReply reply, Offer offer, string phase, Guid? generation = null) =>
        Require(reply == Message(offer, phase, generation), "Bootstrap reply belongs to a different launch.");

    internal static int Serve(Install install, IChannel source)
    {
        string reader = Environment.GetEnvironmentVariable(ToHelper) ?? throw new InvalidDataException();
        string writer = Environment.GetEnvironmentVariable(FromHelper) ?? throw new InvalidDataException();
        Environment.SetEnvironmentVariable(ToHelper, null);
        Environment.SetEnvironmentVariable(FromHelper, null);
        using var input = new AnonymousPipeClientStream(PipeDirection.In, reader);
        using var output = new AnonymousPipeClientStream(PipeDirection.Out, writer);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var offer = Receive<Offer>(input, timeout.Token);
        using var worker = install.Claim(offer);
        Send(output, Message(offer, "ready"));
        Confirm(Receive<HelperReply>(input, timeout.Token), offer, "launch");
        using var documents = offer.Pending.Open ? Console.OpenStandardInput() : null;
        using var player = install.Launch(offer.Pending.Selection, offer.Pending.Hosted ? source : null, offer.Invitation,
            documents: documents, handoff: offer.Pending);
        var active = install.Read().Active!;
        Require(active.App == offer.Pending.App, "Activation selected another version.");
        using var control = new SessionControl(install, player, source, offer.Pending);
        control.Start(TimeSpan.FromMinutes(15));
        Decision decision;
        do { decision = control.Next(); } while (decision == Decision.Continue);
        int exit = player.Wait();
        if (exit != 0) return 1;
        Send(output, Message(offer, decision == Decision.Previous ? "previous" : "closed", active.Generation));
        return 0;
    }

    internal static Decision Run(Install install, Selection selection, Guid? expected, string? invitation, bool open)
    {
        if (invitation != null) DesktopLaunch.CheckInvitation(invitation);
        var (claim, directory) = install.Reserve(selection, invitation != null, open, expected);
        using var input = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        using var output = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
        var start = DesktopLaunch.Child(Path.Combine(directory, Channel.Helper), directory);
        start.ArgumentList.Add("--session");
        start.Environment[ToHelper] = output.GetClientHandleAsString();
        start.Environment[FromHelper] = input.GetClientHandleAsString();
        start.RedirectStandardInput = !open;
        using var helper = Process.Start(start) ?? throw new IOException("Unable to start verified helper.");
        if (!open) helper.StandardInput.Close();
        input.DisposeLocalCopyOfClientHandle();
        output.DisposeLocalCopyOfClientHandle();
        var offer = new Offer(claim, helper.Id, invitation);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            Send(output, offer);
            Confirm(Receive<HelperReply>(input, timeout.Token), offer, "ready");
            install.HelperReady();
            Send(output, Message(offer, "launch"));
        }
        catch
        {
            output.Dispose();
            if (!helper.WaitForExit(5000))
            {
                helper.Kill(entireProcessTree: true);
                helper.WaitForExit();
            }
            throw;
        }
        // The worker now owns the session. No check or switch during live
        // play can act on its response until both processes are closed.
        helper.WaitForExit();
        Require(helper.ExitCode == 0, "The verified desktop process failed.");
        using var ended = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var result = Receive<HelperReply>(input, ended.Token);
        var state = install.Read();
        Require(state.Active != null && state.Active.App == claim.App && state.Pending == null && state.Trial == null,
            "Desktop process did not commit the selected version.");
        bool previous = result.Phase == "previous";
        Confirm(result, offer, previous ? "previous" : "closed", state.Active.Generation);
        return previous ? Decision.Previous : Decision.Closed;
    }
}
