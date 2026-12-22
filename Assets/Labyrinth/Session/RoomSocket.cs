#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // HTTP upgrade only (RFC 6455 section 4). Leave masking, fragmentation,
    // control frames and closing to the platform's managed WebSocket.
    internal sealed class RoomSocket : IDisposable
    {
        internal const bool CaptureContext = false;
        readonly WebSocket socket;
        readonly byte[] incoming;
        readonly int maxSend;
        // The receive now waiting, and how long silence is excused.
        CancellationTokenSource listening;
        long excused;

        RoomSocket(Stream stream, bool server)
        {
            socket = WebSocket.CreateFromStream(stream, server, null, Timeout.InfiniteTimeSpan);
            incoming = new byte[(server ? Rules.InputLimit : RoomLimits.Message) + 1];
            maxSend = server ? RoomLimits.Message : Rules.InputLimit;
        }

        static string AcceptKey(string key)
        {
            using var sha = SHA1.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(
                key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        }

        static Task Write(Stream stream, string text, CancellationToken token)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            return stream.WriteAsync(bytes, 0, bytes.Length, token);
        }

        static async Task<(string, Dictionary<string, string>)> Headers(Stream stream, CancellationToken token)
        {
            byte[] bytes = new byte[16384];
            int size = 0;
            while (true)
            {
                int n = await stream.ReadAsync(bytes, size, bytes.Length - size, token).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException("Incomplete upgrade.");
                size += n;
                if (size >= 4 && bytes[size - 4] == 13 && bytes[size - 3] == 10 &&
                    bytes[size - 2] == 13 && bytes[size - 1] == 10) break;
                if (size == bytes.Length) throw new InvalidDataException("Oversize upgrade.");
            }
            string[] lines = Encoding.ASCII.GetString(bytes, 0, size - 4)
                .Split(new[] { "\r\n" }, StringSplitOptions.None);
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; ++i)
            {
                int separator = lines[i].IndexOf(':');
                if (separator < 1) throw new InvalidDataException("Invalid upgrade header.");
                string name = lines[i].Substring(0, separator);
                string value = lines[i].Substring(separator + 1).Trim();
                if (fields.ContainsKey(name) && (name.StartsWith("Sec-WebSocket-", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "Host", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Duplicate upgrade header.");
                fields[name] = value;
            }
            return (lines[0], fields);
        }

        static bool Upgrade(Dictionary<string, string> fields) =>
            fields.TryGetValue("Upgrade", out var type) && type.Equals("websocket", StringComparison.OrdinalIgnoreCase) &&
            fields.TryGetValue("Connection", out var connection) &&
            Array.Exists(connection.Split(','), s => s.Trim().Equals("Upgrade", StringComparison.OrdinalIgnoreCase));

        internal static async Task<RoomSocket> Accept(TcpClient tcp, bool full, CancellationToken token)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(12));
            using var abort = deadline.Token.Register(tcp.Dispose);
            tcp.NoDelay = true;
            var stream = tcp.GetStream();
            var (request, fields) = await Headers(stream, deadline.Token).ConfigureAwait(false);
            string status = null;
            fields.TryGetValue("Sec-WebSocket-Key", out var key);
            if (request != "GET /room HTTP/1.1") status = "404 Not Found";
            else if (full) status = "409 Conflict";
            else if (!Upgrade(fields) || !fields.ContainsKey("Host") ||
                     !fields.TryGetValue("Sec-WebSocket-Version", out var version) || version != "13" ||
                     key == null || key.Length != 24 || !Convert.TryFromBase64String(key, new byte[16], out int n) ||
                     n != 16 || fields.ContainsKey("Transfer-Encoding") ||
                     (fields.TryGetValue("Content-Length", out var length) && length != "0"))
                status = "400 Bad Request";
            if (status != null)
            {
                await Write(stream, "HTTP/1.1 " + status + "\r\nConnection: close\r\nContent-Length: 0\r\n\r\n",
                            deadline.Token).ConfigureAwait(false);
                return null;
            }
            await Write(stream, "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\n" +
                        "Connection: Upgrade\r\nSec-WebSocket-Accept: " + AcceptKey(key) + "\r\n\r\n",
                        deadline.Token).ConfigureAwait(false);
            return new RoomSocket(stream, true);
        }

        internal static async Task<RoomSocket> Connect(Uri address, CancellationToken token)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(RoomLimits.SeededStartSeconds + 5));
            var tcp = new TcpClient { NoDelay = true };
            using var abort = deadline.Token.Register(tcp.Dispose);
            try
            {
                await tcp.ConnectAsync(address.DnsSafeHost, address.Port).ConfigureAwait(false);
                Stream stream = tcp.GetStream();
                if (address.Scheme == "wss")
                {
                    var tls = new SslStream(stream, false);
                    await tls.AuthenticateAsClientAsync(address.DnsSafeHost).ConfigureAwait(false);
                    stream = tls;
                }
                string key = Convert.ToBase64String(RoomBytes.RandomId().ToByteArray());
                await Write(stream, "GET " + address.AbsolutePath + " HTTP/1.1\r\nHost: " + address.Authority +
                            "\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n" +
                            "Sec-WebSocket-Key: " + key + "\r\n\r\n", deadline.Token).ConfigureAwait(false);
                var (reply, fields) = await Headers(stream, deadline.Token).ConfigureAwait(false);
                if (reply.StartsWith("HTTP/1.1 409 ", StringComparison.Ordinal))
                    throw new RoomDeniedException(RoomDenial.Full);
                // Do not redirect a private return ticket to another origin.
                if (!reply.StartsWith("HTTP/1.1 101 ", StringComparison.Ordinal) || !Upgrade(fields) ||
                    !fields.TryGetValue("Sec-WebSocket-Accept", out string accept) || accept != AcceptKey(key) ||
                    fields.ContainsKey("Sec-WebSocket-Protocol") || fields.ContainsKey("Sec-WebSocket-Extensions"))
                    throw new RoomDeniedException(RoomDenial.Unavailable);
                return new RoomSocket(stream, false);
            }
            catch { tcp.Dispose(); throw; }
        }

        // The next frame shows this guest another island. Assembling it blocks
        // a browser just as the first one did, so excuse the same interval,
        // including for the receive that is already waiting.
        internal void Mounting()
        {
            const int seconds = RoomLimits.FirstInputSeconds;
            lock (incoming)
            {
                excused = Stopwatch.GetTimestamp() + seconds * Stopwatch.Frequency;
                listening?.CancelAfter(TimeSpan.FromSeconds(seconds));
            }
        }

        internal async Task<byte[]> Receive(CancellationToken token, bool deferClose = false, bool mounting = false)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            double silence = mounting ? RoomLimits.FirstInputSeconds : RoomLimits.SilenceSeconds;
            lock (incoming)
            {
                double left = (excused - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency;
                deadline.CancelAfter(TimeSpan.FromSeconds(Math.Max(left, silence)));
                listening = deadline;
            }
            try { return await Message(deadline.Token, deferClose).ConfigureAwait(false); }
            finally { lock (incoming) listening = null; }
        }

        async Task<byte[]> Message(CancellationToken token, bool deferClose)
        {
            int offset = 0;
            while (true)
            {
                var into = new ArraySegment<byte>(incoming, offset, incoming.Length - offset);
                var part = await socket.ReceiveAsync(into, token).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    if (!deferClose) await Close(token).ConfigureAwait(false);
                    throw new EndOfStreamException("Room closed.");
                }
                if (part.MessageType != WebSocketMessageType.Binary || (offset += part.Count) >= incoming.Length)
                    throw new InvalidDataException("Expected a bounded binary room message.");
                if (part.EndOfMessage) return incoming.AsSpan(0, offset).ToArray();
            }
        }

        internal async Task Send(byte[] bytes, CancellationToken token)
        {
            if (bytes.Length > maxSend) throw new InvalidDataException("Oversize room message.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Binary, true,
                                   deadline.Token).ConfigureAwait(false);
        }

        internal async Task Close(CancellationToken token, bool waitForPeer = false)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            if (waitForPeer && socket.State == WebSocketState.Open)
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", deadline.Token).ConfigureAwait(false);
            else if (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseReceived)
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", deadline.Token).ConfigureAwait(false);
        }

        public void Dispose() => socket.Dispose();
    }
}
#endif
