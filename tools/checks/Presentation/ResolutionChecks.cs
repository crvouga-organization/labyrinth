using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckResolution()
        {
            CheckSkyRefresh();
            // A 5K canvas and a native 3200 x 1800 scene should give
            // the same rope width and land detail at the same distance.
            float fov = FrameFacts.VerticalFov;
            float dense = SceneResolution.Scale(5120, 2880);
            Require(Levels.Focus(fov, 2880, dense) == Levels.Focus(fov, 1800) &&
                    Levels.Focus(fov, 1664, .375f) == Levels.Focus(fov, 624) &&
                    Levels.Focus(fov, 1001, .875f) == Levels.Focus(fov, 875) &&
                    Levels.Focus(fov, 0, .5f) == Levels.Focus(fov, 1),
                    "surface detail used the canvas or rounded the scene height up");
            float width = 2 * MathF.Tan(fov * .5f);
            Require(MathF.Abs(1664 / Levels.Focus(fov, 1664) - width) < .00001f &&
                    MathF.Abs(832 / Levels.Focus(fov, 1664, .5f) - width) < .00001f,
                    "scaling the scene changed the field of view");
            const int pixels = 2560 * 1664;
            var scene = new AutoResolution();
            scene.Reset(pixels);
            const double frame = 1.0 / 60;
            // A periodic vsync phase wobble and a single slow upload must
            // not take pixels away. Pausing cannot buy an upshift either.
            for (int i = 0; i < 540; ++i)
                Require(!scene.Sample(i == 9 ? .14 : frame + (i % 2 == 0 ? .002 : -.002)), "jitter changed scene size");
            Require(!scene.Sample(30) && scene.Scale == 1, "pausing changed scene size");

            // Frame times either side of a quarter second used to
            // restart the average forever, even on a focused canvas.
            for (int i = 0; i < 80; ++i)
                Require(!scene.Sample(.31, false) && scene.Scale == 1, "a hidden page reduced the scene");
            for (int i = 0; i < 120; ++i)
                Require(!scene.Sample(i % 40 < 3 ? .31 : frame), "isolated long frames reduced the scene");
            for (int i = 0; i < 60; ++i)
                Require(!scene.Sample(20), "suspension reduced the scene");
            scene.Reset(pixels);
            for (int i = 0; i < 18; ++i)
                Require(!scene.Sample(3, false), "a background pause reduced the scene");
            // A software renderer can take seconds at full size and
            // resume normal display cadence after the overload ends.
            foreach (double d in new[] { 2.73, .009, 2.56, 1.65, 2.74 }) scene.Sample(d);
            Require(scene.Scale == .375f, "a multi-second overload kept the full scene");
            for (int i = 0; i < 3; ++i) scene.Sample(3);
            for (int i = 0; i < 12 * 60; ++i) scene.Sample(frame);
            Require(scene.Scale == 1, "repeated gaps exhausted the return to full size");
            scene.Reset(pixels);
            Require(!scene.Sample(.31), "one interruption reduced the scene");
            for (int i = 0; i < 3; ++i)
                Require(!scene.Sample(.027), "a few late callbacks after a pause reduced the scene");
            scene.Reset(pixels);
            for (int i = 0; i < 4; ++i) scene.Sample(.31);
            Require(scene.Scale < 1, "a persistent sub-four Hz view never reduced the scene");
            for (int i = 0; i < 80; ++i) scene.Sample(.31);
            Require(scene.Scale == 1, "a size-independent delay left a blurry view");
            scene.Reset(pixels);
            for (int i = 0; i < 24; ++i)
                scene.Sample((i % 2 == 0 ? .19 : .33) * scene.Scale * scene.Scale);
            Require(scene.Scale == .375f, "long mixed intervals failed to reduce the scene");
            for (int i = 0; i < 12 * 60; ++i) scene.Sample(frame);
            Require(scene.Scale == 1, "a severe interruption kept a smaller scene after relief");
            scene.Reset(pixels);

            // Alternate a missed refresh with an on-time frame. There is
            // no long consecutive run, but four refreshes were lost in
            // eleven. Recover before the ordinary window has elapsed.
            scene.Reset(pixels);
            for (int i = 0; i < 7; ++i) scene.Sample(i % 2 == 0 ? frame * 2 : frame);
            Require(scene.Scale < 1, "missed every other refresh without reducing the scene");

            // Two blocking uploads can cost more wall time than the whole
            // uneven run above. Subsequent frames are already on time.
            scene.Reset(pixels);
            for (int i = 0; i < 240; ++i)
                Require(!scene.Sample(i == 4 || i == 8 ? .085 : frame), "two unrelated stalls reduced the scene");

            // A run of 100 ms frames may straddle a window. Check every
            // phase of a quiet window and compare with an isolated pair.
            for (int lead = 0; lead < 28; ++lead)
            {
                scene.Reset(pixels);
                for (int i = 0; i < lead; ++i) scene.Sample(frame);
                Require(!scene.Sample(.10) && !scene.Sample(.10), "two stalls reduced the scene");
                for (int i = 0; i < 36; ++i)
                    Require(!scene.Sample(frame), "two stalls spoiled the next window");

                scene.Reset(pixels);
                for (int i = 0; i < lead; ++i) scene.Sample(frame);
                for (int i = 0; i < 3; ++i) scene.Sample(.10);
                Require(scene.Scale == .5f, $"missed the 10 Hz view after {lead} ordinary frames");
            }
            scene.Reset(pixels);
            scene.Sample(.05);
            scene.Sample(.10);
            scene.Sample(.10);
            Require(scene.Scale == .75f, "ignored the quickest of three expensive frames");

            // Two missed refreshes after a cut can come from resizing.
            // Three consecutive misses justify trying half width.
            for (int count = 2; count <= 3; ++count)
            {
                scene.Reset(pixels);
                for (int i = 0; i < 6 && scene.Scale == 1; ++i) scene.Sample(2 * frame);
                Require(scene.Scale == .75f, "skipped the first cut at 30 Hz");
                for (int i = 0; i < count; ++i) scene.Sample(2 * frame);
                for (int i = 0; i < 60; ++i) scene.Sample(frame);
                Require(scene.Scale == (count == 2 ? .75f : .5f), "missed the change in cadence after a cut");
            }

            // A suddenly expensive view takes two refreshes per frame.
            // Reverse a failed attempt to increase its size in 100 ms.
            scene.Reset(pixels);
            for (int i = 0; i < 6; ++i) scene.Sample(2 * frame);
            float busy = scene.Scale;
            Require(busy < 1, "a 30 Hz view did not react within 200 ms");
            for (int i = 0; i < 300 && scene.Scale == busy; ++i) scene.Sample(frame);
            Require(scene.Scale > busy, "a steady view did not try a larger picture");
            Require(!scene.Sample(2 * frame) && !scene.Sample(2 * frame) &&
                    scene.Sample(2 * frame) && scene.Scale == busy, "slow increase survived three missed refreshes");

            scene.Reset(pixels);
            int changes = 0;
            float least = 1;
            for (int i = 0; i < 60 * 60; i++)
            {
                double seconds = Math.Max(frame, .004 + .022 * scene.Scale * scene.Scale);
                if (scene.Sample(seconds)) ++changes;
                least = Math.Min(least, scene.Scale);
                if (i == 45) Require(scene.Scale < 1, "slow scene did not respond within a second");
            }
            Require(least >= .625f && least <= .75f && changes < 14, "scaling did not settle " + changes + " / " + least);
            var prior = scene.Scale;
            Require(!scene.Sample(40) && prior == scene.Scale, "background time grew a busy view");
            for (int i = 0; i < 120 * 60; i++) scene.Sample(frame);
            Require(scene.Scale == 1, "a light view did not recover");

            // During a burst of work even the smallest image is late.
            // Every reduction helps, unlike a fixed browser cap.
            void Burst()
            {
                scene.Reset(pixels);
                for (int i = 0; i < 120; ++i) scene.Sample(.018 + .026 * scene.Scale);
                Require(scene.Scale == .375f, "burst did not reach the dense-display floor");
            }
            Burst();
            changes = 0;
            for (int i = 0; i < 26 * 60; ++i)
            {
                float before = scene.Scale;
                if (!scene.Sample(frame)) continue;
                Require(scene.Scale == before + 1f / 16, "recovery skipped an untested size");
                ++changes;
                if (changes <= 4) Require(i + 1 >= changes * 4 * 60, "rushed a slow view");
            }
            Require(changes == 10 && scene.Scale == 1, "long blur after a temporary overload");

            // A short burst can cost the same at several sizes and end
            // just as we reach half width. No late frame at the floor.
            void HalfSize(int warmup)
            {
                scene.Reset(pixels);
                for (int i = 0; i < warmup * 60; ++i) scene.Sample(frame);
                for (int i = 0; i < 18; ++i) scene.Sample(.026);
                Require(scene.Scale == .5f, "a short flat slowdown did not reach half size");
            }
            HalfSize(0);
            for (int i = 0; i < 3 * 60; ++i) Require(!scene.Sample(frame), "probed an unproven full size early");
            HalfSize(8);
            changes = 0;
            for (int i = 0; i < 10 * 60; ++i)
            {
                float before = scene.Scale;
                if (!scene.Sample(frame)) continue;
                Require(i >= 90 && scene.Scale == before + 1f / 16, "rushed the return from half size");
                ++changes;
            }
            Require(changes == 8 && scene.Scale == 1, "a short flat slowdown left the deck blurry");
            HalfSize(8);
            for (int i = 0; i < 2 * 60; ++i) scene.Sample(frame);
            Require(scene.Scale == 9f / 16, "no cautious first step from half size");
            for (int i = 0; i < 3; ++i) scene.Sample(2 * frame);
            Require(scene.Scale == .5f, "a rejected increase left the view slow");
            for (int i = 0; i < 7 * 60; ++i) Require(!scene.Sample(frame), "retried a rejected increase from half size");

            // A burst can end on either side of the last resize. A
            // partial window at the floor must not cost twenty extra
            // seconds of reduced detail on a previously smooth deck.
            foreach (int tail in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 60, 300 })
            {
                scene.Reset(pixels);
                for (int i = 0; i < 8 * 60; ++i) scene.Sample(frame);
                for (int i = 0; i < 60 && scene.Scale > .375f; ++i)
                    scene.Sample(scene.Scale >= .625f ? 3 * frame : 2 * frame);
                for (int i = 0; i < tail; ++i) scene.Sample(2 * frame);
                // After two equal rate samples the cap test holds
                // the sharper of the two sizes until the rate changes.
                Require(scene.Scale == (tail < 10 ? .375f : .5f), "lost the sharpest capped size");
                if (tail == 300)
                {
                    for (int i = 0; i < 3 * 60; ++i)
                        Require(!scene.Sample(frame), "remembered full size beyond the cap");
                    continue;
                }
                for (int i = 0; i < 11 * 60; ++i)
                {
                    float before = scene.Scale;
                    if (scene.Sample(frame))
                        Require(i >= 90 && scene.Scale == before + 1f / 16, "skipped a trial from the floor");
                }
                Require(scene.Scale == 1, $"late return after {tail} slow frames after reaching the floor");
            }

            // The same short burst after an already smooth deck can occur
            // as other clients join. Recheck every size on the way back.
            void Interruption(int smoothSeconds = 8)
            {
                scene.Reset(pixels);
                for (int i = 0; i < smoothSeconds * 60; ++i) scene.Sample(frame);
                for (int i = 0; i < 24; ++i) scene.Sample(.018 + .026 * scene.Scale);
                Require(scene.Scale == .375f, "a previously light scene failed to react to load");
            }
            Interruption();
            changes = 0;
            for (int i = 0; i < 11 * 60; ++i)
            {
                float before = scene.Scale;
                if (!scene.Sample(frame)) continue;
                Require(scene.Scale == before + 1f / 16, "skipped an intermediate size after a short delay");
                ++changes;
            }
            Require(changes == 10 && scene.Scale == 1, "a short interruption left a proven size blurry");
            for (int i = 0; i < 3; ++i) scene.Sample(.10);
            Require(scene.Scale == .5f, "rolled back only the last increase when the whole view slowed");
            Interruption();
            for (int i = 0; i < 11 * 60; ++i) scene.Sample(frame);
            for (int i = 0; i < 6 * 60; ++i) scene.Sample(frame);
            for (int i = 0; i < 24; ++i) scene.Sample(.018 + .026 * scene.Scale);
            Require(scene.Scale == .375f, "a recurring slowdown did not reach the floor");
            for (int i = 0; i < 3 * 60; ++i) Require(!scene.Sample(frame), "rushed a recurring slowdown");
            Interruption();
            for (int i = 0; i < 360; ++i) scene.Sample(.018 + .026 * scene.Scale);
            for (int i = 0; i < 3 * 60; ++i) Require(!scene.Sample(frame), "remembered an obsolete full size");
            Interruption();
            for (int i = 0; i < 2 * 60 && scene.Scale == .375f; ++i) scene.Sample(frame);
            Require(scene.Scale == .4375f, "slow first step back to a previously smooth size");
            for (int i = 0; i < 3; ++i) scene.Sample(2 * frame);
            Require(scene.Scale == .375f, "a previously smooth size ignored new load");
            for (int i = 0; i < 10 * 60; ++i) Require(!scene.Sample(frame), "retried a rejected recovery");
            // After the full retry delay, give the failed size a full trial.
            // A success lets the rest of a deep climb speed up again.
            int retry = -1;
            for (int i = 0; i < 28 * 60; ++i)
            {
                float before = scene.Scale;
                if (!scene.Sample(frame)) continue;
                Require(scene.Scale == before + 1f / 16, "skipped a size after a rejected recovery");
                if (retry < 0) retry = i;
                else Require(i - retry >= 4 * 60, "short trial after a rejected recovery");
            }
            Require(scene.Scale == 1, "a failed first increase delayed every later increase");
            Interruption();
            scene.Sample(1);
            for (int i = 0; i < 3 * 60; ++i) Require(!scene.Sample(frame), "remembered the old load across a pause");

            // Other seats can load before there have been five good
            // seconds at full size. Try the same burst then. A fall to
            // ten sixteenths need not hit the floor to take a long time.
            Interruption(4);
            CheckClimb(10, 24);
            void PartialDrop()
            {
                scene.Reset(pixels);
                for (int i = 0; i < 4 * 60; ++i) scene.Sample(frame);
                for (int i = 0; i < 120 && scene.Scale > .625f; ++i)
                    scene.Sample(.037 * scene.Scale * scene.Scale);
                Require(scene.Scale == .625f, $"partial drop ended at {scene.Scale}");
            }
            void CheckClimb(int steps, int seconds)
            {
                int count = 0;
                for (int i = 0; i < seconds * 60; ++i)
                {
                    float before = scene.Scale;
                    if (!scene.Sample(frame)) continue;
                    Require(scene.Scale == before + 1f / 16, "skipped a size after a deep drop");
                    ++count;
                    int earliest = count <= 2 ? 4 * count : count == 3 ? 10 : 14;
                    Require(i + 1 >= earliest * 60, "shortened a required trial");
                }
                Require(count == steps && scene.Scale == 1, "stayed small after an early burst");
            }
            PartialDrop();
            CheckClimb(6, 21);
            PartialDrop();
            for (int i = 0; i < 12 * 60 && scene.Scale < 13f / 16; ++i) scene.Sample(frame);
            Require(scene.Scale == 13f / 16, "never tried the third increase");
            for (int i = 0; i < 3 * 60; ++i) Require(!scene.Sample(frame), "failed to confirm the third increase");
            for (int i = 0; i < 8 && scene.Scale > .75f; ++i) scene.Sample(2 * frame);
            Require(scene.Scale == .75f, "ignored delayed work during a shorter climb");
            for (int i = 0; i < 7 * 60; ++i) Require(!scene.Sample(frame), "retried a slow probe after a deep drop");

            // One expensive allocation can be incidental. Losing a
            // refresh on consecutive increases should end the fast climb.
            Interruption();
            for (int step = 7; step <= 8; ++step)
            {
                for (int i = 0; i < 2 * 60 && scene.Scale < step / 16f; ++i) scene.Sample(frame);
                Require(scene.Scale == step / 16f, "one late resize cancelled recovery");
                Require(!scene.Sample(.06), "one late resize lost pixels");
            }
            for (int i = 0; i < 3 * 60; ++i) Require(!scene.Sample(frame), "kept resizing through repeated stalls");

            Burst();
            for (int i = 0; i < 20 * 60 && scene.Scale < 11f / 16; ++i) scene.Sample(frame);
            Require(scene.Scale == 11f / 16, "the fifth increase never came");
            for (int i = 0; i < 3; ++i) scene.Sample(2 * frame);
            Require(scene.Scale == .625f, "missed refreshes did not cancel fast recovery");
            for (int i = 0; i < 7 * 60; ++i) Require(!scene.Sample(frame), "retried a failed size too soon");

            // A missed refresh can look like a 30 Hz cap even after
            // the first drop. Crossing the next threshold restores 60.
            scene.Reset(pixels);
            int missed = 0;
            for (int i = 0; i < 60 * 60; ++i)
            {
                double work = .004 + .022 * scene.Scale * scene.Scale;
                double refreshes = Math.Ceiling(work / frame);
                if (i >= 120 && refreshes > 1) ++missed;
                scene.Sample(refreshes * frame);
            }
            Require(missed < 24 && scene.Scale == .75f, "mistook missed refreshes for a capped browser");

            // If the browser itself caps callbacks, fewer pixels don't
            // help. Restore the sharpest picture and leave it alone.
            scene.Reset(pixels);
            changes = 0;
            for (int i = 0; i < 30 * 60; ++i)
                if (scene.Sample(1.0 / 30))
                {
                    Require(i < 90, "an unchanged cap kept resizing the picture");
                    ++changes;
                }
            Require(scene.Scale == 1 && changes >= 2 && changes <= 4, "30 Hz cap kept reducing the scene");
            for (int i = 0; i < 120; ++i) scene.Sample(Math.Max(frame, .004 + .022 * scene.Scale * scene.Scale));
            Require(scene.Scale < 1, "a former cap disabled scaling");

            // Recreate the deck case where an increase looks affordable
            // for several seconds, then misses the next few refreshes.
            scene.Reset(pixels);
            double sinceChange = 0, elapsed = 0;
            changes = 0;
            while (elapsed < 120)
            {
                double cost = scene.Scale > .75f && (changes == 0 || sinceChange > 2.6) ? .019 : frame;
                elapsed += cost;
                sinceChange += cost;
                if (!scene.Sample(cost)) continue;
                sinceChange = 0;
                ++changes;
            }
            Require(scene.Scale == .75f && changes <= 12, $"delayed load made the deck resize {changes} times");

            // After two minutes in a difficult view the next larger target
            // has failed several times. Now the GPU has room for the entire
            // picture. Two late callbacks every six seconds must not keep
            // resetting the long wait for the next probe.
            scene.Reset(pixels);
            for (int i = 0; i < 120 * 60; i++)
                scene.Sample(Math.Max(frame, .008 + .0312 * scene.Scale * scene.Scale));
            Require(scene.Scale == .5f, "busy view did not settle at half size");
            changes = 0;
            for (int i = 0; i < 120 * 60; i++)
                if (scene.Sample(i % 360 < 2 ? 2 * frame : frame)) ++changes;
            Require(scene.Scale == 1 && changes <= 10, $"isolated delays trapped Auto at {scene.Scale} after {changes} changes");

            // Full size fails several times. A brief success must still
            // respect the backoff. After a long, smooth spell the same
            // interruption should recover like the proven deck above.
            void LastStep(int seconds)
            {
                scene.Reset(pixels);
                for (int i = 0; i < 120 * 60; ++i) scene.Sample(scene.Scale == 1 ? .018 : frame);
                Require(scene.Scale == 15f / 16, "missed a persistent limit at full size");
                for (int i = 0; i < 60 * 60 && scene.Scale < 1; ++i) scene.Sample(frame);
                Require(scene.Scale == 1, "never tried full size again");
                for (int i = 0; i < seconds * 60; ++i) scene.Sample(frame);
                for (int i = 0; i < 24; ++i) scene.Sample(.018 + .026 * scene.Scale);
                Require(scene.Scale == .375f, "a past limit prevented a fresh reduction");
            }
            LastStep(6);
            for (int i = 0; i < 7 * 60; ++i) Require(!scene.Sample(frame), "forgot a recent failed probe");
            LastStep(30);
            for (int i = 0; i < 11 * 60; ++i) scene.Sample(frame);
            Require(scene.Scale == 1, "a past limit delayed recovery after sustained full size");

            // A 55 Hz plateau at the smaller sizes can end at 60 Hz.
            // That is less than a 14% change, but the budget is met.
            scene.Reset(pixels);
            for (int i = 0; i < 600; ++i) scene.Sample(Math.Max(.018, scene.Scale * .026));
            Require(scene.Scale < 1 && scene.Scale > .5f, "failed to find the cheaper plateau");
            for (int i = 0; i < 60 * 60; ++i) scene.Sample(frame);
            Require(scene.Scale == 1, "restoring 60 Hz left the picture stuck below full size");

            scene.Reset(pixels);
            for (int i = 0; i < 90; ++i) scene.Sample(scene.Scale > .5f ? .045 : .024);
            for (int i = 0; i < 90; ++i) scene.Sample(.045);
            Require(scene.Scale == .5f, "a later slowdown undid an effective reduction");
            float footprint = 1 - scene.ScanRecovery;
            Require(footprint >= MathF.Sqrt(.5f) && footprint < .75f, "scan filter lost the moving edge margin");

            // On a dense screen ten milliseconds of work remains even
            // if all scene pixels are free. The two loads here fit at
            // seven and six sixteenths respectively.
            scene.Reset(pixels);
            for (int i = 0; i < 90 * 60; ++i)
                scene.Sample(Math.Max(frame, .010 + .032 * scene.Scale * scene.Scale));
            Require(scene.Scale == .4375f, "dense display skipped a useful size");

            scene.Reset(pixels);
            for (int i = 0; i < 90 * 60; ++i)
                scene.Sample(Math.Max(frame, .010 + .042 * scene.Scale * scene.Scale));
            Require(scene.Scale == .375f, "dense display could not afford the last step");
            Require(1 - scene.ScanRecovery >= MathF.Sqrt(.5f), "lost filter margin on a dense display");
            for (int i = 0; i < 120 * 60; ++i) scene.Sample(frame);
            Require(scene.Scale == 1, "a quiet scene kept the smallest image");

            scene.Reset(1920 * 1080);
            for (int i = 0; i < 120; ++i) scene.Sample(.09 * scene.Scale * scene.Scale);
            Require(scene.Scale == .5f, "full HD lost the 960 by 540 floor");

            scene.Reset(1280 * 720);
            Require(scene.ScanRecovery == 0, "a fixed-size picture kept the smaller filter");
            for (int i = 0; i < 120; i++) scene.Sample(.09 * scene.Scale * scene.Scale);
            Require(scene.Scale == .75f, "small viewport went below its floor");
            scene.Reset(800 * 450);
            for (int i = 0; i < 120; i++) Require(!scene.Sample(.04) && scene.Scale == 1, "small window lost resolution");
        }

        static void CheckSkyRefresh()
        {
            CheckSkyGrid();
            Require(SkyRefresh.Strips(0, 0) == 64 && SkyRefresh.Strips(64, 0) == 64,
                "invalid first or paused sky");
            foreach (int hz in new[] { 12, 30, 47, 60, 120 })
            {
                int count = SkyRefresh.Strips(64, 64.0 / hz);
                Require(count >= 32 && count <= 96 && SkyRefresh.Strips(count, (double)count / hz) == count,
                    "sky work did not settle");
                if (hz >= 30 && hz <= 60)
                    Require(Math.Abs(count - 1.5 * hz) <= .5, "sky got ahead of its light");
                foreach (int width in new[] { 1024, 2048 })
                {
                    CheckSkyMotion(width, hz);
                    int x = 0;
                    for (int i = 0; i < count; ++i)
                    {
                        int next = SkyRefresh.Edge(width, i + 1, count);
                        Require(SkyRefresh.Edge(width, i, count) == x && next > x && next - x <= width / 32,
                            "sky left a seam or exceeded the old per-frame budget");
                        x = next;
                    }
                    Require(x == width, "sky did not wrap");
                }
            }
        }

        static void CheckSkyMotion(int width, int hz)
        {
            var refresh = new SkyRefresh();
            Point painting = default, visible = default;
            int x = 0, swaps = 0;
            for (int i = 0; i < 500; i++)
            {
                // Change quality mid-sweep and cross both wind tile edges.
                if (i == 257) { refresh.Reset(); x = 0; width = 3072 - width; }
                double t = (double)i / hz;
                var drift = new Point((float)((.998 + .001 * t) % 1), (float)((.999 + .001 * t) % 1));
                Point shift = refresh.Advance(width, drift, t);
                Require(refresh.Left == x && refresh.Right > x && refresh.Right <= width, "missing sky columns");
                if (x == 0) painting = drift;
                Require(refresh.Whole == (i == 0 || i == 257) &&
                    refresh.Whole == (x == 0 && refresh.Right == width), "incomplete sky at admission or resize");
                if (refresh.Right == width)
                {
                    visible = painting;
                    x = 0;
                    swaps++;
                }
                else x = refresh.Right;
                Require(refresh.Complete == (x == 0) && shift.Equals(FrameFacts.Travel(visible, drift)) &&
                    shift.Length < .12f, "wind offset and visible sky came from different frames");
            }
            Require(swaps >= 6, "sky stopped refreshing");
        }

        static void CheckSkyGrid()
        {
            const int columns = SkyRefresh.AirColumns, rows = SkyRefresh.AirRows;
            // Compare every indexed corner with the old independent triangles.
            // Keep both sides of the wrap, the diagonal and the winding.
            var grid = SkyRefresh.AirGrid();
            Require(grid.Length == columns * rows * 6, "incomplete atmosphere grid");
            for (int i = 0; i < grid.Length; i++)
            {
                int cell = i / 6, corner = i % 6;
                int x = cell / rows + (corner == 1 || corner >= 4 ? 1 : 0);
                int y = cell % rows + (corner == 2 || corner == 3 || corner == 5 ? 1 : 0);
                Require(grid[i] / (rows + 1) == x && grid[i] % (rows + 1) == y &&
                    grid[i] != ushort.MaxValue, "changed a sky corner or used a primitive restart");
            }
            foreach (int width in new[] { 1024, 2048 })
            for (int count = 1; count <= 96; count++)
            for (int i = 0; i < count; i++)
            {
                int left = SkyRefresh.Edge(width, i, count);
                int right = SkyRefresh.Edge(width, i + 1, count);
                int indices = SkyRefresh.AirIndices(width, left, right, out int first);
                int end = first + indices / (6 * rows);
                Require(indices <= grid.Length && indices % (6 * rows) == 0 && first >= 0 && first < end && end <= columns &&
                    first * width <= left * columns && (first + 1) * width > left * columns &&
                    end * width >= right * columns && (end - 1) * width < right * columns,
                    "clear-air grid missed a strip edge or overdrew a full column");
            }

            // Sample inside both triangles, including the horizon, seam
            // and bright halo. Use the independent CPU light integral.
            float worst = 0;
            foreach (float rise in new[] { -.05f, .001f, .034f, .45f, .95f })
            foreach (float mist in new[] { 1f, 4f, 15f })
            {
                var sun = new Vector3(MathF.Sqrt(1 - rise * rise), rise, 0);
                Vector3 Air(float x, float y)
                {
                    float v = y / rows, turn = x * (2 * MathF.PI / columns);
                    float u = (v - .125f) / (v < .125f ? .125f : .875f);
                    float angle = u * MathF.Abs(u) * MathF.PI / 2;
                    float side = MathF.Cos(angle);
                    var ray = new Vector3(side * MathF.Cos(turn), MathF.Max(.004f, MathF.Sin(angle)), side * MathF.Sin(turn));
                    return Labyrinth.Rendering.Atmosphere.Sky(Vector3.Normalize(ray), sun, mist);
                }
                foreach (int x in new[] { 0, columns / 16, columns / 4, columns / 2, columns - 1 })
                for (int y = rows / 14; y < rows; ++y)
                {
                    var diagonal = Air(x + 1, y) + Air(x, y + 1);
                    for (int k = 0; k <= 1; ++k)
                    {
                        var value = (diagonal + Air(x + k, y + k)) / 3;
                        float offset = (1 + k) / 3f;
                        var exact = Air(x + offset, y + offset);
                        worst = MathF.Max(worst, (exact - value).Length() / MathF.Max(.001f, exact.Length()));
                    }
                }
            }
            Require(worst < .01f, $"interpolated clear air diverged by {worst:P3}");
            Console.WriteLine($"Clear-air grid {columns} x {rows}, worst relative radiance error {worst:P3} (CPU).");
        }
    }
}
