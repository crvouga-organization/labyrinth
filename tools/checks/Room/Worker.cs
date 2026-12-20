using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static partial class RoomEvidence
        {
            // A loopback implementation of the Worker's private callback
            // contract. No service binding, real ticket or external I/O.
            sealed class Callback : IDisposable
            {
                readonly HttpListener listener = new HttpListener();
                readonly Task responder;
                volatile bool closing;
                internal readonly string Origin;
                internal byte[] Chart, Checkpoint;
                internal readonly HashSet<(uint, string)> Ledger = new HashSet<(uint, string)>();
                internal int ChartRetries, SaveRetries, ClaimAttempts, Conflicts;
                internal volatile bool LoseClaimAck, RejectWriter, LoseSaveAck;

                internal Callback()
                {
                    using var port = new TcpListener(IPAddress.Loopback, 0);
                    port.Start();
                    Origin = "http://127.0.0.1:" + ((IPEndPoint)port.LocalEndpoint).Port;
                    port.Stop();
                    listener.Prefixes.Add(Origin + "/");
                    listener.Start();
                    responder = Run();
                }

                async Task Run()
                {
                    while (!closing)
                    {
                        HttpListenerContext context;
                        try { context = await listener.GetContextAsync(); }
                        catch (Exception e) when (closing &&
                            (e is HttpListenerException || e is ObjectDisposedException)) { return; }
                        using var response = context.Response;
                        // Count only the scripted acknowledgement losses. Reusing a
                        // just-completed 204 can lose the next PUT before Serve sees it.
                        response.KeepAlive = false;
                        try { Serve(context.Request, response); }
                        catch { response.StatusCode = 400; throw; }
                    }
                }

                void Serve(HttpListenerRequest request, HttpListenerResponse response)
                {
                    string path = request.RawUrl;
                    Require(request.Headers["Authorization"] == null && request.Headers["Cookie"] == null,
                            "credentials on a private callback");
                    if (RejectWriter)
                    {
                        ++Conflicts;
                        response.StatusCode = 409;
                        return;
                    }
                    if (request.HttpMethod == "GET")
                    {
                        Require(request.Headers["Content-Length"] == null && !request.HasEntityBody, "streamed GET");
                        byte[] bytes = path switch
                        {
                            "/chart" => Chart, "/checkpoint" => Checkpoint,
                            _ => throw new InvalidDataException("unknown callback")
                        };
                        if (bytes == null) { response.StatusCode = 204; return; }
                        if (path == "/checkpoint") response.SendChunked = true;
                        else response.ContentLength64 = bytes.Length;
                        response.OutputStream.Write(bytes);
                        return;
                    }
                    Require(request.ContentLength64 > 0 && request.ContentLength64 <= Rules.ChartLimit &&
                        request.ContentType == "application/octet-stream", "unbounded callback body");
                    byte[] body = new byte[(int)request.ContentLength64];
                    request.InputStream.ReadExactly(body);
                    if (path == "/chart" && request.HttpMethod == "PUT")
                    {
                        Require(Checkpoint == null, "chart was published after a checkpoint");
                        if (Chart == null)
                        {
                            Chart = body;
                            response.StatusCode = 503; // publication succeeded, acknowledgement was lost
                            return;
                        }
                        Require(body.AsSpan().SequenceEqual(Chart), "chart retry changed bytes");
                        ++ChartRetries;
                    }
                    else if (path == "/checkpoint" && request.HttpMethod == "PUT")
                    {
                        var saved = RoomSave.Decode(body);
                        Require(body.Length <= Rules.SaveLimit && (!saved.Seeded ||
                            (Chart != null && SHA256.HashData(Chart).AsSpan().SequenceEqual(saved.Digest))),
                            "checkpoint published before its chart");
                        ulong previous = Checkpoint == null ? 0 : BinaryPrimitives.ReadUInt64LittleEndian(Checkpoint);
                        if (previous >= saved.Generation)
                        {
                            if (!body.AsSpan().SequenceEqual(Checkpoint)) { response.StatusCode = 409; return; }
                            ++SaveRetries;
                        }
                        Checkpoint = body;
                        if (previous == 0 || LoseSaveAck) { response.StatusCode = 503; return; }
                    }
                    else if (request.HttpMethod == "POST" && path.StartsWith("/claim/", StringComparison.Ordinal))
                    {
                        uint run = uint.Parse(path[7..], CultureInfo.InvariantCulture);
                        Require(body.Length == 16 && new Guid(body) != Guid.Empty &&
                            RoomSave.Decode(Checkpoint).Pending.Contains((run, new Guid(body))),
                            "award before durable checkpoint");
                        ++ClaimAttempts;
                        Ledger.Add((run, Convert.ToHexString(SHA256.HashData(body))));
                        if (LoseClaimAck) { response.StatusCode = 503; return; }
                    }
                    else throw new InvalidDataException("incorrect private method or route");
                    response.StatusCode = 204;
                }

                public void Dispose()
                {
                    // Close can fault the pending accept before IsListening
                    // changes. Publish the shutdown before waking the waiter.
                    closing = true;
                    listener.Close();
                    responder.GetAwaiter().GetResult();
                }
            }

            internal static void Claims()
            {
                Require(WorkerRoomStore.RequestTimeout(HttpMethod.Get, "/checkpoint") == TimeSpan.FromSeconds(30) &&
                        WorkerRoomStore.RequestTimeout(HttpMethod.Get, "/chart") == TimeSpan.FromSeconds(30) &&
                        WorkerRoomStore.RequestTimeout(HttpMethod.Put, "/chart") == TimeSpan.FromSeconds(30) &&
                        WorkerRoomStore.RequestTimeout(HttpMethod.Put, "/checkpoint") == TimeSpan.FromSeconds(2) &&
                        WorkerRoomStore.RequestTimeout(HttpMethod.Post, "/claim/1") == TimeSpan.FromSeconds(2),
                        "startup reads or durable write deadlines changed");
                var source = new Source(First, Rules.StoragePart + 1);
                using var worker = new Callback();
                using var store = new WorkerRoomStore(worker.Origin);
                var players = Enumerable.Range(0, Rules.Crew).Select(_ => new Profile(source)).ToArray();
                var crew = new RoomClient[Rules.Crew];
                Guid history;
                Guid[] originals;
                using (var room = source.Open(store))
                using (var server = Listen(room))
                {
                    Require(worker.ChartRetries == 1 && worker.SaveRetries == 1, "no identical publication retry");
                    history = room.History;
                    for (int i = 0; i < Rules.Crew; ++i) crew[i] = Join(room, server, players[i]);
                    originals = RoomSave.Decode(worker.Checkpoint).Accounts.Select(a => a.Ticket).ToArray();
                    crew[1].Dispose();
                    Until(room, () => server.Connections == 3 && source.Game.Online == 3);
                    source.Now += RoomLimits.RecoverySeconds + 1;
                    var newcomer = new Profile(source);
                    Denied(() => Join(room, server, newcomer), RoomDenial.Full);
                    Until(room, () => server.Connections == 3);
                    Require(worker.Ledger.Count == 0, "award before banking");
                    worker.LoseClaimAck = true;
                    source.Game.BankNext = true;
                    Drive(room, crew[0].ExchangeAsync(new Command(1, default, 0)));
                    Require(room.PendingClaims == 4 && worker.Ledger.Count == 1 && worker.ClaimAttempts == 3,
                            "lost claim acknowledgement did not keep four original recipients");
                    crew[1] = Join(room, server, newcomer);
                    Require(crew[1].Seat == 1 && room.PendingClaims == 4, "late arrival replaced an award");
                    source.Game.SailNext = true;
                    Drive(room, crew[0].ExchangeAsync(new Command(2, default, 0, action: Verb.New)));
                    var saved = RoomSave.Decode(worker.Checkpoint);
                    Require(saved.Accounts[1].Ticket != originals[1] &&
                            saved.Pending.Contains((0, originals[1])) && !saved.Pending.Contains((0, saved.Accounts[1].Ticket)),
                            "award followed the replacement seat");
                    foreach (var member in crew) member.Dispose();
                    Until(room, () => server.Connections == 0 && source.Game.Online == 0);
                }
                worker.LoseClaimAck = false;
                using (var restart = source.Open(store))
                {
                    Require(restart.History == history && restart.PendingClaims == 0 && source.Game.Run == 1 &&
                            source.Game.Online == 0 && source.Creates == 1, "authority did not recover pending claims");
                    Require(worker.Ledger.SetEquals(originals.Select(id => (0U, Convert.ToHexString(
                        SHA256.HashData(id.ToByteArray()))))), "incorrect winners after interrupted delivery");
                }
                // No intervening save removed the pending list. Replay once more.
                int attempts = worker.ClaimAttempts;
                using (var restart = source.Open(store))
                using (var client = RoomClient.ConnectLocal(restart, players[0].Guest))
                {
                    Require(worker.ClaimAttempts == attempts + 4 && worker.Ledger.Count == 4 &&
                        RoomSave.Decode(worker.Checkpoint).Pending.Count == 0, "non-idempotent award replay");
                    source.Game.BankNext = true;
                    client.ExchangeLocal(new Command(3, default, 0));
                    var current = RoomSave.Decode(worker.Checkpoint).Accounts;
                    Require(worker.Ledger.Count == 8 && current.All(a => worker.Ledger.Contains(
                        (1U, Convert.ToHexString(SHA256.HashData(a.Ticket.ToByteArray()))))),
                        "next voyage did not pay its own participants exactly once");
                    source.Game.SailNext = true;
                    client.ExchangeLocal(new Command(4, default, 0));
                    byte[] previous = worker.Checkpoint;
                    worker.RejectWriter = true;
                    source.Game.BankNext = true;
                    Throws<IOException>(() => client.ExchangeLocal(new Command(5, default, 0)), "fenced write");
                    Throws<ObjectDisposedException>(restart.Advance, "fenced authority advancing");
                    Require(worker.Conflicts == 1 && ReferenceEquals(worker.Checkpoint, previous) &&
                            worker.Ledger.Count == 8, "stale writer retried or issued a claim");
                }
                Console.WriteLine("Private HTTP callbacks passed chart-before-save, byte-identical retries, four original " +
                                  "winners, lost acknowledgements, two restarts, replacement seat and writer fencing.");
            }

            internal static void Unseeded()
            {
                foreach (string address in new[] { "https://store.internal", "http://store.internal/other",
                    "http://other.test", "http://store.internal#west", "http://127.0.0.1:0", "http://localhost/?room=east" })
                    Reject(() => new WorkerRoomStore(address).Dispose(), "public or invalid callback");
                var source = new Source(7);
                using var worker = new Callback();
                using var store = new WorkerRoomStore(worker.Origin);
                int choices = 0, reads = 0;
                RoomChart Catalogue(ulong? seed)
                {
                    if (seed.HasValue) { Require(seed == source.Seed, "lost installed seed"); ++reads; }
                    else ++choices;
                    return new RoomChart(source.Seed, source.Bytes);
                }
                RoomAuthority Open() => RoomAuthority.Open(store, null, null, source.Verify, source.Mount, Catalogue);
                using (var first = Open())
                {
                    Require(worker.Chart == null && !RoomSave.Decode(worker.Checkpoint).Seeded, "null seed became explicit");
                    worker.LoseSaveAck = true;
                    var profile = new Profile(source);
                    Throws<IOException>(() => RoomClient.ConnectLocal(first, profile.Guest), "ambiguous publication");
                    Throws<ObjectDisposedException>(first.Advance, "writer continued after ambiguous publication");
                    Require(worker.SaveRetries == 3 && source.Game.Online == 1, "unexpected publication count");
                }
                worker.LoseSaveAck = false;
                using var restart = Open();
                Require(choices == 1 && reads == 1 && restart.Chart.Seed == 7 && source.Game.Online == 0,
                    "unseeded room chose another chart or retained a socket after crash");
                Reject(() => source.Open(store), "explicit seed substituted for a null seed");
                Console.WriteLine("Unseeded hosted room retained its installed chart after an ambiguous checkpoint.");
            }
        }
    }
}
