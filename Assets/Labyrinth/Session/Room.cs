using System;
using System.IO;
using System.Security.Cryptography;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Threading;
using System.Threading.Tasks;
#endif
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // Only the owner of Advance calls these methods. The game owns the clock,
    // participation, acknowledgement, cargo and the actual banking decision.
    public interface IRoomGame
    {
        ulong Tick { get; }
        uint Run { get; }
        bool Won { get; }
        bool Wipe { get; }
        Sailor Player(int seat);
        bool Participated(int seat);
        void Join(int seat);
        void Leave(int seat);
        void Forget(int seat);
        void Step(ReadOnlySpan<Command> inputs);
        byte[] Snapshot();
        byte[] Checkpoint();
    }

    // Each store belongs to one room, never to a seed. Only absence returns null.
    // Failed or ambiguous writes must throw. Stop that writer and restore afresh.
    public interface IRoomStore
    {
        byte[] ReadChart();
        void PublishChart(byte[] chart);
        byte[] ReadCheckpoint();
        void WriteCheckpoint(byte[] checkpoint);
    }

    // Optional external ledger. Return false only for a retryable outage. The
    // store deduplicates (room, run, ticket), including a lost acknowledgement.
    public interface IRoomClaims
    {
        bool Claim(uint run, byte[] ticket);
    }

    public static class RoomLimits
    {
        public const string Host = "labyrinth.chrisvouga.dev";
        public const int Port = 8080, IdleSeconds = 60, RecoverySeconds = 300;
        public const int StartSeconds = 12, SeededStartSeconds = 120;
        // A confirmed WebGL seat can spend more than a minute assembling
        // its island before the main thread can issue the first command.
        // Allow the browser's full seating budget only for that mount.
        internal const int FirstInputSeconds = 120;
        // Either end gives up after this much silence. A browser sends nothing
        // while one frame blocks it: 11 to 15 s on a software renderer. The
        // frame that assembles a new expedition's island gets the first interval.
        internal const int SilenceSeconds = 20;
        public const int Message = 65536, Chunk = 32768, Window = 32;
        public const int CommandsInFlight = 16;
        public const int MaxTransfer = Rules.ChartLimit + (1 << 20);
        public const int SaveEveryTicks = 150;
        public const ulong LastGeneration = (1UL << 53) - 1;
        internal const int WelcomeHeader = 4 + 1 + 16 + 8 + 8 + 4;
        public const int Snapshot = Message - WelcomeHeader;
    }

    public sealed class RoomChart
    {
        internal readonly byte[] Hash;
        internal byte[] Data { get; private set; }
        public ulong Seed { get; }
        public ReadOnlyMemory<byte> Bytes => Data;
        public ReadOnlyMemory<byte> Digest => Hash;

        public RoomChart(ulong seed, byte[] bytes) : this(seed, bytes, false) { }

        RoomChart(ulong seed, byte[] bytes, bool owned, byte[] computed = null)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > Rules.ChartLimit)
                throw new InvalidDataException("Invalid chart length.");
            Seed = seed;
            Data = owned ? bytes : (byte[])bytes.Clone();
            Hash = computed ?? RoomBytes.Hash(Data);
        }

        // The transfer and cache readers own freshly allocated buffers. Verify
        // those once without keeping a second full chart alive at admission.
        internal static RoomChart Received(ulong seed, byte[] bytes, byte[] digest)
            => new RoomChart(seed, bytes, true).Check(digest);

#if UNITY_WEBGL && !UNITY_EDITOR
        // The socket owns the freshly inflated bytes and computes their
        // digest together. Keep it independent of the authority's offer.
        internal static async Task<RoomChart> Receive(RoomSocket socket, ulong seed, byte[] data,
                                                      int length, byte[] expected, CancellationToken token)
        {
            var (bytes, digest) = await socket.Expand(data, length, token);
            return new RoomChart(seed, bytes, true, digest).Check(expected);
        }
#endif

        RoomChart Check(byte[] expected)
        {
            if (!Digest.Span.SequenceEqual(expected)) throw new InvalidDataException("Room chart digest mismatch.");
            return this;
        }

        internal void Verify(Action<ulong, byte[]> verify) => verify(Seed, ForReader());

        internal byte[] ForReader()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return Data; // a browser publishes nothing, and has no room for a second copy
#else
            // Do not let a decoder retain a writable alias to the published bytes.
            return Bytes.ToArray();
#endif
        }

        // For a guest that passes it on to nobody and keeps no copy. Once the
        // islands are unpacked, only the seed and the digest are asked for.
        internal void LetGo() => Data = null;
    }

    public readonly struct RoomFrame
    {
        public readonly ulong Tick, Ack;
        public readonly uint Run;
        public readonly byte[] Bytes;
        internal RoomFrame(ulong tick, ulong ack, uint run, byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > RoomLimits.Snapshot)
                throw new InvalidDataException("Invalid room snapshot.");
            Tick = tick;
            Ack = ack;
            Run = run;
            Bytes = bytes;
        }
    }

    public enum RoomDenial { Update, Full, UnknownTicket, AlreadyConnected, WrongRoom, Unavailable }

    public sealed class RoomDeniedException : IOException
    {
        public RoomDenial Reason { get; }
        internal RoomDeniedException(RoomDenial reason) : base(Description(reason)) => Reason = reason;

        internal static string Description(RoomDenial reason) => reason switch
        {
            RoomDenial.Update => "incompatible protocol",
            RoomDenial.Full => "room is full",
            RoomDenial.UnknownTicket => "unknown return ticket",
            RoomDenial.AlreadyConnected => "already connected",
            RoomDenial.WrongRoom => "return ticket belongs to another room",
            _ => "room unavailable"
        };
    }

    internal static class RoomBytes
    {
        internal static byte[] Hash(byte[] bytes, int count = -1)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(bytes, 0, count < 0 ? bytes.Length : count);
        }

        internal static byte[] Content(byte[] id)
        {
            if (id == null) return new byte[32];
            if (id.Length != 32) throw new ArgumentException("Expected a SHA-256 content identity.");
            return (byte[])id.Clone();
        }

        internal static string Key(byte[] hash) =>
            BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();

        // Use all 128 bits. A Guid is just the portable container for these bytes.
        internal static Guid RandomId()
        {
            using var source = RandomNumberGenerator.Create();
            var bytes = new byte[16];
            Guid id;
            do { source.GetBytes(bytes); id = new Guid(bytes); } while (id == Guid.Empty);
            return id;
        }

        internal static byte[] Take(this BinaryReader reader, int length)
        {
            if (length < 0 || length > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException("Truncated room record.");
            return reader.ReadBytes(length);
        }

        internal static void End(this BinaryReader reader)
        {
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Trailing room data.");
        }
    }
}
