#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // The Worker owns the production endpoint. Only an explicitly isolated
    // loopback server takes a filesystem root, listener and launcher signals.
    internal sealed class DedicatedOptions
    {
        internal readonly IPEndPoint Listen;
        internal readonly string Root, ReadyFile, StopFile;
        internal readonly ulong? Seed;
        internal bool Stopping => StopFile != null && File.Exists(StopFile);

        internal DedicatedOptions(string[] args, bool hosted, bool allowLoopback)
        {
            string Option(string key)
            {
                int i = Array.IndexOf(args, key);
                if (i < 0) return null;
                if (i + 1 == args.Length || i != Array.LastIndexOf(args, key) ||
                    string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("Invalid room launch options.");
                return args[i + 1];
            }

            string endpoint = Option("--listen"), root = Option("--data-root"), seed = Option("--seed");
            string ready = Option("--ready-output"), stop = Option("--stop-file");
            if (hosted)
            {
                if (endpoint != null || root != null || seed != null || ready != null || stop != null)
                    throw new ArgumentException("Hosted rooms require private storage.");
                Listen = new IPEndPoint(IPAddress.Any, RoomLimits.Port);
                return;
            }
            if (!allowLoopback || endpoint == null || root == null)
                throw new ArgumentException("Missing private room settings.");
            int split = endpoint.LastIndexOf(':');
            if (split <= 0 || !ushort.TryParse(endpoint.Substring(split + 1), NumberStyles.None,
                                               CultureInfo.InvariantCulture, out ushort port))
                throw new FormatException("Invalid loopback port.");
            Listen = new IPEndPoint(endpoint.Substring(0, split) switch
            {
                "127.0.0.1" => IPAddress.Loopback, "[::1]" => IPAddress.IPv6Loopback,
                _ => throw new FormatException("Expected a loopback listener.")
            }, port);
            Root = Path.GetFullPath(root);
            if (seed != null) Seed = Rules.ParseSeed(seed);
            if (ready != null) ReadyFile = Path.GetFullPath(ready);
            if (stop != null)
            {
                StopFile = Path.GetFullPath(stop);
                string data = Root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(StopFile, ReadyFile, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(StopFile, data, StringComparison.OrdinalIgnoreCase) ||
                    StopFile.StartsWith(data + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Use a separate stop signal outside the room data.");
            }
        }
    }

    // Manual physics consumes one Rules.Seconds step per advance. Keep the
    // fraction in stopwatch units scaled by Hz, independent of render frames.
    internal sealed class DedicatedClock
    {
        readonly Func<long> time;
        readonly Func<bool> advance;
        long last, owed;

        internal DedicatedClock(Func<bool> advance, Func<long> time = null)
        {
            this.advance = advance;
            this.time = time ?? Stopwatch.GetTimestamp;
            last = this.time();
        }

        internal void Pump()
        {
            long now = time();
            long second = Stopwatch.Frequency;
            // Bound retained time after suspension. Spend at most one extra
            // tick per frame, yielding if the first consumed a full interval.
            long elapsed = Math.Min(now - last, 2 * second);
            last = now;
            owed = Math.Min(owed + elapsed * Rules.Hz, 2 * second * Rules.Hz);
            for (int i = 0; i < 2 && owed >= second; i++)
            {
                owed -= second;
                if (!advance())
                {
                    // Empty, welcoming or paused rooms cannot bank game time.
                    owed %= second;
                    last = time();
                    break;
                }
                if (i == 0 && owed >= second && time() - now >= second / Rules.Hz) break;
            }
        }
    }

    internal sealed class DedicatedRoom : IDisposable
    {
        readonly IDisposable storage;
        readonly PlayAuthority host;
        readonly RoomServer listener;
        bool closed;
        internal IPEndPoint Endpoint => listener.Endpoint;
        internal bool Idle => listener.IdleExpired;

        DedicatedRoom(IDisposable storage, PlayAuthority host, RoomServer listener)
        {
            this.storage = storage;
            this.host = host;
            this.listener = listener;
        }

        internal static async Task<DedicatedRoom> StartAsync(SessionRuntime runtime, DedicatedOptions options,
                                                             CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ulong? seed = options.Seed;
            IRoomStore store = options.Root == null ? WorkerRoomStore.FromEnvironment(out seed)
                                                    : new FileRoomStore(options.Root);
            PlayAuthority authority = null;
            RoomServer server = null;
            try
            {
                authority = await PlayAuthority.OpenAsync(runtime, store, seed, null, token);
                token.ThrowIfCancellationRequested();
                server = RoomServer.Start(authority.Room, options.Listen);
                if (options.ReadyFile != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(options.ReadyFile));
                    RoomFiles.Publish(options.ReadyFile, Encoding.ASCII.GetBytes(server.Endpoint.ToString()), false);
                }
                return new DedicatedRoom((IDisposable)store, authority, server);
            }
            catch
            {
                using ((IDisposable)store)
                using (authority)
                    server?.Dispose();
                throw;
            }
        }

        internal bool Advance()
        {
            if (listener.Completion.IsCompleted) throw new IOException("Room listener stopped.");
            // The leased file store and the Worker callback both accept
            // serial writes off-thread. Storage outlives the room's drain.
            ulong before = host.Tick;
            host.Room.AdvanceDedicated();
            return host.Tick != before;
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            using (storage)
            using (host)
                listener.Dispose();
        }
    }
}
#endif
