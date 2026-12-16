using System.Security.Cryptography;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed record Slot(Artifact App, Guid Profile, Guid Generation, bool Fresh);
internal sealed record State(VersionKey? High, Slot? Active, Slot? Previous, Artifact? Staged, Slot? Trial, bool Blocked)
{
    internal void Validate()
    {
        bool Valid(Artifact a) => a.Directory != Guid.Empty && a.Key.Id > 0 && Blob.Hex(a.Key.Digest) &&
            High != null && (a.Key.Id < High.Id || a.Key == High);
        Require(High == null || High.Id is > 0 and <= long.MaxValue && Blob.Hex(High.Digest), "Invalid channel history.");
        Require(!Blocked || High != null && Active?.App.Key != High, "Invalid blocked build.");
        Require(Staged == null || Valid(Staged) && Staged.Key == High && Staged.Key != Active?.App.Key,
            "Invalid staged build.");
        Require(Trial == null || Trial.App == Staged && !Blocked &&
            (Active == null ? Trial.Fresh : Trial.Profile == Active.Profile && Trial.Fresh == Active.Fresh),
            "Invalid pending launch.");
        Require(Previous == null || Active != null && Previous.App.Key.Id != Active.App.Key.Id,
            "Invalid rollback slot.");
        var generations = new HashSet<Guid>();
        foreach (var slot in new[] { Active, Previous, Trial })
            if (slot != null)
                Require(Valid(slot.App) && slot.Profile != Guid.Empty && slot.Generation != Guid.Empty &&
                    generations.Add(slot.Generation),
                    "Invalid profile binding.");
    }
}

internal enum Selection { Current, Update, Previous }

internal sealed partial class Install
{
    private readonly string root, stateFile, writerLock, playerLock, downloadLock;
    private readonly IVerification verifier;
    private readonly Action<Step> report;
    private readonly Packages packages;
    internal Install Watch(Action<Step> step, Action<long, long> progress) => new(root, verifier, step, progress);

    internal Install(string root, IVerification verifier, Action<Step>? report = null, Action<long, long>? progress = null)
    {
        Disk.CheckRoot(root);
        this.root = root;
        this.verifier = verifier;
        this.report = report ?? (_ => { });
        packages = new Packages(root, verifier, this.report, progress);
        stateFile = Path.Combine(root, "state.json");
        writerLock = Path.Combine(root, "writer.lock");
        playerLock = Path.Combine(root, "player.lock");
        downloadLock = Path.Combine(root, "download.lock");
    }

    internal void Initialize()
    {
        Require(!Directory.EnumerateFileSystemEntries(root).Any(),
            "Existing installation requires verified recovery.");
        using var writer = Disk.Write(writerLock);
        using var closed = Disk.Write(playerLock);
        using var download = Disk.Write(downloadLock);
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
        Disk.CheckRoot(root);
        using var download = Disk.Lease(downloadLock);
        report(Step.Checking);
        var (release, proof) = Channel.Read(source, verifier);
        State state;
        using (Disk.Lease(writerLock))
        {
            state = Read();
            Require(state.Trial == null, "Recover the interrupted launch first.");
            state = Observe(state, release.Key);
        }
        if (state.Active?.App.Key == release.Key)
        {
            packages.Installed(state.Active.App);
            return default;
        }
        Require(!state.Blocked || retry, "Update blocked until explicit retry.");
        // Do not hold the profile writer during the network transfer. A
        // player may complete a new voyage selection while we are staging.
        Artifact artifact;
        Transfer transfer = default;
        if (state.Staged != null && Intact(state.Staged)) artifact = state.Staged;
        else (artifact, transfer) = packages.Stage(source, release, proof);
        using (Disk.Lease(writerLock))
        {
            var latest = Read();
            Require(latest.High == release.Key && latest.Trial == null && latest.Active?.App == state.Active?.App,
                "Session changed during staging.");
            if (latest.Staged != artifact || latest.Blocked) Save(latest with { Staged = artifact, Blocked = false });
        }
        report(Step.Staged);
        return transfer;
    }

    internal bool Admit(Player player, IChannel source)
    {
        Disk.CheckRoot(root);
        using var download = Disk.Lease(downloadLock);
        var key = Channel.Read(source, verifier).Release.Key;
        using var writer = Disk.Lease(writerLock);
        var state = Read();
        Require(Owns(state, player), "Join request does not own the active profile.");
        return Observe(state, key).High == player.App.Key;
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
        Disk.CheckRoot(root);
        using var download = Disk.Lease(downloadLock);
        using var writer = Disk.Lease(writerLock);
        using var closed = Disk.Lease(playerLock);
        var state = Read();
        packages.DiscardInterruptedStages();
        return ResolveSelection(Recover(state));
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

    internal bool CanRestore(Player player)
    {
        using var writer = Disk.Lease(writerLock);
        var state = Read();
        if (!Owns(state, player) || state.Active == null || state.Previous == null ||
            state.Previous.App.Key.Id >= state.Active.App.Key.Id) return false;
        packages.Installed(state.Previous.App);
        CheckProfile(state.Previous);
        return true;
    }

    internal Player Launch(Selection selection, IChannel? hosted = null, string? invitation = null,
        string? expected = null, Stream? documents = null)
    {
        Disk.CheckRoot(root);
        Require((hosted != null) == (invitation != null), "A hosted join needs an invitation and a fresh channel.");
        if (invitation != null) DesktopLaunch.CheckInvitation(invitation);
        using var download = Disk.Lease(downloadLock);
        using var writer = Disk.Lease(writerLock);
        using var closed = Disk.Lease(playerLock);
        var state = ResolveSelection(Recover(Read()));
        Require(expected == null || state.Active != null && Profile(state.Active) == expected, "Previous request is stale.");
        if (hosted != null)
            state = Observe(state, Channel.Read(hosted, verifier).Release.Key);
        Slot slot = selection switch
        {
            Selection.Current when state.Active != null => state.Active,
            Selection.Update when state.Staged != null && !state.Blocked =>
                new Slot(state.Staged, state.Active?.Profile ?? Guid.NewGuid(), Guid.NewGuid(), state.Active?.Fresh ?? true),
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
            if (state.Active == null)
                Disk.Publish(Marker(slot), MarkerBytes(slot));
            else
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
            player = new Player(packages.App(slot.App), slot.App, request, invitation, documents);
            CheckProfile(slot);
            if (selection != Selection.Current)
            {
                Disk.Seal(data, flushFiles: true);
                report(Step.Committing);
                publishing = true;
                Save(state with { Active = slot, Previous = state.Active, Staged = null, Trial = null,
                    Blocked = selection == Selection.Previous && slot.App.Key != state.High });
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

}
