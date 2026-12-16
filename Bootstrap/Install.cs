using System.Security.Cryptography;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed record Slot(Artifact App, Guid Profile, Guid Generation);
internal sealed record State(VersionKey? High, Slot? Active, Slot? Previous, Artifact? Staged, Slot? Trial, bool Blocked)
{
    internal void Validate()
    {
        bool Valid(Artifact a) => a.Directory != Guid.Empty && a.Key.Id > 0 && Blob.Hex(a.Key.Digest) &&
            High != null && (a.Key.Id < High.Id || a.Key == High);
        Require(High == null || High.Id > 0 && Blob.Hex(High.Digest), "Invalid channel history.");
        Require(!Blocked || High != null && Active?.App.Key != High, "Invalid blocked build.");
        Require(Staged == null || Valid(Staged) && Staged.Key == High && Staged.Key != Active?.App.Key,
            "Invalid staged build.");
        Require(Trial == null || Trial.App == Staged && !Blocked, "Invalid pending launch.");
        Require(Previous == null || Active != null && Previous.App.Key.Id != Active.App.Key.Id,
            "Invalid rollback slot.");
        var generations = new HashSet<Guid>();
        foreach (var slot in new[] { Active, Previous, Trial })
            if (slot != null)
                Require(Valid(slot.App) && slot.Profile != Guid.Empty && slot.Generation != Guid.Empty &&
                    generations.Add(slot.Generation) && (Active == null || Active.Profile == slot.Profile),
                    "Invalid profile binding.");
    }
}

internal enum Selection { Current, Update, Previous }

internal sealed class Install
{
    private readonly string root, stateFile, writerLock, playerLock;
    private readonly IVerification verifier;
    private readonly Action<Step> report;
    private readonly Packages packages;

    internal Install(string root, IVerification verifier, Action<Step>? report = null)
    {
        Disk.CheckRoot(root);
        this.root = root;
        this.verifier = verifier;
        this.report = report ?? (_ => { });
        packages = new Packages(root, verifier, this.report);
        stateFile = Path.Combine(root, "state.json");
        writerLock = Path.Combine(root, "writer.lock");
        playerLock = Path.Combine(root, "player.lock");
    }

    internal void Initialize()
    {
        Require(!Directory.EnumerateFileSystemEntries(root).Any(),
            "Existing installation requires verified recovery.");
        using var writer = Disk.Write(writerLock);
        using var closed = Disk.Write(playerLock);
        foreach (string name in new[] { "versions", "chunks", "profiles" })
            Disk.Create(Path.Combine(root, name));
        Save(new State(null, null, null, null, null, false));
    }

    internal string Profile(Slot slot) => Path.Combine(root, "profiles", slot.Generation.ToString("N"));

    internal State Read()
    {
        var state = Decode<State>(Disk.Read(stateFile, 16384));
        state.Validate();
        return state;
    }

    private State Save(State state)
    {
        state.Validate();
        Disk.Publish(stateFile, Encode(state));
        return state;
    }

    private State Observe(State state, VersionKey key)
    {
        if (key == state.High) return state;
        Require(state.High == null || key.Id > state.High.Id, "Older or conflicting signed release.");
        return Save(state with { High = key, Staged = null, Blocked = false });
    }

    internal Transfer Stage(IChannel source, bool retry = false)
    {
        using var writer = Disk.Lease(writerLock);
        State state = Read();
        Require(state.Trial == null, "Recover the interrupted launch first.");
        report(Step.Checking);
        var (release, proof) = Channel.Read(source, verifier);
        state = Observe(state, release.Key);
        if (state.Active?.App.Key == release.Key)
        {
            packages.Installed(state.Active.App);
            return default;
        }
        Require(!state.Blocked || retry, "Update blocked until explicit retry.");
        if (state.Staged != null && Intact(state.Staged))
        {
            if (state.Blocked) Save(state with { Blocked = false });
            return default;
        }
        // Repair beside the damaged copy. A failed transfer never unblocks it.
        var (artifact, transfer) = packages.Stage(source, release, proof);
        Save(state with { Staged = artifact, Blocked = false });
        report(Step.Staged);
        return transfer;
    }

    private bool Intact(Artifact app)
    {
        try { packages.Installed(app); return true; }
        catch (Exception e) when (e is IOException or InvalidDataException) { return false; }
    }

    // An uncommitted candidate cannot enter play. Keep its original profile.
    private State Recover(State state) => state.Trial == null ? state :
        Save(state with { Trial = null, Blocked = true });

    internal State Recover()
    {
        using var writer = Disk.Lease(writerLock);
        using var closed = Disk.Lease(playerLock);
        var state = Read();
        packages.DiscardInterruptedStages();
        return Recover(state);
    }

