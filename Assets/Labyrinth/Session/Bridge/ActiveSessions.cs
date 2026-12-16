#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    internal sealed class SoloSession : LocalSession, IProfileSession
    {
        public string ProfileId { get; }

        internal SoloSession(SoloProfile profile, PlayAuthority authority, RoomClient client, SessionViews views)
            : base(profile, authority, client, views) => ProfileId = profile.Id;
    }

    internal class LocalSession : IPlaySession
    {
        readonly SoloProfile profile;
        readonly PlayAuthority authority;
        readonly RoomClient client;
        readonly SessionViews views;
        readonly Queue<Command> commands = new Queue<Command>();
        PlaySnapshot pending;
        bool closed, failed;

        internal LocalSession(SoloProfile profile, PlayAuthority authority, RoomClient client, SessionViews views)
        {
            this.profile = profile;
            this.authority = authority;
            this.client = client;
            this.views = views;
        }

        public PlaySnapshot Snapshot
        {
            get { Pump(false); return views.Current; }
        }

        public void Advance(Command input)
        {
            if (!input.Valid) throw new ArgumentException("Invalid input.");
            if (commands.Count >= 4 * Rules.Hz) throw new PlayException("Saving the voyage is taking too long.");
            commands.Enqueue(input);
            Pump(false);
        }

        // The solver stays on the caller's Unity thread. A periodic or banking
        // checkpoint can finish on disk without blocking the frame. Hold that
        // result until it is durable, then catch up in short batches.
        void Pump(bool flush)
        {
            if (closed) throw new ObjectDisposedException(nameof(LocalSession));
            if (failed) throw Stopped();
            try
            {
                int budget = flush ? commands.Count : 4;
                while (true)
                {
                    if (pending != null)
                    {
                        var writing = profile?.Writing ?? Task.CompletedTask;
                        if (!flush && !writing.IsCompleted) return;
                        writing.GetAwaiter().GetResult();
                        views.Publish(pending);
                        pending = null;
                    }
                    if (commands.Count == 0 || budget-- == 0) return;
                    client.ExchangeLocal(commands.Dequeue());
                    pending = views.Take(client);
                }
            }
            catch (Exception)
            {
                failed = true;
                throw Stopped();
            }
        }

        PlayException Stopped() => new PlayException(profile == null ? "The trial stopped." :
            "The voyage stopped. Reopen the last saved game.");

        public void Dispose()
        {
            if (closed) return;
            try
            {
                using (profile)
                using (authority)
                using (client)
                    if (!failed) Pump(true);
            }
            catch (Exception)
            {
                throw new PlayException(profile == null ? "Could not close the trial." :
                    "Could not finish saving the voyage.");
            }
            finally { closed = true; }
        }
    }

    internal sealed class RemoteSession : IPlaySession
    {
        readonly RoomClient client;
        readonly SessionViews views;
        readonly Queue<Command> commands = new Queue<Command>();
        readonly SemaphoreSlim ready = new SemaphoreSlim(0);
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly Task exchange;
        volatile bool failed;
        bool closed;

        internal RemoteSession(RoomClient client, SessionViews views)
        {
            this.client = client;
            this.views = views;
            exchange = ExchangeAsync(stop.Token);
        }

        public PlaySnapshot Snapshot => views.Current;

        public void Advance(Command input)
        {
            if (closed) throw new ObjectDisposedException(nameof(RemoteSession));
            if (failed) throw new PlayException("The room connection was lost. Rejoin to resume.");
            if (!input.Valid) throw new ArgumentException("Invalid input.");
            lock (commands)
            {
                if (commands.Count >= 4 * Rules.Hz)
                    throw new PlayException("The room is too far behind. Rejoin to resume.");
                commands.Enqueue(input);
            }
            ready.Release();
        }

        async Task<Command> Next(CancellationToken token)
        {
            await ready.WaitAsync(token).ConfigureAwait(false);
            lock (commands) return commands.Dequeue();
        }

        async Task ExchangeAsync(CancellationToken token)
        {
            try
            {
                await client.StreamAsync(Next, _ => views.Publish(views.Take(client)), token)
                    .ConfigureAwait(false);
                failed = !token.IsCancellationRequested;
            }
            catch (Exception) { failed = !token.IsCancellationRequested; }
            finally { client.Dispose(); }
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            stop.Cancel();
            client.Dispose();
            try { exchange.GetAwaiter().GetResult(); }
            finally { ready.Dispose(); stop.Dispose(); }
        }
    }
}
#endif
