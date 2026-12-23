using System.Collections.Generic;
using System.Text;

namespace Labyrinth.Player
{
    // What the memory of the page grew to while an island was loading, and in
    // which part of it. A page never gives memory back, so the parts that made
    // it grow are the ones worth making smaller.
    internal static class PageMemory
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int LabyrinthPageMegabytes();
        static readonly List<(string Part, int Grew)> parts = new List<(string, int)>();
        static int before, last;

        public static void Mark(string part)
        {
            int now = LabyrinthPageMegabytes();
            if (before == 0) before = last = now;
            if (now == last) return;
            int at = parts.FindIndex(p => p.Part == part);
            if (at < 0) parts.Add((part, now - last));
            else parts[at] = (part, parts[at].Grew + now - last);
            last = now;
        }

        // Says it once and begins again.
        public static string Tell()
        {
            const long mega = 1 << 20;
            var words = new StringBuilder("Page memory: ").Append(before).Append(" MB before the island, ").Append(last).Append(" MB now, ")
                .Append(UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() / mega).Append(" MB of it for the game's own objects, ")
                .Append(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / mega).Append(" in use. Grew in:");
            foreach (var (part, grew) in parts) words.Append(' ').Append(part).Append(' ').Append(grew).Append(';');
            parts.Clear();
            before = last = 0;
            return words.ToString();
        }
#else
        public static void Mark(string part) { }
        public static string Tell() => null;
#endif
    }
}
