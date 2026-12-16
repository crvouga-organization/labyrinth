using System.Diagnostics;
using System.Net;
using static Labyrinth.Migration.Starter.Local;

namespace StarterChecks;

internal sealed partial class Suite
{
    private ProcessStartInfo GameClient(params string[] argv)
    {
        var info = Role(Client, argv);
        info.Environment["LAB_READY_FILE"] = Ready;
        info.Environment["LAB_STATE_DIR"] = site.Original;
        return info;
    }

    private void LocalPair(bool seeded)
    {
        string number = (seeded ? ulong.MaxValue : 9_007_199_254_740_995UL).ToString();
        string profile = seeded ? Path.Combine(site.Profile, "islands", number) : site.Profile;
        var launch = Role(Server, "127.0.0.1:0", number, Path.Combine(profile, "island.save"));
        launch.Environment["LAB_DESKTOP_PIPE"] = "1";
        if (seeded)
        {
            launch.Environment["LAB_ISLAND"] = site.Chart;
            launch.Environment["LAB_DESKTOP_WORLD_ID"] = "1";
        }
        using var room = new Child(launch, site.Home);
        string line = room.Line() ?? throw new InvalidDataException("Missing private loopback endpoint.");
        var address = IPEndPoint.Parse(line);
        Require(address.Port != 0 && IPAddress.IsLoopback(address.Address));
        var request = GameClient(line, "", Path.Combine(profile, "solo.ticket"));
        if (seeded) request.Environment["LAB_ISLAND"] = site.Chart;
        using var client = new Child(request, site.Home);
        client.EndInput();
        Require(client.Finish().Length == 0);
        Absent(Ready);
        room.EndInput();
        Require(room.Finish().Length == 0);
    }

    private void TrialCases()
    {
        State(staged: true);
        var initial = Snapshot();
        using (OldOwner())
        {
            var inspect = Role(Server, "--create-world", ulong.MaxValue.ToString(), site.Chart);
            using var survey = new Child(inspect, site.Home);
            survey.EndInput();
            Require(survey.Finish().Contains("existing survey", StringComparison.Ordinal));
            Refused(Role(Server, "--create-world", "00", site.Chart));
            Refused(Role(Server, "--create-world", "0", Path.Combine(site.Original, "islands/0/cartography")));
            string pack = Path.Combine(site.Chart, "island.pack");
            byte[] changed = chart.ToArray();
            changed[0] ^= 1;
            File.WriteAllBytes(pack, changed);
            Refused(Role(Server, "--create-world", ulong.MaxValue.ToString(), site.Chart));
            Require(File.ReadAllBytes(pack).SequenceEqual(changed));
            File.WriteAllBytes(pack, chart);
        }
        Require(initial == Snapshot());
        Refused(Role(Launcher));
        State(staged: true, testing: true);
        var trial = Snapshot();
        Refused(Role(Launcher)); // A trial pointer is never an active delegation.
        Refused(GameClient("--online")); // No old starter holds the lease.
        using (OldOwner())
        {
            Refused(Role(Server, "--create-world", ulong.MaxValue.ToString(), site.Chart));
            LocalPair(false);
            LocalPair(true);
            foreach (bool privateInput in new[] { false, true })
            {
                var invite = GameClient("--online");
                invite.Environment["LABYRINTH_JOIN"] = "wss://labyrinth.chrisvouga.dev/rooms/crew-7/join";
                if (privateInput) invite.Environment["LAB_TICKET_STDIN"] = "1";
                using var hosted = new Child(invite, site.Home);
                // Leave the pipe open and empty. A credential read would hang.
                if (!privateInput) hosted.EndInput();
                Require(hosted.Finish(75).Length == 0);
                Absent(Ready);
            }
            var wrong = GameClient("--online");
            wrong.Environment["LABYRINTH_JOIN"] = "wss://other.example/rooms/crew/join";
            Refused(wrong);
            var suspect = GameClient("127.0.0.1:1", "walk", Path.Combine(site.Profile, "solo.ticket"));
            Refused(suspect);
            var unrelated = GameClient("127.0.0.1:1", "", Path.Combine(site.Original, "saves/7/solo.ticket"));
            Refused(unrelated);
            File.WriteAllText(Ready, "incomplete");
            var stale = GameClient("--online");
            stale.Environment["LABYRINTH_JOIN"] = "wss://labyrinth.chrisvouga.dev/rooms/crew-7/join";
            Refused(stale);
            Require(File.ReadAllText(Ready) == "incomplete");
            File.Delete(Ready);
        }
        Require(trial == Snapshot() && !File.Exists(site.Trace) && !File.Exists(site.Artifact));
        Console.WriteLine("Cached survey, solo and max-seed control pairs, hosted refusal (75) with and without ticket flag.");
    }
}
