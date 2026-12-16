#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // The Worker binds this private callback to one Durable Object and writer
    // epoch. There is no room, invitation or credential in the URL or headers.
    public sealed class WorkerRoomStore : IRoomStore, IRoomClaims, IDisposable
    {
        public const string Origin = "http://store.internal";
        readonly HttpClient client;

        public static WorkerRoomStore FromEnvironment(out ulong? seed)
        {
            string value = Environment.GetEnvironmentVariable("LABYRINTH_SEED");
            seed = value == null ? (ulong?)null : Rules.ParseSeed(value);
            if (seed.HasValue && value != seed.Value.ToString(CultureInfo.InvariantCulture))
                throw new FormatException("Expected a canonical decimal room seed.");
            return new WorkerRoomStore(Environment.GetEnvironmentVariable("LABYRINTH_STORE"));
        }

        public WorkerRoomStore(string origin)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                uri.Scheme != "http" || uri.Port <= 0 || uri.UserInfo.Length != 0 ||
                (uri.Host != "store.internal" && uri.Host != "127.0.0.1" &&
                 uri.Host != "[::1]" && uri.Host != "localhost") ||
                (origin != "http://" + uri.Authority && origin != "http://" + uri.Authority + "/"))
                throw new ArgumentException("Expected the private Worker callback or a loopback test store.");
            var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false };
            client = new HttpClient(handler) { BaseAddress = uri, Timeout = Timeout.InfiniteTimeSpan };
        }

        public byte[] ReadChart() => ReadAsync("/chart", Rules.ChartLimit).GetAwaiter().GetResult();
        public byte[] ReadCheckpoint() => ReadAsync("/checkpoint", Rules.SaveLimit).GetAwaiter().GetResult();
        public void PublishChart(byte[] chart) => Put("/chart", chart, Rules.ChartLimit);

        public void WriteCheckpoint(byte[] checkpoint)
        {
            if (checkpoint == null || checkpoint.Length <= 8 || checkpoint.Length > Rules.SaveLimit)
                throw new InvalidDataException("Invalid checkpoint size.");
            ulong generation = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(checkpoint);
            if (generation == 0 || generation > RoomLimits.LastGeneration)
                throw new InvalidDataException("Invalid checkpoint generation.");
            Put("/checkpoint", checkpoint, Rules.SaveLimit);
        }

        public bool Claim(uint run, byte[] ticket)
        {
            if (ticket == null || ticket.Length != 16 || new Guid(ticket) == Guid.Empty)
                throw new InvalidDataException("Invalid trophy recipient.");
            return WriteAsync(HttpMethod.Post, "/claim/" + run.ToString(CultureInfo.InvariantCulture), ticket)
                .GetAwaiter().GetResult();
        }

        void Put(string path, byte[] data, int limit)
        {
            if (data == null || data.Length == 0 || data.Length > limit)
                throw new InvalidDataException("Invalid publication size.");
            if (!WriteAsync(HttpMethod.Put, path, data).GetAwaiter().GetResult())
                throw new IOException("Lost publication acknowledgement. Restore before writing again.");
        }

        // Reads happen before admission. The first GET includes cold connection
        // setup. Keep the short publication deadline for checkpoints and claims.
        internal static TimeSpan RequestTimeout(HttpMethod method, string path) =>
            TimeSpan.FromSeconds(method == HttpMethod.Get || path == "/chart" ? 30 : 2);

        static bool NoContent(HttpResponseMessage response)
        {
            if ((int)response.StatusCode != 204) return false;
            if (response.Content?.Headers.ContentLength > 0 || response.Headers.TransferEncodingChunked == true)
                throw new InvalidDataException("Body on an empty private response.");
            return true;
        }

        async Task<byte[]> ReadAsync(string path, int limit)
        {
            using var timeout = new CancellationTokenSource(RequestTimeout(HttpMethod.Get, path));
            // A Content-Length, even zero, makes the intercept forward a body
            // stream on GET. Only PUT and POST have content.
            using var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead,
                                                       timeout.Token).ConfigureAwait(false);
            if (NoContent(response)) return null;
            if ((int)response.StatusCode != 200) throw Failure(response);
            long? length = response.Content.Headers.ContentLength;
            if (length <= 0 || length > limit || length.HasValue == (response.Headers.TransferEncodingChunked == true))
                throw new InvalidDataException("Invalid private response length.");
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            if (length.HasValue)
            {
                byte[] exact = new byte[(int)length.Value];
                int offset = 0;
                while (offset < exact.Length)
                {
                    int n = await stream.ReadAsync(exact, offset, exact.Length - offset, timeout.Token).ConfigureAwait(false);
                    if (n == 0) throw new InvalidDataException("Incomplete private response.");
                    offset += n;
                }
                return exact;
            }
            using var result = new MemoryStream();
            var part = new byte[RoomLimits.Chunk];
            while (true)
            {
                int n = await stream.ReadAsync(part, 0, part.Length, timeout.Token).ConfigureAwait(false);
                if (n == 0) break;
                if (n > limit - result.Length) throw new InvalidDataException("Oversize private response.");
                result.Write(part, 0, n);
            }
            if (result.Length == 0) throw new InvalidDataException("Incomplete private response.");
            return result.ToArray();
        }

        static IOException Failure(HttpResponseMessage response) =>
            new IOException((int)response.StatusCode == 409 ? "Private store fenced this writer (HTTP 409)." :
                "Private callback failed (HTTP " + (int)response.StatusCode + ").");

        async Task<bool> WriteAsync(HttpMethod method, string path, byte[] data)
        {
            // Recreate the request, never the bytes. SQLite admits an equal
            // generation only for identical bytes. D1 admits duplicate claims.
            for (int attempt = 0; attempt < 3; ++attempt)
            {
                if (attempt != 0) await Task.Delay(50 * attempt).ConfigureAwait(false);
                using var timeout = new CancellationTokenSource(RequestTimeout(method, path));
                using var request = new HttpRequestMessage(method, path) { Content = new ByteArrayContent(data) };
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                request.Content.Headers.ContentLength = data.Length;
                HttpResponseMessage response;
                try
                {
                    response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                                                      timeout.Token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException || e is IOException)
                {
                    continue;
                }
                using (response)
                {
                    int code = (int)response.StatusCode;
                    if (NoContent(response)) return true;
                    if (code != 408 && code != 429 && (code < 500 || code > 599)) throw Failure(response);
                }
            }
            return false;
        }

        public void Dispose() => client.Dispose();
    }
}
#endif
