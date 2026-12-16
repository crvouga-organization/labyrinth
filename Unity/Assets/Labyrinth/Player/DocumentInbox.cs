using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // A cold open can arrive before the first panel or while a local trial
    // owns the seat. Back pressure preserves order without an unbounded queue.
    internal sealed class DocumentInbox : IDisposable
    {
        internal const int Capacity = 4;
        readonly Queue<PlayRequest> pending = new Queue<PlayRequest>();
        Stream input;
        bool closed, invalid;
        internal Task Reading { get; }
        internal bool Pending { get { lock (pending) return pending.Count > 0; } }
        internal bool Invalid { get { lock (pending) return invalid; } }

        internal DocumentInbox(Func<Stream> open)
        {
            Reading = Task.Factory.StartNew(() => Read(open), CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        void Read(Func<Stream> open)
        {
            try
            {
                using var stream = open();
                lock (pending)
                {
                    if (closed) return;
                    input = stream;
                }
                while (true)
                {
                    lock (pending)
                    {
                        while (!closed && pending.Count == Capacity) Monitor.Wait(pending);
                        if (closed) return;
                    }
                    var request = Invitations.Forwarded(Activation.Read(stream));
                    lock (pending)
                    {
                        if (closed) return;
                        pending.Enqueue(request);
                    }
                }
            }
            catch (EndOfStreamException) { }
            catch (Exception)
            {
                // Keep earlier valid opens. Never print the stream or the error.
                lock (pending) invalid = !closed;
            }
            finally { lock (pending) input = null; }
        }

        // Called once per frame on the UI thread. Opening a document can make
        // the next one inadmissible, so always recheck before taking another.
        internal PlayRequest Take(bool ready)
        {
            if (!ready) return null;
            lock (pending)
            {
                if (pending.Count == 0) return null;
                var request = pending.Dequeue();
                Monitor.Pulse(pending);
                return request;
            }
        }

        public void Dispose()
        {
            Stream stream;
            lock (pending)
            {
                if (closed) return;
                closed = true;
                pending.Clear();
                Monitor.Pulse(pending);
                stream = input;
            }
            try { stream?.Dispose(); }
            catch (IOException) { }
        }
    }
}
