using System;
using Labyrinth.Contracts;
using Saved = Labyrinth.Migration.Checkpoints;
using static Labyrinth.Migration.Import.CheckpointImport;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        void ImportBirds(Saved.Flock source, Point shift)
        {
            Require(source.Birds.Length == birds.Length && source.Grain.Length == spills.Length, "bird census");
            for (int i = 0; i < birds.Length; i++)
            {
                var old = source.Birds[i];
                var saved = old.Habit;
                ref Bird bird = ref birds[i];
                Habit habit = habits[i];
                bird.Position = At(old.Position) + shift;
                bird.Velocity = Point.Forward(old.Yaw) * old.Speed;
                bird.Y = old.Y;
                bird.Yaw = old.Yaw;
                bird.Climb = old.Climb;
                bird.Airborne = old.Airborne;
                bird.Singing = old.Singing;
                bird.Feeding = saved.Feeding;
                habit.Random = saved.Random;
                habit.Wait = saved.Wait;
                habit.Flight = saved.Flight;
                habit.Hunger = saved.Hunger;
                habit.Alarm = saved.Alarm;
                habit.Searches = saved.Searches;
                habit.Height = saved.Height;
                habit.Aim = At(saved.Aim) + shift;
                habit.FledFrom = At(saved.FledFrom) + shift;
            }
            for (int i = 0; i < spills.Length; i++)
            {
                var old = source.Grain[i];
                spills[i].At = At(old.Position) + shift;
                spills[i].Kernels = checked((int)old.Kernels);
            }
        }

        void ImportHerd(Saved.Herd source)
        {
            Require(source.Sheep.Length == sheep.Length && source.Patches.Length == grass.Length, "flock census");
            FodderGrams = source.FodderGrams;
            for (int i = 0; i < grass.Length; i++)
            {
                var p = source.Patches[i];
                // These are saved observations of the unoccupied basin and
                // island-wide fertility, distinct from current local soil.
                Require(p.Capacity is >= 90 and <= 270 && p.Grams <= p.Capacity, "invalid pasture inventory");
                grass[i].Capacity = p.Capacity;
                grass[i].Grams = p.Grams;
                grass[i].Growth = p.Growth;
            }
            for (int i = 0; i < sheep.Length; i++)
            {
                var old = source.Sheep[i];
                ref Sheep animal = ref sheep[i];
                Ewe ewe = flock[i];
                Require(old.Pose != Saved.SheepPose.Absent, "absent sheep at occupied farm");
                animal.Motion = new Motion
                {
                    Position = At(old.Position), Yaw = old.Yaw, Gaze = At(old.Next),
                    Velocity = Point.Forward(old.Yaw) * old.Speed
                };
                Support(ref animal.Motion, default, 0);
                animal.Pose = Enum.Parse<SheepPose>(old.Pose.ToString());
                animal.Destination = At(old.Next);
                animal.Hunger = old.Hunger;
                animal.Thirst = old.Thirst;
                animal.Fatigue = old.Fatigue;
                ewe.Goal = old.Goal == Saved.Goal.Patch ? Goal.Graze : Enum.Parse<Goal>(old.Goal.ToString());
                if (old.Patch.HasValue) ewe.Patch = checked((int)old.Patch.Value);
                ewe.Chew = old.Chew;
                ewe.Browse = old.Browse;
                ewe.Memory = old.KnowsHay;
                ewe.Worry = old.Worry;
                ewe.Calling = old.Calling;
                ewe.Quiet = old.Quiet;
                ewe.Random = old.Random;
            }
        }
    }
}
