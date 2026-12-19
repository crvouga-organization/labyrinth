using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Session;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class BridgeSuite
    {
        // Keep travel and simulation at the original fixed step. Measure the
        // room codec's actual packet including its header for every frame pair.
        sealed class FrameMeter
        {
            readonly RoomDelta delta;
            readonly int command = RoomWire.Input(default).Length;
            readonly Queue<int> recent = new Queue<int>();
            RoomFrame previous, older, decoded;
            int count, peak, largest, currentWindow, worstWindow;
            bool afterTransfer;
            uint peakRun;
            ulong peakTick;
            internal int Recoveries { get; private set; }
            const int Window = Rules.Hz;
            long full, changed, sent, combined;
            internal int LastLength { get; private set; }
            internal bool NewPeak { get; private set; }
            internal bool WithinBudget => worstWindow <= 16 * 1024;

            internal FrameMeter(RoomDelta encoder = null) => delta = encoder ?? new RoomDelta();

            void CheckRecovery(RoomFrame basis, RoomFrame result)
            {
                byte[] packet = delta.Encode(basis, result);
                var damaged = new RoomFrame(basis.Tick, basis.Ack, basis.Run, (byte[])basis.Bytes.Clone());
                damaged.Bytes[^1] ^= 1;
                Require(!RoomDelta.TryRead(packet, damaged, out _), "accepted a different delta baseline");
                Require(RoomDelta.TryRead(RoomDelta.Full(result), damaged, out var recovered, true) &&
                    recovered.Tick == result.Tick && recovered.Ack == result.Ack && recovered.Run == result.Run &&
                    recovered.Bytes.AsSpan().SequenceEqual(result.Bytes), "full recovery changed the authority view");
                Recoveries++;
            }

            internal RoomFrame Record(RoomFrame frame, bool checkRecovery = false, int? commandBytes = null)
            {
                byte[] raw = frame.Bytes;
                if (count++ > 0)
                {
                    byte[] packet = delta.Encode(previous, frame);
                    LastLength = packet.Length;
                    int exchange = packet.Length + (commandBytes ?? command);
                    recent.Enqueue(exchange);
                    currentWindow += exchange;
                    combined += exchange;
                    if (recent.Count > Window) currentWindow -= recent.Dequeue();
                    NewPeak = currentWindow > worstWindow;
                    if (NewPeak)
                    {
                        worstWindow = currentWindow;
                        peakTick = frame.Tick;
                        peakRun = frame.Run;
                    }
                    if (previous.Run != frame.Run)
                    {
                        CheckRecovery(older, previous);
                        Require(RoomDelta.TryRead(packet, default, out _, true), "transfer depends on prior run");
                        afterTransfer = true;
                    }
                    else if (afterTransfer || checkRecovery)
                    {
                        CheckRecovery(previous, frame);
                        afterTransfer = false;
                    }
                    Require(RoomDelta.TryRead(packet, decoded, out var recovered) &&
                        recovered.Tick == frame.Tick && recovered.Run == frame.Run && recovered.Ack == frame.Ack &&
                        recovered.Bytes.AsSpan().SequenceEqual(raw), "delta changed an authoritative view");
                    decoded = recovered;
                    full += raw.Length;
                    sent += packet.Length;
                    peak = Math.Max(peak, raw.Length);
                    largest = Math.Max(largest, packet.Length);
                    for (int j = 0; j < raw.Length; j++)
                        if (j >= previous.Bytes.Length || previous.Bytes[j] != raw[j]) changed++;
                }
                else decoded = frame;
                older = previous;
                previous = frame;
                return decoded;
            }

            internal void Report(string title)
            {
                int n = count - 1;
                Console.WriteLine($"{title}, {n} frames. Full mean/max {full / n}/{peak} B, " +
                    $"changed offsets {changed / n} B mean, room delta mean/max {sent / n}/{largest} B, " +
                    $"{combined * Rules.Hz / (double)n:F2} B/s combined per client, " +
                    $"peak {worstWindow} B over {Math.Min(Window, n)} ticks ending at {peakRun}/{peakTick}, " +
                    $"{Rules.Hz} Hz before WebSocket framing.");
            }
        }

        // Keep a bounded public trace. Include the busiest walking window
        // and the transfer whether or not it is the most expensive moment.
        sealed class VoyageFrames
        {
            const int Length = 20 * Rules.Hz;
            readonly Queue<(RoomFrame frame, int cost, int walking)> recent = new();
            readonly RoomFrame[] busiest = new RoomFrame[Length], transition = new RoomFrame[Length];
            readonly RoomFrame[] high = new RoomFrame[Length];
            readonly (uint run, ulong tick)? match;
            RoomFrame[] selected;
            internal VoyageFrames((uint run, ulong tick)? match) => this.match = match;
            int cost, walkers, peak, after;
            public void Observe(RoomFrame frame, FrameMeter meter, bool walking)
            {
                int bytes = meter.LastLength;
                recent.Enqueue((frame, bytes, walking ? 1 : 0));
                cost += bytes;
                if (walking) walkers++;
                if (recent.Count > Length)
                {
                    var old = recent.Dequeue();
                    cost -= old.cost;
                    walkers -= old.walking;
                }
                if (recent.Count < Length) return;
                if (meter.NewPeak || high[0].Bytes == null)
                {
                    int i = 0;
                    foreach (var item in recent) high[i++] = item.frame;
                }
                if (match != null && recent.Peek().frame.Run == match.Value.run && recent.Peek().frame.Tick == match.Value.tick)
                    selected = recent.Select(value => value.frame).ToArray();
                if (cost > peak && walkers >= Length / 2 && frame.Run == recent.Peek().frame.Run)
                {
                    int i = 0;
                    foreach (var item in recent) busiest[i++] = item.frame;
                    peak = cost;
                }
                if (frame.Run == 1 && frame.Tick == Length / 2 - 1)
                    foreach (var item in recent) transition[after++] = item.frame;
            }

            public void Save(string prefix)
            {
                Require(peak > 0 && after == Length, "incomplete room trace");
                void Write(string label, RoomFrame[] frames)
                {
                    using var output = new BinaryWriter(File.Open($"{prefix}-{label}.frames", FileMode.CreateNew));
                    foreach (var frame in frames)
                    {
                        output.Write(frame.Bytes.Length);
                        output.Write(frame.Bytes);
                    }
                    Console.WriteLine($"{label} public trace {frames[0].Run}/{frames[0].Tick} to " +
                                      $"{frames[^1].Run}/{frames[^1].Tick}, {frames.Length} steps.");
                }
                Write("walk", busiest);
                Write("peak", high);
                Write("transfer", transition);
                if (match != null)
                {
                    Require(selected != null, "unreached window");
                    Write("matched", selected);
                }
            }
        }

        static void Codec(string chart, ulong seed, string prefix)
        {
            ActorRoster();
            ActorInterpolation();
            ContactDelivery();
            byte[] bytes = RoomFiles.Read(chart, Rules.ChartLimit);
            var pair = RoomCharts.Read(seed, bytes);
            var digest = SHA256.HashData(bytes);
            Require(pair.First.Seed == seed && pair.Second.Seed == Rules.Successor(seed), "landfall order");
            foreach (int seats in new[] { 1, Rules.Crew })
            {
                const int ticks = 3 * Rules.Hz;
                var offers = new PlayOffer[Rules.Crew][];
                using var game = new VoyageGame(pair, digest, null, PlaySession.Runtime.Contacts, shared: true);
                for (int i = 0; i < seats; i++) game.Join(i);
                byte[] previous = game.Snapshot();
                var measurements = new FrameMeter();
                using var stream = prefix == null ? null : new BinaryWriter(
                    File.Open($"{prefix}-{seats}.frames", FileMode.CreateNew, FileAccess.Write));
                void Record(byte[] frame)
                {
                    measurements.Record(new RoomFrame(game.Tick, game.Player(0).Ack, game.Run, frame));
                    stream?.Write(frame.Length);
                    stream?.Write(frame);
                }
                Record(previous);
                PlaySnapshot Read(byte[] raw) => SnapshotCodec.Read(new RoomFrame(game.Tick, game.Player(0).Ack,
                    game.Run, raw), pair, offers);
                var opening = Read(previous);
                Require(ReferenceEquals(opening.Island, pair.First) && opening.Actors.Count >= 2 &&
                    opening.Actors.Any(a => a.Kind == ActorKind.Hunter) &&
                    opening.Actors.All(a => (a.Kind == ActorKind.Resident) == a.Appearance.HasValue),
                    "missing authoritative actors");
                if (seats == 1) ProgressFrames(previous, Read, opening, offers);
                Reject(() => Read(previous[..^1]), "truncated snapshot");
                Reject(() => Read(previous.Append((byte)0).ToArray()), "trailing snapshot bytes");
                byte[] bad = (byte[])previous.Clone();
                bad[0] ^= 1;
                Reject(() => Read(bad), "unknown snapshot revision");
                bad[0] ^= 1; bad[8] ^= 1;
                Reject(() => Read(bad), "envelope tick mismatch");
                long allocated = 0;
                var commands = new Command[seats];
                var costs = new double[ticks];
                for (int n = 1; n <= ticks; n++)
                {
                    for (int i = 0; i < seats; i++)
                        commands[i] = new Command((ulong)n, new Point(0, 0.28f), 0.1f * i + n * 0.01f,
                            action: i == 0 && n == 31 ? Verb.Call : Verb.None);
                    game.Step(commands);
                    long start = Stopwatch.GetTimestamp();
                    long prior = GC.GetAllocatedBytesForCurrentThread();
                    byte[] raw = game.Snapshot();
                    allocated += GC.GetAllocatedBytesForCurrentThread() - prior;
                    costs[n - 1] = 1000.0 * (Stopwatch.GetTimestamp() - start) / Stopwatch.Frequency;
                    Record(raw);
                    var view = Read(raw);
                    Require(view.Tick == (ulong)n && view.Crew[0].Equals(game.Player(0)) &&
                        view.Crew.Count(c => c.Online) == seats && view.Contacts.All(c => c.Tick <= view.Tick),
                        "snapshot disagreement");
                    Require(opening.Crew[0].Ack == 0 && opening.Tick == 0, "mutated earlier snapshot");
                }
                Array.Sort(costs);
                measurements.Report($"Moving deck, {seats} occupied");
                Require(measurements.WithinBudget, "moving deck exceeded 16 KiB per second");
                Console.WriteLine($"Portable encode allocated {allocated / ticks} B/frame, p50/p95/p99 ms " +
                    $"{costs[ticks / 2]:F3}/{costs[ticks * 95 / 100]:F3}/{costs[ticks * 99 / 100]:F3}");
            }
        }

        // Independent LVWB wire examples. Change the guest's copy of a real
        // opening frame without changing the world, the session or the chart.
        static void ProgressFrames(byte[] original, Func<byte[], PlaySnapshot> read, PlaySnapshot opening,
                                   PlayOffer[][] offers)
        {
            const int health = 37, stun = 38;
            const int firstSeat = 119, selected = firstSeat + 36, kit = firstSeat + 43;
            Require(original[3] == 'B' && opening.Fruit.Visible && opening.Fruit.At.Equals(opening.Island.Works.Fruit) &&
                    opening.EarlierVoyages.Count == 0 && opening.Contacts.Count == 0 &&
                    opening.HunterHealth == Rules.HunterHealth && offers.All(a => a.Length == 0),
                    "changed opening snapshot layout");
            var sample = (byte[])original.Clone();
            sample[health] = 1;
            sample[stun] = Rules.HunterStun;
            sample[kit] = (byte)(Gear.Spear | Gear.Wraps);
            sample[kit + 1] = (byte)Commission.Accepted;
            sample[kit + 2] = Rules.MaxCredit;
            sample[kit + 3] = Rules.StrikeDuration;
            var view = read(sample);
            var p = view.Crew[0];
            Require(view.HunterHealth == 1 && view.HunterStun == Rules.HunterStun &&
                    p.Gear == (Gear.Spear | Gear.Wraps) && p.Commission == Commission.Accepted &&
                    p.Credit == Rules.MaxCredit && p.StrikeTicks == Rules.StrikeDuration &&
                    view.Crew[1].Equals(opening.Crew[1]) && view.Actors.SequenceEqual(opening.Actors) &&
                    view.Cargo.Equals(opening.Cargo) && ReferenceEquals(view.Island, opening.Island),
                    "guest progress changed the neighboring seat, actors, cargo or chart");
            void Bad(int at, byte value, string what)
            {
                var bytes = (byte[])sample.Clone();
                bytes[at] = value;
                Reject(() => read(bytes), what);
            }
            const int fruit = firstSeat + Rules.Crew * 47;
            Bad(fruit + 13, 1, "barrel held by absent sailor");
            Bad(fruit + 13, 254, "invalid barrel holder");
            Bad(fruit + 12, 2, "non-boolean apple");
            Bad(fruit + 12, 0, "disappearing apple");
            Bad(firstSeat + 38, 1, "duplicated apple");
            var picked = (byte[])sample.Clone();
            picked.AsSpan(fruit, 13).Clear();
            picked[firstSeat + 38] = 4;
            var carried = read(picked);
            Require(!carried.Fruit.Visible && carried.Crew[0].Items == 4 &&
                    carried.Actors.SequenceEqual(view.Actors), "apple pickup shifted the roster");
            Bad(3, (byte)'A', "obsolete guest format");
            Bad(health, Rules.HunterHealth + 1, "excess hunter health");
            Bad(health, Rules.HunterHealth, "stunned healthy hunter");
            Bad(stun, Rules.HunterStun + 1, "excess stun time");
            Bad(kit, 128, "unknown equipment");
            Bad(kit, (byte)Gear.Wraps, "strike without a spear");
            Bad(kit + 1, 255, "unknown commission");
            Bad(kit + 2, Rules.MaxCredit + 1, "excess credit");
            Bad(kit + 3, Rules.StrikeDuration + 1, "excess strike time");
            sample[stun] = 0;
            Bad(health, 0, "hunter roster after defeat");

            // Empty offers precede the empty contact window. Replace only
            // the first seat's list. The actor roster varies between seeds.
            using var window = new MemoryStream();
            using var writer = new BinaryWriter(window);
            new ContactHistory().Write(writer);
            int at = original.Length - (int)window.Length - Rules.Crew;
            PlayOffer[] Read(byte slot, params byte[] list)
            {
                byte[] bytes = original[..at].Concat(list).Concat(original[(at + 1)..]).ToArray();
                bytes[selected] = slot;
                read(bytes);
                return offers[0];
            }
            foreach (byte slot in new[] { Outfitter.SpearSlot, Outfitter.WrapsSlot })
            {
                byte price = Outfitter.Price(slot, opening.Island.Port.Price);
                var kind = slot == Outfitter.SpearSlot ? OfferKind.BuySpear : OfferKind.BuyWraps;
                foreach (var offer in new[] { kind, OfferKind.Equipped, OfferKind.NeedCredit })
                {
                    var quote = Read(slot, 1, (byte)offer, price).Single();
                    Require(quote.Kind == offer && quote.Price == price && quote.Stock == 0 && quote.Item != null,
                            "wrong equipment quote");
                }
                Reject(() => Read(slot, 1, (byte)kind, 0), "wrong equipment price");
                Reject(() => Read(Outfitter.FoodSlot, 1, (byte)kind, price), "equipment in food slot");
            }
            var talk = Read(Outfitter.TalkSlot, 1, (byte)OfferKind.Talk, 255).Single();
            Require(talk.Target == -1 && talk.Kind == OfferKind.Talk, "lost counter offer");
            int residents = opening.Actors.Count(a => a.Kind == ActorKind.Resident);
            if (residents > 0)
                Require(Read(Outfitter.TalkSlot, 1, (byte)OfferKind.Report, 0).Single().Target == 0,
                        "first resident mistaken for the counter");
            Reject(() => Read(Outfitter.TalkSlot, 1, (byte)OfferKind.Report, (byte)residents), "nonresident report");
            Reject(() => Read(Outfitter.TalkSlot, 1, (byte)OfferKind.Talk, 254), "unknown negative talk target");
            Reject(() => Read(Outfitter.TalkSlot, 2, (byte)OfferKind.Working, (byte)OfferKind.Working), "duplicate offer");
            Reject(() => Read(Outfitter.TalkSlot, 1, 255), "unknown offer");
        }

        static void ActorRoster()
        {
            // Three birds with a gap in their IDs and an exact hunter. Each
            // sample's x coordinate independently identifies its owner.
            using var data = new MemoryStream();
            using var w = new BinaryWriter(data);
            var ids = new byte[] { 128, 129, 131, 193 };
            w.Write((byte)ids.Length);
            w.Write(ids);
            int Sample(int id, byte stamp)
            {
                int offset = (int)data.Position;
                // Hunter at x=0 is valid under either encoding. Only the
                // explicit stamp can reject a delayed sample for it.
                int x = (193 - id) * 1024;
                w.Write(stamp);
                for (int i = 0; i < 18; i++) w.Write(unchecked((ushort)(i == 0 ? x : i == 9 ? x >> 16 : 0)));
                w.Write(0f); w.Write((byte)0); w.Write((byte)0); w.Write(1f);
                return offset;
            }
            // At tick 256 these samples have ages 0, 0, 2 and 1. An early
            // sample stays with its group even across the 255-tick wrap.
            int early = Sample(129, 1);
            int hunter = Sample(193, 255);
            Sample(128, 254);
            Sample(131, 0);
            var raw = data.ToArray();
            IReadOnlyList<ActorPose> Read(byte[] bytes)
            {
                using var r = RoomWire.Reader(bytes);
                return SnapshotCodec.ReadActors(r, new PlaySnapshot { Tick = 256 }, null);
            }
            var actors = Read(raw);
            Require(actors.Select(a => (byte)a.Id).SequenceEqual(ids) && actors.All(a => a.Body.At.X == 193 - a.Id),
                "grouped motion changed roster order or sample owner");
            void Invalid(int offset, byte value, string what)
            {
                byte[] changed = (byte[])raw.Clone();
                changed[offset] = value;
                Reject(() => Read(changed), what);
            }
            Invalid(3, 129, "duplicate bird");
            Invalid(early, 253, "stale grouped sample");
            Invalid(hunter, 1, "delayed hunter");
        }

        static void ActorInterpolation()
        {
            var motion = new ActorMotion();
            static ActorPose Pose(float x, float yaw, float phase) => new ActorPose(1, ActorKind.Sheep,
                new PropPose(new Point(x, 8), 2, yaw), new Point(1, 0), default, phase: phase);
            var start = Pose(0, 3.1f, 0.9f);
            var end = Pose(0.3f, -3.1f, 0.2f);
            motion.Show(start, 1, 253, 0, false);
            var a = motion.Show(end, 1, 256, 0, false);
            var b = motion.Show(end, 1, 257, 1, false);
            var c = motion.Show(end, 1, 258, 2, false);
            Require(MathF.Abs(a.Body.At.X - 0.1f) < 0.0001f && MathF.Abs(b.Body.At.X - 0.2f) < 0.0001f &&
                c.Body.At.Equals(end.Body.At) && a.Body.Yaw > 3.1f && b.Body.Yaw > a.Body.Yaw &&
                MathF.Abs(b.Phase - 0.1f) < 0.0001f, "actor phase wrapped in the wrong direction");
            Require(motion.Show(start, 1, 259, 0, true).Body.At.Equals(start.Body.At) &&
                motion.Show(end, 2, 0, 0, false).Body.At.Equals(end.Body.At), "interpolated an interactive actor or cut");
        }

        static void ContactDelivery()
        {
            // Cross the low tick wrap and the fixed slots with several busy
            // steps, then deliver an entire stream window between two draws.
            var window = new ContactHistory();
            var display = new SessionViews();
            display.Publish(new PlaySnapshot { Tick = 59 });
            var initial = display.Current;
            var expected = new List<PlayContact>();
            using var storage = new MemoryStream();
            using var writer = new BinaryWriter(storage);
            for (ulong tick = 60; tick < 76; tick++)
            {
                window.Expire(tick);
                for (int i = 0; i < 5; i++)
                {
                    var cue = new PlayContact(tick, (tick << 10) + (ulong)i, ContactKind.Foot, i - 1,
                                              new Point(tick, i), 0.2f, 0.36f);
                    expected.Add(cue);
                    window.Add(cue);
                }
                storage.SetLength(0);
                window.Write(writer);
                using var reader = RoomWire.Reader(storage.ToArray());
                var actual = ContactHistory.Read(reader, tick);
                Require(actual.SequenceEqual(expected.Where(x => tick - x.Tick < ContactHistory.Ticks)),
                    "lost or reordered simultaneous contacts");
                display.Publish(new PlaySnapshot { Tick = tick, Contacts = actual });
            }
            Require(display.Current.Contacts.SequenceEqual(expected) && initial.Contacts.Count == 0,
                    "dropped cues between draws or mutated an earlier view");
            display.Publish(new PlaySnapshot { Tick = 76, Contacts = expected });
            Require(display.Current.Contacts.Count == 0, "played a cue twice");
        }
    }
}
