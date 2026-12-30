#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Labyrinth.Player
{
    // Only the private Web validation build imports this one-way observation.
    // The page receives marks in its own clock domain. It cannot set a pose.
    internal sealed class AtlasFlight
    {
        [DllImport("__Internal")]
        static extern void LabyrinthReviewMark(int chapter, int mark, float seconds, float x, float y, float z,
                                                 float yaw, float pitch);

        readonly AtlasPilot pilot;
        double start = -1;
        int last = -1;
        AtlasFlight(AtlasPilot pilot) => this.pilot = pilot;

        internal static void Page(AtlasPage page, bool regional) =>
            LabyrinthReviewMark(0, (int)page, regional ? 1 : 0, 0, 0, 0, 0, 0);

        // A review flight needs the fitted water sheet for overhead
        // clearance. Read the chord before fitting the district.
        internal static int RequestedChapter()
        {
            var keys = Keyboard.current;
            if (keys == null || !keys.jKey.isPressed) return 0;
            return keys.digit1Key.isPressed ? 1 : keys.digit2Key.isPressed ? 2 :
                keys.digit3Key.isPressed ? 3 : keys.digit4Key.isPressed ? 4 :
                keys.digit5Key.isPressed ? 5 : keys.digit6Key.isPressed ? 6 : 0;
        }

        internal static AtlasFlight Prepare(int chapter, IIsland island, WildlifeRoutes routes, IReadOnlyList<Chunk> chunks)
        {
            if (chapter == 0) return null;
            try
            {
                var path = new AtlasPilot(chapter, island, routes, chunks);
                LabyrinthReviewMark(chapter, -1, 0, 0, 0, 0, 0, 0);
                return new AtlasFlight(path);
            }
            catch (InvalidOperationException)
            {
                LabyrinthReviewMark(chapter, -2, 0, 0, 0, 0, 0, 0);
                return null;
            }
        }

        internal ViewFrame Observe(in ViewFrame seat, bool playing)
        {
            var keys = Keyboard.current;
            double now = Time.realtimeSinceStartupAsDouble;
            if (!playing) start = -1;
            else if (keys?.jKey.wasPressedThisFrame == true)
            {
                start = start < 0 ? now : -1;
                last = -1;
            }
            if (start < 0) return seat;
            float seconds = (float)(now - start);
            if (seconds > AtlasPilot.Duration + 1.5f) { start = -1; return seat; }
            var pose = pilot.At(seconds);
            int mark = Math.Min((int)seconds, AtlasPilot.Duration);
            if (mark != last)
            {
                LabyrinthReviewMark(pilot.Chapter, mark, seconds, pose.Eye.X, pose.Height, pose.Eye.Z, pose.Yaw, pose.Pitch);
                last = mark;
            }
            return new ViewFrame(seat, pose);
        }
    }
}
#endif
