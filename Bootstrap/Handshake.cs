using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Labyrinth.Bootstrap;

// Only the verified executable receives a challenge, over its own inherited pipes.
internal sealed record Build(ulong Id, string Revision, ushort Protocol, string Content, uint Generator, ushort Schema);
internal sealed record Challenge(Build Build, string Nonce, Guid Profile, string Data, string Lease, bool Hosted);
internal sealed record Ready(string Nonce, Guid Profile, Build Running, Build? Authority, bool Hosted,
    ulong Frame, string? Progress);

internal sealed record Request(string Command, string Nonce,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Profile = null);
internal sealed record Acknowledgement(string Command, string Nonce, bool Accepted);
internal sealed record Status(string Command, string Nonce, bool Accepted, string State,
    ulong Id, long Downloaded, long Total);

internal static class Wire
{
    internal const string ToPlayer = "LABYRINTH_BOOTSTRAP_IN";
    internal const string FromPlayer = "LABYRINTH_BOOTSTRAP_OUT";
    internal const string OpenStream = "LABYRINTH_BOOTSTRAP_OPEN";
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 16
    };

    internal static void Require([DoesNotReturnIf(false)] bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException(reason);
    }

    internal static byte[] Encode<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options);

    internal static T Decode<T>(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(bytes, Options) ?? throw new InvalidDataException("Empty record.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Invalid record.", e);
        }
    }

    internal static void Send<T>(Stream stream, T value) => WriteFrame(stream, Encode(value));

    internal static void WriteFrame(Stream stream, ReadOnlySpan<byte> bytes)
    {
        Require(bytes.Length is > 0 and <= 8192, "Invalid message size.");
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
        stream.Write(length);
        stream.Write(bytes);
        stream.Flush();
    }

    internal static T Receive<T>(Stream stream, CancellationToken cancel = default) =>
        Decode<T>(ReadFrame(stream, cancel));

    internal static byte[] ReadFrame(Stream stream, CancellationToken cancel = default)
    {
        byte[] length = new byte[4];
        stream.ReadExactlyAsync(length, cancel).AsTask().WaitAsync(cancel).GetAwaiter().GetResult();
        int size = BinaryPrimitives.ReadInt32LittleEndian(length);
        Require(size is > 0 and <= 8192, "Invalid startup message size.");
        byte[] bytes = new byte[size];
        stream.ReadExactlyAsync(bytes, cancel).AsTask().WaitAsync(cancel).GetAwaiter().GetResult();
        return bytes;
    }

    // The player must first decode and validate the saves. This fingerprint
    // binds its report to the bytes that the bootstrap is about to activate.
    internal static string Progress(IEnumerable<string> names, string data)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string name in names.Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(name + "\0"));
            using var file = File.OpenRead(Path.Combine(data, name));
            hash.AppendData(SHA256.HashData(file));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
