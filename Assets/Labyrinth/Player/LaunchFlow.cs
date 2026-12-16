using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // All state changes run on the UI thread. Progress is the sole worker callback.
    // Keep each mailbox with its original request, including after cancellation.
    public sealed class LaunchFlow
    {
        sealed class Survey : IProgress<PlayProgress>
        {
            readonly object sync = new object();
            PlayProgress current;
            public PlayProgress Read() { lock (sync) return current; }
            public void Report(PlayProgress value)
            {
                if (!Rules.Finite(value.Fraction)) return;
                lock (sync)
                {
                    if (value.Fraction < current.Fraction) return;
                    current = new PlayProgress(value.Phase,
                        Rules.Clamp(value.Fraction, current.Fraction, 1));
                }
            }
        }

        readonly string root;
        readonly Func<string, IReadOnlyList<PlayProfile>> profiles;
        readonly Func<string, PlayRequest, IProgress<PlayProgress>, CancellationToken, Task<IPlaySession>> open;
        Task<IPlaySession> opening;
        CancellationTokenSource cancellation;
        Survey survey;
        PlayRequest pending, resume;

        public LaunchFlow(string root, Func<string, IReadOnlyList<PlayProfile>> profiles,
            Func<string, PlayRequest, IProgress<PlayProgress>, CancellationToken, Task<IPlaySession>> open)
        {
            this.root = root; this.profiles = profiles; this.open = open;
        }

        public IReadOnlyList<PlayProfile> Profiles { get; private set; } = Array.Empty<PlayProfile>();
        public bool Busy => cancellation != null;
        public bool Cancelling => Busy && cancellation.IsCancellationRequested;
        internal PlayRequest Pending => pending;
        public PlayProgress Progress => survey?.Read() ?? default;
        public IPlaySession Session { get; private set; }
        public PlayRequest Retry { get; private set; }
        public string Problem { get; private set; }

        public void Refresh()
        {
            if (Busy || Session != null) return;
            Retry = null;
            Problem = null;
            Profiles = Array.Empty<PlayProfile>();
            try { Profiles = profiles(root) ?? throw new InvalidOperationException(); }
            catch (Exception error) { Problem = Message(error, "Couldn't read the expedition list. Check the data folder."); }
        }

        public bool Begin(PlayRequest request)
        {
            if (Busy || Session != null || request == null) return false;
            Problem = null;
            Retry = null;
            if (request.Mode == PlayMode.Continue && !KnownProfile(request.ProfileId))
            {
                Problem = "This expedition isn't available. Check the profile list and try again.";
                return false;
            }
            return Start(request, open);
        }

        // A fresh installation renders a real seat from the bundled collection.
        // This is neither a seed choice nor a persistent solo creation.
        internal bool Trial(Func<string, IProgress<PlayProgress>, CancellationToken, Task<IPlaySession>> trial)
        {
            if (Busy || Session != null || Problem != null || Profiles.Count != 0) return false;
            return Start(null, (folder, _, progress, token) => trial(folder, progress, token));
        }

        bool Start(PlayRequest request,
            Func<string, PlayRequest, IProgress<PlayProgress>, CancellationToken, Task<IPlaySession>> begin)
        {
            pending = request;
            survey = new Survey();
            cancellation = new CancellationTokenSource();
            try { opening = begin(root, request, survey, cancellation.Token) ?? throw new InvalidOperationException(); }
            catch (Exception error) { opening = Task.FromException<IPlaySession>(error); }
            return true;
        }

        bool KnownProfile(string id)
        {
            for (int i = 0; i < Profiles.Count; ++i)
                if (Profiles[i].Id == id) return true;
            return false;
        }

        // Wall time since the join began, independent of transfer progress.
        internal static string JoinCaption(string phase, int elapsed) =>
            elapsed < 1 ? phase : $"{phase} · {elapsed / 60}:{elapsed % 60:00} elapsed";

        public void Cancel()
        {
            if (Busy && !Cancelling) cancellation.Cancel();
        }

        // A cancelled job still owns its temporary files and seat until completion.
        // A late, successful result must be closed without ever entering play.
        public bool Poll()
        {
            if (!Busy || !opening.IsCompleted) return false;
            try
            {
                var result = opening.GetAwaiter().GetResult() ?? throw new InvalidOperationException();
                if (Cancelling) result.Dispose();
                else
                {
                    Session = result;
                    // Admission has persisted the private seat. A reconnect
                    // uses that seat or the published profile, never Create.
                    if (pending?.Mode == PlayMode.Join) resume = PlayRequest.Join(pending.Room);
                    else if (result is IProfileSession local && !string.IsNullOrEmpty(local.ProfileId))
                        resume = PlayRequest.Continue(local.ProfileId);
                    else if (pending?.Mode == PlayMode.Continue) resume = pending;
                }
            }
            catch (OperationCanceledException) when (Cancelling) { }
            catch (Exception error)
            {
                Retry = pending;
                Problem = Message(error, pending?.Mode == PlayMode.Join
                    ? "Couldn't join the room. Check the invitation and connection, then try again."
                    : "Couldn't open this expedition. Check available space and the saved chart.");
            }
            finally
            {
                cancellation.Dispose();
                cancellation = null;
                opening = null;
                pending = null;
                survey = null;
            }
            return true;
        }

        public void Leave(Exception failure = null)
        {
            var current = Session;
            Session = null;
            Problem = failure == null ? null : Message(failure, "The expedition was interrupted.");
            try { current?.Dispose(); }
            catch (Exception error) { Problem = Message(error, "Couldn't finish closing the expedition. Check the last save."); }
            if (Problem != null && resume != null)
            {
                if (resume.Mode == PlayMode.Continue && !KnownProfile(resume.ProfileId))
                {
                    // Creation can have published a new, independent history
                    // since the last visit to the title screen.
                    try { Profiles = profiles(root) ?? Array.Empty<PlayProfile>(); }
                    catch (Exception) { Profiles = Array.Empty<PlayProfile>(); }
                }
                if (resume.Mode == PlayMode.Join || KnownProfile(resume.ProfileId)) Retry = resume;
            }
            resume = null;
        }

        static string Message(Exception error, string fallback) =>
            error is PlayException && !string.IsNullOrWhiteSpace(error.Message) ? error.Message : fallback;
    }
}
