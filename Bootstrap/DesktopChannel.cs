using System.Net;
using System.Net.Http.Headers;
using static Labyrinth.Bootstrap.Wire;

namespace Labyrinth.Bootstrap;

internal sealed class ChannelUnavailable() : IOException("Desktop channel unavailable.") { }

// The service supplies a number. It never supplies a download origin or a
// new signing authority. A release asset may redirect once to GitHub's CDN.
internal sealed class DesktopChannel : IChannel, IDisposable
{
    private readonly HttpClient http;
    private readonly CancellationTokenSource stop = new();

    internal DesktopChannel() : this(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
        AutomaticDecompression = DecompressionMethods.None, MaxResponseHeadersLength = 32,
        ConnectTimeout = TimeSpan.FromSeconds(3)
    }) { }

    internal DesktopChannel(HttpMessageHandler handler) =>
        http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };

    public byte[] Pointer() => Record(Channel.Current, 1024, 5);

    private static string Asset(ulong id, string platform, bool archive)
    {
        Require(id is > 0 and <= long.MaxValue && platform == Channel.Native, "Invalid release asset.");
        string file = archive ? $"game-{id}-{platform}.zip" : $"channel-{id}-{platform}.json";
        return Channel.Archives + "/" + file;
    }

    public byte[] Proof(ulong id, string platform) => Record(Asset(id, platform, false), Channel.MaxProof, 8);

    public Stream OpenRange(ulong id, string platform, long offset, long length, long total)
    {
        Require(total is > 0 and <= Channel.MaxArchive && length is > 0 and <= Channel.Chunk &&
            offset >= 0 && offset <= total - length &&
            (offset + length == total || (offset + length) % Channel.Chunk == 0),
            "Invalid archive range.");
        return Open(Asset(id, platform, true), length, 20, offset, total);
    }

    private byte[] Record(string url, int limit, int seconds)
    {
        using var body = Open(url, limit, seconds);
        byte[] bytes = new byte[limit + 1];
        int n = body.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        Require(n > 0 && n <= limit, "Invalid channel record size.");
        return bytes[..n];
    }

    private Stream Open(string url, long limit, int seconds, long? offset = null, long? total = null)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        HttpResponseMessage? reply = null;
        try
        {
            var uri = new Uri(url);
            for (int hop = 0; ; hop++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
                request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
                if (offset.HasValue) request.Headers.Range = new RangeHeaderValue(offset, offset + limit - 1);
                reply = http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                    .GetAwaiter().GetResult();
                if (reply.StatusCode is not (HttpStatusCode.Redirect or HttpStatusCode.TemporaryRedirect)) break;
                var target = reply.Headers.Location;
                Require(hop == 0 && url != Channel.Current && target is { IsAbsoluteUri: true, Scheme: "https",
                    IsDefaultPort: true, UserInfo.Length: 0, Fragment.Length: 0 } &&
                    target.IdnHost is "release-assets.githubusercontent.com" or "objects.githubusercontent.com",
                    "Untrusted download redirect.");
                uri = target;
                reply.Dispose();
            }
            var headers = reply.Content.Headers;
            if (!reply.IsSuccessStatusCode) throw new ChannelUnavailable();
            Require(headers.ContentEncoding.Count == 0 && (headers.ContentLength == null ||
                headers.ContentLength > 0 && headers.ContentLength <= limit), "Invalid channel response.");
            if (offset.HasValue)
            {
                var range = headers.ContentRange;
                Require(reply.StatusCode == HttpStatusCode.PartialContent && range?.Unit == "bytes" &&
                    range.From == offset && range.To == offset + limit - 1 && range.Length == total &&
                    (headers.ContentLength == null || headers.ContentLength == limit), "Unexpected archive range.");
            }
            else Require(reply.StatusCode == HttpStatusCode.OK && headers.ContentRange == null,
                "Incomplete channel record.");
            return new Body(reply.Content.ReadAsStreamAsync(timeout.Token).GetAwaiter().GetResult(), reply, timeout);
        }
        catch (Exception e)
        {
            reply?.Dispose();
            timeout.Dispose();
            if (e is HttpRequestException or OperationCanceledException or IOException) throw new ChannelUnavailable();
            throw;
        }
    }

    internal void Cancel() => stop.Cancel();

    public void Dispose()
    {
        Cancel();
        http.Dispose();
        stop.Dispose();
    }

    // The deadline covers the body too. Stream partial data to the private
    // cache as it arrives so a broken connection does not lose a good prefix.
    private sealed class Body(Stream body, HttpResponseMessage response, CancellationTokenSource timeout) : Stream
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            try { return body.ReadAsync(buffer.AsMemory(offset, count), timeout.Token).AsTask().GetAwaiter().GetResult(); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
            { throw new ChannelUnavailable(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { response.Dispose(); timeout.Dispose(); }
            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    }
}
