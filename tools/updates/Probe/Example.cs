using System.Security.Cryptography;
using Labyrinth.Bootstrap;

namespace Rehearsal;

// Synthetic C# records. None of the old checkpoint or ticket formats are read.
internal sealed record Save(ushort Schema, ulong Seed, string Chart, int Cargo, int Xmm, int Zmm, int Trophies)
{
    internal Save Other() => this with { Seed = Seed == ulong.MaxValue ? 0UL : ulong.MaxValue, Cargo = 0 };
}
internal sealed record Seat(int Number, string Binding);
internal sealed record Room(string Id, ulong Generation, Save Crossing, Seat[] Seats);
internal sealed record Witness(string Nonce, Build Authority, int Seat, string State);
internal sealed record Script(string[] Documents, Request[] Commands);
internal sealed record Reply(string Command, bool Accepted, string State, ulong Id, long Downloaded, long Total);

internal static class Example
{
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    internal static void Store<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        stream.Write(Wire.Encode(value));
        stream.Flush(true);
    }

    internal static T Load<T>(string path) => Wire.Decode<T>(File.ReadAllBytes(path));
}
