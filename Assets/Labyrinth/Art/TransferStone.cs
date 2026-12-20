using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Replace exactly the interrupted length of timber and its iron
        // shoe. The seven exposed ends die into the edges of this seat.
        void TransferStone(V root, V u, V n, float low, float high, float depth, int iron, int bronze, int rub)
        {
            const float left = .241f, right = 1.061f, front = .61f;
            V At(float x, float y, float z) => root + u * x + n * z + Y * y;
            void Shoulder(float y, V up)
            {
                V a = At(left, y, front), b = a;
                void Strip(float x, float z)
                {
                    V c = At(x, y, z), d = At(x, y, front);
                    if (a == b) Tri(a, c, d, up, iron, Metal);
                    else Panel(a, c, d, b, up, Tint(iron, .63f), Metal, iron);
                    a = c;
                    b = d;
                }
                Strip(.31f, .54f);
                Strip(.629f, .54f);
                Strip(.713f, .396f);
                Strip(.799f, .511f);
                Strip(.934f, .511f);
                Strip(.992f, .396f);
                Strip(right, depth);
            }
            Shoulder(low, -Y);
            Shoulder(high, Y);
            Panel(At(right, low, front), At(right, low, depth), At(right, high, depth),
                  At(right, high, front), u, iron, Metal, bronze);

            const float x = District.TransferInset, y = District.TransferHeight;
            V center = At(x, y, District.TransferBack);
            V back = At(x, y, front), face = At(x, y, .629f);
            V Border(int i) => i switch
            {
                <= 3 => At(right, y + (high - y) * (i / 3f), front),
                <= 9 => At(right + (left - right) * ((i - 3) / 6f), high, front),
                <= 15 => At(left, high - (high - low) * ((i - 9) / 6f), front),
                <= 21 => At(left + (right - left) * ((i - 15) / 6f), low, front),
                _ => At(right, low + (y - low) * ((i - 21) / 3f), front)
            };
            V Ray(int i)
            {
                float angle = Tau * ((i % 24) - .5f) / 24;
                return u * Cos(angle) + Y * Sin(angle);
            }
            // Twenty-four flats put the inner surface just over 339 mm
            // from the axle. The wheel sweeps 322 mm. Its bearing runs
            // against the dark plate visible between the moving spokes.
            const float outer = .39f, inner = .342f;
            int bed = Tint(iron, .41f);
            V a = Ray(0);
            for (int i = 0; i < 24; ++i)
            {
                V b = Ray(i + 1), radial = V.Normalize(a + b);
                V p = face + a * outer, q = face + b * outer;
                V r = face + b * inner, s = face + a * inner;
                Panel(Border(i), Border(i + 1), back + b * outer, back + a * outer, n, iron, Metal, bed);
                Panel(back + a * outer, back + b * outer, q, p, radial, iron, Metal, bronze);
                if (i % 6 == 0)
                    Keeper(p, q, r, s, face + radial * .364f, radial, V.Normalize(b - a), n, iron, bronze);
                else Panel(p, q, r, s, n, bronze, Metal, rub);
                Panel(center + a * inner, center + b * inner, r, s, -radial, bed, Metal, bronze);
                Tri(center, center + a * inner, center + b * inner, n, bed, Metal);
                a = b;
            }
        }

        // Cut the bolt head out of the collar. A cap laid on top of
        // a second, complete ring would leave two coincident faces.
        void Keeper(V a, V b, V c, V d, V p, V outwards, V along, V n, int iron, int bronze)
        {
            V cap = p + n * .016f;
            V side = (a + b) * .5f, edge = outwards * .018f;
            for (int i = 1; i <= 8; ++i)
            {
                V next = i switch
                {
                    1 => b, 2 => (b + c) * .5f, 3 => c, 4 => (c + d) * .5f,
                    5 => d, 6 => (d + a) * .5f, 7 => a, _ => (a + b) * .5f
                };
                float angle = Tau * (i % 8) / 8;
                V lip = (outwards * Cos(angle) + along * Sin(angle)) * .018f;
                Panel(side, next, p + lip, p + edge, n, bronze, Metal, Tint(bronze, .65f));
                Panel(p + edge, p + lip, cap + lip * .81f, cap + edge * .81f, edge + lip, iron, Metal, bronze);
                Tri(cap, cap + lip * .81f, cap + edge * .81f, n, iron, Metal);
                side = next; edge = lip;
            }
        }
    }
}
