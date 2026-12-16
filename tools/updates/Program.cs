using System.Diagnostics;
using System.Security.Cryptography;
using Labyrinth.Bootstrap;
using static Rehearsal.Example;

namespace Rehearsal;

internal static class Program
{
    private static int checks, rejected;

    internal static void Check(bool value, string description)
    {
        if (!value) throw new InvalidOperationException("Failed: " + description);
        checks++;
    }

    internal static void Reject<T>(Action action, string reason = "") where T : Exception
    {
        try { action(); }
        catch (T error) when (error.Message.Contains(reason, StringComparison.OrdinalIgnoreCase))
        {
            rejected++;
            return;
        }
        throw new InvalidOperationException("Expected refusal: " + typeof(T).Name + " " + reason);
    }

    private static int Main(string[] args)
    {
        if (args is ["--interrupt"] or ["--documents"]) return Restart.Worker(args[0] == "--documents");
        if (args is ["--session"]) return HelperChecks.Worker();
        if (args.Length != 0) return 2;
        var timer = Stopwatch.StartNew();
        var scratch = Directory.CreateTempSubdirectory("lab-ota-case-");
        try
        {
            Run(scratch.FullName);
            Console.WriteLine($"PASS  {checks} assertions, {rejected} expected refusals in {timer.Elapsed.TotalSeconds:F2}s.");
            Console.WriteLine("Offline fixture only. Production Sigstore, Apple signing/notarization, installed starter transition, Unity and hosted service remain unverified.");
            return 0;
        }
        finally { scratch.Delete(true); }
    }

    private static void Run(string root)
    {
        using var signer = new PublisherFixture();
        using var publicKey = ECDsa.Create();
        publicKey.ImportSubjectPublicKeyInfo(signer.PublicKey, out _);
        var verifier = new Verifier(publicKey);
        var a = signer.Create(101, 1);
        var b = signer.Create(102, 2);
        var feed = new Feed(Path.Combine(root, "feed"));
        ChannelChecks.Run(root, a, verifier, feed);
        Integrity.Run(root, a, signer, publicKey, feed);
        Console.WriteLine("Authenticated metadata, package bounds, exact file sets and production refusals passed.");
        SessionChecks.Run(root, a, b, verifier, feed);
        Console.WriteLine("Bounded document delivery, profile ownership, fresh join checks and periodic background staging passed.");
        HelperChecks.Run(root, a, b, verifier, feed, signer.PublicKey);
        Console.WriteLine("Closed helper handoff, interrupted replacement, signed retry and supervised rollback passed.");

        var one = new Client(Path.Combine(root, "one"), verifier, 1);
        var two = new Client(Path.Combine(root, "two"), verifier, 2);
        byte[] bytes = RandomNumberGenerator.GetBytes(4096);
        ulong seed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
        var save = new Save(1, seed, Hash(bytes), 1, 25100, -8070, 1);
        string host = Path.Combine(root, "host");
        string room = Path.Combine(host, "room");
        Store(room, new Room("harbor", 42, save, [new Seat(1, Hash(one.Ticket)), new Seat(2, Hash(two.Ticket))]));
        string roomDigest = Hash(File.ReadAllBytes(room));
        Store(Path.Combine(host, "build"), a.Build);
        feed.Publish(a);
        foreach (var client in new[] { one, two })
        {
            var watch = Stopwatch.StartNew();
            var stats = client.Install.Stage(feed);
            using (client.Install.Launch(Selection.Update))
            {
                watch.Stop();
                Check(client.Active.App.Key.Id == a.Manifest.Id && stats.Downloaded == a.Archive.Length &&
                    stats.Reused == 0, "Clean A installation");
            }
            Console.WriteLine($"A{client.Seat}  {stats.Downloaded} payload bytes, {watch.Elapsed.TotalMilliseconds:F0} ms to first acknowledged test session.");
            client.AddProgress(save, bytes);
            client.AddProgress(save.Other(), bytes);
            client.CheckProgress(save);
            client.Rejoin(feed, a.Build, roomDigest);
        }
        Recovery.Resume(one, feed, a, b, signer, save);
        Reject<InvalidDataException>(() => two.Open().Launch(Selection.Current, feed, Client.Invite), "update required");
        Recovery.Damaged(two, feed, b, signer.PublicKey);
        Console.WriteLine("Disk pressure, cache damage and interrupted version publication retained A.");
        Recovery.Trials(two, feed, b, signer.PublicKey, save);
        Console.WriteLine("Failed conversion and launch, trial evidence, crash recovery and explicit retry passed.");
        Store(Path.Combine(host, "build"), b.Build);
        one.Rejoin(feed, b.Build, roomDigest);
        two.Rejoin(feed, b.Build, roomDigest);
        string seat = Path.Combine(two.Root, "private", "return");
        File.WriteAllBytes(seat, new byte[16]);
        Reject<EndOfStreamException>(() => two.Open().Launch(Selection.Current, feed, Client.Invite));
        File.WriteAllBytes(seat, two.Ticket);
        Recovery.Previous(one, feed, save);
        Check(Hash(File.ReadAllBytes(room)) == roomDigest, "Hosted progress unmodified");
        two.Rejoin(feed, b.Build, roomDigest);
        var previous = two.State.Previous;
        File.Delete(Path.Combine(two.App(two.Active.App), Channel.Helper));
        feed.Offline = true;
        two.Mode("exit");
        Check(Installed.Run(two.Open(), feed, Startup.Parse([])) == 0 && two.Active.App == previous!.App &&
            two.Active.Profile == previous.Profile && two.Active.Generation != previous.Generation && two.State.Blocked,
            "Automatic recovery from damaged active app");
        two.CheckProgress(save);
        Console.WriteLine($"Two synthetic seats, seed {seed}, crossing, chart, cargo and one trophy preserved. " +
            "Local previous-build request restored A without rewinding the room.");
    }
}
