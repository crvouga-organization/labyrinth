using System;
using System.IO;
using System.Linq;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static partial class RoomEvidence
        {
            internal static void DeltaRoundTrips()
            {
                var random = new Random(386);
                var encoder = new RoomDelta();
                var buffers = new RoomDelta.DecodeBuffers();
                foreach (int size in new[] { 1, 8, 13, 63, 64, 65, 1024, 2832, 16384, RoomLimits.Snapshot })
                {
                    var original = new byte[size];
                    random.NextBytes(original);
                    var initial = new RoomFrame(0, 3, 0, original);
                    void Check(byte[] bytes, bool full = false)
                    {
                        var expected = new RoomFrame(1, 4, 0, bytes);
                        byte[] packet = encoder.Encode(initial, expected);
                        Require(packet.Length <= RoomLimits.Message &&
                            RoomDelta.TryRead(packet, initial, out var actual, full) &&
                            actual.Tick == 1 && actual.Ack == 4 && actual.Bytes.AsSpan().SequenceEqual(bytes),
                            "lossy delta or unbounded frame");
                        Array.Fill(buffers.Other(initial.Bytes, bytes.Length), (byte)0xff);
                        Require(RoomDelta.TryRead(packet, initial, out var borrowed, full, buffers) &&
                            borrowed.Bytes.AsSpan().SequenceEqual(bytes), "stale bytes in a reused browser frame");
                    }

                    Check(original);
                    var independent = new byte[size];
                    random.NextBytes(independent);
                    Check(independent, true);
                    for (int i = 0; i < 12; ++i)
                    {
                        int at = random.Next(size);
                        var changed = (byte[])original.Clone();
                        changed[at] ^= 7;
                        Check(changed);
                        if (size > 1) Check(original[..at].Concat(original[(at + 1)..]).ToArray());
                        if (size + 8 < RoomLimits.Snapshot)
                            Check(original[..at].Concat(BitConverter.GetBytes((long)i)).Concat(original[at..]).ToArray());
                    }
                }

                var basis = new RoomFrame(3, 3, 0, new byte[1024]);
                var target = new RoomFrame(4, 4, 0, new byte[1024]);
                target.Bytes[520] = 1;
                var patch = encoder.Encode(basis, target);
                // A failed decode may dirty the other buffer. It must never
                // change the last confirmed update or an owned frame.
                Require(RoomDelta.TryRead(patch, basis, out var a, buffers: buffers), "first display frame");
                var back = new RoomDelta().Encode(target, basis);
                Require(RoomDelta.TryRead(back, a, out var b, buffers: buffers), "second display frame");
                var bad = (byte[])patch.Clone();
                bad[RoomDelta.Header + 1] ^= 1;
                Require(!RoomDelta.TryRead(bad, b, out _, buffers: buffers) &&
                    b.Bytes.AsSpan().SequenceEqual(basis.Bytes), "damaged update overwrote its baseline");
                Require(RoomDelta.TryRead(patch, b, out var c, buffers: buffers) &&
                    c.Bytes == a.Bytes && c.Bytes != b.Bytes && c.Bytes != target.Bytes &&
                    c.Bytes.AsSpan().SequenceEqual(target.Bytes), "browser did not alternate its delta buffers");
                // A repeated view can be identical even with a different
                // acknowledgement. The wire must not invent either counter.
                var sameBytes = new RoomFrame(2, 2, 0, basis.Bytes);
                Require(!RoomDelta.TryRead(patch, sameBytes, out var redecoded) ||
                        (redecoded.Tick == target.Tick && redecoded.Ack == target.Ack),
                        "unchanged baseline bytes silently shifted the reply counters");
                Require(patch.Length < 64, "sparse patch became full");
                var otherSeat = new RoomFrame(4, ulong.MaxValue, 0, target.Bytes);
                var otherPacket = encoder.Encode(basis, otherSeat);
                Require(otherPacket.AsSpan(RoomDelta.Header).SequenceEqual(patch.AsSpan(RoomDelta.Header)) &&
                        RoomDelta.TryRead(otherPacket, basis, out var separate) && separate.Ack == otherSeat.Ack &&
                        RoomDelta.TryRead(patch, basis, out var originalSeat) && originalSeat.Ack == target.Ack,
                        "a shared pair overwrote the seat acknowledgement");
                var wrong = new RoomFrame(3, 3, 0, new byte[1024]);
                wrong.Bytes[40] = 1;
                Require(!RoomDelta.TryRead(patch, wrong, out _), "wrong baseline silently accepted");
                var corrupt = (byte[])patch.Clone();
                corrupt[RoomDelta.Header + 1] ^= 1;
                Require(!RoomDelta.TryRead(corrupt, basis, out _), "corrupt target accepted");
                Reject(() => RoomDelta.TryRead(patch, basis, out _, true), "delta as recovery reply");
                Reject(() => RoomDelta.TryRead(patch[..^1], basis, out _), "short patch");
                Reject(() => RoomDelta.TryRead(patch.Concat(new byte[1]).ToArray(), basis, out _), "patch trailer");
                var newer = new RoomFrame(0, 5, 1, target.Bytes);
                Require(RoomDelta.TryRead(encoder.Encode(target, newer), target, out var reply, true) &&
                        reply.Run == newer.Run, "next voyage inherited a stale baseline");
            }
        }
    }
}
