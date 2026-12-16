using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Session;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class BridgeSuite
    {
        // A crash can leave claims in the last checkpoint after the ledger
        // paid them. Reopen that exact checkpoint against a copy of the ledger.
        sealed class TrialStore : IRoomStore, IRoomClaims
        {
            internal readonly HashSet<(uint run, Guid ticket)> Paid = new();
            internal int Repeated;
            readonly byte[] chart;
            byte[] saved;

            internal TrialStore(byte[] chart) => this.chart = chart;
            public byte[] ReadChart() => chart;
            public void PublishChart(byte[] bytes) => throw new InvalidOperationException("Replaced the review chart");
            public byte[] ReadCheckpoint() => saved;
            public void WriteCheckpoint(byte[] checkpoint) => saved = checkpoint;
            public bool Claim(uint run, byte[] ticket)
            {
                if (!Paid.Add((run, new Guid(ticket)))) Repeated++;
                return true;
            }

            internal TrialStore Fork()
            {
                var copy = new TrialStore(chart) { saved = saved };
                copy.Paid.UnionWith(Paid);
                return copy;
            }
        }

        sealed class ReviewGuest
        {
            internal readonly RoomAuthority.Peer Peer;
            internal readonly FrameMeter Meter;
            readonly PlayOffer[][] offers = new PlayOffer[Rules.Crew][];
            readonly ActorMotion motion = new ActorMotion();
            Task<RoomFrame> reply;
            int commandBytes;

            internal ReviewGuest(RoomAuthority room, RoomDelta encoder, int seat, Guid ticket)
            {
                Meter = new FrameMeter(encoder);
                Peer = room.Reserve(ticket, false, remote: true);
                Require(Peer.Seat == seat && (ticket == Guid.Empty || ticket == Peer.Ticket), "Wrong room seat");
                reply = Peer.Request(default, confirm: true);
            }

            internal void Send(Command input, ulong expected)
            {
                byte[] bytes = RoomWire.Input(input);
                commandBytes = bytes.Length;
                var received = RoomWire.ReadInput(bytes);
                Require(received.Sequence == expected && received.Equals(input), "Missing or changed room input");
                reply = Peer.Request(received);
            }

            internal void Read(VoyageGame game, RoomCharts charts, int banks, bool bank, bool welcome)
            {
                Require(reply.IsCompleted, "Authority did not answer every seat in the same step");
                RoomFrame frame = reply.GetAwaiter().GetResult();
                if (welcome)
                {
                    using var reader = RoomWire.Reader(RoomWire.Seat(RoomWire.Welcome, Peer, frame));
                    Require(RoomWire.ReadSeat(reader, RoomWire.Welcome) == (Peer.Seat, Peer.Ticket), "Wrong welcome");
                    frame = RoomWire.ReadFrame(reader);
                }
                var view = SnapshotCodec.Read(Meter.Record(frame, bank, commandBytes), charts, offers, motion);
                Require(view.Run == game.Run && view.Tick == game.Tick && frame.Ack == game.Player(Peer.Seat).Ack &&
                        view.Won == game.Won && !view.Wipe && (!bank || view.Phase == 0 && view.Grip == Grip.Secured) &&
                        view.EarlierVoyages.Count == view.Run && (view.Run == 0 || view.EarlierVoyages[0] == charts.First.Seed),
                        "Guest lost voyage, award or display");
                for (int i = 0; i < Rules.Crew; i++)
                    Require(view.Crew[i].Equals(game.Player(i)) && view.Crew[i].Active && view.Crew[i].Trophies == banks,
                        "Guest crew diverged from the room");
            }
        }

        // All peers send before the one authority step. The shared encoder sees
        // the server's frames. Each guest maintains its own decoded baseline.
        sealed class ReviewRoom : IDisposable
        {
            readonly TrialStore store;
            readonly RoomAuthority host;
            readonly ReviewGuest[] guests = new ReviewGuest[Rules.Crew];
            RoomCharts charts;
            VoyageGame game;
            int banks;

            internal ReviewRoom(TrialStore store, ulong seed, ReviewRoom original = null)
            {
                this.store = store;
                banks = original?.banks ?? 0;
                host = RoomAuthority.Open(store, seed, null,
                    (id, bytes) => charts = RoomCharts.Read(id, bytes, installed: false),
                    (chart, saved) => game = new VoyageGame(charts, chart.Digest.ToArray(), saved,
                        _ => new SurveyContacts(), shared: true));
                var encoder = new RoomDelta();
                for (int i = 0; i < guests.Length; i++)
                    guests[i] = new ReviewGuest(host, encoder, i, original?.guests[i].Peer.Ticket ?? Guid.Empty);
                host.Advance();
                foreach (var guest in guests) guest.Read(game, charts, banks, bank: false, welcome: true);
                CheckLedger();
            }

            public void Dispose()
            {
                try { host.Dispose(); }
                finally { game.Dispose(); }
            }

            void CheckLedger()
            {
                Require(host.PendingClaims == 0 && store.Paid.Count == banks * guests.Length, "Lost or extra claims");
                for (uint run = 0; run < banks; run++)
                    foreach (var guest in guests)
                        Require(store.Paid.Contains((run, guest.Peer.Ticket)), "Award assigned to another account");
            }

            void Recover(bool bank)
            {
                CheckLedger();
                var copy = store.Fork();
                var saved = RoomSave.Decode(copy.ReadCheckpoint());
                Require(saved.Payload.AsSpan().SequenceEqual(game.Checkpoint()) &&
                    saved.Pending.Count == (bank ? guests.Length : 0), "Room did not save the exact award or transfer");
                if (bank)
                    foreach (var guest in guests)
                        Require(saved.Pending.Contains((game.Run, guest.Peer.Ticket)), "Wrong durable award recipient");
                using var restored = new ReviewRoom(copy, host.Chart.Seed, this);
                Require(restored.host.History == host.History && restored.game.Run == game.Run &&
                    restored.game.Tick == game.Tick && restored.game.Won == game.Won &&
                    copy.Repeated == saved.Pending.Count, "Room restart lost a voyage or repeated payment");
                Console.WriteLine($"Rejoined all seats at {game.Run}/{game.Tick}, {copy.Paid.Count} distinct awards, " +
                    $"{copy.Repeated} duplicate deliveries ignored.");
            }

            internal void Replay(string path, int firstSteps, int steps, byte[] first, byte[] final)
            {
                int count = 0;
                JourneyReplay.ReadActions(path, host.Chart.Seed, guests.Length, steps, commands =>
                {
                    if (count == firstSteps)
                        Require(game.Checkpoint().AsSpan().SequenceEqual(first), "Room diverged before transfer");
                    ulong sequence = (ulong)++count;
                    for (int i = 0; i < guests.Length; i++) guests[i].Send(commands[i], sequence);
                    bool won = game.Won;
                    uint run = game.Run;
                    host.Advance();
                    bool bank = !won && game.Won;
                    bool transfer = game.Run != run;
                    Require(transfer == (count == firstSteps + 1) && (!transfer || game.Run == 1 && game.Tick == 0),
                        "Unexpected change of island");
                    if (bank) banks++;
                    foreach (var guest in guests)
                    {
                        guest.Read(game, charts, banks, bank, welcome: false);
                        Require(game.Player(guest.Peer.Seat).Ack == sequence, "Room missed a command");
                    }
                    if (bank || transfer) Recover(bank);
                });
                CheckLedger();
                Require(count == steps && banks == 2 && store.Repeated == 0 &&
                    game.Checkpoint().AsSpan().SequenceEqual(final), "Room diverged from the two-voyage replay");
                Console.WriteLine("Portable survey contacts. Command and reply payloads exclude setup and forced repairs.");
                foreach (var guest in guests)
                {
                    guest.Meter.Report($"Seat {guest.Peer.Seat}");
                    Require(guest.Meter.Recoveries == 4, "Missing recovery at a bank or either side of transfer");
                    Require(guest.Meter.WithinBudget, "Four-seat room exceeded 16 KiB per second");
                }
            }
        }

        internal static void FourSeatRoom(byte[] bytes, ulong seed, string path, int firstSteps, int steps,
                                          byte[] first, byte[] final)
        {
            using var room = new ReviewRoom(new TrialStore(bytes), seed);
            room.Replay(path, firstSteps, steps, first, final);
        }
    }
}
