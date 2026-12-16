namespace Labyrinth.Migration.Checkpoints
{
    // All positions in the saved world frame, metres. Linear velocities in
    // m/s, angular in rad/s. The exported references are gameplay roles.
    public sealed record Xz(float X, float Z);
    public sealed record Xyz(float X, float Y, float Z);
    public sealed record Orientation(float X, float Y, float Z, float W);
    public sealed record Transform(Orientation Rotation, Xyz Position);
    public sealed record Velocity(Xyz Linear, Xyz Angular);
    public enum MotionKind { Dynamic, Fixed, KinematicPosition, KinematicVelocity }
    [System.Flags]
    public enum Axes : byte
    {
        None = 0, MoveX = 1, MoveY = 2, MoveZ = 4, RotateX = 8, RotateY = 16, RotateZ = 32
    }
    public enum ShapeKind { Ball, Box, Capsule, Cylinder, RoundedBox, RoundedCylinder, Ground, Compound, Rock }
    public sealed record Body(string Role, MotionKind Kind, bool Enabled, bool Sleeping,
        Transform Pose, Transform Target, Velocity Velocity, Velocity Integrated,
        Axes LockedAxes, float MassKg, Xyz CenterOfMass, Xyz InverseInertiaRoot, Orientation InertiaFrame,
        float LinearDamping, float AngularDamping, float GravityScale, Xyz ForceN, Xyz TorqueNm,
        bool Continuous, float PredictionM, ContactShape[] Shapes);
    public sealed record ContactShape(ShapeKind Kind, float[] Parameters, Transform LocalPose,
        float? DensityKgPerM3, float? MassKg, float Friction, float Restitution,
        uint Groups, uint Filter, uint SolverGroups, uint SolverFilter);
    public sealed record Limit(float Minimum, float Maximum, float Impulse);
    public sealed record Motor(float Speed, float Position, float Stiffness, float Damping,
        float MaximumForce, float Impulse, bool ForceBased);
    public enum GuideKind { Vertical, Hinge, Rail }
    // Travel and speed use metres for the slides, radians for the hinges.
    // A rail also has free vertical motion, retained on its body.
    public sealed record Constraint(string Role, GuideKind Kind, Transform Anchor, Transform LocalAnchor,
        Transform LocalBody, float Travel, float Speed, Limit Stop, Motor Drive, bool Contacts, float[] Impulses);
    public sealed record Support(string Role, string[] Supported, float LoadKg, Transform Pose, ContactShape Shape);
    public sealed record Fitting(string Parent, Transform Pose, ContactShape Shape);
    public sealed record Bearing(string First, string Second, Xyz Normal, float ImpulseNs);
    public sealed record Rock(int TileX, int TileZ, ushort Instance, byte Model, byte Sixteenths, Transform Pose);
    public sealed record Mechanisms(Body[] Bodies, Constraint[] Constraints, Support Plate, Support Pan,
        Fitting Cradle, Fitting Pier, Fitting Runner, Rock[] Rocks, Bearing[] Contacts);
}
