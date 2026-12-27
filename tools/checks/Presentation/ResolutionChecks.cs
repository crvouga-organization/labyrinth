using System;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckResolution()
        {
            CheckSkyRefresh();
            const int pixels = 2560 * 1664;
            var scene = new AutoResolution();
            scene.Reset(pixels);
            const double frame = 1.0 / 60;
            // A periodic vsync phase wobble and a single slow upload must
            // not take pixels away. Pausing cannot buy an upshift either.
            for (int i = 0; i < 540; ++i)
                Require(!scene.Sample(i == 9 ? .14 : frame + (i % 2 == 0 ? .002 : -.002)), "jitter changed scene size");
            Require(!scene.Sample(30) && scene.Scale == 1, "pausing changed scene size");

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

            scene.Reset(pixels);
            for (int i = 0; i < 90; ++i) scene.Sample(scene.Scale > .5f ? .045 : .024);
            for (int i = 0; i < 90; ++i) scene.Sample(.045);
            Require(scene.Scale == .5f, "a later slowdown undid an effective reduction");

            scene.Reset(1280 * 720);
            for (int i = 0; i < 120; i++) scene.Sample(.09 * scene.Scale * scene.Scale);
            Require(scene.Scale == .75f, "small viewport went below its floor");
            scene.Reset(800 * 450);
            for (int i = 0; i < 120; i++) Require(!scene.Sample(.04) && scene.Scale == 1, "small window lost resolution");
        }

        static void CheckSkyRefresh()
        {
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
    }
}
