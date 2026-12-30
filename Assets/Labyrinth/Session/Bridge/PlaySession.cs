using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    public static class PlaySession
    {
        static SessionRuntime runtime;
        internal static void Configure(SessionRuntime installed) => runtime = installed;
        internal static SessionRuntime Runtime => runtime ?? throw new PlayException("The game build is unavailable.");

        public static IReadOnlyList<PlayProfile> Profiles(string root)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return Array.Empty<PlayProfile>();
#else
            try { return SoloProfile.List(root); }
            catch (Exception) { throw new PlayException("Saved voyages could not be listed."); }
#endif
        }

        public static async Task<IPlaySession> OpenAsync(string root, PlayRequest request,
            IProgress<PlayProgress> progress, CancellationToken cancellation)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellation.ThrowIfCancellationRequested();
            try
            {
#if !UNITY_WEBGL || UNITY_EDITOR
                if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException();
#endif
                var installed = Runtime;
                progress?.Report(new PlayProgress("Opening voyage", 0.02f));
                if (request.Mode == PlayMode.Join)
                    return await JoinAsync(installed, root, request, progress, cancellation);
#if UNITY_WEBGL && !UNITY_EDITOR
                throw new PlayException("Choose a room to play in the browser.");
#else
                if (request.Mode != PlayMode.Create && request.Mode != PlayMode.Continue)
                    throw new PlayException("This voyage cannot be opened.");
                var profile = await Task.Run(() => new SoloProfile(root, request), cancellation);
                return await LocalAsync(installed, profile, progress, cancellation);
#endif
            }
            catch (Exception) when (cancellation.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellation);
            }
            catch (PlayException) { throw; }
            catch (RoomDeniedException e)
            {
                throw new PlayException(e.Reason switch
                {
                    RoomDenial.Full => "This room already has four players.",
                    RoomDenial.AlreadyConnected => "This sailor is already connected.",
                    RoomDenial.Update => "Update the game before joining this room.",
                    RoomDenial.WrongRoom or RoomDenial.UnknownTicket => "This return ticket is not valid for this room.",
                    _ => "The room is unavailable."
                });
            }
            catch (Exception)
            {
                // Keep filenames, invitations, private documents and socket details off the screen and logs.
                throw new PlayException(request.Mode switch
                {
                    PlayMode.Join => "Could not join the room. Check the invitation and connection.",
                    PlayMode.Continue => "Could not restore the saved voyage. Keep its files for recovery.",
                    _ => "Could not create this island. Your other voyages are unchanged."
                });
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        public static Task<IPlaySession> TrialAsync(string root, IProgress<PlayProgress> progress, CancellationToken token)
            => Task.FromException<IPlaySession>(new PlayException("Choose a room to play in the browser."));
#else
        // The launcher decides when to offer the first-install trial. Never
        // inspect or create anything at root, even if admission is cancelled.
        public static async Task<IPlaySession> TrialAsync(string root, IProgress<PlayProgress> progress,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var installed = Runtime;
                progress?.Report(new PlayProgress("Opening the installed islands", 0.02f));
                return await LocalAsync(installed, null, progress, token);
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                throw new OperationCanceledException(token);
            }
            catch (Exception) { throw new PlayException("Could not open the installed islands."); }
        }

        static async Task<IPlaySession> LocalAsync(SessionRuntime installed, SoloProfile profile,
            IProgress<PlayProgress> progress, CancellationToken token)
        {
            PlayAuthority authority = null;
            RoomClient client = null;
            try
            {
                IRoomStore store = profile == null ? new TrialStore() : profile;
                authority = await PlayAuthority.OpenAsync(installed, store, profile?.Seed, progress, token);
                var views = new SessionViews();
                void Verify(ulong seed, byte[] bytes)
                {
                    var chart = authority.Room.Chart;
                    if (seed != chart.Seed || !bytes.AsSpan().SequenceEqual(chart.Bytes.Span))
                        throw new InvalidDataException("The local chart changed during admission.");
                    views.Charts = authority.Charts;
                }

                token.ThrowIfCancellationRequested();
                progress?.Report(new PlayProgress("Joining the crew", 0.92f));
                var guest = new RoomGuest(Verify, views.Read, profile: profile?.Id ?? "trial",
                    loadTicket: profile == null ? null : profile.ReadTicket,
                    saveTicket: profile == null ? null : profile.WriteTicket,
                    contentId: installed.Content, verifyAuthority: installed.VerifyAuthority);
                client = RoomClient.ConnectLocal(authority.Room, guest);
                views.Publish(views.Take(client));
                token.ThrowIfCancellationRequested();
                if (profile != null) await Task.Run(() => profile.Publish(token), token);
                progress?.Report(new PlayProgress("Aboard", 1));
                if (profile != null) return new SoloSession(profile, authority, client, views);
                token.ThrowIfCancellationRequested();
                return new LocalSession(null, authority, client, views);
            }
            catch
            {
                using (profile)
                using (authority)
                    client?.Dispose();
                throw;
            }
        }

