namespace Labyrinth.Contracts
{
    // The sluice faces into the chamber. Local +Z points away from the approach.
    // Heights are metres above the surveyed floor at Works.Chest. The pivot lies
    // on the back rim and the lid rotates about local +X by LidAngle radians.
    public static class Chest
    {
        public static readonly Point Half = new Point(0.63f, 0.49f);
        public const float Rim = 0.46f, Rest = 0.16f, Wall = 0.055f;
        public const float Crown = Rest + 2 * Harbor.CargoHalfHeight + 0.10f;

        public static Point Hinge(Works works) => works.Chest + works.Sluice.Outward * Half.Z;
        public static Point WorldHalf(Works works)
        {
            Point d = works.Sluice.Outward;
            float x = System.MathF.Abs(d.X), z = System.MathF.Abs(d.Z);
            return new Point(Half.X * z + Half.Z * x, Half.X * x + Half.Z * z);
        }
        public static float LidAngle(int ticks) => Rules.Ease(ticks / (float)Harbor.Open) * 1.73f;
    }
}
