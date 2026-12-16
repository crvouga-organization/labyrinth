using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed record Startup(bool Open, string? Invitation, bool Helper, bool Install = false)
{
    internal static Startup Parse(string[] args)
    {
        var result = args switch
        {
            [] => new Startup(false, null, false),
            ["--install"] => new Startup(false, null, false, Install: true),
            ["--open-stream"] => new Startup(true, null, false),
            ["--join", var invitation] => new Startup(false, invitation, false),
            ["--open-stream", "--join", var invitation] => new Startup(true, invitation, false),
            ["--session"] => new Startup(false, null, true),
            _ => throw new InvalidDataException(Program.Unsupported)
        };
        if (result.Invitation != null) DesktopLaunch.CheckInvitation(result.Invitation);
        return result;
    }
}

internal static class Installed
{
    // A separate release decision is required even after the toolchain, OS
    // policy, trusted distribution, initial handoff and rehearsal are proven.
    // No CLI, package field, environment variable or build switch enables it.
    private static bool Authorized => false;

    internal static int Start(Startup request)
    {
        if (!Authorized) throw new NotSupportedException("Installed activation is disabled.");
        Disk.CheckContext();
        Production.CheckPins();
        var verifier = new Production();
        verifier.VerifyApplication(Production.Distribution, Channel.Native);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Disk.OutsideCheckout(home);
        string root = OperatingSystem.IsMacOS()
            ? Path.Combine(home, "Library", "Application Support", Channel.BundleId)
            : Path.Combine(home, ".local", "share", "labyrinth");
        var install = Open(root, verifier, initialize: !request.Helper);
        using var channel = new DesktopChannel();
        return request.Helper ? Handoff.Serve(install, channel) : Run(install, channel, request);
    }

    // A session worker may only reopen an existing generation. The outer
    // application creates a complete empty installation before publication.
    internal static Install Open(string root, IVerification verifier, bool initialize)
    {
        Disk.CheckContext();
        Require(Path.IsPathFullyQualified(root) && Path.GetFullPath(root) == root, "Invalid application directory.");
        if (initialize && !Path.Exists(root))
        {
            var parent = Directory.GetParent(root)!;
            var missing = new Stack<string>();
            while (!parent.Exists)
            {
                missing.Push(parent.FullName);
                parent = parent.Parent!;
            }
            Disk.OutsideCheckout(parent.FullName);
            while (missing.TryPop(out var folder))
            {
                Disk.Create(folder);
                Disk.OutsideCheckout(folder);
            }
            string site = Path.GetDirectoryName(root)!;
            string draft = Path.Combine(site, $".install-{Guid.NewGuid():N}");
            Disk.Create(draft);
            try
            {
                new Install(draft, verifier).Initialize();
                Directory.Move(draft, root);
                Disk.Sync(site);
            }
            finally { if (Directory.Exists(draft)) Directory.Delete(draft, true); }
        }
        var install = new Install(root, verifier);
        // A pre-existing directory without state is ambiguous, even if it
        // appears empty. Only our newly published draft can start fresh.
        _ = install.Read();
        return install;
    }

    internal static int Run(Install install, IChannel channel, Startup request)
    {
        Require(!request.Helper, "Session workers cannot dispatch another helper.");
        if (request.Invitation != null) DesktopLaunch.CheckInvitation(request.Invitation);
        using var supervisor = install.Supervise();
        var state = install.Recover();
        if (request.Invitation != null ||
            state.Active == null && (state.Staged == null || state.Blocked || request.Install))
        {
            // Only a failed first install lacks a player that can request
            // retry. A normal start may still discover a newer signed build.
            install.Stage(channel, retry: request.Install && state.Active == null);
            state = install.Read();
        }

        bool update = state.Eligible(Selection.Update) != null;
        Decision decision;
        try
        {
            decision = Handoff.Run(install, update ? Selection.Update : Selection.Current,
                state.Active?.Generation, request.Invitation, request.Open);
        }
        catch (Exception e) when (state.Active != null && request.Invitation == null &&
            e is IOException or InvalidDataException or OperationCanceledException or
                UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            bool pending = install.Read().Pending != null;
            var recovered = install.Recover();
            if (recovered.Active != state.Active) throw;
            if (update)
            {
                // The original pair remains eligible without a fresh network
                // response. Never downgrade an invitation to an offline launch.
                decision = Handoff.Run(install, Selection.Current, state.Active.Generation, null, request.Open);
            }
            else
            {
                if (recovered.Eligible(Selection.Previous) == null || !pending && install.Intact(state.Active.App))
                    throw;
                decision = Handoff.Run(install, Selection.Previous, state.Active.Generation, null, request.Open);
            }
        }
        if (decision == Decision.Previous)
        {
            var current = install.Read().Active!;
            decision = Handoff.Run(install, Selection.Previous, current.Generation, null, request.Open);
        }
        Require(decision == Decision.Closed, "Unexpected desktop exit.");
        return 0;
    }
}