#endif
        static async Task<IPlaySession> JoinAsync(SessionRuntime installed, string root, PlayRequest request,
            IProgress<PlayProgress> progress, CancellationToken token)
        {
            var uri = RoomClient.Resolve(request.Room);
            if (!installed.AllowLoopback && uri.Scheme != "wss") throw new PlayException("Use a hosted invitation.");
            var views = new SessionViews();
            void Checking()
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new PlayProgress("Checking the room chart", 0.7f));
            }
            void Checked(RoomCharts pair)
            {
                token.ThrowIfCancellationRequested();
                views.Charts = pair;
                progress?.Report(new PlayProgress("Joining the crew", 0.9f));
            }
            void Verify(ulong seed, byte[] bytes)
            {
                Checking();
                Checked(RoomCharts.Read(seed, bytes, indexSha256: installed.IndexSha256));
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            if (uri.Scheme != "wss" || request.Ticket != null) throw new PlayException("Use a public room invitation.");
            async Task CheckChart(ulong seed, byte[] bytes, CancellationToken cancel)
            {
                Checking();
                Checked(await RoomCharts.ReadAsync(seed, bytes, installed.IndexSha256, cancel));
            }
            var seat = new BrowserSeat();
            var guest = new RoomGuest(Verify, views.Read, profile: "web",
                loadTicket: seat.Load, saveTicket: seat.Save,
                contentId: installed.Content, verifyAuthority: installed.VerifyAuthority)
                { ReadChart = CheckChart, ReadWelcome = views.ReadWelcome };
            string existing = BrowserSeat.Existing(uri);
            if (existing != null) guest.UseReturnTicket(request.Room, existing);
#else
            string seats = Path.Combine(root, "rooms");
            string cache = Path.Combine(root, "charts");
            var guest = new RoomGuest(Verify, views.Read, cache,
                loadTicket: key => Tickets.Load(seats, key), saveTicket: (key, bytes) => Tickets.Save(seats, key, bytes),
                contentId: installed.Content, verifyAuthority: installed.VerifyAuthority);
            if (request.Ticket != null) guest.UseReturnTicket(request.Room, request.Ticket);
            foreach (string path in new[] { seats, cache })
            {
                Directory.CreateDirectory(path);
                SoloProfile.CheckPath(path);
            }
#endif
            progress?.Report(new PlayProgress("Connecting to the room", 0.12f));
            var client = await RoomClient.ConnectAsync(request.Room, guest, token, progress);
            try
            {
                token.ThrowIfCancellationRequested();
                views.Publish(views.Take(client));
                progress?.Report(new PlayProgress("Aboard", 1));
                return new RemoteSession(client, views);
            }
            catch { client.Dispose(); throw; }
        }
    }
}
