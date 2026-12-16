using System;
using System.IO;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Measured independently with the original chart::open and
        // worlds::signature. Read only these two sanitized fixture streams.
        sealed record SeededCase(int PayloadBytes, string Payload, int PackBytes, string Pack, string Footer,
                                 string Signature, int RoomBytes, string Room);

        static void CheckSeededProfile(ulong seed)
        {
            SeededCase pin = seed switch
            {
                1082 => new SeededCase(148114, "f2c11f39d7f0135d75bc28177b05042603e847c91d47867728564fd5fff508be",
                    21619042, "abebdacfb366cd843ac7141f0c9cbac7f32fae847ce6c76e4336bad35493f4fb",
                    "41ec2dc587edbf847f6e90ff84eae8a8b5fc7486ddc9283839a485595ed5898e",
                    "126c3272393fcd4200ca09e1eeea1e23f6264d269a1b525e5a3edd62a9f281ab55e0fb19fb98b713b8ae1ddf" +
                    "f12af2d70a33024b0487e8de4a1afa6d8f9ffb6df144fc131228fe802142b132ace1f58772cb9a06849d7f22",
                    9442937, "937e216d8874389c47b80b28dcc82a9a921ef9fc2e6c73a25c62cb1d56f913f8"),
                ulong.MaxValue => new SeededCase(149262, "6f6ebefaf56b8c6f3d58e6bb440b86b0cb33564d19b4b157aaa2fe60e5d9174c",
                    21747012, "aafa95dd01f6e30f43c3f4a7bab9c09227cb9219a04abdb821b5791d3fbe38b4",
                    "32a1485bf672f9e52dd238fa0b0aa7c550afd9078be068f8e9514710bd500a05",
                    "50503aaaf60994ba852643b6911f426cda5bf0abf68ea92a92637d19c8d754e666f99fa1b2a773c885e5a56f" +
                    "c348bd54d3d1c409bfdfede21428995dff88e778b7de8a21e16e3cd3371c0ef93939c8d979cf16dc65701585",
                    9401722, "56fe678b4b52f76b9ca22c846a5ab3015e22a9ba89dc51db4657c5b8d2bad4d6"),
                _ => throw new InvalidDataException("Unrecognized seeded fixture.")
            };
            using var input = Console.OpenStandardInput();
            byte[] Part(int size, string sha)
            {
                var data = new byte[size];
                input.ReadExactly(data);
                Require(Sha(data) == sha, "wrong seeded fixture bytes");
                return data;
            }
            var simulation = Part(pin.PayloadBytes, pin.Payload);
            var raw = Part(pin.PackBytes, pin.Pack);
            var chart = new RoomChart(seed, Part(pin.RoomBytes, pin.Room));
            Require(input.ReadByte() < 0, "seeded fixture trailer");
            var original = Banks.Source.Pair(raw, seed, pin.Pack);
            var port = LegacyIsland.Load(original, seed).Port;
            var sites = new CheckpointChart(seed, pin.Pack, pin.Signature,
                new Xz(port.Landing.X, port.Landing.Z), new Xz(port.Market.X, port.Market.Z), port.Stock);
            CheckpointChart Bind(ulong id) => id == seed ? sites : throw new InvalidDataException("Wrong seeded occupant.");
            var target = new CheckpointImport(chart, pin.Room, pin.Pack, () => new SurveyContacts());
            var outer = AuthorityFixture(simulation, false);
            var saved = new OriginalReceipt(outer.Length, Sha(outer));
            var source = new AuthorityBinding(saved, 41, pin.Payload, new Guid("ca46c30b-7adc-4f3a-b269-9984d3ab1c15"),
                                               seed, pin.Room);
            WithPrivateRoot(root => {
                CheckpointConverter.Preserve(root, outer, saved);
                Reject(() => target.PrepareAuthority(root, source with { RequestedSeed = null }, chart, Bind, out _),
                       "generated room became a collection draw");
                Reject(() => target.PrepareAuthority(root, source, chart,
                        _ => sites with { Signature = new string('0', 176) }, out _), "wrong saved survey signature");
                var result = target.PrepareAuthority(root, source, chart, Bind, out var receipt);
                Require(receipt.Run == 0 && receipt.Claims == 0, "unexpected first-voyage awards");
                CheckSoloProfile(target, chart, result, receipt, raw, Convert.FromHexString(pin.Footer));
                CheckDesktopBatch(target, chart, Bind, outer, source, raw, Convert.FromHexString(pin.Footer));
                Require(CheckpointConverter.Recover(root, saved).AsSpan().SequenceEqual(outer) && Sha(raw) == pin.Pack,
                        "changed seeded source");
            });
            Console.WriteLine($"Reopened seed {seed} twice with its original account and exact converted pair {pin.Room}.");
        }
    }
}
