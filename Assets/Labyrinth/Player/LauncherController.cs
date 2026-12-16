using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // One owner for the ordered request/reply pipe. An interactive request
    // may wait behind a status poll, but never shares an outstanding reply.
    internal sealed class LauncherController
    {
        sealed class Request
        {
            internal readonly string Command, Profile;
            internal readonly CancellationToken Cancel;
            internal readonly TaskCompletionSource<bool> Result;

            internal Request(string command, string profile = null, CancellationToken cancel = default)
            {
                Command = command;
                Profile = profile;
                Cancel = cancel;
                if (command != "status")
                    Result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        readonly int owner = Environment.CurrentManagedThreadId;
        readonly Func<string, Task<string>> exchange;
        string nonce;
        double deadline, nextStatus;
        bool expired;
        Request waiting, sent;
        Task<string> reply;

        internal bool Active { get; private set; }
        internal bool Connected { get; private set; }
        internal bool ProfileUnconfirmed { get; private set; }
        internal string Status { get; private set; } = "Checking for updates…";
        internal bool Available => Connected && waiting == null &&
            (sent == null || sent.Command == "status" || sent.Cancel.IsCancellationRequested);

        internal LauncherController(double now, Func<string, Task<string>> exchange)
        {
            deadline = now + 45;
            this.exchange = exchange;
        }

        void MainThread()
        {
            if (owner != Environment.CurrentManagedThreadId) throw new InvalidOperationException();
        }

        // Only the main thread consumes the result of the rendered-seat trial.
        // Losing IPC later never reverses an already committed local session.
        internal void Confirm(string challenge, string acknowledgement)
        {
            MainThread();
            if (expired || Active || !Activation.Hex(challenge, 64) || acknowledgement != "true")
                throw new InvalidDataException();
            nonce = challenge;
            Active = Connected = true;
        }

        internal Task<bool> Join(CancellationToken cancel) => Queue(new Request("join", cancel: cancel));
        internal Task<bool> Previous() => Queue(new Request("previous"));
        internal Task<bool> Retry() => Queue(new Request("retry"));
        internal Task<bool> Profile(string id) => Activation.ProfileId(id)
            ? Queue(new Request("profile", id)) : throw new InvalidDataException();

        // Await on the caller's Unity context. The session and its disposal
        // belong to the UI thread, including when the launcher denies a join.
        internal async Task<IPlaySession> Admit(string root, PlayRequest request, PlayBuild running,
            IProgress<PlayProgress> progress, CancellationToken cancel, Func<Task<IPlaySession>> open)
        {
            MainThread();
            bool hosted = request.Mode == PlayMode.Join;
            if (Active && hosted)
            {
                progress.Report(new PlayProgress("Checking for a compatible build", 0));
                bool approved = await Join(cancel);
                cancel.ThrowIfCancellationRequested();
                if (!approved) throw new PlayException(Connected
                    ? "Couldn’t verify the current build. Check your connection and updates, then try again."
                    : "Reopen Labyrinth from the launcher before joining a room.");
            }
            cancel.ThrowIfCancellationRequested();
            var session = await open() ?? throw new InvalidOperationException();
            try
            {
                if (!Activation.Matches(session.Snapshot.Authority, running))
                    throw new PlayException("The authority is running a different build. Check for updates.");
                if (hosted) return session;
                if (!(session is IProfileSession local) || !Activation.ProfileId(local.ProfileId) ||
                    request.Mode == PlayMode.Continue && local.ProfileId != request.ProfileId)
                    throw new PlayException("Couldn’t verify the saved voyage.");
                if (Active)
                {
                    // Creation has already published a real voyage. A launcher
                    // failure must not offer Create again or discard the save.
                    string id = local.ProfileId;
                    ProfileUnconfirmed = true;
                    try
                    {
                        await Task.Run(() => Activation.CheckSave(root, id));
                        ProfileUnconfirmed = !await Profile(id);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                                              e is InvalidDataException) { }
                }
                return session;
            }
            catch { session.Dispose(); throw; }
        }

        Task<bool> Queue(Request request)
        {
            MainThread();
            if (!Available) return Task.FromResult(false);
            waiting = request;
            return request.Result.Task;
        }

        internal void Poll(double now, bool allowStatus = true)
        {
            MainThread();
            if (!Active)
            {
                if (now >= deadline)
                {
                    expired = true;
                    throw new TimeoutException();
                }
                return;
            }
            if (!Connected) return;
            if (waiting != null && waiting.Cancel.IsCancellationRequested)
            {
                waiting.Result.TrySetCanceled();
                waiting = null;
            }

            try
            {
                if (sent != null)
                {
                    // Drain a cancelled request's reply without ever granting it
                    // to a later click, even if both requests name the same room.
                    if (sent.Cancel.IsCancellationRequested) sent.Result.TrySetCanceled();
                    if (now >= deadline) throw new TimeoutException();
                    if (!reply.IsCompleted) return;
                    var result = LauncherReply.Read(reply.GetAwaiter().GetResult(), sent.Command, nonce);
                    if (sent.Command == "status")
                        Status = result.Accepted ? result.Status : "Update status is unavailable.";
                    else if (sent.Command == "previous" && result.Accepted) Connected = false;
                    else if (sent.Command == "retry" && result.Accepted) Status = "Update check requested.";
                    sent.Result?.TrySetResult(result.Accepted);
                    sent = null;
                    reply = null;
                }

                if (!Connected) return;
                if (waiting == null)
                {
                    if (!allowStatus || now < nextStatus) return;
                    waiting = new Request("status");
                    nextStatus = now + 2;
                }
                sent = waiting;
                waiting = null;
                deadline = now + (sent.Command == "join" || sent.Command == "previous" ? 30 : 5);
                string profile = sent.Profile == null ? "" : ",\"profile\":\"" + sent.Profile + "\"";
                reply = exchange("{\"command\":\"" + sent.Command + "\",\"nonce\":\"" + nonce + "\"" + profile + "}");
            }
            catch (Exception)
            {
                // A damaged or late stream cannot be resynchronized safely.
                Connected = false;
                Status = "Launcher disconnected. Reopen Labyrinth to join rooms or recover an update.";
                sent?.Result?.TrySetResult(false);
                waiting?.Result?.TrySetResult(false);
                sent = waiting = null;
                reply = null;
            }
        }
    }
}
