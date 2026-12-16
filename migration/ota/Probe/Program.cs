using System.Diagnostics;
using System.IO.Pipes;
using Labyrinth.Bootstrap;
using static Labyrinth.Bootstrap.Wire;
using static Rehearsal.Example;

namespace Rehearsal;

// This executable only lives inside the disposable signed test ZIPs. It
// exercises real child ownership and private pipes without requiring Unity.
internal static class Program
{
    private sealed record Hello(Challenge Request, byte[] Ticket);

    private static int Main(string[] args)
    {
        try
        {
            var build = Load<Build>(Path.Combine(AppContext.BaseDirectory, "build.json"));
            if (args is ["--authority"])
            {
                var hello = Receive<Hello>(Console.OpenStandardInput());
                Send(Console.OpenStandardOutput(), Answer(hello, build));
                return 0;
            }
            return Play(build, args);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException)
        {
            return 13;
        }
    }

    private static string Client(Challenge request)
    {
        string root = Path.GetDirectoryName(request.Lease)!;
        Require(File.Exists(Path.Combine(root, "fixture", "mode")) &&
            Path.GetDirectoryName(request.Data) == Path.Combine(root, "profiles") &&
            request.Lease == Path.Combine(root, "player.lock"), "Missing test workspace.");
        return root;
    }

    private static string[] Saves(string data) =>
        Directory.GetFiles(data, "island.save", SearchOption.AllDirectories);

    private static Witness Answer(Hello hello, Build build)
    {
        var request = hello.Request;
        string root = Client(request);
        if (request.Hosted)
        {
            string host = Path.Combine(root, "..", "host");
            byte[] bytes = File.ReadAllBytes(Path.Combine(host, "room"));
            var room = Decode<Room>(bytes);
            var seat = room.Seats.Single(s => s.Binding == Hash(hello.Ticket));
            return new Witness(request.Nonce, Load<Build>(Path.Combine(host, "build")),
                seat.Number, Hash(bytes));
        }
        foreach (string path in Saves(request.Data))
        {
            var save = Load<Save>(path);
            Require(save.Schema == build.Schema && save.Chart == Hash(File.ReadAllBytes(
                Path.Combine(root, "charts", save.Seed.ToString(), "island.pack"))), "Incompatible save or chart.");
        }
        return new Witness(request.Nonce, build, 0, Fingerprint(request.Data));
    }

    private static string Fingerprint(string path) => Progress(
        Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(path, f)), path);

    private static Witness Exchange(Challenge request, string root)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        start.ArgumentList.Add("--authority");
        using var server = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            byte[] ticket = request.Hosted ? File.ReadAllBytes(Path.Combine(root, "private", "return")) : [];
            Send(server.StandardInput.BaseStream, new Hello(request, ticket));
            var reply = Receive<Witness>(server.StandardOutput.BaseStream, timeout.Token);
            Require(server.WaitForExit(5000) && server.ExitCode == 0 && reply.Nonce == request.Nonce,
                "No fresh authority reply.");
            return reply;
        }
        finally
        {
            if (!server.HasExited) { server.Kill(); server.WaitForExit(); }
        }
    }

    private static int Play(Build build, string[] args)
    {
        using var input = new AnonymousPipeClientStream(PipeDirection.In, Environment.GetEnvironmentVariable(ToPlayer)!);
        using var output = new AnonymousPipeClientStream(PipeDirection.Out, Environment.GetEnvironmentVariable(FromPlayer)!);
        Environment.SetEnvironmentVariable(ToPlayer, null);
        Environment.SetEnvironmentVariable(FromPlayer, null);
        var request = Receive<Challenge>(input);
        Require(request.Hosted ? args is ["--join", "labyrinth://join/harbor"] : args.Length == 0,
            "Unexpected launch option.");
        string root = Client(request);
        string fixture = Path.Combine(root, "fixture");
        string mode = File.ReadAllText(Path.Combine(fixture, "mode"));
        if (mode == "crash" || mode == "candidate-crash" && build.Schema == 2) return 12;
        using var lease = mode == "lease" ? null :
            new FileStream(request.Lease, FileMode.Open, FileAccess.Write, FileShare.None);

        string header = Path.Combine(request.Data, request.Profile.ToString("D"), "profile");
        if (File.Exists(header)) Require(Load<ushort>(header) <= build.Schema, "Cannot downgrade this save.");
        if (!File.Exists(header) || Load<ushort>(header) != build.Schema) Store(header, build.Schema);
        foreach (string path in Saves(request.Data))
        {
            var previous = Load<Save>(path);
            Require(previous.Schema <= build.Schema && previous.Trophies >= 0, "Unreadable progress.");
            if (previous.Schema < build.Schema)
            {
                Store(path, previous with { Schema = build.Schema });
                if (mode == "conversion") return 14; // fail midway through a real copy
            }
        }
        if (mode == "oversize")
        {
            output.Write([255, 255, 255, 127]);
            return 15;
        }
        string progress = Fingerprint(request.Data);
        Witness? reply = mode == "absent" ? null : Exchange(request, root);
        if (reply != null)
        {
            if (!request.Hosted) Require(reply.State == progress, "Authority read another profile.");
            Store(Path.Combine(fixture, "observed"), reply);
        }

        // A tiny offscreen software frame for the pipe fixture. This is not
        // evidence of a Unity presentation, GPU submission or actual gameplay.
        ulong frame = 0;
        if (mode != "frame")
        {
            byte[] image = new byte[64 * 36];
            for (int i = 0; i < image.Length; ++i) image[i] = (byte)(i % 64 + i / 64 + (int)build.Id);
            File.WriteAllBytes(Path.Combine(fixture, "frame"), image);
            frame++;
        }
        var ready = new Ready(mode == "nonce" ? "old" : request.Nonce,
            mode == "profile" ? Guid.Empty : request.Profile,
            mode == "build" ? build with { Id = 1 } : build,
            mode == "stale" ? build with { Generator = 1 } : reply?.Authority,
            mode == "scope" ? !request.Hosted : request.Hosted, frame,
            mode switch { "unreadable" => null, "digest" => "changed", _ => progress });
        if (mode == "disconnect") input.Dispose();
        Send(output, ready);
        if (mode == "disconnect")
        {
            // Keep the lease for a short interval while the commit pipe is closed.
            Task.Delay(250).GetAwaiter().GetResult();
            return 18;
        }
        if (!Receive<bool>(input)) return 16;
        if (mode == "exit") return 0;
        if (mode.StartsWith("previous", StringComparison.Ordinal))
        {
            Send(output, new Request("previous", mode == "previous-stale" ? "stale" : request.Nonce));
            var ack = Receive<Acknowledgement>(input);
            Require(ack.Nonce == request.Nonce && ack.Command == "previous", "Unexpected acknowledgement.");
            Store(Path.Combine(fixture, "ack"), ack.Accepted);
            if (ack.Accepted)
            {
                File.WriteAllText(Path.Combine(fixture, "mode"), "normal");
                return mode == "previous-crash" ? 17 : 0;
            }
        }
        while (input.ReadByte() >= 0) { } // A live player holds the lease through EOF.
        return 0;
    }
}
