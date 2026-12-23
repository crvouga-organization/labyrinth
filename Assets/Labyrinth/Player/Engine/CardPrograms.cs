using UnityEngine;

namespace Labyrinth.Player
{
    // Counts the programs the graphics card is given, for the log. Each holds
    // up the picture it is first needed in, so one that turns up after the
    // loading page is one that Rehearsal has missed.
    internal static class CardPrograms
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int LabyrinthPrograms();
        static int known;
        static double opened, next;

        // Since the last time.
        public static int Fresh()
        {
            int now = LabyrinthPrograms(), more = now - known;
            known = now;
            return more;
        }

        // In every frame. The first one with an island follows its first picture.
        public static void Watch(bool island)
        {
            if (!island) { next = 0; return; }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < next) return;
            bool first = next == 0;
            if (first) opened = now;
            next = now + 1;
            int more = Fresh();
            if (first) Debug.Log("Programs: " + more + " more by the first picture of the island, " + known + " in all.");
            else if (more > 0) Debug.Log("Programs: " + more + " more after " + (int)(now - opened) + " s on the island.");
        }
#else
        public static int Fresh() => 0;
        public static void Watch(bool island) { }
#endif
    }
}
