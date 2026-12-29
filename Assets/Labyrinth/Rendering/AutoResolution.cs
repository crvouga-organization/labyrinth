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
        const double RestoreWindow = 9, FirstWait = 1.6, Proven = 24;
        const double Gap = .25;
        bool recovering;
        int step, floor, frames, slow, heavy, late, priorStep, unchanged;
        int firstStep, costlyStep;
        double elapsed, limited, longest, stable, priorMean, blockedAt, recovery, sinceRaise, restore, recent;
        double gapWindow, quickest;
        public float Scale => (float)step / Full;
        // A lower resolution already blends neighbouring pixels on the
        // way back to the display. Recover some grain, leaving headroom
        // for moving diagonals. Stop just short of half a mip level.
        public float ScanRecovery => .58f * Math.Min(.5f, 1 - Scale);

        public void Reset(double pixels)
        {
            // One sixteenth clears the pipeline's 5% dead band. Keep at
            // least three eighths of each dimension on dense displays and
            // leave small windows alone at roughly 960 x 540 pixels.
            floor = (int)Math.Ceiling(Full * Math.Clamp(Math.Sqrt(960 * 540 / Math.Max(1, pixels)), .375, 1));
            step = Full;
            blockedAt = gapWindow = 0;
            recovery = Trial;
            sinceRaise = double.PositiveInfinity;
            Restart();
        }

        void Restart(double provenFor = 0)
        {
            recovering = false;
            firstStep = Full;
            frames = slow = heavy = late = priorStep = unchanged = costlyStep = 0;
            stable = elapsed = limited = longest = recent = 0;
            restore = provenFor;
        }

        public bool Sample(double seconds, bool focused = true)
        {
            if (floor == Full) return false;
            // Even a focused canvas can take several seconds to draw.
            // Discard suspensions as long as the room silence timeout.
            if (!(seconds > 0 && seconds < 20) || seconds >= Gap && !focused)
            {
                gapWindow = 0;
                Restart();
                return false;
            }
            // A quarter-second gap can be a tab switch. Ignore the first
            // one, then measure the cost when it keeps happening in play.
            // Count ordinary frame time between gaps, not the gaps themselves.
            if (seconds >= Gap)
            {
                bool firstGap = gapWindow <= 0;
                gapWindow = .45;
                if (firstGap)
                {
                    Restart();
                    return false;
                }
            }
            else if (gapWindow > 0) gapWindow -= seconds;
            sinceRaise += seconds;
            // Only ordinary frames can test a return to a sharper view.
            if (seconds < Gap) restore = Math.Max(0, restore - seconds);
            recent = Math.Max(0, recent - seconds);
            // A resize can lose a refresh without affecting the trimmed
            // mean. If two successive increases do so, space out the rest.
            if ((recovering || firstStep < Full) && sinceRaise < .2 && seconds > 1.5 * Budget)
            {
                if (costlyStep + 1 == step)
                {
                    recovering = false;
                    firstStep = Full;
                }
                costlyStep = step;
            }
            elapsed += seconds;
            longest = Math.Max(longest, seconds);
            // Count at most one extra refresh per sample for the early
            // decision. Even two long, isolated pauses must not look like
            // a run of expensive frames. Short intervals still offset
            // late ones when a browser callback slips and catches up.
            limited += Math.Min(seconds, 2 * Budget);
            double paced = limited - Math.Min(longest, 2 * Budget);
            slow = seconds > Budget * 1.5 ? slow + 1 : 0;
            // A sudden 10 Hz view can lose half a second before the
            // ordinary window closes. Count consecutive slow intervals
            // across that boundary while the scene size stays the same.
            // Once a smaller view has already been tried, three more
            // intervals near two refreshes justify the next cut. Still
            // give the lowest size two full windows to detect a cap.
            double urgent = priorStep > step && step > floor ? 1.75 : 2.5;
            if (gapWindow <= 0 && seconds >= urgent * Budget)
            {
                quickest = heavy == 0 ? seconds : Math.Min(quickest, seconds);
                ++heavy;
            }
            else heavy = 0;
            ++frames;
            double expected = (frames - 1) * Budget;
            // After a gap let two more good frames outweigh a short
            // burst. Consecutive misses still trigger the early test.
            bool severe = heavy >= 3;
            if (!severe && (frames < (gapWindow > 0 ? 10 : 8) || elapsed < .45))
            {
                // A run of missed refreshes can be recognised much sooner.
                // Be especially quick to reverse a recent increase. Even
                // the shortest trial needs three consecutive slow frames.
                bool trial = sinceRaise < 2;
                bool repeated = frames >= 5 && paced >= expected + 2.5 * Budget ||
                                gapWindow > 0 && slow >= 3 && elapsed - longest > expected * 6;
                if (!repeated && slow < (trial ? 3 : 6) &&
                    (!trial || frames < 5 || elapsed - longest < expected * 1.35))
                    return false;
            }

            // One slow frame (a buffer allocation, for instance) cannot
            // make the next forty frames blurry. Repeated slow frames can.
            // In the severe case take the best of all three samples.
            // Only the last one may belong to this window.
            double span = elapsed;
            double mean = severe ? quickest : (elapsed - longest) / (frames - 1);
            // A pair of system stalls can dominate a whole window.
            // Keep the true rate for persistent slowdowns and fixed caps.
            double excess = elapsed - longest - expected;
            if (!severe && frames >= 8 && paced <= expected * 1.12)
                mean = paced / (frames - 1);
            if (severe) heavy = 0;
            elapsed = limited = longest = frames = slow = 0;
            if (blockedAt > 0)
            {
                // A browser capped at 30 Hz can give exactly the same
                // result with far fewer pixels. Keep the sharper picture
                // until frame times change materially.
                if (mean > Budget * 1.018 && Math.Abs(mean - blockedAt) < blockedAt * .14) return false;
                blockedAt = 0;
                recovering = restore >= FirstWait;
                // The interval that ended a plateau can straddle two
                // frame rates. Start the comparison with a full window.
                return false;
            }

            if (mean > Budget * 1.018)
            {
                // Only a late window on the way up invalidates a return.
                // The load can still be increasing on the way down.
                if (recovering && !double.IsInfinity(sinceRaise)) restore = 0;
                // An isolated pair of late frames used to erase as much
                // as 48 s of recovery. Charge one second per extra 60 Hz
                // refresh after excluding the longest frame. Sustained
                // delays still cancel a probe and reduce the size below.
                stable = mean > Budget * 1.12 ? 0 : Math.Max(0, stable - excess / Budget);
                double tolerance = step < Full / 2 ? 0.055 : .03;
                bool flat = priorStep > step && Math.Abs(mean - priorMean) <= priorMean * tolerance;
                if (flat && step == floor)
                {
                    // At a 60 Hz display both 29 ms and 19 ms of work can
                    // present every other refresh. Only call it a cap once
                    // even the smallest picture has failed to draw faster.
                    if (++unchanged < 2) return false;
                    step = priorStep;
                    blockedAt = priorMean;
                    // A short interruption can also give the same rate
                    // at two sizes. Keep the time left from full size
                    // counting down while the cap holds.
                    Restart(step <= Full / 2 ? restore : 0);
                    return true;
                }
                if (step == floor)
                {
                    // It did help. Later load at the floor says nothing
                    // about the cost of the old size in the old view.
                    priorStep = unchanged = 0;
                    recovering = floor < Full / 2 && recovery == Trial;
                    return false;
                }
                // A new target can take a few seconds to show its cost.
                // A fall just before the next probe is still a failed
                // increase. Charge a failed quick return the unspent
                // part of its trial before trying that size again.
                bool undo = sinceRaise < Rollback;
                if (++late < 2 && mean < Budget * (undo ? 1.06 : 1.12)) return false;
                stable = 0;
                if (undo)
                {
                    restore = 0;
                    double unspent = recovering ? Math.Max(0, Trial - sinceRaise) : 0;
                    recovery = Math.Min(48, recovery * 2 + unspent);
                }
                heavy = costlyStep = 0;
                sinceRaise = double.PositiveInfinity;
                // Pixel cost roughly follows area. Limit the jump to
                // four steps since geometry and CPU time stay put. Try
                // half size first. Only a late window at that scale can
                // spend the last two steps on a large canvas.
                bool noRelief = priorStep > step && mean >= priorMean * (1 - tolerance);
                if (!flat)
                {
                    priorMean = mean;
                    priorStep = step;
                }
                int next = (int)(step * Math.Sqrt(.96 * Budget / mean));
                int lower = step > Full / 2 ? Math.Max(floor, Full / 2) : floor;
                // At two frames per second even a perfect saving on every
                // pixel cannot bring the smallest scene within budget.
                // Avoid spending seconds testing intermediate sizes.
                // Normally undo one increase. When all three frames
                // took over two refreshes, respond to the measured
                // cost even during a trial. Test half size before going
                // below it, as on an ordinary reduction.
                if (undo && !severe) --step;
                else if (mean >= .5) step = floor;
                else if (severe && next <= lower) step = lower;
                else step = Math.Max(Math.Max(lower, step - 4), next);
                // A failed first probe still pays the full retry delay.
                // If the retry then holds for its whole trial, the third
                // increase can use the shorter wait. A second rejection
                // or a larger cut cancels the shorter trials.
                if (!undo || !recovering || step != firstStep) firstStep = Full;
                // A temporary load can stop on the very frame that
                // reached the floor. Let a proven view test its return
                // without requiring yet another late window there. A
                // sustained cap still goes through the checks above.
                recovering = late == 1 && restore > 0 &&
                             (step == floor ? floor < Full / 2 : noRelief && step <= Full / 2);
                // A renderer that took a quarter second per frame cannot
                // reach 60 Hz on pixel savings alone. Once it can hold 60,
                // try restoring detail promptly, subject to the usual rollback.
                if (gapWindow > 0 && !undo && recovery == Trial)
                {
                    recovering = true;
                    restore = RestoreWindow;
                }
                unchanged = late = 0;
                return true;
            }

            late = priorStep = unchanged = 0;
            stable += span;
            // Remember a smooth full-size view across a short interruption.
            // After climbing back, require a longer spell at full size so
            // recurring bursts cannot keep forcing a rapid climb.
            if (step == Full)
            {
                // Lower steps retire their penalty on the next increase.
                // Full size has no next step. Once it has held, an old
                // failed probe must not delay a later, unrelated return.
                if (stable >= Proven) recovery = Trial;
                if (stable >= 3 && sinceRaise >= Proven && recovery == Trial)
                {
                    // A few good seconds before a large drop can justify
                    // shorter trials later. Keep the quick first step for
                    // a longer run at full size.
                    recent = 6 + Trial;
                    if (stable >= 5) restore = RestoreWindow;
                }
                return false;
            }
            // With vsync the fastest measurable interval may be 16.67 ms.
            // Try one step, backing off if the extra work loses refreshes.
            // The long wait applies to retrying a size that failed. Once
            // that size survives its trial, test the next one normally.
            bool first = double.IsInfinity(sinceRaise);
            double wait = first ? recovery : Math.Min(Rollback, recovery);
            // After two full trials, try one size sooner. Give that size
            // a full trial before continuing the faster climb.
            if (step == firstStep + 2 || step >= firstStep + 4) wait = Trial / 2;
            bool spare = mean < Budget * .85 || (recovering && step >= floor + 4);
            bool returning = recovering && restore > 0;
            if (stable < wait && !(spare && stable >= 1) &&
                !(returning && stable >= (first ? FirstWait : .8))) return false;
            if (!first && sinceRaise >= wait) recovery = Math.Max(Trial, recovery / 2);
            // A drop of six steps takes at least 24 seconds to undo at four seconds per step.
            if (first && step <= Full - 6 && recent > 0 && recovery == Trial) firstStep = step;
            stable = sinceRaise = recent = 0;
            heavy = 0;
            ++step;
            restore = returning && step < Full ? FirstWait : 0;
            return true;
        }
    }
}