    // Local play can always use the last working pair while a newer build is
    // unavailable. An online join must instead go through fresh admission.
    internal Player PlayLocal()
    {
        var state = Recover();
        if (state.Staged != null && !state.Blocked)
        {
            try { return Launch(Selection.Update); }
            catch (Exception e) when (state.Active != null &&
                e is IOException or InvalidDataException or OperationCanceledException or System.ComponentModel.Win32Exception)
            {
                report(Step.Restoring);
            }
        }
        try { return Launch(Selection.Current); }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            if (state.Active == null || state.Previous == null ||
                state.Previous.App.Key.Id >= state.Active.App.Key.Id || Intact(state.Active.App)) throw;
            report(Step.Restoring);
            return Launch(Selection.Previous, expected: Profile(state.Active));
        }
    }

    // Run off the UI thread. A successful acknowledgement only asks the
    // current process to close. Relaunch requires a clean exit and new leases.
    internal Player? HandleRequest(Player player)
    {
        bool Available()
        {
            try
            {
                using var writer = Disk.Lease(writerLock);
                var state = Read();
                if (state.Active == null || Profile(state.Active) != player.Data || state.Previous == null ||
                    state.Previous.App.Key.Id >= state.Active.App.Key.Id) return false;
                packages.Installed(state.Previous.App);
                CheckProfile(state.Previous);
                return true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return false;
            }
        }
        return player.PreviousRequested(Available)
            ? Launch(Selection.Previous, expected: player.Data) : null;
    }

    internal Player Launch(Selection selection, IChannel? hosted = null, string? invitation = null, string? expected = null)
    {
        Require((hosted != null) == (invitation != null), "A hosted join needs an invitation and a fresh channel.");
        if (invitation != null) Player.CheckInvitation(invitation);
        using var writer = Disk.Lease(writerLock);
        using var closed = Disk.Lease(playerLock);
        var state = Recover(Read());
        Require(expected == null || state.Active != null && Profile(state.Active) == expected, "Previous request is stale.");
        if (hosted != null)
            state = Observe(state, Channel.Read(hosted, verifier).Release.Key);
        Slot slot = selection switch
        {
            Selection.Current when state.Active != null => state.Active,
            Selection.Update when state.Staged != null && !state.Blocked =>
                new Slot(state.Staged, state.Active?.Profile ?? Guid.NewGuid(), Guid.NewGuid()),
            Selection.Previous when state.Previous != null && state.Active != null &&
                state.Previous.App.Key.Id < state.Active.App.Key.Id => state.Previous,
            _ => throw new InvalidDataException("No eligible application and profile.")
        };
        Require(hosted == null || slot.App.Key == state.High, "Update required before hosted join.");
        var release = packages.Installed(slot.App);
        string data = Profile(slot);
        Disk.Check(Path.Combine(root, "profiles"), true);
        if (selection == Selection.Update)
        {
            report(Step.Copying);
            Require(!Path.Exists(data), "Profile already exists.");
            Disk.Create(Path.Combine(data, slot.Profile.ToString("D")));
            if (state.Active != null)
                Disk.CopyProfile(Profile(state.Active), data, CheckProfile(state.Active));
            Disk.Seal(data);
            Disk.Sync(Path.GetDirectoryName(data)!);
            state = Save(state with { Trial = slot });
        }
        else CheckProfile(slot);
        Player? player = null;
        bool publishing = false;
        try
        {
            var request = new Challenge(release.Build, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
                slot.Profile, data, playerLock, hosted != null);
            report(Step.Starting);
            closed.Dispose(); // The new player takes this lease while we still hold the writer.
            player = new Player(packages.App(slot.App), request, invitation);
            if (selection != Selection.Current)
            {
                CheckProfile(slot);
                Disk.Seal(data, flushFiles: true);
                report(Step.Committing);
                publishing = true;
                Save(state with { Active = slot, Previous = state.Active, Staged = null, Trial = null,
                    Blocked = selection == Selection.Previous && state.Active?.App.Key == state.High });
            }
            player.Commit();
        }
        catch
        {
            player?.Dispose();
            // If the ready player disappeared before accepting permission to
            // play, restore the original pair even if rename already succeeded.
            if (selection == Selection.Update) Recover(state);
            else if (publishing) Save(state);
            throw;
        }
        report(Step.Active);
        return player;
    }

    private string[] CheckProfile(Slot slot)
    {
        string data = Profile(slot);
        Disk.Check(Path.Combine(root, "profiles"), true);
        Disk.Check(data, true);
        Disk.Check(Path.Combine(data, slot.Profile.ToString("D")), true);
        // Complete enumeration also rejects nested links before player access.
        return Disk.Files(data).ToArray();
    }
}
