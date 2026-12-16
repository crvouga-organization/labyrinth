using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Labyrinth.Bootstrap;
using static Labyrinth.Bootstrap.Wire;
using static Rehearsal.Program;

namespace Rehearsal;

internal static class ChannelChecks
{
    // A handler with no networking stack. Every reply is local to this test.
    private sealed class Script : HttpMessageHandler
    {
        internal readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> Replies = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Check(request.Method == HttpMethod.Get && request.Headers.Authorization == null &&
                !request.Headers.Contains("Cookie") && request.Headers.CacheControl?.NoCache == true &&
                request.Headers.AcceptEncoding.Single().Value == "identity", "Private, uncached read");
            return Task.FromResult(Replies.Dequeue()(request));
        }
    }

    internal static void Run(string temp, Payload a, Verifier verifier, Feed feed)
    {
        var args = Production.Arguments("/root", "/bundle", a.Build.Revision, a.Package.Archive.Sha256);
        Check(args.SequenceEqual(new[] { "verify-blob", "--trusted-root", "/root", "--bundle", "/bundle",
            "--certificate-identity", Verifier.Fixture.Workflow, "--certificate-oidc-issuer", Verifier.Fixture.Issuer,
            "--certificate-github-workflow-repository", "crvouga-organization/labyrinth",
            "--certificate-github-workflow-ref", "refs/heads/main", "--certificate-github-workflow-sha",
            a.Build.Revision, "sha256:" + a.Package.Archive.Sha256 }), "Pinned offline verification policy");
        Reject<InvalidDataException>(() => Production.Arguments("/root", "/proof", "--override", a.Build.Content));
        string pin = Path.Combine(temp, "pin");
        File.WriteAllText(pin, "test");
        Production.CheckDigest(pin, Blob.Hash("test"u8));
        Reject<InvalidDataException>(() => Production.CheckDigest(pin, Blob.Hash("different"u8)), "integrity");
        var envelope = Decode<Envelope>(a.Proof);
        Reject<InvalidDataException>(() => Production.CheckBundle(envelope.Bundle, a.Build.Content));
        var digest = Convert.ToBase64String(Convert.FromHexString(a.Build.Content));
        foreach (var entries in new object[] { Array.Empty<object>(), new[] { new { inclusionPromise = new { } } },
            new[] { new { inclusionProof = new { rootHash = "missing-checkpoint" } } } })
        {
            var incomplete = JsonSerializer.SerializeToElement(new
            {
                mediaType = "application/vnd.dev.sigstore.bundle.v0.3+json",
                messageSignature = new { messageDigest = new { algorithm = "SHA2_256", digest }, signature = "incomplete" },
                verificationMaterial = new { tlogEntries = entries }
            });
            Reject<InvalidDataException>(() => Production.CheckBundle(incomplete, a.Build.Content));
            Reject<InvalidDataException>(() => Production.CheckBundle(incomplete, a.Package.Archive.Sha256), "digest");
        }

        feed.Publish(a);
        Build Verify() => Labyrinth.Bootstrap.Program.VerifyFiles(feed.ChannelFile(a.Build.Id), feed.Archive(a.Build.Id), verifier);
        Check(Verify() == a.Build, "Read-only channel check returned the exact player identity");
        byte[] altered = a.Archive.ToArray();
        altered[^1] ^= 1;
        File.WriteAllBytes(feed.Archive(a.Build.Id), altered);
        Reject<InvalidDataException>(() => Verify(), "chunk");
        feed.Publish(a);
        File.WriteAllBytes(feed.ChannelFile(a.Build.Id), Encode(envelope with { ArchiveBundle = envelope.Bundle }));
        Reject<InvalidDataException>(() => Verify(), "signature");
        var wrong = JsonSerializer.SerializeToElement(new
        {
            fixture = envelope.ArchiveBundle.GetProperty("fixture"),
            revision = new string('c', 40)
        });
        Reject<InvalidDataException>(() => Channel.Verify(Encode(envelope with { ArchiveBundle = wrong }), verifier), "publisher");
        Reject<InvalidDataException>(() => Channel.Verify(Encode(new { envelope.Manifest, envelope.Bundle }), verifier));

        var script = new Script();
        using var channel = new DesktopChannel(script);
        var queue = script.Replies;
        static HttpResponseMessage Record(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        static HttpResponseMessage Redirect(string uri)
        {
            var reply = new HttpResponseMessage(HttpStatusCode.Redirect);
            reply.Headers.Location = new Uri(uri);
            return reply;
        }

        string platform = Channel.Native;
        string assets = "https://github.com/crvouga-organization/labyrinth/releases/download/desktop/";
        const string asset = "https://release-assets.githubusercontent.com/release/download";
        queue.Enqueue(r =>
        {
            Check(r.RequestUri!.AbsoluteUri == "https://labyrinth.chrisvouga.dev/desktop/current.json",
                "Fixed service pointer");
            return Record(Encode(new Pointer(a.Build.Id)));
        });
        queue.Enqueue(r =>
        {
            Check(r.RequestUri!.AbsoluteUri == assets + $"channel-{a.Build.Id}-{platform}.json" &&
                r.Headers.Range == null, "Platform-specific proof");
            return Redirect(asset);
        });
        queue.Enqueue(r => { Check(r.RequestUri!.AbsoluteUri == asset, "Release proof redirect"); return Record(a.Proof); });
        Check(Channel.Read(channel, verifier).Release.Build == a.Build, "Authenticated network contract");
        const long offset = 12345;
        const long length = Channel.Chunk - offset;
        long total = a.Archive.Length;
        HttpResponseMessage Part(long start = offset)
        {
            var reply = new HttpResponseMessage(HttpStatusCode.PartialContent)
                { Content = new ByteArrayContent(a.Archive, (int)offset, (int)length) };
            reply.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, start + length - 1, total);
            return reply;
        }
        Stream Range() => channel.OpenRange(a.Build.Id, platform, offset, length, total);
        queue.Enqueue(r =>
        {
            Check(r.RequestUri!.AbsoluteUri == assets + $"game-{a.Build.Id}-{platform}.zip" &&
                r.Headers.Range?.ToString() == $"bytes={offset}-{Channel.Chunk - 1}", "Exact resumed interval");
            return Redirect(asset);
        });
        queue.Enqueue(r =>
        {
            Check(r.RequestUri!.AbsoluteUri == asset && r.Headers.Range?.ToString() == $"bytes={offset}-{Channel.Chunk - 1}",
                "Redirect preserved exact resume range");
            return Part();
        });
        using (var input = Range())
        {
            byte[] actual = new byte[length];
            input.ReadExactly(actual);
            Check(actual.AsSpan().SequenceEqual(a.Archive.AsSpan((int)offset, (int)length)) && input.ReadByte() < 0,
                "Release range bytes");
        }
        foreach (string target in new[] { asset.Replace("https:", "http:"), asset.Replace(".com/", ".com.invalid/"),
            asset.Replace("https://", "https://wrong@"), asset.Replace(".com/", ".com:4321/"), asset + "#fragment" })
        {
            queue.Enqueue(_ => Redirect(target));
            Reject<InvalidDataException>(() => Range(), "redirect");
        }
        queue.Enqueue(_ => Redirect(asset));
        Reject<InvalidDataException>(() => channel.Pointer(), "redirect");
        queue.Enqueue(_ => Redirect(asset));
        queue.Enqueue(_ => Redirect(asset));
        Reject<InvalidDataException>(() => Range(), "redirect");
        queue.Enqueue(_ => Record(new byte[1025]));
        Reject<InvalidDataException>(() => channel.Pointer());
        queue.Enqueue(_ => Record(new byte[1]));
        Reject<InvalidDataException>(() => Range(), "range");
        queue.Enqueue(_ => Part(offset + 1));
        Reject<InvalidDataException>(() => Range(), "range");
        queue.Enqueue(_ => { var part = Part(); part.Content.Headers.ContentEncoding.Add("gzip"); return part; });
        Reject<InvalidDataException>(() => Range(), "response");
        queue.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        Reject<IOException>(() => Range(), "unavailable");
        Reject<InvalidDataException>(() => channel.OpenRange(a.Build.Id, platform, offset, length - 1, total));
        Reject<InvalidDataException>(() => channel.Proof(a.Build.Id, "../invalid"));
        Check(queue.Count == 0, "No unexpected requests");
    }
}
