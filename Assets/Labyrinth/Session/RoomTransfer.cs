using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // One compressed immutable copy per authority. A guest acknowledges each
    // 32-chunk window before the relay has to buffer any more chart data.
    internal static class RoomTransfer
    {
        static byte[] Number(int n) => RoomWire.Packet(w => w.Write(n));

#if !UNITY_WEBGL || UNITY_EDITOR
        internal static byte[] Compress(RoomChart chart)
        {
            using var output = new MemoryStream();
            using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, true))
                deflate.Write(chart.Data, 0, chart.Data.Length);
            if (output.Length > RoomLimits.MaxTransfer) throw new InvalidDataException("Oversize island transfer.");
            return output.ToArray();
        }

        internal static async Task Send(RoomSocket socket, Lazy<byte[]> compressed, CancellationToken token)
        {
            byte[] need = await socket.Receive(token).ConfigureAwait(false);
            if (need.Length != 1 || need[0] > 1) throw new InvalidDataException("Invalid chart request.");
            if (need[0] == 0) return;
            var data = compressed.Value;
            await socket.Send(Number(data.Length), token).ConfigureAwait(false);
            int chunks = 0;
            for (int at = 0; at < data.Length; at += RoomLimits.Chunk)
            {
                int length = Math.Min(RoomLimits.Chunk, data.Length - at);
                byte[] packet = RoomWire.Packet(w => { w.Write((ulong)length); w.Write(data, at, length); });
                await socket.Send(packet, token).ConfigureAwait(false);
                if (++chunks % RoomLimits.Window != 0) continue;
                byte[] ack = await socket.Receive(token).ConfigureAwait(false);
                if (!ack.AsSpan().SequenceEqual(Number(chunks)))
                    throw new InvalidDataException("Incorrect chart window acknowledgement.");
            }
        }

#endif
        internal static async Task<RoomChart> Receive(RoomSocket socket, RoomGuest guest, ulong seed,
                                                      byte[] digest, int length, CancellationToken token,
                                                      IProgress<PlayProgress> progress)
        {
            RoomChart chart = guest.Cached(seed, digest, length);
            bool miss = chart == null;
            await socket.Send(new byte[] { miss ? (byte)1 : (byte)0 }, token).ConfigureAwait(RoomSocket.CaptureContext);
            if (miss)
            {
                using var r = RoomWire.Reader(await socket.Receive(token).ConfigureAwait(RoomSocket.CaptureContext));
                int size = r.ReadInt32();
                r.End();
                if (size < 1 || size > RoomLimits.MaxTransfer) throw new InvalidDataException("Invalid chart transfer size.");
                var data = new byte[size];
                int chunks = 0;
                for (int at = 0; at < size; at += RoomLimits.Chunk)
                {
                    byte[] part = await socket.Receive(token).ConfigureAwait(RoomSocket.CaptureContext);
                    int take = Math.Min(RoomLimits.Chunk, size - at);
                    using var block = RoomWire.Reader(part);
                    if (part.Length != take + 8 || block.ReadUInt64() != (ulong)take)
                        throw new InvalidDataException("Invalid chart chunk.");
                    Buffer.BlockCopy(part, 8, data, at, take);
                    if (++chunks % RoomLimits.Window == 0)
                        await socket.Send(Number(chunks), token).ConfigureAwait(RoomSocket.CaptureContext);
                    if (chunks % RoomLimits.Window == 0 || at + take == size)
                        progress?.Report(new PlayProgress("Receiving the room chart", 0.20f + 0.45f * (at + take) / size));
                }
#if UNITY_WEBGL && !UNITY_EDITOR
                chart = await RoomChart.Receive(socket, seed, data, length, digest, token);
#else
                chart = Expand(data, seed, digest, length);
#endif
            }
            var check = guest.ReadChart;
            if (check == null) guest.Verify(chart);
            else await check(chart.Seed, chart.ForReader(), token).ConfigureAwait(RoomSocket.CaptureContext);
            token.ThrowIfCancellationRequested();
            if (miss) guest.Cache(chart);
#if UNITY_WEBGL && !UNITY_EDITOR
            chart.LetGo();
#endif
            return chart;
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        // DeflateStream may read past the final DEFLATE block. Supply the
        // last byte separately so a trailer, even one byte, leaves unread
        // input. Asking for another byte beyond the limit means truncation.
        sealed class DeflateInput : MemoryStream
        {
            internal DeflateInput(byte[] data) : base(data, false) { }

            int Limit(int count)
            {
                long remaining = Length - Position;
                if (remaining == 0 && count != 0) throw new InvalidDataException("Unfinished DEFLATE block.");
                return (int)Math.Min(count, Math.Max(1, remaining - 1));
            }

            public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Limit(count));
            public override int Read(Span<byte> buffer) => base.Read(buffer.Slice(0, Limit(buffer.Length)));
        }

        internal static RoomChart Expand(byte[] data, ulong seed, byte[] digest, int length)
        {
            if (length < 1 || length > Rules.ChartLimit) throw new InvalidDataException("Invalid expanded chart size.");
            using var source = new DeflateInput(data);
            using var inflater = new DeflateStream(source, CompressionMode.Decompress);
            byte[] bytes = new byte[length];
            int at = 0;
            while (at < bytes.Length)
            {
                int n = inflater.Read(bytes, at, bytes.Length - at);
                if (n == 0) throw new InvalidDataException("Incomplete room chart.");
                at += n;
            }
            if (inflater.ReadByte() != -1 || source.Position != source.Length)
                throw new InvalidDataException("Excess chart data.");
            return RoomChart.Received(seed, bytes, digest);
        }
#endif
    }
}
