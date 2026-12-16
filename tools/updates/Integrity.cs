using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Bootstrap;
using static Labyrinth.Bootstrap.Wire;
using static Rehearsal.Program;

namespace Rehearsal;

internal static class Integrity
{
    internal static void Run(string root, Payload a, PublisherFixture signer, ECDsa publicKey, Feed feed)
    {
        var verifier = new Verifier(publicKey);
        Check(Channel.Current == "https://labyrinth.chrisvouga.dev/desktop/current.json" &&
            Channel.Archives == "https://github.com/crvouga-organization/labyrinth/releases/download/desktop" &&
            Channel.BundleId == "dev.chrisvouga.labyrinth" && Channel.MaxProof == 2097152 &&
            Channel.MaxArchive == 805306368 && Channel.MaxExpanded == 2147483648L &&
            Channel.MaxFiles == 4096, "Pinned delivery channel, identity and budgets");
        var sample = a.Manifest;
        var package = a.Package;
        using var badKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var production = new Production();
        Reject<NotSupportedException>(() => Channel.Verify(a.Proof, production), "production Sigstore");
        Reject<NotSupportedException>(() => production.VerifyApplication(root, "macos-arm64"), "notarization");
        foreach (string option in new[] { "--unsupported-mode", "--install", "--session", "--open-stream", "--policy",
            "--join " + Client.Invite, "--verify-channel proof.json game.zip" })
        {
            var start = new ProcessStartInfo(PublisherFixture.Bootstrap, option)
                { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            using var process = Process.Start(start)!;
            string error = process.StandardError.ReadToEnd();
            string output = process.StandardOutput.ReadToEnd();
            bool expected = option switch
            {
                "--unsupported-mode" => error.Contains(Labyrinth.Bootstrap.Program.Unsupported),
                "--verify-channel proof.json game.zip" => error.Contains("verification failed"),
                _ => error.Contains(Production.Trust) && error.Contains(Production.Apple)
            };
            Check(process.WaitForExit(5000) && process.ExitCode == 1 && expected &&
                (option == "--policy" ? output.Contains(Channel.Workflow) && output.Contains(Channel.Current) &&
                    output.Contains(Production.CosignVersion) : output.Length == 0), "Installed entry fails closed");
        }

        Reject<InvalidDataException>(() => Channel.Verify(a.Proof, new Verifier(badKey)), "test signature");
        foreach (var mismatch in new[] { Verifier.Fixture with { Issuer = "wrong" },
            Verifier.Fixture with { Workflow = Channel.Workflow.Replace("main", "other") },
            Verifier.Fixture with { TransparencyVerified = false } })
            Reject<InvalidDataException>(() => Channel.Verify(a.Proof, new Verifier(publicKey, mismatch)), "publisher");
        var envelope = Decode<Envelope>(a.Proof);
        Reject<InvalidDataException>(() => Channel.Verify(Encode(envelope with
            { Manifest = envelope.Manifest + " " }), verifier), "test signature");
        Reject<InvalidDataException>(() => Channel.Verify(new byte[Channel.MaxProof + 1], verifier), "proof length");
        var duplicate = Encoding.UTF8.GetBytes(envelope.Manifest.Replace("{\"format\":", "{\"format\":2,\"format\":"));
        Reject<InvalidDataException>(() => Channel.Verify(signer.Sign(sample, duplicate), verifier), "record");
        void Invalid(Manifest bad, string message) =>
            Reject<InvalidDataException>(() => Channel.Verify(signer.Sign(bad), verifier), message);
        void InvalidPackage(Package bad, string message) =>
            Invalid(sample with { Platforms = new() { [Channel.Native] = bad } }, message);
        Invalid(sample with { Format = 1 }, "package format");
        Invalid(sample with { Platforms = new() { ["windows-x64"] = package } }, "platform");
        InvalidPackage(package with { MinimumOs = "9999.0" }, "operating system");
        foreach (var bad in new[] { sample with { Id = 0 }, sample with { Id = ulong.MaxValue },
            sample with { Generator = uint.MaxValue }, sample with { Revision = "abc" },
            sample with { Protocol = 0 }, sample with { Content = new string('g', 64) },
            sample with { Schema = 0 }, sample with { Generator = 0 } }) Invalid(bad, "identity");
        InvalidPackage(package with { Chunks = [] }, "chunk plan");
        InvalidPackage(package with { Archive = new Blob(Channel.MaxArchive + 1, package.Archive.Sha256) }, "chunk plan");
        foreach (string path in new[] { "../escape", "Data/../../escape", "/dev/null", "a:b",
            "a\\b", "Data//x", "Data/./x", "data/COMMON.BANK", "Data/.hidden" })
        {
            var files = new Dictionary<string, Entry>(package.Files) { [path] = package.Files[Channel.Player] };
            InvalidPackage(package with { Files = files }, "path");
        }
        var missing = new Dictionary<string, Entry>(package.Files);
        var overlap = new Dictionary<string, Entry>(package.Files) { ["Data"] = package.Files[Channel.Player] };
        InvalidPackage(package with { Files = overlap }, "overlap");
        missing.Remove(Channel.Helper);
        InvalidPackage(package with { Files = missing }, "bootstrap");
        missing = new(package.Files);
        missing.Remove(Channel.TrustRoot);
        InvalidPackage(package with { Files = missing }, "root");
        missing = new(package.Files);
        missing.Remove(Channel.Cosign);
        InvalidPackage(package with { Files = missing }, "bootstrap");
        var tooBig = new Dictionary<string, Entry>(package.Files)
        {
            ["extra"] = new Entry(package.Archive with { Bytes = Channel.MaxExpanded }, false)
        };
        InvalidPackage(package with { Files = tooBig }, "file size");

        var clean = new Client(Path.Combine(root, "integrity"), verifier, 3);
        feed.Publish(a);
        File.WriteAllText(feed.Current, "{\"id\":101,\"url\":\"file:///blocked\"}");
        Reject<InvalidDataException>(() => clean.Install.Stage(feed), "record");
        File.WriteAllBytes(feed.Current, new byte[1025]);
        Reject<InvalidDataException>(() => clean.Install.Stage(feed), "pointer");
        Example.Store(feed.Current, new Pointer(sample.Id));
        File.WriteAllBytes(feed.ChannelFile(sample.Id), Encode(envelope with { Manifest = envelope.Manifest + " " }));
        Reject<InvalidDataException>(() => clean.Install.Stage(feed), "signature");
        File.WriteAllBytes(feed.ChannelFile(sample.Id), Encode(envelope with { ArchiveBundle = envelope.Bundle }));
        Reject<InvalidDataException>(() => clean.Install.Stage(feed), "signature");
        File.WriteAllBytes(feed.ChannelFile(sample.Id), signer.Sign(sample with { Id = sample.Id + 1 }));
        Reject<InvalidDataException>(() => clean.Install.Stage(feed), "pointer mismatch");
        Check(clean.State.High == null && feed.Bytes == 0, "No pin or download before authentication");

        // An authenticated release with matching chunks must also prove the
        // whole archive, exact entries, file hashes and executable modes.
        ulong next = sample.Id;
        void BadArchive(Package plan, string reason)
        {
            var manifest = sample with { Id = ++next, Platforms = new() { [Channel.Native] = plan } };
            feed.Publish(new Payload(manifest, signer.Sign(manifest), a.Archive));
            Reject<InvalidDataException>(() => clean.Install.Stage(feed), reason);
            Check(clean.State.Active == null && clean.State.Staged == null, "Invalid ZIP not installed");
        }
        BadArchive(package with { Archive = package.Archive with { Sha256 = new string('0', 64) } }, "archive digest");
        var changed = new Dictionary<string, Entry>(package.Files);
        changed.Remove("Data/common.bank");
        BadArchive(package with { Files = changed }, "file count");
        changed.Add("Data/substitute", package.Files["Data/common.bank"]);
        BadArchive(package with { Files = changed }, "archive entry");
        changed = new(package.Files) { ["Data/common.bank"] = new Entry(new Blob(Channel.Chunk * 2,
            new string('a', 64)), false) };
        BadArchive(package with { Files = changed }, "application digest");
        changed = new(package.Files) { ["Data/common.bank"] = package.Files["Data/common.bank"] with { Executable = true } };
        BadArchive(package with { Files = changed }, "archive entry");

        using (var zip = new MemoryStream())
        {
            zip.Write(a.Archive);
            using (var edit = new ZipArchive(zip, ZipArchiveMode.Update, true))
                edit.GetEntry(Channel.Player)!.ExternalAttributes = unchecked((int)0xa0000000);
            feed.Publish(signer.Pack(a.Build with { Id = ++next }, package.Files, zip.ToArray()));
            Reject<InvalidDataException>(() => clean.Install.Stage(feed), "archive entry");
        }
        string state = Path.Combine(clean.Root, "state.json");
        File.WriteAllText(state, "{");
        Reject<InvalidDataException>(() => clean.Open().Recover(), "record");
        Reject<InvalidDataException>(clean.Install.Initialize, "verified recovery");
        Check(File.ReadAllText(state) == "{", "Torn state never reset");

        string old = Path.Combine(root, "unrecognized");
        Disk.Create(old);
        File.WriteAllText(Path.Combine(old, "state.json"), "{\"active\":{\"build\":1,\"profile\":2}}");
        string history = Disk.Fingerprint(old);
        var unsupported = new Install(old, verifier);
        Reject<InvalidDataException>(unsupported.Initialize, "verified recovery");
        Reject<InvalidDataException>(() => unsupported.Read(), "record");
        Reject<FileNotFoundException>(() => unsupported.Recover());
        Check(Disk.Fingerprint(old) == history, "Unrecognized history remains untouched");
        string worktree = Path.Combine(root, "checkout");
        Disk.Create(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), "throwaway marker");
        Reject<InvalidDataException>(() => new Install(worktree, verifier), "development checkout");
        string here = Environment.CurrentDirectory;
        try
        {
            var outside = new Client(Path.Combine(root, "outside"), verifier, 7);
            var initial = outside.State;
            Environment.CurrentDirectory = worktree;
            Reject<InvalidDataException>(() => outside.Install.Stage(feed), "development checkout");
            Reject<InvalidDataException>(() => outside.Install.Launch(Selection.Update), "development checkout");
            Environment.CurrentDirectory = here;
            File.WriteAllText(Path.Combine(outside.Root, ".git"), "later checkout");
            Reject<InvalidDataException>(() => outside.Install.Recover(), "development checkout");
            Check(outside.State == initial, "A later checkout cannot mutate an installation");
        }
        finally { Environment.CurrentDirectory = here; }
    }
}
