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
        public const float LaunchRun = 27;
        public const int IssuedBays = 5, WorkingBays = 8, MaxBays = 11;
        public const float Bay = 2.8f, IssuedLength = IssuedBays * Bay + .5f;
        readonly byte addedBays;
        public int Bays => IssuedBays + addedBays;
        public float PierLength => Bays * Bay + .5f;
        // Minimum water depths in metres, as used in the survey and on
        // the pilot's sheet. Retain the limits of previously issued piers.
        public float ShipClearance => Bays == IssuedBays ? 1.6f : ShipLayout.Draught + .16f;
        public float LaunchClearance => Davits ? Sea - Tender.MaxBed : .57f;
        public int Piles => 2 * (Bays + 1);
        public int PierParts => Piles + 2;
        public Point Toe => Landing - new Point(0, PierLength);
        public const float Reach = 1.9f, CargoRadius = 0.30f, CargoHalfHeight = 0.33f, CargoKg = 16;
        public const float CargoBevel = 0.055f;
        // Distance from the cargo axis to the hand rail, and the tube's cross-section radius in metres.
        public const float RailRadius = CargoRadius * 0.9f, RailThickness = CargoRadius * 0.094f;
        // Unit facing, with -1 for the left hand and +1 for the right.
        public static Point RailOffset(Point forward, int side) =>
            (forward.Right * (side * 0.6f) - forward * 0.8f) * RailRadius;

        public const float Lip = 0.115f, GripHeight = 0.71f, StowReach = 1.78f;

        // Bottom of the vessel above the carrier's feet and the axis of
        // the load in a settled two-handed carry. The tube itself sits
        // another CargoHalfHeight above this, at the sailor's waist.
        public const float CarryBottom = .575f;
        public static Point CarryAt(Point facing) => facing * .74f + facing.Right * .15f;
        // Ticks from starting a two-handed reach to taking the load.
        public const int ReachDuration = 11;
        public const int Journey = 9 * Rules.Hz, Open = Rules.Hz + Rules.Hz / 4;
        public readonly Point Landing;
        public readonly Wharf Wharf;
        public readonly bool Davits;
        public Harbor(Point landing, int bays = IssuedBays, Wharf wharf = default, bool davits = false)
        {
            if (!landing.Finite) throw new ArgumentException("Invalid landing");
            if (bays != IssuedBays && (bays < WorkingBays || bays > MaxBays))
                throw new ArgumentOutOfRangeException(nameof(bays));
            if (bays == IssuedBays && wharf.Count != 0) throw new ArgumentException("No working frontage");
            Wharf = wharf;
            Davits = davits;
            addedBays = (byte)(bays - IssuedBays);
            Landing = landing;
        }
        public int Crossing => Davits ? Tender.Passage : Journey;
        public float LaunchHalfLength => Davits ? Tender.HalfLength : BoatHalfLength;
        public float LaunchHalfWidth => Davits ? Tender.HalfBeam : BoatHalfWidth;
        public Point Berth => Landing - new Point(0, PierLength + LaunchHalfLength);
        public Point Ship
        {
            get
            {
                // Keep the originally sounded datum, including its float
                // evaluation order, for the keel and every saved crew seat.
                Point berth = Landing - new Point(0, PierLength + BoatHalfLength);
                return berth - new Point(0, LaunchRun) - new Point(0, BoatHalfLength + ShipHalfLength);
            }
        }
        public BoatPose Passage(float phase)
        {
            if (!(phase >= 0 && phase <= 2*Crossing)) throw new ArgumentOutOfRangeException(nameof(phase));
            if (Davits) return Tender.Fit(this, phase);
            float u = Math.Min(phase, 2 * Journey - phase) / Journey;
            return new BoatPose(Berth - new Point(0, LaunchRun * (1 - Rules.Ease(u))), Deck);
        }
        public Point Boat(int phase)
        {
            if ((uint)phase >= 2*Crossing) throw new ArgumentOutOfRangeException(nameof(phase));
            return Passage(phase).Center;
        }
        public float BoatFloor(int phase) => Passage(phase).Sole;
        public float BoatStanding(Point p, int phase) => Passage(phase).Floor(p);
        public bool HeadToPier(int phase) => phase < Crossing;
        public float Fall(int phase) => Passage(phase).Paid;
        public Point Recall(int phase) => phase == 0 ? Berth + new Point(0, LaunchHalfLength + .64f) :
            Ship + (Davits ? Tender.Bell : new Point(0, ShipHalfLength - .58f));
        public Point Cradle => Ship + new Point(1.62f, 3.05f);
        public Point Seat(int id)
        {
            // Keep the starboard hand by the anchor tackle and out of
            // the turn from the davits to the cradle. A sailor who stays
            // aboard can keep this station through the whole expedition.
            if (Davits && id == 1)
            {
                var anchor = ShipLayout.Cathead;
                return Ship + (anchor.Center - anchor.Half - new Point(.32f, .8f));
            }
            return Ship + new Point((id & 1) == 0 ? -.68f : .68f, 4 + 1.6f * (id / 2));
        }
        public bool OnBoat(Point p, int phase, float padX = 0, float padZ = 0)
        {
            if ((uint)phase >= 2*Crossing) throw new ArgumentOutOfRangeException(nameof(phase));
            return Passage(phase).Contains(p,padX,padZ);
        }
        public bool OnPier(Point p, float pad = 0)
        {
            if (p.Z > Landing.Z + pad || p.Z < Landing.Z - PierLength - pad) return false;
            float across = MathF.Abs(p.X - Landing.X);
            if (across <= PierHalfWidth + pad) return true;
            if (across > PierHalfWidth + PierHouse.Depth + pad) return false;
            for (int i = 0; i < Wharf.Count; i++)
                if (Wharf.House(this, i).Floor.Contains(p, pad + .0001f)) return true;
            return false;
        }
        public bool OnShip(Point p)
        {
            Point d = p - Ship;
            return MathF.Abs(d.Z) <= ShipHalfLength && (MathF.Abs(d.X) <= Beam(d.Z) ||
                Davits && d.X < 0 && d.X >= Tender.Offset + Tender.HalfBeam &&
                MathF.Abs(d.Z - Tender.Station) <= Tender.Gap);
        }

        // Longitudinal offsets and half-beam. Interpolate along the actual hull.
        static readonly float[] Stations = { -10.5f,-9.6f,-8.4f,-6.95f,-5.1f,-2.35f,1.5f,4.5f,
                                              6,7,7.8f,8.4f,8.9f,9.3f,9.65f,10,10.5f };
        static readonly float[] Widths = { 2.24f,2.5f,2.75f,2.96f,3.12f,3.25f,3.25f,3.14f,
                                          2.98f,2.78f,2.54f,2.29f,2.04f,1.79f,1.55f,1.31f,1.31f };
        // Half the launch's width, bow at the far end.
        public static float LaunchBeam(float z)
        {
            float t = z / BoatHalfLength;
            return BoatHalfWidth * (1 - .215f * t * t * t * t - .055f * t);
        }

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

    // Measurements in metres for the same crew member in the room and the
    // player. Breadth scales the shoulders. Leave a millimetre of elbow flex.
    public readonly struct CrewReach
    {
        public readonly float Height, Breadth, HalfShoulders, ArmReach;

        public CrewReach(ulong seat)
        {
            Height = 1.55f + 0.35f * Rules.Unit(seat, 0x43);
            Breadth = 0.89f + 0.26f * Rules.Unit(seat, 0x44);
            HalfShoulders = Height * Breadth * 0.112f;
            ArmReach = Height * 0.396f - 0.001f;
        }

        // A deep knee bend with the trunk inclined from the hips. The
        // shoulder advances with the facing while the feet stay planted.
        public Point LowShoulder(Point at, float y, Point forward, int side, out float height)
        {
            height = y + Height * 0.49f;
            return at + forward * (Height * 0.22f) + forward.Right * (side * HalfShoulders);
        }

        // For a handle on the ground below a bank, fold the trunk forward
        // over bent knees. Both arms still use a single shoulder line.
        public Point FoldedShoulder(Point at, float y, Point forward, int side, out float height)
        {
            height = y + Height * .395f;
            return at + forward * (Height * .322f) + forward.Right * (side * HalfShoulders);
        }

        // Settled under load. The hips move back while the trunk and
        // shoulder advance. Both hands must use the same posture.
        public Point StandingShoulder(Point at, float y, Point forward, int side, out float height)
        {
            height = y + Height * (0.490f + 0.261f);
            return at + forward * (Height * (-0.027f + 0.054f + 0.047f)) +
                   forward.Right * (side * HalfShoulders);
        }
    }
}
