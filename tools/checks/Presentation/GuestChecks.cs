using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Observe the very same confirmed sleeper with each crew cut.
        // Compare the arrived pose to joining partway through a night.
        internal static void GuestSleep(PlaySnapshot before, PlaySnapshot after)
        {
            var fit = new SleepClearance();
            var sailor = before.Crew[0];
            var floor = new FootSupport(sailor.Position, sailor.Y);
            var awake = BodyInput.Crew(sailor, default, floor, floor);
            awake.RestAtInn(before.Island, sailor);
            Require(!awake.Bed.Active, "claimed a pallet by walking to it");
            sailor = after.Crew[0];
            var resting = BodyInput.Crew(sailor, default, floor, floor);
            resting.RestAtInn(after.Island, sailor);
            Require(resting.Bed.Active && GuestBed.Beside(after.Island, sailor, out var guest) &&
                    resting.Bed.Bed.Equals(guest.Center) && resting.Bed.Pillow.Equals(guest.Pillow),
                    "lost the support for a confirmed guest");
            for (int i = 0; i < Rules.Crew; i++)
            {
                var cut = Outfit.Crew(People, i);
                var rig = new BodyMotion(cut);
                rig.Step(awake, Rules.Seconds);
                BodyPose settled = default;
                for (int tick = 0; tick < 3 * Rules.Hz; tick++) settled = rig.Step(resting, Rules.Seconds);
                var joined = new BodyMotion(cut).Step(resting, Rules.Seconds);
                Require(settled.Life == Condition.Asleep && settled.Blink == 1 && settled.Recline == 1 &&
                    Vector3.Distance(settled.Head, joined.Head) < .001f &&
                    Vector3.Distance(settled.Pelvis, joined.Pelvis) < .001f, "changed guest beds on joining");
                fit.Observe(rig.Clothing(cut), settled, resting.Bed);
            }
            Require(fit.EndMargin > 0 && fit.SideMargin > 0 && fit.Low > -.012f,
                    $"guest off the pallet, lowest {fit.Low * 1000:F1} mm at {fit.Lowest}");
            Console.WriteLine($"Guest margins over four coats {fit.EndMargin * 1000:F1} mm at ends, " +
                              $"{fit.SideMargin * 1000:F1} mm at sides, lowest {fit.Low * 1000:F1} mm");
        }
    }
}
