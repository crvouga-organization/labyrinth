using System;

namespace Labyrinth.Rendering
{
    // Only the Auto setting changes the pixel count during play. Measure
    // completed frames in real seconds. Never wait for a GPU query or use
    // the game clock (which may be catching up after a stall).
    internal sealed class AutoResolution
    {
        const int Full = 16;
        const double Budget = 1.0 / 60;
        int step, floor, frames, late, priorStep, unchanged;
        double elapsed, longest, stable, priorMean, blockedAt, recovery, sinceRaise;
        public float Scale => (float)step / Full;

        public void Reset(double pixels)
        {
            // One sixteenth clears the pipeline's 5% dead band. Even a
            // sustained overload keeps half the linear resolution. Leave
            // small windows alone once they reach roughly 960 x 540.
            floor = (int)Math.Ceiling(Full * Math.Clamp(Math.Sqrt(960 * 540 / Math.Max(1, pixels)), .5, 1));
            step = Full;
            blockedAt = 0;
            recovery = 4;
            sinceRaise = double.PositiveInfinity;
            Restart();
        }

        void Restart()
        {
            frames = late = priorStep = unchanged = 0;
            stable = elapsed = longest = 0;
        }

        public bool Sample(double seconds)
        {
            if (floor == Full) return false;
            if (!(seconds > 0 && seconds < .25))
            {
                Restart();
                return false;
            }
            sinceRaise += seconds;
            elapsed += seconds;
            longest = Math.Max(longest, seconds);
            if (++frames < 8 || elapsed < .45) return false;

            // One slow frame (a buffer allocation, for instance) cannot
            // make the next forty frames blurry. Repeated slow frames can.
            double span = elapsed, mean = (elapsed - longest) / (frames - 1);
            elapsed = longest = frames = 0;
            if (blockedAt > 0)
            {
                // A browser capped at 30 Hz can give exactly the same
                // result with far fewer pixels. Keep the sharper picture
                // until frame times change materially.
                if (Math.Abs(mean - blockedAt) < blockedAt * .14) return false;
                blockedAt = 0;
            }

            if (mean > Budget * 1.018)
            {
                stable = 0;
                if (priorStep > step && mean >= priorMean * .97 && mean <= priorMean * 1.03)
                {
                    if (++unchanged < 2) return false;
                    step = priorStep;
                    blockedAt = priorMean;
                    Restart();
                    return true;
                }
                if (step == floor || (++late < 2 && mean < Budget * 1.12)) return false;
                if (sinceRaise < 2) recovery = Math.Min(48, recovery * 2);
                sinceRaise = double.PositiveInfinity;
                // Pixel cost roughly follows area. Limit the jump to
                // three steps since geometry and CPU time stay put.
                priorMean = mean;
                priorStep = step;
                step = Math.Max(Math.Max(floor, step - 3), (int)(step * Math.Sqrt(.96 * Budget / mean)));
                unchanged = late = 0;
                return true;
            }

            late = priorStep = unchanged = 0;
            if (step == Full) return false;
            stable += span;
            // With vsync the fastest measurable interval may be 16.67 ms.
            // Try one step, backing off if the extra work loses refreshes.
            if (stable < recovery && !(mean < Budget * .85 && stable >= 1)) return false;
            if (sinceRaise >= recovery && !double.IsInfinity(sinceRaise)) recovery = Math.Max(4, recovery / 2);
            stable = sinceRaise = 0;
            ++step;
            return true;
        }
    }
}
