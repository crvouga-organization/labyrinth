using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Labyrinth.Checks.Journey;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Import;
using Labyrinth.Session;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    // Test-only extension of the Portable fixture assembly. Keep its account,
    // catalogue, contacts and ledger definitions in the import owner's code.
    internal static partial class Program
    {
        const string Third = "7722da9ac7287ef1df6e6554d795b7be44761570aad78f09128ce24f05d92579";
        const string Pair = "205cceaadf8679be19758b3cf4b3103a88c9e69746d1a08f03a6afbe007e2b2f";
        static readonly (ulong Slot, Guid History, Guid Destination, InstallRole Role)[] Assignments = {
            (11, new Guid("1b3b30cd-3f71-4614-b93f-e1b95b3050c1"), new Guid("4ebdad58-19bd-4489-9354-0479ae29008a"), InstallRole.Active),
            (7, new Guid("4a470108-76cd-4220-a0f4-a43d8a823ae1"), new Guid("47b4d7e1-c5f0-43b4-84cb-35b5877b91a2"), InstallRole.Previous),
            (3, new Guid("e49cf6b8-52cf-422a-a784-ace70119416d"), new Guid("fb4aabb8-8a0d-470f-8813-a80040fb8424"), InstallRole.Dormant)
        };

        static byte[] ThirdAuthority()
        {
            using var packed = File.OpenRead("migration/Portable/Checks/Import/third-v1.bin.gz");
            Require(packed.Length == 42883, "third landfall size");
            using var gzip = new GZipStream(packed, CompressionMode.Decompress);
            var bytes = new byte[101328];
            gzip.ReadExactly(bytes);
            Require(gzip.ReadByte() == -1 && Sha(bytes) == Third, "third landfall source");
            return AuthorityFixture(bytes, false);
        }

        static byte[] SyntheticSeat() => Encoding.ASCII.GetBytes(FormerPlayer.ToString(CultureInfo.InvariantCulture));

        internal static void WriteHistories(string original)
        {
            var bytes = ThirdAuthority();
            foreach (var entry in Assignments)
            {
                string folder = Path.Combine(original, "saves", entry.Slot.ToString(CultureInfo.InvariantCulture));
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "island.save"), bytes);
                File.WriteAllBytes(Path.Combine(folder, "solo.ticket"), SyntheticSeat());
            }
            Directory.CreateDirectory(Path.Combine(original, "saves", "1"));
        }

        internal static DesktopRehearsal Coordinator(string output, byte[] frozen, ulong build)
        {
            string scratch = Directory.CreateTempSubdirectory("starter-catalogue-").FullName;
            RoomChart chart;
            try { chart = InstalledPair(scratch, 0); }
            finally { Directory.Delete(scratch, recursive: true); }
            var source = new FixtureCharts();
            var importer = new CheckpointImport(chart, Pair, source.Bind(0).Sha256, () => new SurveyContacts());
            var original = ThirdAuthority();
            var seat = SyntheticSeat();
            var reviews = Assignments.Select(entry => {
                var authority = new AuthorityBinding(new OriginalReceipt(original.Length, Sha(original)),
                    41, Third, entry.History, null, Pair);
                ulong version = entry.Role == InstallRole.Active ? build : entry.Role == InstallRole.Previous ? 20UL : 0UL;
                var profile = new ProfileBinding(authority, new OriginalReceipt(frozen.Length, Sha(frozen)),
                    new OriginalReceipt(seat.Length, Sha(seat)), Sha(Array.Empty<byte>()),
                    version, entry.Slot, entry.Destination);
                return new ReviewedDestination(ReviewFixture(authority, profile), importer, chart, source.Bind);
            }).ToArray();
            var register = new RehearsalRegister(reviews.Select(r => CheckpointImport.ReviewedHead(r.Review)));
            return new DesktopRehearsal(output, register, reviews, () => new SurveyContacts());
        }

        internal static void CheckHistories(string output, string digest, string state, ulong build)
        {
            var batch = CheckpointConverter.ReopenBatch(output, digest, () => new SurveyContacts());
            Require(batch.Installer.StateSha256 == state && batch.Installer.Build == build &&
                    batch.Installer.Profile == 11 && batch.Histories.Length == Assignments.Length, "wrong batch");
            foreach (var entry in Assignments)
            {
                var record = batch.Histories.Single(h => h.Profile.Source.Slot == entry.Slot);
                Require(record.Profile.Role == entry.Role && record.Profile.Source.Destination == entry.Destination &&
                    record.Profile.Resume == (entry.Role == InstallRole.Active) && record.Profile.Seat == 0 &&
                    record.Authority.Source.History == entry.History && record.Authority.Generation == 42 &&
                    record.Authority.Claims == 0 && record.Authority.Run == 2, "wrong history or owner");
            }
            var active = batch.Histories.Single(h => h.Profile.Resume);
            string folder = Path.Combine(output, CheckpointConverter.VerifiedDirectory, "profiles",
                                         active.Profile.Source.Destination.ToString("D"));
            var room = RoomSave.Decode(File.ReadAllBytes(Path.Combine(folder, "room.save")));
            var pair = RoomCharts.Read(room.Seed, File.ReadAllBytes(Path.Combine(folder, "catalogue.chart")), installed: true);
            using var game = Expedition.Restore(room.Payload, pair.First, pair.Second, new SurveyContacts(),
                                                 new VillageLife(), chartDigest: room.Digest);
            Require(game.Hold.Count == 2 && game.Hold[0] == 7 && game.Hold[1] == 12 && game[0].Trophies == 2 &&
                    game.Tick == 0 && game.PaidMask == 0, "different third-landfall ledger");
        }
    }
}
