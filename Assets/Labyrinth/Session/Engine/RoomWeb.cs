#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // Only admission and the chart transfer await browser events. Every yield
    // returns to Unity's main synchronization context without a Task timer.
    internal sealed class RoomSocket : IDisposable
    {
        internal const bool CaptureContext = true;
        readonly byte[] incoming = new byte[RoomLimits.Message];
        int id;
        long listened, silence;

        [DllImport("__Internal")] static extern int LabyrinthRoomOpen(string path, string host, int local,
                                                                    int limit, int capacity);
        [DllImport("__Internal")] static extern int LabyrinthRoomStatus(int id);
        [DllImport("__Internal")] static extern int LabyrinthRoomPoll(int id, [Out] byte[] bytes, int limit);
        [DllImport("__Internal")] static extern int LabyrinthRoomSend(int id, byte[] bytes, int length, int budget);
        [DllImport("__Internal")] static extern int LabyrinthRoomInflate(int id, byte[] bytes, int size, int length);
        [DllImport("__Internal")] static extern int LabyrinthRoomExpanded(int id, [Out] byte[] bytes, int length, [Out] byte[] digest);
        [DllImport("__Internal")] static extern void LabyrinthRoomClose(int id);

        internal string Interruption { private get; set; } = "The room did not send its details.";
        PlayException Interrupted() => new PlayException(Interruption + " Check your connection, then try again.");
        int Check(int result) => result >= 0 ? result : throw Interrupted();
        void CheckTime(long since, int seconds)
        {
            if (Stopwatch.GetTimestamp() - since > seconds * Stopwatch.Frequency)
                throw Interrupted();
        }

        internal static async Task<RoomSocket> Connect(Uri address, CancellationToken token)
        {
            if (address.Scheme != "wss" || address.Host != RoomLimits.Host || !address.IsDefaultPort)
                throw new FormatException("Use a hosted room invitation.");
            var socket = new RoomSocket();
            try
            {
                long since = Stopwatch.GetTimestamp();
                socket.id = LabyrinthRoomOpen(address.AbsolutePath, RoomLimits.Host,
                    PlaySession.Runtime.AllowLoopback ? 1 : 0, RoomLimits.Message, RoomLimits.Window + 2);
                if (socket.id <= 0) throw new PlayException("Open this game from its page in your browser.");
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    int state = LabyrinthRoomStatus(socket.id);
                    if (state > 0) return socket;
                    if (state < 0)
                        throw new PlayException("Could not reach the room. Choose Try again or open the original invitation.");
                    if (Stopwatch.GetTimestamp() - since > (RoomLimits.SeededStartSeconds + 5) * Stopwatch.Frequency)
                        throw new PlayException("The room did not answer in time. Try again with the same invitation.");
                    await Task.Yield();
                }
            }
            catch { socket.Dispose(); throw; }
        }

        internal bool TrySend(byte[] packet)
        {
            if (packet.Length > Rules.InputLimit) throw new InvalidDataException("Oversize room input.");
            return Check(LabyrinthRoomSend(id, packet, packet.Length, RoomLimits.Message)) == 1;
        }

        internal byte[] Poll()
        {
            int n = Check(LabyrinthRoomPoll(id, incoming, incoming.Length));
            if (n == 0) return null;
            silence = 0;
            return incoming.AsSpan(0, n).ToArray();
        }

        internal void CheckConnection(bool pending)
        {
            Check(LabyrinthRoomStatus(id));
            // A frame that blocks the page holds back the room's replies too.
            // Count only a second of it, so mounting an island is not silence.
            long now = Stopwatch.GetTimestamp(), gap = Math.Min(now - listened, Stopwatch.Frequency);
            listened = now;
            silence = pending ? silence + gap : 0;
            if (silence > RoomLimits.SilenceSeconds * Stopwatch.Frequency) throw Interrupted();
        }

        internal async Task Send(byte[] bytes, CancellationToken token)
        {
            long since = Stopwatch.GetTimestamp();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (TrySend(bytes)) return;
                CheckTime(since, 5);
                await Task.Yield();
            }
        }

        internal async Task<byte[]> Receive(CancellationToken token)
        {
            long since = Stopwatch.GetTimestamp();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                byte[] bytes = Poll();
                if (bytes != null) return bytes;
                CheckTime(since, 20);
                await Task.Yield();
            }
        }

        internal async Task<(byte[] bytes, byte[] digest)> Expand(byte[] data, int length, CancellationToken token)
        {
            if (length < 1 || length > Rules.ChartLimit || LabyrinthRoomInflate(id, data, data.Length, length) != 1)
                throw new InvalidDataException("Browser cannot expand this room chart.");
            var bytes = new byte[length];
            var digest = new byte[32];
            long since = Stopwatch.GetTimestamp();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int ready = LabyrinthRoomExpanded(id, bytes, length, digest);
                if (ready < 0)
                    throw new PlayException("The chart could not open. Try again to reload it from the same room.");
                if (ready == 1) return (bytes, digest);
                if (ready == 2) return (bytes, null);
                CheckTime(since, 20);
                await Task.Yield();
            }
        }

        internal Task Close(CancellationToken token, bool waitForPeer = false)
        {
            Dispose();
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            if (id > 0) LabyrinthRoomClose(id);
            id = 0;
        }
    }

    public sealed partial class RoomClient
    {
        // RemoteSession owns this client. The guest decodes each frame
        // before publication and only the decoded snapshot escapes.
        internal RoomWindow StartWindow(Action accepted, Func<RoomFrame, bool> prepareRun) =>
            new RoomWindow(this, socket.TrySend, socket.Poll, _ => accepted(), new RoomDelta.DecodeBuffers(), prepareRun);

        internal void CheckConnection(bool pending) => socket.CheckConnection(pending);
    }

    internal sealed class RemoteSession : IPacedRoom
    {
        readonly RoomClient client;
        readonly RoomClient.RoomWindow window;
        readonly SessionViews views;
        IEnumerator<object> mounting;
        bool closed;

        internal RemoteSession(RoomClient client, SessionViews views)
        {
            this.client = client;
            this.views = views;
            window = client.StartWindow(() => views.Publish(views.Take(client)), PrepareRun);
        }

        // The authority has advanced to another run. Use about half a
        // display interval at 60 Hz, leaving time to draw the last view.
        // The decoder still checks the actual edition in the new snapshot.
        bool PrepareRun(RoomFrame next)
        {
            if (Snapshot.HuntPlan == null) return true;
            long until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 125;
            mounting ??= RunPlan.Steps(views.Charts.Island(next.Run), next.Run).GetEnumerator();
            while (mounting.MoveNext())
                if (Stopwatch.GetTimestamp() >= until) return false;
            mounting.Dispose();
            mounting = null;
            return true;
        }

        public PlaySnapshot Snapshot => views.Current;
        public bool CanAdvance => window.CanAdvance;
        public void Advance(Command input) => Exchange(input);
        public void PollFrame(Action afterReply) => Exchange(null, afterReply);

        void Exchange(Command? input, Action afterReply = null)
        {
            if (closed) throw new ObjectDisposedException(nameof(RemoteSession));
            try
            {
                if (input.HasValue) window.Submit(input.Value);
                else window.Pump(afterReply);
                client.CheckConnection(window.WaitingForSocket);
            }
            catch (Exception)
            {
                Dispose();
                throw new PlayException("The room connection was lost. Rejoin to resume.");
            }
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            mounting?.Dispose();
            client.Dispose();
        }
    }

    // Private browser storage is separate from native player profiles. A proposal
    // must be saved before confirmation, including when storage is restricted.
    internal sealed class BrowserSeat
    {
        [DllImport("__Internal")] static extern int LabyrinthRoomLoad(string key, [Out] byte[] data, int limit);
        [DllImport("__Internal")] static extern int LabyrinthRoomStore(string key, string previous, string value);
        const string Prefix = "labyrinth:web:seat:";
        string previous;

        static string Read(string key, int capacity)
        {
            byte[] data = new byte[capacity];
            int size = LabyrinthRoomLoad(key, data, capacity);
            if (size < 0) throw new PlayException("Check this site's storage before joining.");
            return size == 0 ? null : Encoding.ASCII.GetString(data, 0, size);
        }

        internal static string Existing(Uri room)
        {
            string path = Convert.ToBase64String(RoomBytes.Hash(Encoding.UTF8.GetBytes(room.AbsolutePath)));
            return Read("labyrinth:" + path, 39);
        }

        internal byte[] Load(string key)
        {
            previous = Read(Prefix + key, 132);
            if (previous == null) return null;
            byte[] bytes = Convert.FromBase64String(previous);
            if (bytes.Length != 97 || previous != Convert.ToBase64String(bytes))
                throw new InvalidDataException("Invalid saved browser seat.");
            return bytes;
        }

        internal void Save(string key, byte[] bytes)
        {
            string next = Convert.ToBase64String(bytes);
            if (LabyrinthRoomStore(Prefix + key, previous, next) != 1)
                throw new PlayException("The browser could not save this seat. Check site storage and other tabs.");
            previous = next;
        }
    }
}
#endif
