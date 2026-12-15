using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Labyrinth.Migration.Delivery
{
    // A structural rehearsal of the old starter's constraints. The fixture
    // programs are text and the test signer cannot create production proofs.
    internal static class StarterFixture
    {
        private sealed record Blob(int bytes, string sha256);
        private sealed record Package(Blob archive, Dictionary<string, Blob> files);
        private sealed record Manifest(int format, ulong id, string revision, int protocol, string content,
            Dictionary<string, Package> platforms);
        private sealed record OldPointer(ulong id);

        private static Blob Measure(byte[] bytes) =>
            new Blob(bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));

        private static byte[] Archive(Dictionary<string, byte[]> files)
        {
            using var result = new MemoryStream();
            using (var zip = new ZipArchive(result, ZipArchiveMode.Create, true))
            {
                foreach (var file in files)
                {
                    var entry = zip.CreateEntry(file.Key, CompressionLevel.NoCompression);
                    entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using Stream output = entry.Open();
                    output.Write(file.Value);
                }
            }
            return result.ToArray();
        }

        // This fixture deliberately uses a narrower four-file set than the old
        // asset importer. The bridge has no rendering assets or previous runtime.
        private static void CheckPackage(string platform, ulong id, byte[] archive, byte[] manifest,
            byte[] proof, ECDsa signer, JsonElement contract)
        {
            if (manifest.Length + proof.Length > contract.GetProperty("maxProofBytes").GetInt32() ||
                !signer.VerifyData(manifest, proof, HashAlgorithmName.SHA256))
                throw new InvalidDataException("Rejected test proof.");
            var release = JsonSerializer.Deserialize<Manifest>(manifest)!;
            if (release.format != 1 || release.id != id || release.protocol < 1 ||
                !release.platforms.TryGetValue(platform, out Package? package) ||
                package.files.Count > contract.GetProperty("maxFiles").GetInt32() ||
                archive.Length > contract.GetProperty("maxArchiveBytes").GetInt32() ||
                package.archive != Measure(archive))
                throw new InvalidDataException("Rejected starter package.");

            string suffix = platform == "windows-x64" ? ".exe" : "";
            var required = new HashSet<string>(StringComparer.Ordinal)
            {
                "bin/client" + suffix, "bin/server" + suffix, "bin/launcher" + suffix, "client/assets/gouache.wgsl"
            };
            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            if (zip.Entries.Count != required.Count || !required.SetEquals(package.files.Keys))
                throw new InvalidDataException("Incomplete starter payload.");
            long remaining = contract.GetProperty("maxExpandedBytes").GetInt64();
            foreach (var entry in zip.Entries)
            {
                if (!required.Remove(entry.FullName) || (remaining -= entry.Length) < 0 ||
                    entry.Length == 0 || entry.Length > 1024 || (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000)
                    throw new InvalidDataException("Invalid fixture entry.");
                using var file = entry.Open();
                var bytes = new byte[entry.Length];
                file.ReadExactly(bytes);
                if (file.ReadByte() != -1 || package.files[entry.FullName] != Measure(bytes))
                    throw new InvalidDataException("Wrong fixture digest.");
            }
        }

        internal static void Run(JsonElement baseline)
        {
            // Proposed pointer extension. The deployed pointer is unchanged.
            var pointer = JsonSerializer.SerializeToUtf8Bytes(new { id = 11, unity = 13 });
            var old = JsonSerializer.Deserialize<OldPointer>(pointer)!;
            Program.Check(old.id == 11, "dormant starter ID");
            var starter = baseline.GetProperty("starter");
            using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var targets = starter.GetProperty("primary").EnumerateArray()
                .Concat(starter.GetProperty("additional").EnumerateArray()).Select(v => v.GetString()!).ToArray();
            Program.Check(targets.Distinct().Count() == 5, "desktop targets");
            foreach (string target in targets)
            {
                string suffix = target == "windows-x64" ? ".exe" : "";
                var files = new Dictionary<string, byte[]>();
                foreach (string name in new[] { "client", "server", "launcher" })
                    files.Add("bin/" + name + suffix, Encoding.ASCII.GetBytes("Inert handoff fixture " + name));
                files.Add("client/assets/gouache.wgsl", Encoding.ASCII.GetBytes("Handoff receipt"));

                (byte[] zip, byte[] manifest, byte[] proof) Sign()
                {
                    var zip = Archive(files);
                    var package = new Package(Measure(zip), files.ToDictionary(x => x.Key, x => Measure(x.Value)));
                    var manifest = JsonSerializer.SerializeToUtf8Bytes(new Manifest(1, old.id,
                        baseline.GetProperty("revision").GetString()!, starter.GetProperty("protocol").GetInt32(),
                        starter.GetProperty("content").GetString()!, new Dictionary<string, Package> { [target] = package }));
                    return (zip, manifest, signer.SignData(manifest, HashAlgorithmName.SHA256));
                }

                var signed = Sign();
                void Verify() => CheckPackage(target, old.id, signed.zip, signed.manifest, signed.proof, signer, starter);
                Verify();
                Program.Reject(() => CheckPackage(target, old.id, signed.zip, signed.manifest, signed.proof, other, starter),
                    "test signer");
                Program.Reject(() => CheckPackage(target, 13, signed.zip, signed.manifest, signed.proof, signer, starter),
                    "pointer mismatch");
                signed.manifest[5] ^= 1;
                Program.Reject(Verify, "modified manifest");
                signed = Sign();
                signed.zip[0] ^= 1;
                Program.Reject(Verify, "damaged update");
                files.Remove("bin/server" + suffix);
                signed = Sign();
                Program.Reject(Verify, "missing server");
                files.Add("Labyrinth.app/Contents/MacOS/Labyrinth", new byte[] { 1 });
                signed = Sign();
                Program.Reject(Verify, "direct Unity replacement");
            }
            Console.WriteLine("Validated five in-memory bridge layouts with ephemeral test signatures. No production signer or app launch.");
        }
    }
}
