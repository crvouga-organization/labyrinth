namespace Labyrinth.Contracts
{
    // Metres in the launch frame. The outward ends are short landing
    // stages. Their noses retain the issued transfer points at the ship
    // and pier, while the transoms and displaced water sit well inboard.
    public static class LaunchLayout
    {
        public const float Stage = .88f, HalfHull = Harbor.BoatHalfLength - Stage;
        public const float HullDepth = 1.94f * .77f, PlatformDepth = .145f;
        public const float MastRadius = .172f, MastHeight = 6.1f;
        public static readonly Point Mast = new Point(-1.12f, -3.15f);
        public const float Eaves = 1.86f, Aft = -3.13f, Fore = -.48f;
        public static float Beam(float z) => Harbor.LaunchBeam(z * (Harbor.BoatHalfLength / HalfHull));

        // A fixed, tensioned warp extends from the bow to the first pier
        // pile. A grooved traction wheel winds against it in either direction.
        // Its hanging carriage moves vertically relative to the rolling hull.
        public const float Pull = -2.245f, Line = .43f, Radius = .032f;
        public const float Pitch = .365f, Axle = Harbor.Deck + Line + Pitch;
        public static readonly Point Wheel = new Point(Pull, .43f);
        public const float Bow = 9.15f;
        public const float Quay = Harbor.ShipHalfLength + Harbor.LaunchRun + 2 * Harbor.BoatHalfLength + QuayFitting.Toe;
        public static float Turn(Harbor harbor, Point boat) => (boat.Z - harbor.Boat(0).Z) / Pitch;
    }
}
