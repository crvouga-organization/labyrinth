using System.Numerics;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The joints of anything on two legs, in this order. Extras come after.
    internal static class Man
    {
        public const int Pelvis = 0, Chest = 1, Head = 2, Jaw = 3, ArmL = 4, ForeL = 5, HandL = 6, ArmR = 7, ForeR = 8, HandR = 9,
                         ThighL = 10, ShinL = 11, FootL = 12, ThighR = 13, ShinR = 14, FootR = 15, Extra = 16;
    }

    internal static class Cat
    {
        public const int Hips = 0, Chest = 1, Neck = 2, Head = 3, Jaw = 4, FrontL = 5, FrontR = 8, HindL = 11, HindR = 14, Tail = 17, Tip = 18, Extra = 19;
    }

    // Places and turns, short to write. The workshop builds this file too.
    internal static partial class Rig
    {
        public static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
        public static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        // Pitch nods forward, yaw turns to the right, roll leans to the left.
        public static Quaternion Q(float pitch, float yaw = 0, float roll = 0) => Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll);

        static Quaternion Basis(Vector3 along, Vector3 side)
        {
            Vector3 y = Vector3.Normalize(along), z = side - y * Vector3.Dot(side, y);
            z = z.LengthSquared() < 1e-8f ? Vector3.Normalize(Vector3.Cross(y, Abs(y.X) < .9f ? X : Z)) : Vector3.Normalize(z);
            Vector3 x = Vector3.Cross(y, z);
            return Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
        }

        // Turns what rested along one way, with its bend to one side, into another.
        public static Quaternion Aim(Vector3 rest, Vector3 bend, Vector3 to, Vector3 side) =>
            Quaternion.Normalize(Basis(to, side) * Quaternion.Conjugate(Basis(rest, bend)));
    }
}
