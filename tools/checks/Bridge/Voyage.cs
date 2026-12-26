using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class BridgeSuite
    {
        static void Voyage(string chart, ulong seed, string prefix = null, (uint run, ulong tick)? window = null)
        {
            byte[] bytes = RoomFiles.Read(chart, Rules.ChartLimit);
            byte[] digest = SHA256.HashData(bytes);
            var pair = RoomCharts.Read(seed, bytes);
            var meter = new FrameMeter();
            var recording = prefix == null ? null : new VoyageFrames(window);
            var runtime = PlaySession.Runtime;
            var clients = new RoomClient[2];
            var views = new SessionViews[2];
            string folder = Path.Combine(Path.GetDirectoryName(chart), "..", "crew");
            using var store = new FileRoomStore(folder);
            store.PublishChart(bytes);
            VoyageGame Mount(byte[] saved) => new VoyageGame(pair, digest, saved, runtime.Contacts, shared: true);
            VoyageGame mirror = null;
            RoomAuthority room = null;
            bool leaving = false;
            int restarts = 0, reconnects = 0, secured = 0, trades = 0;
            int opening = 0;

            void Verify(ulong id, byte[] data) => Require(id == seed && data.AsSpan().SequenceEqual(bytes),
                "reopened a different chart");
            void Start() => room = RoomAuthority.Open(store, seed, null, Verify,
                (_, saved) => mirror = Mount(saved), contentId: runtime.Content, build: runtime.Build);
            void Stop()
            {
                foreach (var client in clients) client?.Dispose();
                try { room?.Dispose(); }
                finally { mirror?.Dispose(); }
            }
            void Join(int seat)
            {
                var screen = views[seat] = new SessionViews { Charts = pair };
                var guest = new RoomGuest(Verify, screen.Read, profile: "crew" + seat,
                    loadTicket: key => Tickets.Load(folder, key),
                    saveTicket: (key, data) => Tickets.Save(folder, key, data),
                    contentId: runtime.Content, verifyAuthority: runtime.VerifyAuthority);
                var client = clients[seat] = RoomClient.ConnectLocal(room, guest);
                Require(client.Seat == seat, "reconnected to a different seat");
                screen.Publish(screen.Take(client));
            }

            void Observe(JourneyOperation operation, int seat, ReadOnlySpan<Command> commands, Expedition game,
                         VillageLife life, string stage)
            {
                PlaySnapshot view;
                switch (operation)
                {
                    case JourneyOperation.Join:
                        if (views[seat] != null) reconnects++;
                        Join(seat);
                        view = views[seat].Current;
                        break;
                    case JourneyOperation.Leave:
                        // The authority releases the passenger before its next tick.
                        clients[seat].Dispose();
                        clients[seat] = null;
                        leaving = true;
                        return;
                    case JourneyOperation.Step:
                        // Queue the other seat first. ExchangeLocal owns the only
                        // Advance and both replies must see that same operation.
                        var second = commands[1].Sequence == 0 ? null : clients[1].ExchangeAsync(commands[1]);
                        var frame = clients[0].ExchangeLocal(commands[0]);
                        if (second != null)
                        {
                            var reply = second.GetAwaiter().GetResult();
                            Require(reply.Bytes.AsSpan().SequenceEqual(frame.Bytes), "different public views");
                            views[1].Publish(views[1].Take(clients[1]));
                        }
                        leaving = false;
                        meter.Record(frame);
                        views[0].Publish(views[0].Take(clients[0]));
                        view = views[0].Current;
                        recording?.Observe(frame, meter, view.Crew[0].Moving);
                        secured += view.Contacts.Count(e => e.Kind == ContactKind.Secure);
                        trades += view.Contacts.Count(e => e.Kind == ContactKind.Trade);
                        break;
                    case JourneyOperation.Reload:
                        byte[] saved = game.Checkpoint();
                        if (!leaving)
                            Require(saved.AsSpan().SequenceEqual(mirror.Checkpoint()), "authority checkpoint disagreement");
                        // A motion checkpoint preserves the crew. A room shutdown
                        // also drops held loads, so restart the room at the ship.
                        using (var restored = Mount(saved))
                        {
                            Require(saved.AsSpan().SequenceEqual(restored.Checkpoint()), "checkpoint changed on load");
                            view = SnapshotCodec.Read(new RoomFrame(restored.Tick, restored.Player(0).Ack,
                                restored.Run, restored.Snapshot()), pair, new PlayOffer[Rules.Crew][]);
                        }
                        if (stage == "Transfer" || game.Run == 1 && game.Won && game[1].Online)
                        {
                            Stop();
                            if (game.Run == 0) RecoverDeparture(folder, store.ReadCheckpoint(), bytes, seed, runtime);
                            Start();
                            Join(0);
                            Join(1);
                            view = views[1].Current;
                            restarts++;
                        }
                        break;
                    default: throw new InvalidDataException("Unknown journey operation.");
                }
                var state = game.Snapshot();
                if (state.Lid > 0 && state.Lid < Harbor.Open)
                {
                    if (operation == JourneyOperation.Step) opening++;
                    Require(view.Cargo.Visible && view.Cargo.At.Equals(state.Cargo.Position) &&
                        view.Cargo.Bottom == state.Cargo.Y && view.Grip == Grip.Free && !game.Found &&
                        life.Village.Claimant == -1 && game.Hint(0).Action != UseAction.Lift &&
                        !view.Offers.Any(x => x.Kind == OfferKind.Lift || x.Kind == OfferKind.Reclaim),
                        "moving coffer hid its contents or offered a premature pickup");
                }
                foreach (ref readonly var resident in life.Village.Residents)
                {
                    var actor = view.Actors[resident.Id];
                    var who = resident.Identity;
                    var appearance = actor.Appearance.Value;
                    Require(actor.Id == resident.Id && appearance.Face == who.Face && appearance.People == who.People &&
                        appearance.Age == who.Age && appearance.Height == who.Height &&
                        appearance.Complexion == who.Complexion && appearance.Occupation == resident.Occupation,
                        "changed resident identity");
                    // Even a distant sample changes immediately when a
                    // resident sits on a mat, gets up or falls asleep.
                    Require(actor.Pose == (byte)resident.Posture,
                        $"remote posture for {resident.Id} at {view.Tick}");
                    // A fresh decode after a reload has no interpolation history.
                    // Every distant coordinate must still lie in its rounding cell.
                    if (operation == JourneyOperation.Reload)
                    {
                        const float half = 1f / 1024;
                        Require(MathF.Abs(actor.Body.At.X - resident.Position.X) <= half &&
                            MathF.Abs(actor.Body.At.Z - resident.Position.Z) <= half &&
                            MathF.Abs(actor.Body.Bottom - resident.Y) <= half &&
                            MathF.Abs(actor.Body.Yaw - resident.Yaw) <= 1f / 8192 &&
                            MathF.Abs(actor.Climb - resident.Motion.RiseSpeed) <= half,
                            "remote resident sample exceeded its precision bound");
                    }
                    for (int i = 0; i < 2; i++)
                        if (game[i].Online && game[i].Position.Distance(resident.Position) < ActorSamples.Range)
                            Require(actor.Body.At.Equals(resident.Position) && actor.Body.Bottom == resident.Y &&
                                actor.Body.Yaw == resident.Yaw && actor.Velocity.Equals(resident.Velocity) &&
                                actor.Slope == resident.Slope && actor.Phase == resident.Phase &&
                                MathF.Abs(actor.Climb - resident.Motion.RiseSpeed) <= 1f / 8192,
                                "delayed an interactive resident or lost walking precision");
                }
                int firstBird = life.Village.Residents.Length + life.Village.Sheep.Length;
                foreach (ref readonly var bird in life.Village.Birds)
                {
                    var actor = view.Actors[firstBird + bird.Id];
                    Require(actor.Kind == ActorKind.Bird && actor.Singing == bird.Singing &&
                        actor.Airborne == bird.Airborne && actor.Feeding == bird.Feeding &&
                        MathF.Abs(actor.Phase - bird.Phase) <= 1f / 8192,
                        "stale flight phase or call");
                }
                if (view.Tick != game.Tick || view.Run != game.Run || view.Won != game.Won ||
                    !ReferenceEquals(view.Island, pair.Island(game.Run)) || view.EarlierVoyages.Count != game.Run ||
                    view.Run == 1 && view.EarlierVoyages[0] != seed || view.Grip != game.Grip ||
                    view.Holder != state.Carrier || view.BarrelHolder != state.Holder || view.Cargo.Visible != (game.Lid > 0) ||
                    view.Fruit.Visible != state.Fruit.HasValue || view.Fruit.Bottom != game.FruitBottom ||
                    state.Fruit is Point apple && !view.Fruit.At.Equals(apple) ||
                    view.HunterHealth != state.HunterHealth || view.HunterStun != state.HunterStun ||
                    view.ReachingSeat != state.ReachingSeat || view.ReachTicks != state.ReachTicks ||
                    view.Cargo.Visible && (!view.Cargo.At.Equals(state.Cargo.Position) || view.Cargo.Bottom != state.Cargo.Y) ||
                    view.Gate != state.Lock.Lift || view.Sluice != state.Sluice.Lift ||
                    view.Shortcut != state.Shortcut.Lift || view.Entrance != state.Entrance.Lift ||
                    view.Clock != game.Clock || !view.Wind.Equals(life.Village.Weather.WindVelocity) ||
                    view.Rain != state.Weather.Rain || !view.Crew[0].Equals(game[0]) || !view.Crew[1].Equals(game[1]))
                    throw new InvalidDataException($"Authority disagreed at {stage}, tick {game.Tick}.");
            }
            try
            {
                Start();
                var legs = JourneyDriver.Run(Surveyor.Read(bytes, seed), runtime.Contacts, Observe);
                Require(legs.Length == 2 && mirror.Run == 1 && mirror.Won, "missing return");
                Require(opening > 2, "no moving coffer frames");
                Require(restarts == 3 && reconnects >= 4 && secured == 2 && trades == 3,
                        "missing reconnect or repeated contact");
                Console.WriteLine($"{restarts} room restarts and {reconnects} passenger returns, " +
                                  $"{trades} purchases and {secured} cradle contacts.");
                meter.Report("Two-island voyage");
                Require(meter.Recoveries == 2, "missing baseline recovery across transfer");
                recording?.Save(prefix);
                foreach (var leg in legs)
                    Console.WriteLine($"Bridge island {leg.Seed}, bank {leg.BankTick}, end {leg.EndTick}, " +
                                      $"{leg.Reloads} reloads.");
                Require(meter.WithinBudget, "voyage exceeded 16 KiB per second");
            }
            finally { Stop(); }
        }
    }
}
