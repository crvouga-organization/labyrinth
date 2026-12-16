// One client process, one independent production transport, ticket and chart cache.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Session;

static class Crew
{
    static double Millis => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    static string phase = "admission";

    static void Check(bool ok)
    {
        if (!ok) throw new InvalidDataException();
    }

    static async Task Await(Func<bool> ready, CancellationToken token)
    {
        while (!ready()) await Task.Delay(3, token);
    }

    static async Task Run(string[] args)
    {
        string endpoint = args[0];
        Check(endpoint.StartsWith("ws://127.0.0.1:", StringComparison.Ordinal) &&
              RoomClient.Resolve(endpoint).Host == "127.0.0.1");
        bool bundled = args[1] == "bundled";
        ulong? seed = bundled ? null : Rules.ParseSeed(args[1]);
        string digest = bundled ? null : args[3];
        byte[] content = Convert.FromHexString(args[2]);
        int count = int.Parse(args[4]), warmup = int.Parse(args[5]);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(65 + count / Rules.Hz));
        var token = timeout.Token;
        byte[] ticket = null;
        SessionViews screen = null;
        async Task<RoomClient> Join()
        {
            screen = new SessionViews();
            var guest = new RoomGuest((id, bytes) =>
            {
                Check(!seed.HasValue || id == seed);
                screen.Charts = RoomCharts.Read(id, bytes, bundled, bundled ? args[3] : null);
            }, screen.Read, cacheDirectory: "charts", loadTicket: _ => ticket, saveTicket: (_, bytes) => ticket = bytes,
               contentId: content, verifyAuthority: build => Check(build.Equals(default(PlayBuild))));
            var connected = await RoomClient.ConnectAsync(endpoint, guest, token);
            seed ??= connected.Chart.Seed;
            digest ??= Convert.ToHexString(connected.Chart.Digest.Span).ToLowerInvariant();
            Check(connected.Chart.Seed == seed);
            Check(Convert.ToHexString(connected.Chart.Digest.Span).ToLowerInvariant() == digest);
            return connected;
        }

        string Signal(string name) => Path.Combine("..", name);
        double connecting = Millis;
        using var client = await Join();
        var initial = screen.Take(client);
        int seat = initial.Seat;
        Check(client.Frame.Ack == 0 && initial.Run == 0 && ticket != null);
        double joinMs = Millis - connecting;
        File.WriteAllText("pending", JsonSerializer.Serialize(new { seat, joinMs, initial.Tick,
            seed = seed.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            chartSha256 = digest, chartBytes = client.Chart.Bytes.Length }));
        File.Move("pending", "ready");
        phase = "barrier";
        await Await(() => File.Exists(Signal("begin")), token);
        double start = long.Parse(File.ReadAllText(Signal("begin"))) / 1e6;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        // After measuring all four, withhold a half-second of new inputs on one
        // seat. Its socket stays open and all replies are consumed.
        int pause = seat == 0 ? Rules.Hz / 2 : 0;
        int last = count + 4 * Rules.Hz - pause;
        var sent = new double[last + 1];
        var calls = new bool[last + 1];
        int scheduled = 0, issued = 0;
        async Task<Command> Next(CancellationToken cancel)
        {
            int index = ++scheduled;
            if (seat == 3 && index > last) await Task.Delay(Timeout.Infinite, cancel);
            double due = start + (index - 1) * 1000.0 / Rules.Hz;
            // A saturated sender can be seconds behind its nominal schedule.
            // Start the pause at the actual last send and resume at 30 Hz.
            if (pause != 0 && index > count)
                due = sent[count] + (index - count + pause) * 1000.0 / Rules.Hz;
            while (Millis < due) await Task.Delay(Math.Max(1, (int)(due - Millis)), cancel);
            // Pace back and forth on distinct lanes near the actual spawn points.
            float side = (seat & 1) == 0 ? -1 : 1;
            float direction = ((index - 1) / 18) % 2 == 0 ? side : -side;
            bool call = index > warmup && index <= count - 15 && (index - warmup - 12 - 16 * seat) % 90 == 0;
            if (index <= last) { calls[index] = call; sent[index] = Millis; Volatile.Write(ref issued, index); }
            return new Command((ulong)index, new Point(0.36f * direction, 0), direction * 1.5f,
                               action: call ? Verb.Call : Verb.None);
        }

