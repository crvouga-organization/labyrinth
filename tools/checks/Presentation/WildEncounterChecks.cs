using System;
using System.IO;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckRouteSteps(WildlifeRoutes direct)
        {
            var island = new TrailIsland(GuideForm(Creature.Deer), population: 23);
            using (var stop = new CancellationTokenSource())
            using (var fit = WildlifeRoutes.Steps(island, stop.Token).GetEnumerator())
            {
                Require(fit.MoveNext(), "no pause in a fresh fit");
                stop.Cancel();
                bool refused = false;
                try { fit.MoveNext(); }
                catch (OperationCanceledException) { refused = true; }
                Require(refused, "resumed a cancelled fit");
            }
            int steps = 0;
            foreach (var _ in WildlifeRoutes.Steps(island)) ++steps;
            Require(steps > 0, "a partial fit was published");
            foreach (var _ in WildlifeRoutes.Steps(island)) Require(false, "rebuilt a finished fit");
            var staged = WildlifeRoutes.For(island);
            Require(staged.Ranges.Count == direct.Ranges.Count, "lost a colony between steps");
            for (int i = 0; i < staged.Ranges.Count; i++)
            {
                var a = staged.Ranges[i]; var b = direct.Ranges[i];
                Require(a.Slots == b.Slots, "lost a visitor between steps");
                for (int t = 0; t < Rules.Day; t += 37)
                for (int j = 0; j < a.Slots; j++)
                {
                    bool seen = a.ObserveSlot(t, j, out int visitor, out var pose);
                    bool expected = b.ObserveSlot(t, j, out int other, out var prior);
                    Require(seen == expected && (!seen || (visitor == other && pose.Equals(prior))),
                            "staging changed a departure or contact");
                }
            }
            var shared = new TrailIsland(GuideForm(Creature.Deer), population: 23);
            using var paused = WildlifeRoutes.Steps(shared).GetEnumerator();
            Require(paused.MoveNext(), "another island's fit was reused");
            var first = WildlifeRoutes.For(shared);
            Require(!paused.MoveNext() && ReferenceEquals(first, WildlifeRoutes.For(shared)),
                    "a resumed fit replaced an already mounted one");
        }

        // A passage record only changes pace on an unchanged fitted lane.
        // Prove that it leaves the stock pose alone when absent, that one
        // delay is the same lane at an earlier clock and that a damaged
        // record is refused before any animal moves.
        static void CheckWildEncounters()
        {
            Point offset = new Point(0, 3);
            Require(Expedition.Approaching(offset, new Point(0, -3), 1) &&
                    !Expedition.Approaching(offset, new Point(3, 0), 1) &&
                    !Expedition.Approaching(offset, new Point(0, 3), 1) &&
                    !Expedition.Approaching(offset, new Point(0, -1), 1) &&
                    !Expedition.Approaching(offset, default, 1), "approach direction and time to contact");
            (int start, int duration) FirstDrink(byte shade)
            {
                var site = new TrailIsland(GuideForm(Creature.Deer), population: 1, shade: shade);
                var lane = WildlifeRoutes.For(site).Ranges[0];
                int start = -1;
                // Dawn at clock zero falls inside the deer's waking
                // interval. Start in the previous night before it wakes.
                for (int t = (Rules.Night + Rules.Day) / 2; t < Rules.Day; t++)
                {
                    if (lane.ObserveSlot(t, 0, out _, out var pose) && pose.Action == WildAction.Drink)
                    {
                        if (start < 0) start = t;
                    }
                    else if (start >= 0) return (start, t - start);
                }
                throw new InvalidDataException("No drink on the open bank");
            }
            var sunny = FirstDrink(0);
            var shaded = FirstDrink(255);
            Require(sunny.start == shaded.start && sunny.duration > shaded.duration,
                    $"Drinking timing in sun {sunny} and shade {shaded}");
            Console.WriteLine($"First drink at tick {sunny.start}, open {sunny.duration} ticks, shaded {shaded.duration}");
            var island = new TrailIsland(GuideForm(Creature.Deer), population: 23);
            var routes = WildlifeRoutes.For(island);
            CheckRouteSteps(routes);
            Require(ReferenceEquals(routes, WildlifeRoutes.For(island)), "a second fit of one island object");
            Require(!ReferenceEquals(routes, WildlifeRoutes.For(new TrailIsland(GuideForm(Creature.Deer), population: 23))),
                    "equal seeds shared a mounted fit");
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                var other = new TrailIsland(GuideForm(Creature.Deer), population: 23);
                bool refused = false;
                try { WildlifeRoutes.For(other, cancelled.Token); }
                catch (OperationCanceledException) { refused = true; }
                Require(refused && ReferenceEquals(WildlifeRoutes.For(other), WildlifeRoutes.For(other)),
                        "a cancelled fit left a mount behind");
            }

            WildRange range = null;
            foreach (var r in routes.Ranges)
                if (r.Walking) { range = r; break; }
            Require(range != null && range.Slots > 1, "no walking range to follow");

            // A day clock shifted by a late arrival wraps both ways.
            Require(WildEncounter.Clock(40, 64 * 30) == 10 && WildEncounter.Clock(5, 64 * 12) == 5 - 12 + Rules.Day &&
                    WildEncounter.Clock(Rules.Day - 1, -64 * 3) == 2, "delayed day clock");

            var none = new WildPassage(Array.Empty<WildEncounter>(), Array.Empty<WildEncounter>(), 1);
            int slot = 0, delay = 64 * 45;
            var records = new[] { new WildEncounter(range.Index, slot, delay, rate: 48, turn: -9, lift: 14, hold: 3) };
            var current = new WildPassage(Array.Empty<WildEncounter>(), records, 1);
            var previous = new WildPassage(records, records, 0);
            int shown = 0;
            for (int tick = 0; tick < Rules.Day; tick += 7)
                for (int i = 0; i < range.Slots; ++i)
                {
                    bool stock = range.ObserveSlot(tick, i, out int member, out var pose);
                    Require(none.Observe(range, i, tick, out int m0, out var p0) == stock && m0 == member &&
                            (!stock || p0.Equals(pose)), "an absent record changed a pose");
                    if (i != slot) continue;
                    bool late = range.ObserveSlot(WildEncounter.Clock(tick, records[0].Delay), i, out int old, out var lane);
                    bool got = current.Observe(range, i, tick, out int m1, out var p1);
                    Require(got == late && m1 == old && (!late || p1.Equals(records[0].Adjust(lane))),
                            "a delayed animal left its lane");
                    if (late)
                    {
                        ++shown;
                        Require(p1.At.Equals(lane.At) && p1.Travel == lane.Travel && p1.Action == lane.Action &&
                                p1.Speed <= lane.Speed + 1e-6f && Math.Abs(p1.Alert - 14 / 31f) < 1e-6f,
                                "a record moved the animal sideways");
                    }
                    // The previous view of the same record yields the same pose at alpha 0.
                    bool back = previous.Observe(range, i, tick, out int m2, out var p2);
                    Require(back == late && m2 == old && (!back || p2.Equals(p1)), "record interpolation start");
                }
            Require(shown > 0, "the delayed animal never showed");

            // Records come and go in key order and only for walking ranges.
            using var buffer = new MemoryStream();
            using (var write = new BinaryWriter(buffer, System.Text.Encoding.UTF8, true))
                WildRecords.Write(write, records);
            byte[] bytes = buffer.ToArray();
            Require(bytes.Length == 2 + 12 * records.Length, "record size");
            WildEncounter[] Read(byte[] data)
            {
                using var read = new BinaryReader(new MemoryStream(data));
                return WildRecords.Read(read, island);
            }
            var round = Read(bytes);
            Require(round.Length == 1 && round[0].Key == records[0].Key && round[0].Delay == delay &&
                    round[0].Rate == 48 && round[0].Turn == -9 && round[0].Lift == 14 && round[0].Hold == 3,
                    "record round trip");
            byte[] Edit(Action<byte[]> change)
            {
                var copy = (byte[])bytes.Clone();
                change(copy);
                return copy;
            }
            Reject(() => Read(Edit(b => b[0] = 3)), "unknown record version");
            Reject(() => Read(Edit(b => b[1] = 0)), "empty record");
            Reject(() => Read(Edit(b => b[1] = 97)), "record over its limit");
            Reject(() => Read(Edit(b => b[1] = 2)), "short record");
            Reject(() => Read(bytes.AsSpan(0, bytes.Length - 1).ToArray()), "truncated record");
            Reject(() => Read(Edit(b => { b[2] = 0xff; b[3] = 0x7f; })), "range outside the island");
            Reject(() => Read(Edit(b => { b[4] = 0xff; b[5] = 0x7f; })), "slot outside its range");
            Reject(() => Read(Edit(b => BitConverter.GetBytes(Rules.Day * WildEncounter.Unit).CopyTo(b, 6))), "delay of a whole day");
            Reject(() => Read(Edit(b => b[10] = 100)), "rate beyond the fast pace");
            Reject(() => Read(Edit(b => b[10] = unchecked((byte)-60))), "rate beyond the back pace");
            Reject(() => Read(Edit(b => b[12] = 32)), "alert above its range");
            Reject(() => Read(Edit(b => b[13] = 25)), "memory above its limit");
            Reject(() => Write(new[] { new WildEncounter(range.Index, 0) }), "quiet record");
            Reject(() => Write(new[] { records[0], records[0] }), "repeated key");
            Reject(() => Write(new[] { new WildEncounter(range.Index, 1, delay), records[0] }), "keys out of order");

            // One of them stands beside its lane, so every record says where.
            const int metre = WildEncounter.Metre, patience = WildEncounter.Patience;
            var beside = new WildEncounter(range.Index, 1, x: metre, z: -metre / 2, rise: metre / 4, push: patience, step: WildEncounter.Pace);
            byte[] both = Write(new[] { records[0], beside });
            Require(both.Length == 2 + 20 * 2 && both[0] == 2, "size of a record beside the lane");
            var stood = Read(both);
            Require(stood[0].Key == records[0].Key && !stood[0].Aside && stood[1].Key == beside.Key && stood[1].X == beside.X &&
                    stood[1].Z == beside.Z && stood[1].Rise == beside.Rise && stood[1].Push == patience && stood[1].Step == beside.Step,
                    "a record beside the lane changed on its way");
            range.ObserveSlot(0, 1, out _, out var bed);
            var moved = beside.Place(bed);
            Require(moved.At.Distance(bed.At + beside.Shift) < 1e-4f && MathF.Abs(moved.Y - bed.Y - .25f) < 1e-4f && moved.Effort == 0,
                    "an animal does not stand where its record says");
            WildEncounter Off(int x = 0, int z = 0, int rise = 0, int push = 0, int step = 0) => new WildEncounter(range.Index, 1, 0, x: x, z: z, rise: rise, push: push, step: step);
            Reject(() => Write(new[] { Off(x: 3 * metre, push: patience) }), "an animal too far from its lane");
            Reject(() => Write(new[] { Off(x: metre) }), "an animal that stepped aside for nobody");
            Reject(() => Write(new[] { Off(x: metre, rise: 2 * metre, push: patience) }), "an animal in the air");
            Reject(() => Write(new[] { Off(rise: metre, push: patience) }), "an animal above its lane");
            Reject(() => Write(new[] { Off(x: metre, push: patience, step: 100) }), "an animal that runs aside");
            Reject(() => Write(new[] { Off(push: WildEncounter.Most + 1) }), "more pushing than counts");
            Reject(() => Read(both.AsSpan(0, both.Length - 1).ToArray()), "truncated record beside the lane");

            byte[] Write(WildEncounter[] list)
            {
                using var stream = new MemoryStream();
                using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) WildRecords.Write(w, list);
                return Read(stream.ToArray()).Length == list.Length ? stream.ToArray() : null;
            }

            Console.WriteLine("Wild encounters passed: absent records, delayed lanes, steps aside, clock wrap, mounts and damaged records");
        }
    }
}
