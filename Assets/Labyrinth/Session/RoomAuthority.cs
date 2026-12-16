using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // Only a game that can identify a payout or transfer before stepping
    // may advance behind a dedicated server's periodic checkpoint.
    internal interface IDedicatedRoomGame : IRoomGame
    {
        bool RequiresDurability(ReadOnlySpan<Command> inputs);
    }

    // A socket owns a reservation and a bounded input window.
    // All game callbacks run on the caller of Open, ConnectLocal, Advance or Dispose.
    public sealed class RoomAuthority : IDisposable
    {
        readonly object gate = new object();
        readonly Peer[] peers = new Peer[Rules.Crew];
        readonly bool[] replaceable = new bool[Rules.Crew];
        readonly Command[] commands = new Command[Rules.Crew];
        readonly IRoomGame game;
        readonly IRoomStore store;
        readonly RoomSave save;
        readonly Func<ulong> now;
        Task writing;
        bool stopped;
        internal readonly byte[] Content;
        public RoomChart Chart { get; }
        public PlayBuild Authority { get; private set; }
        public Guid History => save.History;
        public ulong Generation => save.Generation;
        public int PendingClaims => save.Pending.Count;

        RoomAuthority(IRoomStore store, IRoomGame game, RoomChart chart, RoomSave save,
                      Func<ulong> now, byte[] contentId)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.store = store;
            this.save = save;
            Chart = chart;
            this.now = now ?? (() => (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            Content = RoomBytes.Content(contentId);
        }

        // The caller owns the mounted game and store, including on open failure.
        // Close the transport, then this authority, then the game and store.
        // A null requested seed selects the Worker's unseeded path. It
        // cannot PUT /chart. Resolve a shipped chart by its saved ID on return.
        public static RoomAuthority Open(IRoomStore store, ulong? requestedSeed,
            Func<ulong, byte[]> createChart, Action<ulong, byte[]> verifyChart,
            Func<RoomChart, byte[], IRoomGame> mount, Func<ulong?, RoomChart> bundled = null,
            byte[] contentId = null, Func<ulong> clock = null, PlayBuild build = default)
        {
            if (store == null || verifyChart == null || mount == null) throw new ArgumentNullException();
            RoomWire.ValidateBuild(build, contentId);
            byte[] bytes = store.ReadCheckpoint();
            RoomSave saved = bytes == null ? null : RoomSave.Decode(bytes);
            if (saved != null && (saved.Seeded != requestedSeed.HasValue ||
                                  (saved.Seeded && saved.Seed != requestedSeed.Value)))
                throw new InvalidDataException("The room seed differs from its checkpoint.");

            RoomChart chart;
            bool publish = false;
            if (requestedSeed.HasValue)
            {
                byte[] original = store.ReadChart();
                if (original == null && saved != null) throw new InvalidDataException("Missing saved room chart.");
                if (original == null && createChart == null) throw new InvalidDataException("No chart to open.");
                publish = original == null;
                chart = new RoomChart(requestedSeed.Value, original ?? createChart(requestedSeed.Value));
            }
            else
            {
                if (bundled == null) throw new ArgumentException("An unseeded room needs the installed catalogue.");
                chart = bundled(saved?.Seed) ?? throw new InvalidDataException("Missing installed room chart.");
            }
            if (saved != null && (saved.Seed != chart.Seed || !chart.Digest.Span.SequenceEqual(saved.Digest)))
                throw new InvalidDataException("The saved chart has changed.");
            chart.Verify(verifyChart);
            var state = saved ?? new RoomSave {
                History = RoomBytes.RandomId(), Seeded = requestedSeed.HasValue,
                Seed = chart.Seed, Digest = chart.Hash
            };
            var authority = new RoomAuthority(store, mount(chart, state.Payload), chart, state, clock, contentId)
            {
                Authority = build
            };
            state.Payload = null;
            if (state.Pending.Count != 0 && !(store is IRoomClaims))
                throw new InvalidDataException("This room requires its trophy ledger.");
            foreach (var claim in state.Pending)
                if (claim.Run > authority.game.Run) throw new InvalidDataException("Claim from a future voyage.");
            bool dirty = saved == null;
            for (int i = 0; i < Rules.Crew; ++i)
            {
                Sailor player = authority.game.Player(i);
                if (state.Accounts[i].Ticket == Guid.Empty && (player.Occupied || player.Online))
                    throw new InvalidDataException("Seat without a room account.");
                if (player.Online || (state.Accounts[i].Ticket != Guid.Empty && state.Accounts[i].Left == 0))
                {
                    authority.Leave(i);
                    dirty = true;
                }
            }
            authority.RefreshEligibility();
            // Never open the listener before both durable publications. In
            // particular a failed first PUT cannot leave a chartless checkpoint.
            if (publish) store.PublishChart(chart.Bytes.ToArray());
            if (dirty) authority.Save();
            else authority.Deliver();
            return authority;
        }

        void Save(bool background = false)
        {
            Drain();
            // Only immutable bytes leave the simulation thread. No new
            // generation, ledger call or store disposal may overtake them.
            byte[] bytes = save.Encode(game.Checkpoint());
            if (background && save.Pending.Count == 0)
            {
                writing = Task.Run(() => store.WriteCheckpoint(bytes));
                return;
            }
            store.WriteCheckpoint(bytes);
            ++save.Generation;
            Deliver();
        }

        void Drain()
        {
            if (writing == null) return;
            Task pending = writing;
            writing = null;
            pending.GetAwaiter().GetResult();
            ++save.Generation;
            foreach (var peer in peers) peer?.ReleaseReplies();
        }

        void Deliver()
        {
            if (!(store is IRoomClaims ledger)) return;
            while (save.Pending.Count > 0)
            {
                int last = save.Pending.Count - 1;
                var claim = save.Pending[last];
                if (!ledger.Claim(claim.Run, claim.Ticket.ToByteArray())) break;
                // The next ordinary checkpoint retires this claim. A crash
                // before then repeats exactly the same idempotent ledger key.
                save.Pending.RemoveAt(last);
            }
        }

        void RefreshEligibility()
        {
            for (int i = 0; i < peers.Length; ++i)
                replaceable[i] = game.Won || game.Wipe || !game.Participated(i);
        }

        bool Expired(int seat, ulong time)
        {
            ulong left = save.Accounts[seat].Left;
            return replaceable[seat] && time > left && time - left > RoomLimits.RecoverySeconds;
        }

        internal Peer Reserve(Guid ticket, bool pending, bool remote = false)
        {
            lock (gate)
            {
                if (stopped) throw new RoomDeniedException(RoomDenial.Unavailable);
                int seat = -1;
                if (ticket != Guid.Empty)
                {
                    seat = Array.FindIndex(save.Accounts, a => a.Ticket == ticket);
                    if (seat < 0 && !pending) throw new RoomDeniedException(RoomDenial.UnknownTicket);
                    if (seat >= 0 && peers[seat] != null) throw new RoomDeniedException(RoomDenial.AlreadyConnected);
                }
                if (seat < 0)
                {
                    // Never replace an absent participant just for being late.
                    // Even a fallen sailor can still be owed this voyage's prize.
                    for (int i = 0; i < peers.Length; ++i)
                        if (peers[i] == null && save.Accounts[i].Ticket == Guid.Empty) { seat = i; break; }
                    ulong time = now();
                    if (seat < 0)
                        for (int i = 0; i < peers.Length; ++i)
                            if (peers[i] == null && Expired(i, time)) { seat = i; break; }
                    if (seat < 0) throw new RoomDeniedException(RoomDenial.Full);
                    ticket = RoomBytes.RandomId();
                }
                return peers[seat] = new Peer(this, seat, ticket, remote);
            }
        }

        internal sealed class Peer : IDisposable
        {
            readonly RoomAuthority room;
            internal readonly int Seat;
            internal readonly Guid Ticket;
            internal readonly bool Remote;
            internal volatile bool Joined, Closed;
            internal Command Input;
            internal TaskCompletionSource<RoomFrame> Reply;
            readonly Queue<(Command input, TaskCompletionSource<RoomFrame> reply)> incoming;
            Queue<(TaskCompletionSource<RoomFrame> reply, RoomFrame frame)> held;

            internal Peer(RoomAuthority room, int seat, Guid ticket, bool remote)
            {
                this.room = room;
                Seat = seat;
                Ticket = ticket;
                Remote = remote;
                if (remote) incoming = new Queue<(Command, TaskCompletionSource<RoomFrame>)>(RoomDelta.InFlight);
            }

            internal Task<RoomFrame> Request(Command command, bool confirm = false)
            {
                if (Remote && !confirm)
                {
                    // A save may hold the game lock for several ticks. Keep
                    // collecting the next commands while the owner is busy.
                    lock (incoming)
                    {
                        if (Closed) throw new ObjectDisposedException(nameof(Peer));
                        if (!Joined || incoming.Count + (held?.Count ?? 0) >= RoomDelta.InFlight)
                            throw new InvalidOperationException("Invalid room input window.");
                        var reply = new TaskCompletionSource<RoomFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
                        incoming.Enqueue((command, reply));
                        return reply.Task;
                    }
                }
                lock (room.gate)
                {
                    if (Closed || room.stopped) throw new ObjectDisposedException(nameof(Peer));
                    if (Reply != null || Joined == confirm) throw new InvalidOperationException("Invalid room request order.");
                    Input = command;
                    Reply = new TaskCompletionSource<RoomFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
                    return Reply.Task;
                }
            }

            internal void BeginStep()
            {
                if (!Remote) return;
                lock (incoming)
                    if (incoming.Count != 0) (Input, Reply) = incoming.Peek();
            }

            internal void Publish(RoomFrame frame, bool welcome)
            {
                if (Remote && !welcome)
                    lock (incoming)
                    {
                        incoming.Dequeue();
                        if (room.writing != null)
                        {
                            // Keep the same input credit until the dependent
                            // reply is released. Later ticks cannot pass it.
                            held ??= new Queue<(TaskCompletionSource<RoomFrame>, RoomFrame)>(RoomDelta.InFlight);
                            held.Enqueue((Reply, frame));
                            Reply = null;
                            return;
                        }
                    }
                Reply.SetResult(frame);
                Reply = null;
            }

            internal void ReleaseReplies()
            {
                if (held == null || held.Count == 0) return;
                lock (incoming)
                    while (held.Count != 0)
                    {
                        var (reply, frame) = held.Dequeue();
                        reply.SetResult(frame);
                    }
            }

            internal RoomFrame ExchangeLocal(Command input)
            {
                var result = Request(input);
                room.Advance();
                return result.GetAwaiter().GetResult();
            }

            public void Dispose()
            {
                lock (room.gate)
                {
                    if (Closed) return;
                    Closed = true;
                    Reply?.TrySetCanceled();
                    if (Remote)
                        lock (incoming)
                        {
                            while (incoming.Count != 0) incoming.Dequeue().reply.TrySetCanceled();
                            while (held?.Count > 0) held.Dequeue().reply.TrySetCanceled();
                        }
                    if (!Joined) room.peers[Seat] = null;
                }
            }
        }

        void Join(Peer peer)
        {
            Drain();
            int i = peer.Seat;
            ref var account = ref save.Accounts[i];
            if (account.Ticket != peer.Ticket && account.Ticket != Guid.Empty)
            {
                if (!Expired(i, now())) throw new RoomDeniedException(RoomDenial.Full);
                game.Forget(i);
            }
            account = new RoomSave.Account { Ticket = peer.Ticket };
            game.Join(i);
            peer.Joined = true;
            if (!game.Player(i).Online) throw new InvalidDataException("Admission did not connect the sailor.");
        }

        void Leave(int i)
        {
            Drain();
            game.Leave(i);
            save.Accounts[i].Left = now();
            peers[i] = null;
        }

        internal RoomFrame JoinLocal(Peer peer)
        {
            lock (gate)
            {
                if (stopped || peer.Closed) throw new ObjectDisposedException(nameof(RoomAuthority));
                try
                {
                    Join(peer);
                    var frame = new RoomFrame(game.Tick, game.Player(peer.Seat).Ack, game.Run, game.Snapshot());
                    Save();
                    RefreshEligibility();
                    return frame;
                }
                catch (RoomDeniedException) { peer.Dispose(); throw; }
                catch { Stop(); throw; }
            }
        }

        // Call once per fixed 30 Hz step. Empty rooms neither step nor autosave.
        public void Advance() => Advance(null);

        internal void AdvanceDedicated() =>
            Advance(game as IDedicatedRoomGame ?? throw new InvalidOperationException("Missing checkpoint barriers."));

        void Advance(IDedicatedRoomGame dedicated)
        {
            lock (gate)
            {
                if (stopped) throw new ObjectDisposedException(nameof(RoomAuthority));
                try { AdvanceLocked(dedicated); }
                catch { Stop(); throw; }
            }
        }

        void AdvanceLocked(IDedicatedRoomGame dedicated)
        {
            if (writing != null && (writing.IsCompleted || dedicated == null)) Drain();
            bool active = false, dirty = false, periodic = false;
            int joining = 0, replies = 0;
            Array.Clear(commands, 0, commands.Length);
            for (int i = 0; i < peers.Length; ++i)
            {
                var peer = peers[i];
                if (peer == null) continue;
                if (peer.Closed)
                {
                    Leave(i);
                    dirty = true;
                    continue;
                }
                if (!peer.Joined)
                {
                    if (peer.Reply == null) continue;
                    try { Join(peer); }
                    catch (RoomDeniedException e)
                    {
                        peer.Reply.TrySetException(e);
                        peer.Dispose();
                        continue;
                    }
                    joining |= 1 << i;
                    continue;
                }
                active = true;
                if (!peer.Remote) dedicated = null;
                peer.BeginStep();
                if (peer.Reply == null) continue;
                replies |= 1 << i;
                Command input = peer.Input;
                if (input.Valid && input.Sequence > game.Player(i).Ack) commands[i] = input;
            }

            if (joining != 0)
            {
                // Welcome must show the exact restored tick. Persist admission
                // before sending it, then resolve the existing crew's commands.
                RefreshEligibility();
                Publish(joining, true);
                dirty = false;
            }
            if (active)
            {
                bool won = game.Won;
                bool wiped = game.Wipe;
                uint run = game.Run;
                ulong tick = game.Tick;
                if (writing != null && (dedicated == null || dedicated.RequiresDurability(commands))) Drain();
                game.Step(commands);
                dirty |= won != game.Won || wiped != game.Wipe || run != game.Run;
                if (dirty) Drain();
                if (!won && game.Won && store is IRoomClaims)
                {
                    // Freeze recipients before a disconnect, later run or seat
                    // replacement. Never use the list of connected sockets.
                    for (int i = 0; i < Rules.Crew; ++i)
                        if (save.Accounts[i].Ticket != Guid.Empty && game.Participated(i))
                            save.Pending.Add((game.Run, save.Accounts[i].Ticket));
                }
                periodic = tick != game.Tick && game.Tick % RoomLimits.SaveEveryTicks == 0;
            }
            if (active || dirty) RefreshEligibility();
            if (dirty || periodic) Save(background: !dirty && dedicated != null);
            if (replies != 0) Publish(replies);
        }

        void Publish(int recipients, bool saveAdmission = false)
        {
            byte[] snapshot = game.Snapshot();
            if (snapshot == null || snapshot.Length == 0 || snapshot.Length > RoomLimits.Snapshot)
                throw new InvalidDataException("Invalid room snapshot.");
            if (saveAdmission) Save();
            if (writing?.IsCompleted == true) Drain();
            byte[] shared = null;
            for (int i = 0; i < peers.Length; ++i)
            {
                if ((recipients & (1 << i)) == 0) continue;
                var peer = peers[i];
                // Remote sockets share a frozen baseline. A local decoder
                // always gets its own bytes, even beside a hosted guest.
                byte[] bytes = peer.Remote ? (shared ??= (byte[])snapshot.Clone()) : (byte[])snapshot.Clone();
                peer.Publish(new RoomFrame(game.Tick, game.Player(i).Ack, game.Run, bytes), saveAdmission);
            }
        }

        void Stop()
        {
            stopped = true;
            foreach (var peer in peers) peer?.Dispose();
            Drain();
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (stopped) return;
                Stop();
                bool dirty = false;
                for (int i = 0; i < peers.Length; ++i)
                    if (peers[i]?.Joined == true) { Leave(i); dirty = true; }
                if (dirty) Save();
            }
        }
    }
}
