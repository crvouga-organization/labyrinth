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
        const double Trial = 4, Rollback = Trial + .5;
        int step, floor, frames, slow, late, priorStep, unchanged;
        double elapsed, longest, stable, priorMean, blockedAt, recovery, sinceRaise;
        public float Scale => (float)step / Full;
        // A lower resolution already blends neighbouring pixels on the
        // way back to the display. Recover some grain, leaving headroom
        // for moving diagonals. Stop just short of half a mip level.
        public float ScanRecovery => .58f * (1 - Scale);

        public void Reset(double pixels)
        {
            // One sixteenth clears the pipeline's 5% dead band. Even a
            // sustained overload keeps half the linear resolution. Leave
            // small windows alone once they reach roughly 960 x 540.
            floor = (int)Math.Ceiling(Full * Math.Clamp(Math.Sqrt(960 * 540 / Math.Max(1, pixels)), .5, 1));
            step = Full;
            blockedAt = 0;
            recovery = Trial;
            sinceRaise = double.PositiveInfinity;
            Restart();
        }

        void Restart()
        {
            frames = slow = late = priorStep = unchanged = 0;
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
            slow = seconds > Budget * 1.5 ? slow + 1 : 0;
            ++frames;
            if (frames < 8 || elapsed < .45)
            {
                // A run of missed refreshes can be recognised much sooner.
                // Be especially quick to reverse a recent increase. Even
                // the shortest trial needs three consecutive slow frames.
                bool trial = sinceRaise < 2;
                if (slow < (trial ? 3 : 6) &&
                    (!trial || frames < 5 || elapsed - longest < (frames - 1) * Budget * 1.35))
                    return false;
            }

            // One slow frame (a buffer allocation, for instance) cannot
            // make the next forty frames blurry. Repeated slow frames can.
            double span = elapsed, mean = (elapsed - longest) / (frames - 1);
            double excess = elapsed - longest - (frames - 1) * Budget;
            elapsed = longest = frames = slow = 0;
            if (blockedAt > 0)
            {
                // A browser capped at 30 Hz can give exactly the same
                // result with far fewer pixels. Keep the sharper picture
                // until frame times change materially.
                if (mean > Budget * 1.018 && Math.Abs(mean - blockedAt) < blockedAt * .14) return false;
                blockedAt = 0;
            }

            if (mean > Budget * 1.018)
            {
                // An isolated pair of late frames used to erase as much
                // as 48 s of recovery. Charge one second per extra 60 Hz
                // refresh after excluding the longest frame. Sustained
                // delays still cancel a probe and reduce the size below.
                stable = mean > Budget * 1.12 ? 0 : Math.Max(0, stable - excess / Budget);
                bool flat = priorStep > step && mean >= priorMean * .97 && mean <= priorMean * 1.03;
                if (flat && step == floor)
                {
                    // At a 60 Hz display both 29 ms and 19 ms of work can
                    // present every other refresh. Only call it a cap once
                    // even the smallest picture has failed to draw faster.
                    if (++unchanged < 2) return false;
                    step = priorStep;
                    blockedAt = priorMean;
                    Restart();
                    return true;
                }
                if (step == floor)
                {
                    // It did help. Later load at the floor says nothing
                    // about the cost of the old size in the old view.
                    priorStep = unchanged = 0;
                    return false;
                }
                // A new target can take a few seconds to show its cost.
                // A fall just before the next probe is still a failed
                // increase. Undo only the pixels we just added and leave
                // more time before trying that size again.
                bool undo = sinceRaise < Rollback;
                if (++late < 2 && mean < Budget * (undo ? 1.06 : 1.12)) return false;
                stable = 0;
                if (undo) recovery = Math.Min(48, recovery * 2);
                sinceRaise = double.PositiveInfinity;
                // Pixel cost roughly follows area. Limit the jump to
                // three steps since geometry and CPU time stay put. A
                // failed one-step increase should only cost one step.
                if (!flat)
                {
                    priorMean = mean;
                    priorStep = step;
                }
                step = undo ? step - 1 :
                    Math.Max(Math.Max(floor, step - 3), (int)(step * Math.Sqrt(.96 * Budget / mean)));
                unchanged = late = 0;
                return true;
            }

            late = priorStep = unchanged = 0;
            if (step == Full) return false;
            stable += span;
            // With vsync the fastest measurable interval may be 16.67 ms.
            // Try one step, backing off if the extra work loses refreshes.
            // The long wait applies to retrying a size that failed. Once
            // that size survives its trial, test the next one normally.
            double wait = double.IsInfinity(sinceRaise) ? recovery : Math.Min(Rollback, recovery);
            if (stable < wait && !(mean < Budget * .85 && stable >= 1)) return false;
            if (sinceRaise >= wait && !double.IsInfinity(sinceRaise)) recovery = Math.Max(Trial, recovery / 2);
            stable = sinceRaise = 0;
            ++step;
            return true;
        }
    }
}
