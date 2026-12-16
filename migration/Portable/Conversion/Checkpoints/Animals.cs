using Labyrinth.Contracts;

namespace Labyrinth.Migration.Checkpoints
{
    public sealed record Bird(Xz Position, float Y, float Yaw, float Speed, float Climb, bool Airborne,
        bool Singing, Habit Habit);
    public sealed record Habit(ulong Random, ushort Wait, ushort Flight, float Height, Xz Aim,
        bool Feeding, ushort Hunger, ushort Searches, ushort Alarm, Xz FledFrom);
    public sealed record Spill(Xz Position, uint Kernels);
    public sealed record Flock(Bird[] Birds, Spill[] Grain);
    public enum SheepPose { Absent, Stand, Walk, Graze, Drink, Rest, Alert, Bleat }
    public enum Goal { Patch, Rack, Bank, Bed, Away, Rejoin }
    public sealed record Sheep(Xz Position, float Yaw, SheepPose Pose, Goal Goal, ulong? Patch, Xz Away,
        Xz Next, ushort Rethink, float Speed, float Hunger, float Thirst, float Fatigue, ushort Chew,
        ushort Browse, ushort KnowsHay, ushort Worry, ushort Calling, ushort Quiet, ulong Random);
    public sealed record Grass(ushort Capacity, ushort Grams, float Growth);
    public sealed record Herd(Sheep[] Sheep, Grass[] Patches, ushort Unloading, ushort FodderGrams,
        uint Eaten, uint Watered);

    internal sealed partial class Reader
    {
        private Flock ReadFlock(uint version)
        {
            // The only legal omission after birds were introduced is an
            // exact end of the v4 stream. A partial flock always fails.
            if (version < 4 || (version == 4 && Done)) return null;
            var birds = ReadArray(7, () => new Bird(Point(), F32(), F32(), F32(), F32(), Bool(), Bool(), null));
            for (int i = 0; i < birds.Length; ++i)
            {
                ulong random = U64();
                ushort wait = U16(), flight = U16();
                float height = F32();
                Xz aim = Point();
                // Advance no random stream when filling absent habits.
                var habit = version < 9
                    ? new Habit(random, wait, flight, height, aim, false,
                        (ushort)(Rules.Stream(random, 92) % (8 * 7 * Rules.Hz)),
                        (ushort)(4 + Rules.Stream(random, 93) % 12), 0, new Xz(0, 0))
                    : new Habit(random, wait, flight, height, aim, Bool(), U16(), U16(), U16(), Point());
                birds[i] = birds[i] with { Habit = habit };
            }
            return new Flock(birds, ReadArray(16, () => version >= 9 ? new Spill(Point(), U32())
                : new Spill(new Xz(0, 0), 0)));
        }

        private Herd ReadHerd()
        {
            if (!Bool()) return null; // abandoned farms really have no flock
            var animals = ReadArray(3, () =>
            {
                Xz pos = Point();
                float yaw = F32();
                var posture = (SheepPose)Variant(7);
                var goal = (Goal)Variant(5);
                ulong? patch = goal == Goal.Patch ? U64() : null;
                Check(patch is null or < 6, "pasture address");
                return new Sheep(pos, yaw, posture, goal, patch, goal == Goal.Away ? Point() : null,
                    Point(), U16(), F32(), F32(), F32(), F32(), U16(), U16(), U16(), U16(), U16(), U16(), U64());
            });
            var patches = ReadArray(6, () => new Grass(U16(), U16(), F32()));
            foreach (Grass g in patches)
                Check(g.Grams <= g.Capacity && g.Growth >= 0 && g.Growth < 1, "pasture inventory");
            var herd = new Herd(animals, patches, U16(), U16(), U32(), U32());
            Check(herd.FodderGrams <= 2000, "fodder inventory");
            return herd;
        }
    }
}
