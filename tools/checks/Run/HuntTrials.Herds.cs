using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntBot
    {
        // Somebody stands where a herd draws together. It closes round them,
        // and each animal then waits for the others. Whichever way over open
        // ground they walk from there, and keep walking, they get out of it.
        internal IEnumerable<(string What, bool Good, string Note)> TryHerds()
        {
            watch = () => game.Mend(0);
            const int gather = 8 * Rules.Hz, walk = 10 * Rules.Hz;
            const float away = 3;
            int rings = 0;
            foreach (var herd in WildlifeRoutes.For(site).Ranges)
            {
                if (!herd.Walking || herd.Species.Length < .7f || herd.Slots < 4) continue;
                bool kept = false;
                foreach (int hour in Gathered(herd).Take(3))
                {
                    int from = (hour - gather + Rules.Day) % Rules.Day;
                    if (!(Middle(herd, hour) is Point at)) continue;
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
                        for (; t < walk && far < away; t++)
                        {
                            Tick(way, way);
                            far = MathF.Max(far, Here.Distance(start));
                            // Nor does it matter if they leave and come back in the middle of it.
                            if (kept || !game.Encounters.ToArray().Any(e => e.Aside)) continue;
                            Reload();
                            kept = true;
                        }
                        yield return ("out of a herd", far >= away,
                            $"{herd.Species.Form} {herd.Index} at {start}, clock {game.Clock}, {near} of them within 2.4 m: {far:F1} m in {t / (float)Rules.Hz:F0} s towards {k * 45}");
                    }
                }
                // Left alone, all of them go back to where they were going.
                game.Place(0, site.Port.Exit, site.Sample(site.Port.Exit).Y);
                for (int i = 0; i < 20 * Rules.Hz; i++) Tick();
                int off = game.Encounters.ToArray().Count(e => e.Range == herd.Index && (e.Aside || e.Push > 0));
                yield return ("back to its lanes", off == 0 || site.Port.Exit.Distance(herd.Food[0].At) < 40, $"{herd.Species.Form} {herd.Index}: {off} still stand aside");
            }
            Say($"stood in {rings} herds");
        }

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
