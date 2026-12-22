using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // The same results as the framework's Math and MathF on the authority.
    // IL2CPP checks those classes before every call and never inlines them.
    // A survey makes hundreds of millions of these calls on a small CPU share.
    public static class Scalar
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Max(float a, float b) => a > b ? a : a <= b ? b : a + b; // NaN stays NaN

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Min(float a, float b) => a < b ? a : a >= b ? b : a + b;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Max(int a, int b) => a > b ? a : b;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Min(int a, int b) => a < b ? a : b;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte Max(byte a, byte b) => a > b ? a : b;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Abs(float a) => a <= 0 ? 0 - a : a;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Abs(int a) => a < 0 ? -a : a;

        // Survey coordinates stay far inside the range of an integer.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Floor(float a)
        {
            int whole = (int)a;
            return whole > a ? whole - 1 : whole;
        }
    }
}
