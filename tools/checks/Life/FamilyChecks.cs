using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // life --families SEED [SEED...], or with a saved pair as PATH:SEED.
        // --moments adds who is doing what and where, 48 times a day, and the busiest corners
        // to point a camera at (--moments=X,Z only looks within 12 m of there), --second leaves out the first landfall.
        static void FamilyDays(string[] args)
        {
            string ask = Array.Find(args, a => a.StartsWith("--moments"));
            bool moments = ask != null, second = Array.IndexOf(args, "--second") >= 0;
            string[] where = ask != null && ask.Contains('=') ? ask.Substring(10).Split(',') : null;
            Point? there = where == null ? (Point?)null : new Point(float.Parse(where[0], CultureInfo.InvariantCulture), float.Parse(where[1], CultureInfo.InvariantCulture));
            foreach (string arg in args)
            {
                if (arg.StartsWith("--")) continue;
                int cut = arg.LastIndexOf(':');
                ulong seed = Rules.ParseSeed(arg.Substring(cut + 1));
                var pair = cut < 0 ? Surveyor.Create(seed, null, CancellationToken.None) : Surveyor.Read(File.ReadAllBytes(arg.Substring(0, cut)), seed);
                if (!second) WatchFamilies(pair.First, moments, there);
                WatchFamilies(pair.Second, moments, there);
            }
        }

        // A whole day of a village with everybody the chart counts.
        static void WatchFamilies(IIsland map, bool moments = false, Point? there = null)
        {
            var town = (ISettlement)map;
            var alone = new Village(map);
            var clock = Stopwatch.StartNew();
            var village = new Village(map, families: true);
            double founding = clock.Elapsed.TotalMilliseconds;
            WalkRoundTrees(map);
            var woods = Woods.For(map);
            var relief = IslandRelief.For(map);
            Planted(map, village);
            int heads = alone.Residents.Length, count = village.Residents.Length, mouths = map.Port.Abandoned ? 0 : town.Homes.Sum(h => h.Residents);
            Require(count <= Math.Min(64, mouths) && village.Households == heads, "more people than the chart feeds");
            for (int i = 0; i < heads; i++)
                Require(village.Residents[i].Equals(alone.Residents[i]), "a family changed its householder");
            Require(village.Attendant == alone.Attendant && village.Farmer == alone.Farmer && village.Stock == alone.Stock, "a family changed the town");
            for (int i = heads; i < count; i++)
            {
                var r = village.Residents[i];
                var home = town.Homes.First(h => h.Plot == r.Home.Plot);
                Require(r.Id == i && r.InBed && r.Role == MarketRole.None && r.Occupation == home.Work && r.Home.Door.Equals(home.Door) &&
                        r.Identity.Age is >= 6 and <= 81 && r.Identity.Height is >= .98f and < 2, "somebody without a bed");
                Point head = Point.Forward(r.Yaw);
                float x = MathF.Abs(head.X) > .5f ? Interior.MatLength : Interior.MatWidth;
                float z = MathF.Abs(head.Z) > .5f ? Interior.MatLength : Interior.MatWidth;
                var room = new Interior(home, r.Home.Walls);
                foreach (var piece in room.PublicFittings())
                {
                    var box = piece.On(room.Floor);
                    Require(MathF.Abs(r.Position.X - box.Center.X) >= x * .5f + box.Half.X ||
                            MathF.Abs(r.Position.Z - box.Center.Z) >= z * .5f + box.Half.Z,
                            $"Family mat {i} under a public fitting at {box.Center}");
                }
                for (int j = 0; j < i; j++)
                {
                    var other = village.Residents[j];
                    Require(r.Identity.Face != other.Identity.Face && r.Identity.People == other.Identity.People &&
                            r.Position.Distance(other.Position) > .64f, $"{i} lies on {j}");
                }
            }
            foreach (var h in village.Haunts)
                foreach (var home in town.Homes)
                    Require(h.At.Distance(home.Approach) > 1, "somebody sits in a doorway");

            var partners = Conversations(town, village, woods);
            int talking = 0;
            bool answered = false;
            var crew = new Sailor[Rules.Crew];
            Village replay = null, doorway = null;
            int first = -1, second = -1, meeting = 0;
            var spent = new int[count, 16];
            var out_ = new bool[count];
            var abed = new int[count];
            int stalled = 0, worst = 0, together = 0, atDusk = 0;
            float closest = 9;
            // Two who walk side by side each have legs of their own.
            var step = new int[count, count]; int abreast = 0, instep = 0, marched = 0; string marchers = "nobody";
            double ordinary = 0, whole = 0;
            var busy = new List<(int Score, float Day, Point At, string Who)>();
            var before = village.Residents.ToArray();
            void Tick(Village v, ulong tick, int at) => v.Step(tick, at, crew);
            for (int t = 1; t <= Rules.Day - 1; t++)
            {
                int at = t % Rules.Day;
                clock.Restart(); Tick(alone, (ulong)t, at); ordinary += clock.Elapsed.TotalMilliseconds;
                clock.Restart(); Tick(village, (ulong)t, at);
                double took = clock.Elapsed.TotalMilliseconds; whole += took;
                if (replay != null) Tick(replay, (ulong)t, at);
                if (!answered && partners.Count != 0) answered = StreetCall(map, village, partners);
                var now = village.Residents;
                if (doorway != null)
                {
                    Tick(doorway, (ulong)t, at);
                    SameLifeEvents(village, doorway);
                    ref readonly var a = ref now[first];
                    ref readonly var b = ref now[second];
                    Require(a.Position.Distance(before[first].Position) < .1f &&
                            b.Position.Distance(before[second].Position) < .1f &&
                            a.Position.Distance(b.Position) > .5f, $"a jump or overlap leaving {a.Home.Plot}, tick {t}");
                    if (!a.Home.Inside(a.Position) && !b.Home.Inside(b.Position))
                    {
                        Require(doorway.Save().AsSpan().SequenceEqual(village.Save()), "a shared turn diverges on reload");
                        Console.WriteLine($"Shared turn on {map.Seed}, {first} and {second} through after {t - meeting} ticks");
                        doorway = null;
                    }
                }
                // A longer planning edge can finish on top of a log while
                // the first step of the actual walk still meets its side.
                for (int i = 0; i < count; i++)
                {
                    ref readonly var prior = ref before[i];
                    ref readonly var next = ref now[i];
                    if (!next.Position.Equals(prior.Position) &&
                        relief.TimberBlocks(prior.Position, prior.Y + .22f, next.Position, next.Y + .22f,
                                            prior.LoadKg > 0 ? .315f : .265f, 1.54f))
                        throw new InvalidDataException($"{i} crosses a fallen trunk at {next.Position}, tick {t}");
                }
                int out1 = 0;
                for (int i = heads; i < count; i++)
                {
                    ref readonly var r = ref now[i];
                    Require(r.Position.Distance(before[i].Position) < .1f && MathF.Abs(r.Y - before[i].Y) < .3f, $"{i} jumps at {t}");
                    Require(r.Position.Equals(before[i].Position) || !woods.Meets(before[i].Position, r.Position, .245f, out int tree),
                            $"{i} walks through a tree at {r.Position}, tick {t}");
                    spent[i, (int)r.Job]++;
                    if (r.Job == Job.Greet && partners.TryGetValue(r.Destination, out var partner) &&
                        r.Position.Distance(r.Destination) < .08f && r.Gaze.Distance(partner) < .2f)
                    {
                        for (int j = heads; j < i; j++)
                            if (now[j].Job == Job.Greet && now[j].Destination.Equals(partner) &&
                                now[j].Position.Distance(partner) < .08f) talking++;
                    }
                    if (!r.Home.Inside(r.Position)) { out_[i] = true; if (!r.Moving) out1++; }
                    if (r.InBed) { if (abed[i] == 0 && t > Rules.Dusk / 2) abed[i] = t; }
                    else abed[i] = 0;
                    if (t < Rules.Dusk) stalled += r.DelayedTicks - before[i].DelayedTicks;
                    worst = Math.Max(worst, r.DelayedTicks);
                    if (t % 5 != 0) continue;
                    for (int j = 0; j < i; j++)
                        if (MathF.Abs(now[j].Y - r.Y) < 1.5f) closest = MathF.Min(closest, now[j].Position.Distance(r.Position));
                }
                for (int i = 0; i < count; i++)
                    for (int j = 0; j < i; j++)
                    {
                        ref readonly var a = ref now[i]; ref readonly var b = ref now[j];
                        // Fork at the first actual delay on a shared route out.
                        // No resident, clock time or arrangement of beds is prescribed.
                        if (first < 0 && a.Errand == Errand.Leave && b.Errand == Errand.Leave &&
                            a.Home.Plot == b.Home.Plot && a.Home.Turn.Equals(b.Home.Turn) &&
                            a.Home.Inside(a.Position) && b.Home.Inside(b.Position) &&
                            (a.DelayedTicks > before[i].DelayedTicks || b.DelayedTicks > before[j].DelayedTicks))
                        {
                            first = i; second = j; meeting = t;
                            doorway = Planted(map, Reload(map, village));
                        }
                        bool pair = a.Speed > .5f && b.Speed > .5f && a.Position.Distance(b.Position) < 2.2f && a.Velocity.Unit.Dot(b.Velocity.Unit) > .9f;
                        bool same = pair && MathF.Abs(MathF.IEEERemainder(a.Phase - b.Phase, 1)) < .08f;
                        if (pair) abreast++;
                        if (same) instep++;
                        step[i, j] = same ? step[i, j] + 1 : 0;
                        if (step[i, j] > marched) { marched = step[i, j]; marchers = FormattableString.Invariant($"{j} and {i} at {t / (float)Rules.Day:F4}, {a.Position.X:F0},{a.Position.Z:F0}"); }
                    }
                together = Math.Max(together, out1);
                if (t == Rules.Dusk) atDusk = out1;
                if (moments && t % (Rules.Day / 48) == 0)
                    Console.WriteLine(FormattableString.Invariant($"{t / (float)Rules.Day:F3} ") + string.Join("  ", now.ToArray().Where(r => r.Job is not (Job.Sleep or Job.Walk) && !r.Home.Inside(r.Position))
                        .Select(r => FormattableString.Invariant($"{r.Id}/{r.Identity.Age} {r.Job} {r.Position.X:F0},{r.Position.Z:F0}"))));
                if (moments && t % (4 * Rules.Hz) == 0)
                    foreach (var middle in now)
                    {
                        if (middle.Home.Inside(middle.Position) || there is Point spot && middle.Position.Distance(spot) > 12) continue;
                        var near = now.ToArray().Where(r => !r.Home.Inside(r.Position) && r.Position.Distance(middle.Position) < 9)
                            .Select(r => (Who: r, Does: r.Identity.Age < 14 && r.Position.Distance(before[r.Id].Position) * Rules.Hz > 1.3f ? "Run" : r.LoadKg > 0 && r.Job == Job.Walk ? "Carry" : r.Job.ToString())).ToArray();
                        int score = near.Where(n => n.Does is not ("Rest" or "Walk")).Select(n => n.Does).Distinct().Count() * 4 + near.Length;
                        float day = t / (float)Rules.Day;
                        int same = busy.FindIndex(b => MathF.Abs(b.Day - day) < .03f && b.At.Distance(middle.Position) < 15);
                        if (same >= 0 && busy[same].Score >= score) continue;
                        if (same >= 0) busy.RemoveAt(same);
                        busy.Add((score, day, middle.Position, string.Join("  ", near.Select(n => FormattableString.Invariant($"{n.Who.Id}/{n.Who.Identity.Age} {n.Does} {n.Who.Position.X:F0},{n.Who.Position.Z:F0}")))));
                    }
                now.CopyTo(before);
                if (t == Rules.Dusk / 2) replay = Planted(map, Village.Restore(map, village.Save()));
            }
            foreach (var b in busy.OrderByDescending(b => b.Score).Take(10))
                Console.WriteLine(FormattableString.Invariant($"busy {b.Day:F4} at {b.At.X:F0},{b.At.Z:F0}, {b.Score}: {b.Who}"));
            Console.WriteLine(FormattableString.Invariant($"Side by side {abreast / (float)Rules.Hz:F0} s, in step {100f * instep / Math.Max(1, abreast):F0}% of it, longest {marched / (float)Rules.Hz:F1} s: {marchers}"));
            Require(instep < abreast * .25f || abreast < 20 * Rules.Hz, "neighbours march in step");
            Require(replay.Save().AsSpan().SequenceEqual(village.Save()), "a household forgets its afternoon on reload");
            Require(closest > .5f, $"two people stand in each other, {closest:F2} m");
            if (talking > 60 * Rules.Hz && !answered)
                Console.WriteLine($"No audible return from an open stance on {map.Seed}");
            Console.WriteLine($"Conversations on {map.Seed}: {partners.Count / 2} places, " +
                              $"{talking / (float)Rules.Hz:F1} s talking face to face");
            int early = Enumerable.Range(heads, count - heads).Count(i => !out_[i]);
            int late = Enumerable.Range(heads, count - heads).Count(i => abed[i] == 0);
            int home0 = count == heads ? 0 : Enumerable.Range(heads, count - heads).Max(i => abed[i]);
            string Share(Job job) => $"{job.ToString().ToLowerInvariant()} {Enumerable.Range(heads, count - heads).Sum(i => spent[i, (int)job]) / Rules.Hz / Math.Max(1, count - heads)}";
            Console.WriteLine($"Families of {map.Seed}: {heads} households, {count} people of {mouths}, {village.Residents.ToArray().Count(r => r.Identity.Age < 16)} children, " +
                $"{village.Haunts.Count} haunts ({string.Join(", ", village.Haunts.GroupBy(h => h.Kind).Select(g => $"{g.Count()} {g.Key}"))}). Seconds a day each: " +
                string.Join(", ", new[] { Job.Mend, Job.Sweep, Job.Sit, Job.Drink, Job.Angle, Job.Greet, Job.Tend, Job.Walk, Job.Rest, Job.Startled }.Select(Share)) +
                $". Up to {together} about at once, {atDusk} at dusk, {early} stayed in, {late} never came home, last abed {(home0 - Rules.Dusk) / Rules.Hz} s after dusk. " +
                $"Closest {closest:F2} m, waits {stalled / Rules.Hz} s in all, at most {worst / Rules.Hz} s. Founded in {founding:F0} ms, " +
                $"{whole / Rules.Day * 1000:F0} us a tick for {ordinary / Rules.Day * 1000:F0} alone, save {village.Save().Length} bytes");
            for (int i = heads; i < count; i++)
                if (!out_[i] || abed[i] == 0)
                {
                    var r = village.Residents[i];
                    Console.WriteLine($"  {i} of {town.Homes.First(h => h.Plot == r.Home.Plot).Work} house {r.Home.Plot} age {r.Identity.Age} bed {(r.Home.Bed - r.Home.Door).Dot(r.Home.Outward.Right):F2},{r.Home.Depth(r.Home.Bed):F2} turn " +
                        $"{(r.Home.Turn - r.Home.Door).Dot(r.Home.Outward.Right):F2},{r.Home.Depth(r.Home.Turn):F2} now {(r.Position - r.Home.Door).Dot(r.Home.Outward.Right):F2},{r.Home.Depth(r.Position):F2} {r.Errand} {r.Job} waits {r.DelayedTicks / Rules.Hz} s to {(r.Destination - r.Home.Door).Dot(r.Home.Outward.Right):F2},{r.Home.Depth(r.Destination):F2}, near " +
                        string.Join(" ", village.Residents.ToArray().Where(o => o.Id != i && o.Position.Distance(r.Position) < 1.5f).Select(o => $"{o.Id} {o.Errand} {(o.Position - r.Home.Door).Dot(r.Home.Outward.Right):F2},{r.Home.Depth(o.Position):F2}")) + " " +
                        $"householder abed {(alone.Residents.ToArray().First(o => o.Home.Plot == r.Home.Plot).Home.Bed - r.Home.Door).Dot(r.Home.Outward.Right):F2}");
                }
            Require(doorway == null, $"housemates {first} and {second} still inside after meeting at {meeting}");
            Require(late == 0 && early == 0, "a household does not sleep at home or never leaves it");
        }
    }
}