        bool finished = false, sawDeparture = false;
        ulong previous = 0;
        using var trace = new StreamWriter("frames.ndjson");
        void Accept(RoomFrame frame)
        {
            double received = Millis;
            var state = screen.Take(client);
            Check(frame.Run == 0 && frame.Ack == previous + 1 && frame.Tick > initial.Tick);
            previous = frame.Ack;
            if (frame.Ack <= (ulong)last)
            {
                int index = (int)frame.Ack;
                // Village voices can share a numerical source ID with a sailor.
                // Match the actual sender's command tick, strength and contact.
                var voices = state.Contacts.Where(c => c.Kind == ContactKind.Voice && c.Loudness == 1 &&
                    c.Source >= 0 && c.Source < Rules.Crew).ToArray();
                var sailor = state.Crew[seat];
                ulong call = calls[index] ? voices.Single(c => c.Source == seat && c.Tick == frame.Tick &&
                    c.At.Distance(sailor.Position) < .25f && MathF.Abs(c.Y - sailor.Y - 1.5f) < .25f).Sequence : 0;
                trace.WriteLine(JsonSerializer.Serialize(new {
                    index, tick = frame.Tick, sent = sent[index] - start, received = received - start,
                    pending = Volatile.Read(ref issued) - index,
                    x = sailor.Position.X, z = sailor.Position.Z, moving = sailor.Moving,
                    allMoving = state.Crew.All(p => p.Moving), online = state.Crew.Count(p => p.Online),
                    payload = client.PayloadBytes, call, voices = voices.Select(c => c.Sequence)
                }));
                if (index != last) return;
                trace.Flush();
                if (seat != 3) return;
            }
            else if (!state.Crew[3].Online)
            {
                if (!sawDeparture) File.WriteAllText(Signal("departed-" + seat), "");
                sawDeparture = true;
                return;
            }
            else if (!sawDeparture || state.Crew[3].Ack <= (ulong)(count + 4 * Rules.Hz)) return;
            else File.WriteAllText(Signal("returned-" + seat), "");
            finished = true;
            stop.Cancel();
        }

        phase = "stream";
        try { await client.StreamAsync(Next, Accept, stop.Token); }
        catch (OperationCanceledException) when (finished) { }
        Check(finished);
        double? returnMs = null;
        int repairs = client.Recoveries;
        if (seat == 3)
        {
            phase = "departure";
            bool Seen(string name) => Enumerable.Range(0, 3).All(i => File.Exists(Signal(name + i)));
            await Await(() => Seen("departed-"), token);
            phase = "rejoin";
            var cached = File.ReadAllBytes(Path.Combine("charts", digest + ".chart"));
            Check(SHA256.HashData(cached).AsSpan().SequenceEqual(client.Chart.Digest.Span));
            double retry = Millis;
            using var returning = await Join();
            var restored = screen.Take(returning);
            Check(restored.Seat == seat && returning.Frame.Ack == previous && restored.Tick >= client.Frame.Tick);
            var reply = await returning.ExchangeAsync(new Command(previous + 1, default, 0, action: Verb.Call), token);
            Check(screen.Take(returning).Seat == seat && reply.Ack == previous + 1);
            returnMs = Millis - retry;
            repairs += returning.Recoveries;
            phase = "rejoined";
            await Await(() => Seen("returned-"), token);
            await returning.CloseAsync(token);
        }
        File.WriteAllText("done", JsonSerializer.Serialize(new { seat, repairs, returnMs, sawDeparture }));
    }

    // Prepare once outside every measured interval. The authority chooses
    // the requested page on creation and its own recorded page on reopening.
    static void Prepare(string id, string collection)
    {
        ulong seed = Rules.ParseSeed(id);
        Check(seed.ToString(System.Globalization.CultureInfo.InvariantCulture) == id);
        using var pin = new StreamReader(typeof(Crew).Assembly.GetManifestResourceStream("islands.sha256"));
        string index = pin.ReadToEnd().Trim();
        var store = new TrialStore();
        RoomCharts charts = null;
        void Open(byte[] prior)
        {
            VoyageGame game = null;
            try
            {
                using var room = RoomAuthority.Open(store, null, null,
                    (key, bytes) => charts = RoomCharts.Read(key, bytes, true, index),
                    (chart, saved) => game = new VoyageGame(charts, chart.Digest.ToArray(), saved,
                                                           _ => new SurveyContacts(), shared: true),
                    saved =>
                    {
                        Check(prior == null ? !saved.HasValue : saved == seed);
                        return RoomCharts.Installed(collection, saved ?? seed, index);
                    });
                var bytes = store.ReadCheckpoint();
                var state = RoomSave.Decode(bytes);
                Check(!state.Seeded && state.Seed == seed && state.Generation == 1 && room.Generation == 1 &&
                      state.Digest.AsSpan().SequenceEqual(room.Chart.Digest.Span) &&
                      state.Pending.Count == 0 && state.Accounts.All(a => a.Ticket == Guid.Empty && a.Left == 0));
                Check(game.Tick == 0 && game.Run == 0 && !game.Won && !game.Wipe &&
                      state.Payload.AsSpan().SequenceEqual(game.Checkpoint()) &&
                      Enumerable.Range(0, Rules.Crew).All(i => !game.Player(i).Occupied && !game.Player(i).Online &&
                          game.Player(i).Ack == 0 && !game.Participated(i)));
                if (prior == null) return;
                Check(prior.AsSpan().SequenceEqual(bytes));
                using (var file = new FileStream("room.save", FileMode.CreateNew, FileAccess.Write))
                    file.Write(bytes);
                Console.WriteLine(JsonSerializer.Serialize(new {
                    seed = id, second = charts.Second.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    indexSha256 = index, chartSha256 = RoomBytes.Key(state.Digest), chartBytes = room.Chart.Bytes.Length,
                    payloadSha256 = RoomBytes.Key(RoomBytes.Hash(state.Payload)),
                    saveSha256 = RoomBytes.Key(RoomBytes.Hash(bytes))
                }));
            }
            finally { game?.Dispose(); }
        }
        Open(null);
        Open(store.ReadCheckpoint());
    }

    static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && args[0] == "--prepare-bundled")
            {
                phase = "prepare";
                Prepare(args[1], args[2]);
            }
            else await Run(args);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(phase + " " + e.GetType().Name);
            return 1;
        }
    }
}
