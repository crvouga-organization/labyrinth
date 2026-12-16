using System.Text;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed partial class Install
{
    private string Selected(Slot slot) => Path.Combine(Profile(slot), slot.Profile.ToString("D"));
    private string Marker(Slot slot) => Path.Combine(Selected(slot), "fresh");
    private static byte[] MarkerBytes(Slot slot) => Encoding.ASCII.GetBytes(slot.Profile.ToString("D"));

    private static bool ProfileId(string? text, out Guid id) =>
        Guid.TryParseExact(text, "D", out id) && id != Guid.Empty && id.ToString("D") == text;

    private string[] CheckProfile(Slot slot)
    {
        string data = Profile(slot);
        Disk.Check(Path.Combine(root, "profiles"), true);
        Disk.Check(data, true);
        Disk.Check(Selected(slot), true);
        if (slot.Fresh)
        {
            Require(Disk.Read(Marker(slot), 36).SequenceEqual(MarkerBytes(slot)) &&
                Directory.EnumerateFileSystemEntries(Selected(slot)).Count() == 1,
                "Invalid empty profile receipt.");
        }
        else
        {
            string checkpoint = Path.Combine(Selected(slot), "room.save");
            Disk.Check(checkpoint);
            Require(new FileInfo(checkpoint).Length > 0 && !Path.Exists(Marker(slot)), "Missing saved voyage.");
        }
        // Reject nested links throughout the generation before any copy.
        return Disk.Files(data).ToArray();
    }

    // Only a genuinely new installation receives a fresh receipt. A clean
    // first publication can outlive the player that was about to select it.
    // Never infer a new profile from an absent or unreadable checkpoint.
    private State ResolveSelection(State state)
    {
        if (state.Active is not { Fresh: true } slot) return state;
        var saved = CheckProfile(slot).Where(name => name.EndsWith("/room.save", StringComparison.Ordinal)).ToArray();
        if (saved.Length == 0) return state;
        Require(saved.Length == 1, "Ambiguous first profile selection.");
        Require(ProfileId(Path.GetDirectoryName(saved[0]), out var profile), "Invalid profile owner.");
        return Select(state, profile);
    }

    private State Select(State state, Guid profile)
    {
        var active = state.Active!;
        var selected = active with { Profile = profile, Fresh = false };
        CheckProfile(selected);
        if (active == selected) return state;
        // The player flushes each file before publication. Flush the names
        // of the checkpoint and its GUID directory before binding the slot.
        Disk.Sync(Selected(selected));
        Disk.Sync(Profile(selected));
        var next = Save(state with { Active = selected });
        // Selection is durable first. An interruption here leaves only an
        // unused marker in an unselected directory, never an empty selection.
        if (active.Fresh)
        {
            File.Delete(Marker(active));
            Disk.Sync(Selected(active));
        }
        return next;
    }

    internal bool Select(Player player, string? profile)
    {
        if (!ProfileId(profile, out var id)) return false;
        Disk.CheckRoot(root);
        using var writer = Disk.Lease(writerLock);
        var state = Read();
        if (!Owns(state, player)) return false;
        Select(state, id);
        return true;
    }

    private bool Owns(State state, Player player) => state.Active != null &&
        Profile(state.Active) == player.Data && state.Active.App == player.App && player.OwnsLease;
}
