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
        internal static byte[] Compress(RoomChart chart)
        {
            using var output = new MemoryStream();
            using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, true))
                deflate.Write(chart.Data, 0, chart.Data.Length);
            if (output.Length > RoomLimits.MaxTransfer) throw new InvalidDataException("Oversize island transfer.");
            return output.ToArray();
        }

        static byte[] Number(int n) => RoomWire.Packet(w => w.Write(n));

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

        internal static async Task<RoomChart> Receive(RoomSocket socket, RoomGuest guest, ulong seed,
                                                      byte[] digest, int length, CancellationToken token)
        {
            RoomChart chart = guest.Cached(seed, digest, length);
            bool miss = chart == null;
            await socket.Send(new byte[] { miss ? (byte)1 : (byte)0 }, token).ConfigureAwait(false);
            if (miss)
            {
                using var r = RoomWire.Reader(await socket.Receive(token).ConfigureAwait(false));
                int size = r.ReadInt32();
                r.End();
                if (size < 1 || size > RoomLimits.MaxTransfer) throw new InvalidDataException("Invalid chart transfer size.");
                var data = new byte[size];
                int chunks = 0;
                for (int at = 0; at < size; at += RoomLimits.Chunk)
                {
                    byte[] part = await socket.Receive(token).ConfigureAwait(false);
                    int take = Math.Min(RoomLimits.Chunk, size - at);
                    using var block = RoomWire.Reader(part);
                    if (part.Length != take + 8 || block.ReadUInt64() != (ulong)take)
                        throw new InvalidDataException("Invalid chart chunk.");
                    Buffer.BlockCopy(part, 8, data, at, take);
                    if (++chunks % RoomLimits.Window == 0)
                        await socket.Send(Number(chunks), token).ConfigureAwait(false);
                }
                chart = Expand(data, seed, digest, length);
            }
            guest.Verify(chart);
            if (miss) guest.Cache(chart);
            return chart;
        }

        internal static RoomChart Expand(byte[] data, ulong seed, byte[] digest, int length)
        {
            if (length < 1 || length > Rules.ChartLimit) throw new InvalidDataException("Invalid expanded chart size.");
            using var source = new MemoryStream(data, false);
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
            var chart = new RoomChart(seed, bytes);
            if (!chart.Digest.Span.SequenceEqual(digest)) throw new InvalidDataException("Room chart digest mismatch.");
            return chart;
        }
    }
}
