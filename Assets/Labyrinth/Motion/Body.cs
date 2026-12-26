using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // The game owns every root, support and handle. All dimensions here are metres.
    public readonly struct BodyShape
    {
        public readonly ulong Identity;
        public readonly float Height, Shoulders, Hips, Thigh, Shin, Arm, Forearm;
        internal readonly CrewReach Crew;
        public float Ankle => Height * 0.048f;

        // Side of the renderer's cube about the pelvis, in metres.
        public float DrawSize => Height * 1.7f;

        public BodyShape(ulong identity, float height, float breadth = 1f)
        {
            if (!(height >= .98f && height <= 2.25f && breadth >= 0.75f && breadth <= 1.35f))
                throw new ArgumentOutOfRangeException(nameof(height));
            Identity = identity;
            Crew = default;
            Height = height;
            Shoulders = height * breadth * 0.224f;
            Hips = height * breadth * 0.115f;
            Thigh = height * (0.24f + 0.019f * Rules.Unit(identity, 0x41));
            Shin = height * 0.491f - Thigh;
            Arm = height * (0.179f + 0.011f * Rules.Unit(identity, 0x42));
            Forearm = height * 0.396f - Arm; // Includes the palm to the centre of a grip.
        }

        BodyShape(ulong identity, CrewReach crew) : this(identity, crew.Height, crew.Breadth)
        {
            Crew = crew;
            Shoulders = 2 * crew.HalfShoulders;
            Forearm = crew.ArmReach + 0.001f - Arm;
        }

        public static BodyShape For(ulong identity) => new BodyShape(identity, new CrewReach(identity));

        public static BodyShape Resident(ulong face, float height) =>
            new BodyShape(face, height, 0.89f + 0.22f * Rules.Unit(face, 0x44));
    }

    // A surveyed surface or a measured plane. Origin and Yaw describe the support,
    // independent of the sample point. A boat's changing world XZ is its Origin.
    public readonly struct FootSupport
    {
        public readonly Point At, Gradient, Origin;
        public readonly float Y, Yaw;
        public readonly ulong Id;
        readonly IIsland ground;

        public FootSupport(Point at, float y, Point gradient = default, ulong id = 0,
                           Point origin = default, float yaw = 0)
        {
            if (!at.Finite || !origin.Finite || !gradient.Finite || !Rules.Finite(y) || !Rules.Finite(yaw))
                throw new ArgumentException("Invalid foot support");
            At = at; Y = y; Gradient = gradient; Id = id; Origin = origin; Yaw = yaw; ground = null;
        }

        public static FootSupport Deck(Point origin, ulong id = 1) =>
            new FootSupport(origin, Harbor.Deck, default, id, origin);

        public static FootSupport Ship(Harbor harbor, Point at, float bottom)
        {
            Point local = at - harbor.Ship;
            float y = ShipLayout.Bearing(local, bottom);
            bool stair = ShipLayout.InHatch(local) && local.Z > ShipLayout.Toe && local.Z < ShipLayout.Head;
            Point grade = stair ? new Point(0, ShipLayout.Grade) : default;
            return new FootSupport(at, y, grade, 2, harbor.Ship);
        }

        // A launch under way, tilted as it lies on the water.
        public static FootSupport Deck(Point origin, in Ride ride, ulong id = 1) =>
            new FootSupport(origin, Harbor.Deck + ride.Heave, new Point(-ride.Roll, ride.Pitch), id, origin);

        public static FootSupport Boat(in BoatPose craft, in Ride ride, Point at)
        {
            var local = craft.Local(at);
            float rise = craft.Davits && local.Z > craft.Heel && local.Z < Tender.Head ? craft.Slope : 0;
            Point grade = craft.Forward*(ride.Pitch+rise)-craft.Forward.Right*ride.Roll;
            return new FootSupport(at, craft.Floor(at)+ride.Lift(local), grade, 1, craft.Center, craft.Yaw);
        }

        FootSupport(IIsland ground, Point at, Point gradient) : this(at, ground.Sample(at).Y, gradient) =>
            this.ground = ground;

        // For unbuilt terrain only. A resolved support overrides this on stairs, decks and bridges.
        public static FootSupport Ground(IIsland island, Point at)
        {
            const float d = 0.11f;
            var dx = new Point(d, 0);
            var dz = new Point(0, d);
            var gradient = new Point(island.Sample(at + dx).Y - island.Sample(at - dx).Y,
                                     island.Sample(at + dz).Y - island.Sample(at - dz).Y) * (0.5f / d);
            return new FootSupport(island, at, gradient);
        }

        // Keep the tangent for the drift of a prop. A planted sole may
        // be half a pace beyond it, across a crest or a change of grade.
        public float Height(Point at) => Y + Gradient.Dot(at - At);
        internal float SoleHeight(Point at) => ground == null ? Height(at) : ground.Sample(at).Y;
        internal Vector3 Normal => Vector3.Normalize(new Vector3(-Gradient.X, 1, -Gradient.Z));
        internal Point Local(Point world)
        {
            Point along = Point.Forward(Yaw);
            return new Point((world - Origin).Dot(along.Right), (world - Origin).Dot(along));
        }
        internal Point World(Point local)
        {
            Point along = Point.Forward(Yaw);
            return Origin + along.Right * local.X + along * local.Z;
        }
    }

    public readonly struct Handholds
    {
        public readonly Vector3 Left, Right;
        public readonly bool Active;
        internal readonly float Progress;
        internal readonly Point RailForward;
        internal bool OnRail => RailForward.Squared > 0.5f;
        public Handholds(Vector3 left, Vector3 right) : this(left, right, default) { }

        Handholds(Vector3 left, Vector3 right, Point railForward, float progress = 1)
        {
            if (!Rules.Finite(left.LengthSquared()) || !Rules.Finite(right.LengthSquared()) ||
                !(progress > 0 && progress <= 1))
                throw new ArgumentException("Invalid handholds");
            Left = left; Right = right; Active = progress == 1; Progress = progress; RailForward = railForward;
        }

        // The continuous bronze rail permits a grip from any side. Facing is the
        // carrier's yaw. Only a confirmed transfer supplies the final contact.
        public static Handholds Tideglass(Point at, float bottom, float facing, float progress = 1)
        {
            Point ahead = Point.Forward(facing);
            float y = bottom + Harbor.CargoHalfHeight;
            return new Handholds(BodyMotion.XYZ(at + Harbor.RailOffset(ahead, -1), y),
                                 BodyMotion.XYZ(at + Harbor.RailOffset(ahead, 1), y), ahead, progress);
        }
    }

    public struct BodyInput
    {
        public Point Position, Velocity, Gaze, Wind; // m/s relative to support, gaze direction, m/s
        public float Bottom, Yaw, Pitch, LoadKg, Rain, Fatigue, Speaking;
        public float Acknowledging;       // 0 at rest, 1 at the bottom of a listening nod
        public float Hurt;                 // 0 whole, 1 hardly standing
        public float Cheer, Alarm;         // -1 glum to 1 glad, 0 calm to 1 startled
        public Point Blow;                 // the way a hit throws the body, 1 as it lands and then dying away
        public Point Dash;                 // the way of a dodge
        public float Dodge;                // 0 to 1 through a dodge, 0 outside one
        public float Kneel;                // height above the ground of what the hands tend, 0 when upright
        // A supported walk follows the same resolved phase as the sound
        // stream. Local turns and settling still choose their own stance.
        public float? WalkCycle;
        public FootSupport Left, Right;
        public Handholds Handles;
        internal LadderFlight Ladder;
        internal bool Lookout;
        internal float Mount;
        public HandWork Work;
        public LiftNet Net;
        public bool FromNet;
        public Point? FishBoard;
        public float Sorting;
        public Stint Stint;                // what a resident is busy with where they stand or sit
        public BedSupport Bed;
        public bool SittingUp;             // awake, hips supported by the mat
        public float? BedPhase;             // resolved fraction of sitting down and lying back
        internal Point? Thwart;
        internal float BenchHeight;
        internal BenchReach Touch;
        internal Boatman.Hold? PullLeft, PullRight;
        internal float Lean;
        public float Sip;             // fraction of a reach, drink and return
        public DiningPlace Dining;         // measured bench, or height zero on a loose stool
        public SpearMotion Spear;
        public bool Lantern;               // a lit one is carried
        public Condition Life;

        public BodyInput(Point at, float bottom, float yaw, Point velocity, FootSupport left, FootSupport right)
        {
            this = default;
            Position = at; Bottom = bottom; Yaw = yaw; Velocity = velocity;
            Left = left; Right = right;
        }

        // Other players see the confirmed sleeper settle into the
        // actual berth. Watching, looking around and waiting do not claim it.
        public void RestAboard(Harbor harbor, in Sailor sailor)
        {
            if (sailor.Life != Condition.Asleep || !ShipBerth.Beside(harbor, sailor, out var berth)) return;
            Settle(BedSupport.Aboard(berth));
        }

        public void RestAtInn(IIsland island, in Sailor sailor)
        {
            if (sailor.Life != Condition.Asleep || !GuestBed.Beside(island, sailor, out var bed)) return;
            Settle(new BedSupport(bed.Center, bed.Headward, bed.MatY, bed.Pillow, bed.PillowY));
        }

        void Settle(BedSupport bed)
        {
            Bed = bed;
            Velocity = default;
            Spear = default;
            Lantern = false;
        }

        public static BodyInput Crew(in Sailor sailor, Point relativeVelocity, FootSupport left, FootSupport right)
            => new BodyInput(sailor.Position, sailor.Y, sailor.Yaw, relativeVelocity, left, right)
            {
                Life = sailor.Life, Pitch = sailor.Pitch, Speaking = sailor.Voice * 0.01f,
                WalkCycle = sailor.FootPhase > 0 ? Walking.Unpack(sailor.FootPhase) : null
            };
    }

    public readonly struct FootPose
    {
        public readonly Vector3 Hip, Knee, Ankle, Sole, Normal, Forward;
        public readonly float Pressure;
        internal readonly float Roll;       // radians, positive with the heel up and the toes still down
        public readonly bool Planted, Landed;
        internal FootPose(Vector3 hip, Vector3 knee, Vector3 ankle, Vector3 sole,
                          Vector3 normal, Vector3 forward, float pressure, bool planted, bool landed, float roll = 0)
        {
            Hip = hip; Knee = knee; Ankle = ankle; Sole = sole;
            Normal = normal; Forward = forward; Pressure = pressure; Planted = planted; Landed = landed;
            Roll = roll;
        }
    }

    public readonly struct ArmPose
    {
        public readonly Vector3 Shoulder, Elbow, Hand;
        public readonly float GripError;
        internal ArmPose(Vector3 shoulder, Vector3 elbow, Vector3 hand, float error)
        {
            Shoulder = shoulder; Elbow = elbow; Hand = hand; GripError = error;
        }
    }

    public struct BodyPose
    {
        public Vector3 Pelvis, Chest, Neck, Head;
        public Vector3? BasketRim;
        public Handline Line;
        public bool Catch;
        public Vector3 SpearAxis;
        // How far loose cloth and long hair hang from plumb. Radians, in the body's own frame.
        public Vector3 Trail;
        internal Point RailForward;
        internal Vector3 LeftRung, RightRung;
        internal float List;                // radians, positive with the right hip high
        public Expression Face;
        public Stint Doing;                 // the tool in hand, which can outlast the wish by a moment
        public BodyTool Tool;
        public LanternPose Lantern;
        public float Seated;                // 1 resting on a seat
        public bool OnBench;                // the hall already supplies the seat
        internal Vector3 Tumble, TumbleAbout; // the whole body turned, axis times radians, and the point it turns about
        public float Recline;
        public float HipYaw, ChestYaw, HeadYaw, HeadPitch, EyeYaw, EyePitch, Blink, Mouth, Effort, Grip;
        public FootPose LeftFoot, RightFoot;
        public ArmPose LeftArm, RightArm;
        public Condition Life;
    }
}
