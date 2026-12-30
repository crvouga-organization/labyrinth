#if UNITY_WEBGL && !UNITY_EDITOR
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Labyrinth.World
{
    internal static partial class ChartCodec
    {
        [DllImport("__Internal")] static extern int LabyrinthChartBegin(byte[] source, int start, int count);
        [DllImport("__Internal")] static extern int LabyrinthChartPoll(int id, [Out] byte[] digest);
        [DllImport("__Internal")] static extern void LabyrinthChartEnd(int id);

        // Use the browser's SHA-256 implementation for large ranges. For a
        // small bank the round trip would cost more than the digest itself.
        static async Task<byte[]> BrowserDigest(byte[] source, int start, int count, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            int id = LabyrinthChartBegin(source, start, count);
            if (id == 0) return null; // no Web Crypto
            Check(id > 0, "Cannot start chart verification.");
            try
            {
                var digest = new byte[32];
                long since = Stopwatch.GetTimestamp();
                while (true)
                {
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                    int done = LabyrinthChartPoll(id, digest);
                    if (done == 1) return digest;
                    if (done != 0 || Stopwatch.GetTimestamp() - since > 20 * Stopwatch.Frequency)
                        throw new InvalidDataException("Could not verify the chart.");
                }
            }
            finally { LabyrinthChartEnd(id); }
        }
    }
}
#endif
