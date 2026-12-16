using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using static Labyrinth.Migration.Starter.Local;

namespace Labyrinth.Migration.Starter;

// A staged release has no right to convert, choose an installer or announce
// readiness. Pair its two local roles only to close the interrupted attempt.
// This is a control exchange. There is no room protocol, frame or save writer.
internal static class Trial
{
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name);

    internal static void Survey(string root, string digits, string chart, Action<ulong, string> verify)
    {
        ulong seed = Number(digits);
        Require(chart == Path.Combine(root, "islands", digits, "cartography") &&
                Env("LAB_DESKTOP_PIPE") == null && Env("LAB_ISLAND") == null);
        DirectoryTree(chart);
        verify(seed, chart);
        Console.WriteLine("Checked the existing survey. No new chart was created.");
    }

    internal static int Close(string role, string[] argv, string root, ulong slot, string stamp)
    {
        bool server = role == "server";
        Require(Env("LAB_STATE_DIR") == (server ? null : root) &&
                Env("LAB_READY_FILE") == (server ? null : Path.Combine(root, "ready")) &&
                Env("LAB_DESKTOP_PIPE") == (server ? "1" : null));
        string? island = Env("LAB_ISLAND");
        Require(Env("LAB_DESKTOP_WORLD_ID") == (server && island != null ? "1" : null));

        if (!server && argv is ["--online"])
        {
            const string prefix = "wss://labyrinth.chrisvouga.dev/rooms/", suffix = "/join";
            var url = Env("LABYRINTH_JOIN") ?? throw new InvalidDataException();
            Require(island == null && Env("LAB_TICKET_STDIN") is null or "1" &&
                    url.StartsWith(prefix, StringComparison.Ordinal) && url.EndsWith(suffix, StringComparison.Ordinal) &&
                    url.Length > prefix.Length + suffix.Length);
            OpenRequest.Room(url[prefix.Length..^suffix.Length]);
            // No hosted admission and no reading or relaying private ticket bytes.
            return 75;
        }

        Require(argv.Length == 3 && Env("LABYRINTH_JOIN") == null && Env("LAB_TICKET_STDIN") == null);
        string profile = Path.Combine(root, "saves", slot.ToString());
        if (island != null)
        {
            string digits = Directory.GetParent(island)!.Name;
            Number(digits);
            Require(island == Path.Combine(root, "islands", digits, "cartography") &&
                    (!server || argv[1] == digits));
            DirectoryTree(island);
            profile = Path.Combine(profile, "islands", digits);
            DirectoryTree(profile);
        }
        Require(argv[2] == Path.Combine(profile, server ? "island.save" : "solo.ticket"));

        // The starter has no transferable lease inside a trial. Bind the
        // cancellation to one parent, snapshot and expedition. Neither peer
        // sends any credential, gameplay data or profile path to the other.
        var pair = SHA256.HashData(Encoding.UTF8.GetBytes($"close/v1\n{getppid()}\n{stamp}\n{profile}"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        if (server)
        {
            Require(argv[0] == "127.0.0.1:0");
            Number(argv[1]); // Default solo gets entropy, never a profile selector.
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start(1);
            Console.WriteLine(listener.LocalEndpoint);
            Console.Out.Flush();
            using var client = listener.AcceptTcpClientAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
            listener.Stop();
            client.GetStream().Write(pair);
            client.Client.Shutdown(SocketShutdown.Send);
            // The old driver drops its ownership pipe after the client exits.
            var eof = Task.Run(() => Console.OpenStandardInput().ReadByte());
            Require(eof.WaitAsync(timeout.Token).GetAwaiter().GetResult() == -1);
        }
        else
        {
            Require(argv[1] == "");
            var address = IPEndPoint.Parse(argv[0]);
            Require(address.Address.Equals(IPAddress.Loopback) && address.Port > 0 && address.ToString() == argv[0]);
            using var client = new TcpClient(AddressFamily.InterNetwork);
            client.ConnectAsync(address, timeout.Token).AsTask().GetAwaiter().GetResult();
            var echo = new byte[pair.Length];
            client.GetStream().ReadExactlyAsync(echo, timeout.Token).AsTask().GetAwaiter().GetResult();
            Require(echo.AsSpan().SequenceEqual(pair));
        }
        return 0; // driver::Boot::Closed before readiness. The staged trial stays unconfirmed.
    }
}
