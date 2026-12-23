using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What is made of stock cut to measure: the shoes of a wheel, and a cask.
    internal sealed partial class Fittings
    {
        // Draw the end of each iron shoe down to a worn edge. The edge
        // bears on the sill at zero. The socket sits behind both lower ties.
        void Shoe(Vector3 p, float pitch, float depth)
        {
            var at = p + Y * .223f;
            var w = X * (pitch * .303f);
            var d = Z * (depth - .064f);
            var heel = w * .32f;
            var toe = d * .25f;
            var a = p - heel + toe;
            var b = p + heel + toe;
            var c = p + heel - toe;
            var e = p - heel - toe;
            Face(a, b, at + w + d, 0x495558, Metal, at - w + d);
            Face(b, c, at + w - d, 0x593f32, Metal, at + w + d);
            Face(c, e, at - w - d, 0x536362, Metal, at + w - d);
            Face(e, a, at - w + d, 0x674935, Metal, at - w - d);
            Face(a, e, c, Iron, Metal, b);
            Stock(at + Y*.06f, X*(pitch*.607f), Y*.137f, Z*(2*depth-.127f), 0x684636, Metal);
            Stock(p + Y*.37f, X*(pitch*.56f), Y*.037f, Z*(2*depth-.113f), 0xb67743, Metal);
        }

        // The physics cylinder is the outside of a bound cask. Form the
        // bilge by steaming the staves, then drive two pairs of hoops on
        // from the ends. The top head sits in a croze below the stave tips.
        public static Fittings Barrel()
        {
            var f = new Fittings();
            const float h = Foundations.CaskHeight, r = Foundations.CaskRadius;
            const float head = h - .048f;
            const int count = 18;
            float Radius(float t) => r - .003f - .079f * (2*t - 1) * (2*t - 1);
            Vector3 Ray(int i)
            {
                float a = (i % count) * (2 * PI / count);
                return Z * Cos(a) + X * Sin(a);
            }

            uint[] oak = { 0x84502b, 0x734327, 0x965833, 0x643d25, 0x884e2a };
            for (int i = 0; i < count; ++i)
            {
                Vector3 a = Ray(i), b = Ray(i + 1);
                Vector3 mid = Vector3.Normalize(a + b);
                uint color = oak[(i * 7 + i / 3) % oak.Length];
                byte panel = (byte)(DistrictPanels.CrossGrain | ((i & 3) << 6));
                // A shallow groove between boards, shaded down to the join.
                Vector3 start = Vector3.Lerp(a, b, .021f), end = Vector3.Lerp(b, a, .021f);
                Vector3 Tip(float t, Vector3 ray) => Y * (h * t) + ray * Radius(t);
                Vector3 lip = Tip(0, start), right = Tip(0, end);
                Vector3 root = Tip(0, a) - a * .004f, tail = Tip(0, b) - b * .004f;
                f.Face(default, tail, root, Dark, Wood);
                f.Face(root, tail, right, Dark, Wood, lip);
                for (int j = 1; j <= 8; ++j)
                {
                    float t = j * .125f;
                    Vector3 x = Tip(t, start), z = Tip(t, end);
                    Vector3 lo = Tip(t, a) - a * .004f, hi = Tip(t, b) - b * .004f;
                    f.Face(root, lip, x, Dark, Wood, lo);
                    f.Face(lip, right, z, color, Wood, x, panel);
                    f.Face(right, tail, hi, 0x593622, Wood, z);
                    root = lo; lip = x; right = z; tail = hi;
                }
                Vector3 innerL = Y * h + a * .265f, innerR = Y * h + b * .265f;
                Vector3 seatL = Y * head + a * .266f, seatR = Y * head + b * .266f;
                f.Face(innerL, lip, right, i % 2 == 0 ? Ash : 0xa76b3c, Wood, innerR);
                f.Face(innerL, root, lip, Dark, Wood);
                f.Face(innerR, right, tail, Dark, Wood);
                f.Face(seatR, seatL, innerL, Dark, Wood, innerR, panel);
                f.Face(Y * head, seatL, seatR, 0x69442a, Wood);

                void Hoop(float center, float breadth, uint finish, int join)
                {
                    float low = center - breadth / 2, high = center + breadth / 2;
                    float bottom = Min(r, Radius(low / h) + .008f);
                    float top = Min(r, Radius(high / h) + .008f);
                    var p = Y * low + a * bottom;
                    var q = Y * low + b * bottom;
                    var x = Y * high + a * top;
                    var z = Y * high + b * top;
                    f.Face(p, q, z, finish, Metal, x);
                    f.Face(p, p - .016f*a, q - .016f*b, Iron, Metal, q);
                    f.Face(x, z, z - .016f*b, finish, Metal, x - .016f*a);
                    if (i == join)
                    {
                        Vector3 pin = (p + q + x + z) * .25f;
                        f.Rod(pin - mid*.004f, pin + mid*.008f, .013f, .009f, Copper, Metal, 7);
                    }
                }
                Hoop(.047f, .047f, Iron, 3);
                Hoop(.252f, .055f, 0x35625b, 16);
                Hoop(h - .252f, .055f, 0x366867, 3);
                Hoop(h - .047f, .047f, Iron, 16);
            }
            // End boards butt against the croze. The bung is off-centre,
            // leaving the clear heel of the adze on the opposing side.
            for (int row = -2; row <= 2; ++row)
            {
                float x = (row + .5f)*.092f;
                float z = Sqrt(.264f*.264f-x*x);
                f.Stock(Y*(head+.003f)+X*x, X*.005f, Y*.006f, Z*(2*z), Dark, Wood);
            }
            var bung = Y * head + X * .186f;
            f.Rod(bung, bung + Y * .012f, .041f, .038f, Scale, Metal, 10);
            f.Rod(bung + Y * .011f, bung + Y * .021f, .031f, .029f, Ash, Wood, 10);
            return f;
        }
    }
}
