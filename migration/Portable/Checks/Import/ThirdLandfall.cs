using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Checks.Journey;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // This crew remained in the single account through both recorded
        // deposits. Never infer a real room's paid seats from its display.
        static void CheckThirdLandfall(FixtureCharts source, string directory)
        {
            const string sha = "7722da9ac7287ef1df6e6554d795b7be44761570aad78f09128ce24f05d92579";
            var bytes = new byte[101328];
            using (var packed = File.OpenRead("migration/Portable/Checks/Import/third-v1.bin.gz"))
            {
                Require(packed.Length == 42883, "third landfall size");
                using var data = new GZipStream(packed, CompressionMode.Decompress);
                data.ReadExactly(bytes);
                Require(data.ReadByte() == -1 && Sha(bytes) == sha, "third landfall source");
            }
            using var trace = JsonDocument.Parse(File.ReadAllBytes("migration/reference/voyage-v1.json"));
            var moments = trace.RootElement.GetProperty("moments");
            Require(trace.RootElement.GetProperty("base").GetString() == Base &&
                    moments.GetProperty("0-banked").GetProperty("blake3").GetString() ==
                        "fd6b220760db260050e5a4d4242df66a5fed9cab02163012fc56d815994ab2bf" &&
                    moments.GetProperty("1-banked").GetProperty("blake3").GetString() ==
                        "6385d1fe7f60f48a016f6c1752faf55b6e64473202b982b16ad2a4085a24bc91",
                    "unverified deposit history");

            var original = CheckpointConverter.Decode(bytes, source.Bind).Transfer;
            ulong[] recovered = { 7, 12 };
            Require(original.Run == 2 && original.Tick == 0 && original.Seed == 0 &&
                    original.Crew[0].Ack == moments.GetProperty("1-banked").GetProperty("ack").GetUInt64() + 1 &&
                    original.Hold.Count == 2 && original.Hold.Recent.SequenceEqual(recovered) && !original.Cargo.Won,
                    "third landfall ledger");

            RoomChart room = InstalledPair(directory, original.Seed);
            const string roomSha = "205cceaadf8679be19758b3cf4b3103a88c9e69746d1a08f03a6afbe007e2b2f";
            var target = new CheckpointImport(room, roomSha, source.Bind(original.Seed).Sha256, () => new SurveyContacts());
            Reject(() => target.ConvertState(bytes, sha, source.Bind), "unattested lifetime counts");
            var awards = new AwardLedger(sha, original.Run, 0, new uint[] { 2, 0, 0, 0 });
            byte[] current = target.ConvertState(bytes, sha, source.Bind, awards: awards);
            using var restored = target.Open(current);
            Require(restored.Hold.Count == 2 && restored.Hold[0] == 7 && restored.Hold[1] == 12 &&
                    restored.Run == 2 && restored.Island.Seed == 0 && restored.Tick == 0 &&
                    restored[0].Trophies == 2 && restored.PaidMask == 0 && !restored.Won && restored.Events.IsEmpty,
                    "recovered display or duplicate payment");

            var host = RoomCharts.Read(0, room.Bytes.ToArray());
            var guest = RoomCharts.Read(0, room.Bytes.ToArray());
            Require(host.First.Seed == 0 && host.Second.Seed == 32, "unexpected installed pair");
            using var authority = new VoyageGame(host, room.Digest.ToArray(), current, _ => new SurveyContacts(), shared: true);
            PlaySnapshot Read(byte[] snapshot) => SnapshotCodec.Read(
                new RoomFrame(authority.Tick, authority.Player(0).Ack, authority.Run, snapshot),
                guest, new PlayOffer[Rules.Crew][]);
            byte[] frame = authority.Snapshot();
            var view = Read(frame);
            Require(view.EarlierVoyages.SequenceEqual(recovered) && view.Crew[0].Trophies == 2 && !view.Won &&
                    view.Island.Seed == 0 && view.Tick == 0, "guest display");
            var marker = new byte[16];
            BinaryPrimitives.WriteUInt64LittleEndian(marker, 7);
            BinaryPrimitives.WriteUInt64LittleEndian(marker.AsSpan(8), 12);
            int at = frame.AsSpan().IndexOf(marker);
            Require(at >= 0 && frame.AsSpan().LastIndexOf(marker) == at, "ambiguous display position");
            ulong missing = 0;
            while (IslandCatalogue.Contains(guest.First, guest.Second, missing)) missing++;
            BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(at), missing);
            Reject(() => Read(frame), "foreign guest trophy");
            CheckImportedAuthorities(target, room, source, bytes, awards);
            Console.WriteLine($"Verified prior displays 7 and 12 on third landfall 0, host and guest, room SHA-256 {roomSha}.");
        }
    }
}
