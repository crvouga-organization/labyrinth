using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // The caller supplies the actual survey and frame decoders. Remote hooks
    // run on a network continuation. Hand decoded data to the rendering thread.
    public sealed class RoomGuest
    {
        readonly Action<ulong, byte[]> verify;
        readonly Action<RoomFrame> read;
        internal readonly Action<PlayBuild> VerifyAuthority;
        // The browser checks the chart and fits the first plan over several
        // frames. Finish before asking for a seat or committing a ticket.
        internal Func<ulong, byte[], CancellationToken, Task> ReadChart { get; set; }
        internal Func<RoomFrame, CancellationToken, Task> ReadWelcome { get; set; }
        readonly Func<string, byte[]> loadTicket;
        readonly Action<string, byte[]> saveTicket;
        readonly string cache, profile;
        string importScope;
        Guid imported;
        int joining;
        internal readonly byte[] Content;

        // Omit both ticket callbacks only for a transient guest. A private
        // profile atomically replaces records under the supplied hex key.
        public RoomGuest(Action<ulong, byte[]> verifyChart, Action<RoomFrame> readSnapshot,
                         string cacheDirectory = null, string profile = "player",
                         Func<string, byte[]> loadTicket = null, Action<string, byte[]> saveTicket = null,
                         byte[] contentId = null, Action<PlayBuild> verifyAuthority = null)
        {
            if (string.IsNullOrEmpty(profile) || profile.Length > 128 || profile.Contains("\n"))
                throw new ArgumentException("Invalid profile name.");
            if ((loadTicket == null) != (saveTicket == null)) throw new ArgumentException("Supply both ticket callbacks.");
            verify = verifyChart ?? throw new ArgumentNullException(nameof(verifyChart));
            read = readSnapshot ?? throw new ArgumentNullException(nameof(readSnapshot));
            this.loadTicket = loadTicket;
            this.saveTicket = saveTicket;
            this.profile = profile;
            cache = cacheDirectory;
            Content = RoomBytes.Content(contentId);
            VerifyAuthority = verifyAuthority;
        }

        internal void Read(RoomFrame frame) => read(frame);
        internal void Verify(RoomChart chart) => chart.Verify(verify);

        internal static string Scope(Uri uri) =>
            uri.Scheme == "wss" ? "wss://" + uri.Host + ":443" + uri.AbsolutePath : null;

        // The native ticket importer supplies the two separate fields of a private
        // .labyrinth file. Preserve the unsigned 128-bit decimal value.
        public void UseReturnTicket(string invitation, string decimalTicket)
        {
            string scope = Scope(RoomClient.Resolve(invitation));
            if (scope == null || string.IsNullOrEmpty(decimalTicket) || decimalTicket.Length > 39 ||
                decimalTicket[0] == '0') throw new FormatException("Invalid hosted return ticket.");
            var bytes = new byte[16];
            foreach (char digit in decimalTicket)
            {
                int carry = digit - '0';
                if (carry < 0 || carry > 9) throw new FormatException("Expected decimal ticket digits.");
                for (int i = 0; i < bytes.Length; ++i)
                {
                    carry += 10 * bytes[i];
                    bytes[i] = (byte)(carry & 255);
                    carry >>= 8;
                }
                if (carry != 0) throw new FormatException("Invalid return ticket length.");
            }
            if (Interlocked.Exchange(ref joining, 1) != 0) throw new InvalidOperationException("A join is in progress.");
            try { importScope = scope; imported = new Guid(bytes); }
            finally { Volatile.Write(ref joining, 0); }
        }

        string PathFor(byte[] digest) => Path.Combine(cache, RoomBytes.Key(digest) + ".chart");

        internal RoomChart Cached(ulong seed, byte[] digest, int length)
        {
            if (cache == null) return null;
            try
            {
                byte[] bytes = RoomFiles.Read(PathFor(digest), length);
                return bytes.Length == length ? RoomChart.Received(seed, bytes, digest) : null;
            }
            catch (Exception e) when (CacheError(e)) { return null; }
        }

        static bool CacheError(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is InvalidDataException;

        internal void Cache(RoomChart chart)
        {
            if (cache == null) return;
            try
            {
                Directory.CreateDirectory(cache);
                string path = PathFor(chart.Hash);
                RoomFiles.Publish(path, chart.Data, File.Exists(path));
            }
            catch (Exception e) when (CacheError(e)) { } // Verified memory copy is sufficient.
        }

        internal sealed class Admission : IDisposable
        {
            readonly RoomGuest guest;
            readonly byte[] key;
            readonly Guid history;
            internal Guid Ticket { get; private set; }
            internal bool Pending { get; private set; }

            internal Admission(RoomGuest guest, string endpoint, Guid history)
            {
                this.guest = guest;
                this.history = history;
                // Loopback ports are ephemeral. The persisted local history
                // stays stable across restarts. Remote keys also bind the host.
                string scope = endpoint ?? "local/" + history.ToString("N");
                key = RoomBytes.Hash(Encoding.UTF8.GetBytes(scope + "\n" + guest.profile));
                if (Interlocked.Exchange(ref guest.joining, 1) != 0)
                    throw new InvalidOperationException("A join for this profile is in progress.");
                try
                {
                    if (guest.importScope != null && guest.importScope != endpoint)
                        throw new RoomDeniedException(RoomDenial.WrongRoom);
                    Ticket = guest.imported;
                    byte[] record = guest.loadTicket?.Invoke(RoomBytes.Key(key));
                    if (record == null) return;
                    if (record.Length != 97 || !record.AsSpan(65).SequenceEqual(RoomBytes.Hash(record, 65)) ||
                        !record.AsSpan(0, 32).SequenceEqual(key) || record[64] > 1)
                        throw new InvalidDataException("Invalid private return ticket.");
                    if (new Guid(record.AsSpan(32, 16)) != history)
                        throw new RoomDeniedException(RoomDenial.WrongRoom);
                    Ticket = new Guid(record.AsSpan(48, 16));
                    if (Ticket == Guid.Empty) throw new InvalidDataException("Empty return ticket.");
                    if (guest.imported != Guid.Empty && guest.imported != Ticket)
                        throw new RoomDeniedException(RoomDenial.WrongRoom);
                    Pending = record[64] != 0 && guest.imported == Guid.Empty;
                }
                catch { Dispose(); throw; }
            }

            void Write(Guid ticket, bool pending)
            {
                if (guest.saveTicket == null) return;
                var bytes = new byte[97];
                key.CopyTo(bytes, 0);
                history.ToByteArray().CopyTo(bytes, 32);
                ticket.ToByteArray().CopyTo(bytes, 48);
                bytes[64] = pending ? (byte)1 : (byte)0;
                RoomBytes.Hash(bytes, 65).CopyTo(bytes, 65);
                guest.saveTicket(RoomBytes.Key(key), bytes);
            }

            // Stage before confirming. A dropped welcome can then recover the
            // saved seat. Only an uncommitted proposal may be proposed anew.
            internal void Stage(Guid ticket)
            {
                if (ticket == Guid.Empty || (Ticket != Guid.Empty && !Pending && Ticket != ticket))
                    throw new RoomDeniedException(RoomDenial.UnknownTicket);
                if (ticket == Ticket) return;
                Write(ticket, true);
                Ticket = ticket;
                Pending = true;
            }

            internal void Commit()
            {
                if (Pending || guest.imported != Guid.Empty) Write(Ticket, false);
            }

            public void Dispose() => Interlocked.Exchange(ref guest.joining, 0);
        }
    }
}
