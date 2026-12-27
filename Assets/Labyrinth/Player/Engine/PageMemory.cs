using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

namespace Labyrinth.Player
{
    // What the memory of the page grew to while an island was loading, and in
    // which part of it. A page never gives memory back, so the parts that made
    // it grow are the ones worth making smaller.
    internal static class PageMemory
    {
        // Set in every frame: no island is on screen.
        public static bool Hidden;

        // On the private Web player measure work on the player thread.
        // Start again after each yield so network and frame waits are
        // never charged to the next piece of the island.
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
        static readonly Dictionary<string,(double Total, double Peak)> work = new Dictionary<string,(double, double)>();
        static double start;
#endif

        [System.Diagnostics.Conditional("LABYRINTH_VALIDATION")]
        public static void StartWork()
        {
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
            start = Time.realtimeSinceStartupAsDouble;
#endif
        }

        [System.Diagnostics.Conditional("LABYRINTH_VALIDATION")]
        public static void Measure(string part)
        {
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
            double now = Time.realtimeSinceStartupAsDouble;
            work.TryGetValue(part, out var prior);
            double span = now - start;
            work[part] = (prior.Total + span, System.Math.Max(prior.Peak, span));
            start = now;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int LabyrinthPageMegabytes();
        // Page: all of it. Own: what the game's own objects may lie in. The
        // rest of a part's growth belongs to the engine.
        static readonly List<(string Part, int Page, int Own)> parts = new List<(string, int, int)>();
        static int before, page, own;

        // A browser takes away what was dropped in small slices, one before each
        // frame, and the page grows meanwhile. Asked for by name, it is all
        // gone before the next frame. That takes about a tenth of a second.
        const long Room = 32_000_000, Litter = 32_000_000;
        static long kept;                               // in use after the last time
        static int asked = -1, times;

        // Whether the page would soon grow for things that were dropped. If so
        // the caller has to rest until the next frame. Only while nothing of an
        // island shows, or the pause would be seen.
        public static bool Due()
        {
            if (asked == Time.frameCount) return true;
            long used = Profiler.GetMonoUsedSizeLong();
            if (asked >= 0) { kept = used; asked = -1; }
            if (used < kept) kept = used;
            if (!Hidden || used - kept < Litter || Profiler.GetMonoHeapSizeLong() - used > Room) return false;
            System.GC.Collect();
            asked = Time.frameCount;
            times++;
            return true;
        }

        static int Megabytes(long bytes) => (int)((bytes + 500_000) / 1_000_000);

        public static void Mark(string part)
        {
            int now = LabyrinthPageMegabytes(), mine = Megabytes(Profiler.GetMonoHeapSizeLong());
            if (before == 0) { before = page = now; own = mine; }
            if (now == page && mine == own) return;
            int at = parts.FindIndex(p => p.Part == part);
            if (at < 0) { at = parts.Count; parts.Add((part, 0, 0)); }
            parts[at] = (part, parts[at].Page + now - page, parts[at].Own + mine - own);
            page = now; own = mine;
        }

        // Says it once and begins again.
        public static string Tell()
        {
            var words = new StringBuilder("Page memory: ").Append(before).Append(" MB before the island, ").Append(page).Append(" MB now. Own objects: ")
                .Append(own).Append(" MB, ").Append(Megabytes(Profiler.GetMonoUsedSizeLong())).Append(" in use. Engine: ")
                .Append(Megabytes(Profiler.GetTotalReservedMemoryLong())).Append(" MB, ").Append(Megabytes(Profiler.GetTotalAllocatedMemoryLong())).Append(" in use. Cleared ").Append(times).Append(" times. Grew in:");
            foreach (var (part, grew, mine) in parts) words.Append(' ').Append(part).Append(' ').Append(grew).Append(" (own ").Append(mine).Append(");");
            parts.Clear();
#if LABYRINTH_VALIDATION
            words.Append(" Longest slice ms:");
            foreach (var item in work)
                words.Append(' ').Append(item.Key).Append(' ').Append((int)(item.Value.Peak * 1000 + .5)).Append(';');
            words.Append(" Preparation ms:");
            foreach (var item in work)
                words.Append(' ').Append(item.Key).Append(' ').Append((int)(item.Value.Total * 1000 + .5)).Append(';');
            work.Clear();
#endif
            before = page = own = times = 0;
            return words.ToString();
        }
#else
        public static void Mark(string part) { }
        public static bool Due() => false;
        public static string Tell() => null;
#endif
    }
}
