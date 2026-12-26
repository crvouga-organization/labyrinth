using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Checks.Journey;
using Labyrinth.Session;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntBot
    {
        // Somebody stands where a herd draws together. It closes round them,
        // and each animal then waits for the others. Whichever way over open
        // ground they walk from there they get out of it in twenty seconds,
        // or in twenty more by turning elsewhere, as anybody would.
        internal IEnumerable<(string What, bool Good, string Note)> TryHerds(Point? only = null)
        {
            watch = () => game.Mend(0);
            const int gather = 8 * Rules.Hz, patience = 20 * Rules.Hz;
            const float away = 3;
            int rings = 0, walks = 0, slow = 0;
            foreach (var herd in WildlifeRoutes.For(site).Ranges)
            {
                if (!herd.Walking || herd.Species.Length < .7f || herd.Slots < 4) continue;
                bool kept = false;
                foreach (int hour in Gathered(herd).Take(3))
                {
                    int from = (hour - gather + Rules.Day) % Rules.Day;
                    if (!(Middle(herd, hour) is Point at) || only is Point spot && at.Distance(spot) > 1) continue;
                    rings++;
                    void Close()
                    {
                        game.Hour(from);
                        game.Place(0, at, site.Sample(at).Y);
                        for (int i = 0; i < gather; i++) Tick();
                    }
                    Close();
                    int near = Around(herd, hour).Count(p => p.Distance(Here) < 2.4f);
                    for (int k = 0; k < 8; k++)
                    {
                        Point way = Point.Forward(k * MathF.PI / 4);
                        if (k > 0) Close();
                        Point start = Here;
                        if (!game.Free(start, way, away + 1)) continue;
                        float far = 0;
                        int t = 0;
                        var story = new List<string>();
                        // One way until then, or until it has led nowhere for so long.
                        void Try(Point to, float length, int until, int give)
                        {
                            // Whoever slides off along an animal goes on to where they were going. The solver of the checks
                            // stops them dead at a low rock beside the way, so where no animal is what holds them they go
                            // round it, as people do. Never round an animal: that has to make room.
                            Point goal = Here + to * length, mark = Here;
                            int idle = 0, round = 0, tries = 0, since = t;
                            for (; t < until && far < away; t++)
                            {
                                Point on = (goal - Here).Unit, was = Here;
                                if (game.Penned(0, on)) idle = round = 0;
                                Tick(round > 0 ? Point.Forward(on.Yaw + Rounds[tries % Rounds.Length]) : on, goal - Here);
                                if (round > 0) { if (--round == 0) tries++; }
                                else if (Here.Distance(was) > .02f) idle = 0;
                                else if (++idle == 6) { idle = 0; round = 10; }
                                far = MathF.Max(far, Here.Distance(start));
                                if (t % Rules.Hz == 0) story.Add($"  after {t / Rules.Hz} s at {Here}{game.Herded(0, to)}\n      {game.Trace(0, (goal - Here).Unit * 4)}");
                                // Nor does it matter if they leave and come back in the middle of it.
                                if (!kept && game.Encounters.ToArray().Any(e => e.Aside)) { Reload(); kept = true; }
                                if (Here.Distance(mark) > .5f) { mark = Here; since = t; }
                                else if (t - since >= give) { t++; return; }
                            }
                        }
                        Try(way, away + 1, patience, patience);
                        walks++;
                        if (far < away || t > patience / 2) slow++;
                        for (int turn = 0; far < away && t < 2 * patience; turn++)
                            Try(Point.Forward((k + Elsewhere[turn % Elsewhere.Length]) * MathF.PI / 4), 2 * away + 1, 2 * patience, 2 * Rules.Hz);
                        if (far < away) foreach (string line in story) Say(line);
                        yield return ("out of a herd", far >= away,
                            $"{herd.Species.Form} {herd.Index} at {start}, clock {game.Clock}, {near} of them within 2.4 m: {far:F1} m in {t / (float)Rules.Hz:F0} s, first towards {k * 45}");
                    }
                }
                if (only != null) continue;
                // The visitor goes back to the harbour. A townsperson
                // may still be walking through the sleeping place.
                game.Place(0, site.Port.Exit, site.Sample(site.Port.Exit).Y);
                var touched = new int[herd.Slots];
                float room = 4;
                for (int i = 1; i <= patience; ++i)
                {
                    Tick();
                    game.Disturbances(herd.Index, touched, i);
                    room = MathF.Min(room, game.GrazingRoom(herd));
                }
                int[] off = game.Encounters.ToArray()
                    .Where(e => e.Range == herd.Index && (e.Aside || e.Push > 0)).Select(e => (int)e.Slot).ToArray();
                int unprompted = off.Count(slot => touched[slot] == 0);
                int pending = off.Length;
                if (pending != 0 && unprompted == 0)
                {
                    pending = Rejoin(herd, touched, patience, ref room);
                    Say($"{herd.Species.Form} {herd.Index}: after twenty seconds {off.Length} still reacting, {pending} did not settle");
                }
                if (room < 4)
                    yield return ("grazer clearance", room >= -.01f,
                        $"{herd.Species.Form} {herd.Index}: nearest resident {room:F3} m from its body");
                yield return ("back to its lanes", pending == 0,
                    $"{herd.Species.Form} {herd.Index}: {pending} still stand aside, {unprompted} without a fresh disturbance");
            }
            // Sooner or later a herd moves on by itself, and whoever turns often enough gets out of it without any
            // help. So it has to be the rare one who needs that: 1 in 270 at most where they give way, 1 in 20 where they don't.
            if (only == null)
                yield return ("herds give way", slow <= 1 + walks / 50, $"{slow} of {walks} got out of a herd only after ten seconds or by turning");
            Say($"stood in {rings} herds and walked off {walks} times, {slow} of them only after ten seconds or by turning");
        }

        // Retain the ordinary twenty-second reading for every undisturbed
        // animal. Follow an interrupted one from that exact checkpoint on
        // its own clock. This cannot shift the next herd's start.
        int Rejoin(WildRange herd, int[] touched, int patience, ref float room)
        {
            var saved = game.Checkpoint();
            using var after = Expedition.Restore(saved, site, second ? chart.First : chart.Second,
                new SurveyContacts(yielding: true), new VillageLife(), chartDigest: digest);
            if (!saved.SequenceEqual(after.Checkpoint())) throw new InvalidOperationException("a displaced animal changed on reload");
            var command = new Command[1];
            int pending = 0;
            for (int i = patience + 1; i <= 2 * patience; ++i)
            {
                var p = after[0];
                command[0] = new Command(p.Ack + 1, default, p.Yaw, p.Pitch, Verb.None, p.Selected);
                after.Step(command);
                after.Mend(0);
                after.Disturbances(herd.Index, touched, i);
                room = MathF.Min(room, after.GrazingRoom(herd));
                // Keep observing after the first return. Someone
                // else may follow on the same path a few seconds later.
                pending = 0;
                foreach (ref readonly var e in after.Encounters)
                {
                    if (e.Range != herd.Index || !e.Aside && e.Push == 0) continue;
                    ++pending;
                    if (i - touched[e.Slot] >= patience) return pending;
                }
            }
            return pending;
        }

        // To one side of a rock, to the other, and back out of a corner of it.
        static readonly float[] Rounds = { 1.2f, -1.2f, 2.4f, -2.4f };
        // Eighths of a turn from the way that did not work, the near ones first.
        static readonly int[] Elsewhere = { 1, -1, 2, -2, 3, -3, 4 };

        IEnumerable<Point> Around(WildRange herd, int clock)
        {
            for (int slot = 0; slot < herd.Slots; slot++)
            {
                var state = new WildEncounter(herd.Index, slot);
                foreach (var w in game.Encounters.ToArray()) if (w.Key == state.Key) state = w;
                if (herd.ObserveSlot(WildEncounter.Clock(clock, state.Delay), slot, out _, out var pose)) yield return state.Place(pose).At;
            }
        }

        // The hours at which four of them stand closest together, a minute or more apart.
        IEnumerable<int> Gathered(WildRange herd)
        {
            var hours = new List<(float Wide, int Hour)>();
            var stand = new List<Point>();
            for (int hour = 0; hour < Rules.Day; hour += 5 * Rules.Hz)
            {
                stand.Clear();
                for (int slot = 0; slot < herd.Slots; slot++)
                    if (herd.ObserveSlot(hour, slot, out _, out var pose)) stand.Add(pose.At);
                float best = float.MaxValue;
                foreach (var p in stand)
                    if (stand.Count >= 4) best = MathF.Min(best, stand.Select(q => q.Distance(p)).OrderBy(d => d).ElementAt(3));
                if (best < 4) hours.Add((best, hour));
            }
            var taken = new List<int>();
            foreach (var (_, hour) in hours.OrderBy(h => h.Wide).ThenBy(h => h.Hour))
            {
                if (taken.Any(o => Math.Abs(o - hour) < 60 * Rules.Hz)) continue;
                taken.Add(hour);
                yield return hour;
            }
        }

        // The widest gap in the thick of them that somebody can stand in.
        Point? Middle(WildRange herd, int hour)
        {
            var stand = new List<Point>();
            for (int slot = 0; slot < herd.Slots; slot++)
                if (herd.ObserveSlot(hour, slot, out _, out var pose)) stand.Add(pose.At);
            Point heart = stand.OrderBy(p => stand.Select(q => q.Distance(p)).OrderBy(d => d).ElementAt(3)).First();
            Point? found = null;
            float room = .75f * herd.Species.Length;
            for (int x = -6; x <= 6; x++)
                for (int z = -6; z <= 6; z++)
                {
                    Point at = heart + new Point(x, z) * .25f;
                    float gap = stand.Min(p => p.Distance(at));
                    if (gap <= room || site.Sample(at).Depth > .3f || !game.Room(at)) continue;
                    room = gap; found = at;
                }
            return found;
        }
    }
}
