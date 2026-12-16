using System.Security.Cryptography;
using Labyrinth.Bootstrap;
using static Rehearsal.Example;
using static Rehearsal.Program;

namespace Rehearsal;

internal sealed class Client
{
    internal const string Invite = "labyrinth://join/harbor";
    internal readonly string Root;
    internal readonly Install Install;
    internal readonly byte[] Ticket = RandomNumberGenerator.GetBytes(16);
    internal readonly int Seat;
    private readonly IVerification verifier;
    private readonly Dictionary<ulong, byte[]> solo = new();

    internal Client(string root, IVerification verifier, int seat)
    {
        Root = root;
        Seat = seat;
        this.verifier = verifier;
        Disk.Create(root);
        Install = Open();
        Install.Initialize();
        Disk.Create(Path.Combine(root, "fixture"));
        Disk.Create(Path.Combine(root, "private"));
        File.WriteAllBytes(Path.Combine(root, "private", "return"), Ticket);
        Mode("normal");
    }

    internal Install Open(Action<Step>? progress = null) => new(Root, verifier, progress);
    internal State State => Install.Read();
    internal Slot Active => State.Active ?? throw new InvalidOperationException("No active installation.");
    internal string Data => Install.Profile(Active);
    internal string Profile => Path.Combine(Data, Active.Profile.ToString("D"));
    internal string App(Artifact app) => Path.Combine(Root, "versions", app.Directory.ToString("N"), "app");
    internal string Fixture(string name) => Path.Combine(Root, "fixture", name);
    internal void Mode(string value) => File.WriteAllText(Fixture("mode"), value);

    internal void AddProgress(Save save, byte[] chart)
    {
        if (Active.Fresh)
        {
            string marker = Path.Combine(Profile, "fresh");
            Check(File.ReadAllText(marker) == Active.Profile.ToString("D"), "Durable empty profile receipt");
            var id = Guid.NewGuid();
            Store(Path.Combine(Data, id.ToString("D"), "room.save"), save.Schema);
            // The first save reached disk, but the player stopped before it
            // could ask the supervisor to remember the selected GUID.
            var restored = Open().Recover().Active!;
            Check(restored.Profile == id && !restored.Fresh && !File.Exists(marker), "Recovered first saved profile");
        }
        string common = Path.Combine(Root, "charts", save.Seed.ToString());
        Disk.Create(common);
        File.WriteAllBytes(Path.Combine(common, "island.pack"), chart);
        string path = Path.Combine(Profile, "islands", save.Seed.ToString());
        Store(Path.Combine(path, "island.save"), save);
        solo[save.Seed] = RandomNumberGenerator.GetBytes(16);
        File.WriteAllBytes(Path.Combine(path, "solo.ticket"), solo[save.Seed]);
        File.WriteAllText(Path.Combine(path, "chart.digest"), save.Chart);
    }

    internal void CheckProgress(Save expected)
    {
        string path = Path.Combine(Profile, "islands", expected.Seed.ToString());
        Check(Load<Save>(Path.Combine(path, "island.save")) == expected &&
            Hash(File.ReadAllBytes(Path.Combine(Root, "charts", expected.Seed.ToString(), "island.pack"))) == expected.Chart &&
            File.ReadAllText(Path.Combine(path, "chart.digest")) == expected.Chart, "Crossing, cargo, location, trophies and chart");
        Check(File.ReadAllBytes(Path.Combine(path, "solo.ticket")).SequenceEqual(solo[expected.Seed]) &&
            File.ReadAllBytes(Path.Combine(Root, "private", "return")).SequenceEqual(Ticket) &&
            !Directory.Exists(Path.Combine(Data, "private")) && !Directory.Exists(Path.Combine(Data, "charts")),
            "Separate immutable chart and private hosted seat");
    }

    internal void Rejoin(Feed feed, Build expected, string roomDigest)
    {
        File.Delete(Fixture("observed"));
        using var player = Open().Launch(Selection.Current, feed, Invite);
        var reply = Load<Witness>(Fixture("observed"));
        Check(reply.Authority == expected && reply.Seat == Seat && reply.State == roomDigest,
            "Same room, seat and authority on rejoin");
        Check(File.ReadAllBytes(Fixture("frame")).Length == 64 * 36, "Synthetic frame");
    }
}
