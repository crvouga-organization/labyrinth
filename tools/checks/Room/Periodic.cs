using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static partial class RoomEvidence
        {
            // Hold the actual file publication, including the case in which
            // the bytes committed but the owning room lost the acknowledgement.
            sealed class PausedStore : IRoomStore, IRoomClaims, IDisposable
            {
                readonly FileRoomStore files;
                readonly Source source = new Source(First);
                readonly int owner = Environment.CurrentManagedThreadId;
                internal readonly ManualResetEventSlim Started = new ManualResetEventSlim();
                internal readonly ManualResetEventSlim Release = new ManualResetEventSlim();
                internal readonly HashSet<(uint, Guid)> Ledger = new HashSet<(uint, Guid)>();
                internal GuardedGame Game;
                internal bool Pause, LoseAck, LedgerOutage, HoldUntilNext;
                internal int Writes, Claims, BackgroundWrites;
                int busy;

                internal PausedStore(string root) => files = new FileRoomStore(Path.Combine(root, Guid.NewGuid().ToString("N")));

                internal RoomAuthority Open() => RoomAuthority.Open(this, First, source.Create, source.Verify,
                    (_, bytes) => Game = new GuardedGame(this, bytes));

                internal void OnOwner(bool idle)
                {
                    Require(Environment.CurrentManagedThreadId == owner && (!idle || Volatile.Read(ref busy) == 0),
                            "game escaped owner or crossed a checkpoint barrier");
                }

                public byte[] ReadChart() => files.ReadChart();
                public void PublishChart(byte[] chart) => files.PublishChart(chart);
                public byte[] ReadCheckpoint() => files.ReadCheckpoint();
                public void WriteCheckpoint(byte[] bytes)
                {
                    Require(Interlocked.Exchange(ref busy, 1) == 0, "overlapping checkpoint writes");
                    try
                    {
                        ++Writes;
                        bool hold = Pause;
                        Pause = false;
                        if (Environment.CurrentManagedThreadId != owner) Interlocked.Increment(ref BackgroundWrites);
                        if (hold)
                        {
                            Require(Environment.CurrentManagedThreadId != owner, "dedicated write blocked the owner");
                            Started.Set();
                            Require(Release.Wait(3000), "checkpoint was never released");
                        }
                        else if (!HoldUntilNext || Writes != 4) OnOwner(false);
                        files.WriteCheckpoint(bytes);
                        if (hold && LoseAck) throw new IOException("Unconfirmed checkpoint");
                    }
                    finally { Volatile.Write(ref busy, 0); }
                }

                public bool Claim(uint run, byte[] ticket)
                {
                    OnOwner(true);
                    var key = (run, new Guid(ticket));
                    Require(RoomSave.Decode(ReadCheckpoint()).Pending.Contains(key), "award before durable recipients");
                    ++Claims;
                    Ledger.Add(key);
                    return !LedgerOutage;
                }

                public void Dispose()
                {
                    OnOwner(true);
                    files.Dispose();
                    Started.Dispose();
                    Release.Dispose();
                }
            }

            sealed class GuardedGame : Probe, IDedicatedRoomGame
            {
                readonly PausedStore store;
                internal GuardedGame(PausedStore store, byte[] bytes) : base(bytes) => this.store = store;
                public bool RequiresDurability(ReadOnlySpan<Command> inputs)
                {
                    if (!BankNext && !SailNext) return false;
                    store.Release.Set();
                    return true;
                }

                byte[] IRoomGame.Checkpoint() { store.OnOwner(true); return Checkpoint(); }
                void IRoomGame.Join(int seat) { store.OnOwner(true); Join(seat); }
                void IRoomGame.Leave(int seat) { store.OnOwner(true); Leave(seat); }
                void IRoomGame.Step(ReadOnlySpan<Command> commands)
                {
                    store.OnOwner(BankNext || SailNext);
                    Step(commands);
                    if (store.HoldUntilNext && Tick == 2 * RoomLimits.SaveEveryTicks) store.Release.Set();
                }
            }

            static RoomAuthority.Peer ReadyForSave(RoomAuthority room, GuardedGame game)
            {
                var peer = room.Reserve(default, false, remote: true);
                var join = peer.Request(default, true);
                room.AdvanceDedicated();
                Require(join.IsCompletedSuccessfully && join.Result.Tick == game.Tick, "unconfirmed admission");
                for (int i = 1; i < RoomLimits.SaveEveryTicks; ++i) room.AdvanceDedicated();
                Require(game.Tick == RoomLimits.SaveEveryTicks - 1, "unexpected periodic boundary");
                return peer;
            }

            static Task<RoomFrame> HoldWrite(RoomAuthority room, PausedStore store, RoomAuthority.Peer peer)
            {
                store.Pause = true;
                var first = peer.Request(new Command(1, default, 0));
                room.AdvanceDedicated();
                Require(store.Started.Wait(3000) && !first.IsCompleted && room.Generation == 2 &&
                    store.Game.Tick == RoomLimits.SaveEveryTicks, "periodic checkpoint acknowledged early");
                return first;
            }

            internal static void Periodic(string root)
            {
                using (var store = new PausedStore(root))
                using (var room = store.Open())
                using (var peer = ReadyForSave(room, store.Game))
                {
                    var reply = peer.Request(new Command(1, default, 0));
                    room.Advance();
                    Require(reply.IsCompletedSuccessfully && room.Generation == 3 && store.Writes == 3,
                        "ordinary room no longer synchronous");
                }
                using (var store = new PausedStore(root))
                using (var room = new Source(First).Open(store))
                    Throws<InvalidOperationException>(room.AdvanceDedicated, "a game without settlement barriers");

                using (var store = new PausedStore(root))
                using (var room = store.Open())
                using (var peer = ReadyForSave(room, store.Game))
                {
                    var replies = new Task<RoomFrame>[RoomDelta.InFlight];
                    replies[0] = HoldWrite(room, store, peer);
                    for (int i = 1; i < replies.Length; ++i)
                    {
                        replies[i] = peer.Request(new Command((ulong)i + 1, default, 0));
                        room.AdvanceDedicated();
                    }
                    Throws<InvalidOperationException>(() => peer.Request(default), "held input credit reused");
                    for (int i = 0; i < Rules.Hz; ++i) room.AdvanceDedicated();
                    Require(store.Game.Tick == RoomLimits.SaveEveryTicks + RoomDelta.InFlight - 1 + Rules.Hz &&
                        store.Game.Accepted == replies.Length && replies.All(t => !t.IsCompleted) &&
                        room.Generation == 2 && store.Writes == 3, "blocked writer stalled physics or leaked replies");
                    store.Release.Set();
                    Require(SpinWait.SpinUntil(() => { room.AdvanceDedicated(); return replies[0].IsCompleted; }, 3000),
                        "saved frames remained blocked");
                    var original = new Probe(RoomSave.Decode(store.ReadCheckpoint()).Payload);
                    Require(room.Generation == 3 && original.Tick == RoomLimits.SaveEveryTicks &&
                        original.Player(0).Ack == 1, "writer followed mutable game state");
                    for (int i = 0; i < replies.Length; ++i)
                    {
                        var reply = replies[i];
                        Require(reply.IsCompletedSuccessfully && reply.Result.Ack == (ulong)i + 1 &&
                            reply.Result.Tick == (ulong)(RoomLimits.SaveEveryTicks + i) &&
                            new Probe(reply.Result.Bytes).Player(0).Ack == reply.Result.Ack, "held reply reordered");
                    }
                    var next = peer.Request(new Command((ulong)replies.Length + 1, default, 0));
                    room.AdvanceDedicated();
                    Require(next.IsCompletedSuccessfully, "durable reply credit not returned");
                }
                CheckBankBarrier(root, loseAck: false);
                CheckBankBarrier(root, loseAck: true);
                CheckAdmissionBarrier(root, loseAck: false);
                CheckAdmissionBarrier(root, loseAck: true);
                CheckNextPeriod(root);
                CheckDeparting(root, shutdown: false);
                CheckDeparting(root, shutdown: true);
                Console.WriteLine("Periodic file write passed concurrent steps, bounded replies, failed writes, claims and restore.");
            }

            static void CheckNextPeriod(string root)
            {
                using var store = new PausedStore(root) { HoldUntilNext = true };
                using var room = store.Open();
                using var peer = ReadyForSave(room, store.Game);
                var first = HoldWrite(room, store, peer);
                for (int i = 1; i < RoomLimits.SaveEveryTicks; ++i) room.AdvanceDedicated();
                Require(!first.IsCompleted && store.Writes == 3, "periodic writes accumulated");
                var second = peer.Request(new Command(2, default, 0));
                room.AdvanceDedicated();
                Require(first.IsCompletedSuccessfully && SpinWait.SpinUntil(
                    () => Volatile.Read(ref store.BackgroundWrites) == 2, 3000), "next generation was not scheduled");
                room.Advance();
                var saved = RoomSave.Decode(store.ReadCheckpoint());
                Require(second.IsCompletedSuccessfully && second.Result.Ack == 2 && room.Generation == 4 &&
                    saved.Generation == 4 && new Probe(saved.Payload).Tick == 2 * RoomLimits.SaveEveryTicks,
                    "checkpoint cadence or generation changed");
            }

            static void CheckAdmissionBarrier(string root, bool loseAck)
            {
                using var store = new PausedStore(root) { LoseAck = loseAck };
                using var room = store.Open();
                using var peer = ReadyForSave(room, store.Game);
                var held = HoldWrite(room, store, peer);
                using var joining = room.Reserve(default, false, remote: true);
                var welcome = joining.Request(default, true);
                store.Release.Set();
                if (loseAck)
                {
                    Throws<IOException>(room.AdvanceDedicated, "admitted a seat after an ambiguous write");
                    Require(welcome.IsCanceled && held.IsCanceled && store.Game.Online == 1 && store.Writes == 3,
                        "uncommitted admission survived");
                    return;
                }
                room.AdvanceDedicated();
                Require(held.IsCompletedSuccessfully && welcome.IsCompletedSuccessfully &&
                    welcome.Result.Tick == held.Result.Tick && room.Generation == 4 &&
                    RoomSave.Decode(store.ReadCheckpoint()).Accounts[joining.Seat].Ticket == joining.Ticket,
                    "welcome passed the save or skipped its own durable admission");
            }

            static void CheckBankBarrier(string root, bool loseAck)
            {
                using var store = new PausedStore(root) { LoseAck = loseAck, LedgerOutage = true };
                Guid ticket;
                using (var room = store.Open())
                using (var peer = ReadyForSave(room, store.Game))
                {
                    ticket = peer.Ticket;
                    var held = HoldWrite(room, store, peer);
                    var bank = peer.Request(new Command(2, default, 0));
                    store.Game.BankNext = true;
                    if (loseAck)
                    {
                        Throws<IOException>(room.AdvanceDedicated, "banked after an ambiguous write");
                        Throws<ObjectDisposedException>(room.Advance, "continued a failed authority");
                        Require(!store.Game.Won && room.Generation == 2 && store.Writes == 3 &&
                            held.IsCanceled && bank.IsCanceled && store.Claims == 0, "failed write escaped");
                    }
                    else
                    {
                        room.AdvanceDedicated();
                        Require(held.IsCompletedSuccessfully && bank.IsCompletedSuccessfully && room.Generation == 4 &&
                            store.Game.Won && room.PendingClaims == 1 && store.Claims == 1, "bank save or claim lost");
                        store.Game.SailNext = true;
                        room.AdvanceDedicated();
                        Require(store.Game.Run == 1 && room.PendingClaims == 1 && room.Generation == 5,
                            "transfer displaced an undelivered claim");
                    }
                }
                store.LedgerOutage = false;
                using var restored = store.Open();
                Require(restored.PendingClaims == 0 && store.Game.Player(0).Ack == (loseAck ? 1UL : 2UL) &&
                    (loseAck ? store.Ledger.Count == 0 && restored.Generation == 4 && store.Writes == 4 :
                        store.Ledger.SetEquals(new[] { (0u, ticket) }) && store.Claims == 4 && store.Game.Run == 1),
                    "restart replayed an ambiguous write or misdirected an award");
            }

            static void CheckDeparting(string root, bool shutdown)
            {
                using var store = new PausedStore(root);
                using (var room = store.Open())
                {
                    var peer = ReadyForSave(room, store.Game);
                    var held = HoldWrite(room, store, peer);
                    var queued = peer.Request(new Command(2, default, 0));
                    if (!shutdown) peer.Dispose();
                    store.Release.Set();
                    if (shutdown) room.Dispose();
                    else room.AdvanceDedicated();
                    Require(held.IsCanceled && queued.IsCanceled && room.Generation == 4 && store.Game.Online == 0,
                        "closed seat kept pending replies or lost leave save");
                }
                using var restored = store.Open();
                Require(store.Game.Online == 0 && store.Game.Player(0).Ack == 1 && restored.Generation == 4,
                        "disconnected input replayed on restore");
            }
        }
    }
}
