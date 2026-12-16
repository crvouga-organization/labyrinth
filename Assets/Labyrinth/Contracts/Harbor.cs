using System;

namespace Labyrinth.Contracts
{
    // All stations and fittings are relative to the surveyed landing. Boat phase
    // is the only moving coordinate. Support, sound, mesh and reach share it.
    public readonly struct Harbor
    {
        public const float Deck = -5.44f, Sea = Deck - 0.74f;
        public const float BoatHalfLength = 4.5f, BoatHalfWidth = 2.04f, PierHalfWidth = 1.55f;
        public const float ShipHalfLength = 10.5f, GangwayHalfWidth = 1.15f;
        public const float PierLength = 14.5f, LaunchRun = 27;
        public const float Reach = 1.9f, CargoRadius = 0.30f, CargoHalfHeight = 0.33f, CargoKg = 16;
        // Distance from the cargo axis to the hand rail, and the tube's cross-section radius in metres.
        public const float RailRadius = CargoRadius * 0.9f, RailThickness = CargoRadius * 0.094f;
        public const float Lip = 0.115f, GripHeight = 0.71f;
        public const int Journey = 9 * Rules.Hz, Open = Rules.Hz + Rules.Hz / 4;
        public readonly Point Landing;
        public Harbor(Point landing)
        {
            if (!landing.Finite) throw new ArgumentException("Invalid landing");
            Landing = landing;
        }
        public Point Berth => Landing - new Point(0, PierLength + BoatHalfLength);
        public Point Boat(int phase)
        {
            if (phase < 0 || phase >= Journey * 2) throw new ArgumentOutOfRangeException(nameof(phase));
            float u = Math.Min(phase, 2 * Journey - phase) / (float)Journey;
            return Berth - new Point(0, LaunchRun * (1 - Rules.Ease(u)));
        }
        public Point Ship => Boat(0) - new Point(0, BoatHalfLength + ShipHalfLength);
        public Point Cradle => Ship + new Point(1.62f, 3.05f);
        public Point Seat(int id) => Ship + new Point((id & 1) == 0 ? -0.68f : 0.68f, 4 + 1.6f * (id / 2));
        public bool OnBoat(Point p, int phase, float padX = 0, float padZ = 0)
        {
            Point d = p - Boat(phase);
            return MathF.Abs(d.X) <= BoatHalfWidth - padX && MathF.Abs(d.Z) <= BoatHalfLength - padZ;
        }
        public bool OnPier(Point p) => MathF.Abs(p.X - Landing.X) <= PierHalfWidth &&
            p.Z <= Landing.Z && p.Z >= Landing.Z - PierLength;
        public bool OnShip(Point p)
        {
            Point d = p - Ship;
            return MathF.Abs(d.Z) <= ShipHalfLength && MathF.Abs(d.X) <= Beam(d.Z);
        }

        // Longitudinal offsets and half-beam. Interpolate along the actual hull.
        static readonly float[] Stations = { -10.5f,-9.6f,-8.4f,-6.95f,-5.1f,-2.35f,1.5f,4.5f,
                                              6,7,7.8f,8.4f,8.9f,9.3f,9.65f,10,10.5f };
        static readonly float[] Widths = { 2.24f,2.5f,2.75f,2.96f,3.12f,3.25f,3.25f,3.14f,
                                          2.98f,2.78f,2.54f,2.29f,2.04f,1.79f,1.55f,1.31f,1.31f };
        public static float Beam(float z)
        {
            for (int i = 1; i < Stations.Length; i++)
            {
                if (z > Stations[i]) continue;
                float t = MathF.Max(0, (z - Stations[i-1]) / (Stations[i] - Stations[i-1]));
                return Widths[i-1] + (Widths[i] - Widths[i-1]) * t;
            }
            return Widths[Widths.Length - 1];
        }
    }
}
