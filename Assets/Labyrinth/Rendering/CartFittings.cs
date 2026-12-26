using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // A broad plinth takes the wash, with a battered pier and a
        // flared pan above the high water line. Leave the hearth footprint
        // clear outside the original three-quarter metre radius.
        public static Fittings FireStand(in FireSupport bearing)
        {
            var f = new Fittings();
            float top = bearing.Lift, low = bearing.Bottom;
            float cap = top - .20f;
            f.Masonry(Y * (low + .16f), 1.05f, .32f, 1.05f, Shade, .086f, .10f);
            int courses = (int)MathF.Ceiling((cap - low - .32f) / .27f);
            float rise = (cap - low - .32f) / courses;
            for (int i = 0; i < courses; ++i)
            {
                float y = low + .32f + (i + .5f) * rise;
                float span = .88f - i * (.13f / courses);
                f.Masonry(Y * y, span, rise - .004f, span, i % 2 == 0 ? Pale : Shade, .076f, .038f);
            }
            f.Masonry(Y * (cap + .032f), .96f, .076f, .96f, Pale, .068f, -.08f);
            f.Turned(Y * top, 16, Wrought, Metal,
                (0, -.15f), (.34f, -.15f), (.468f, -.098f), (.557f, .022f), (.582f, .034f),
                (.58f, .066f), (.537f, .072f), (.495f, .032f), (.38f, -.005f), (0, -.005f));
            for (int i = 0; i < 8; ++i)
            {
                float r = i * MathF.PI / 4;
                Vector3 side = X * MathF.Sin(r) + Z * MathF.Cos(r);
                var a = Y * top + side * .545f;
                f.Rod(a - Y * .027f, a - Y * .027f + side * .031f, .014f, .016f, Bronze, Metal, 6);
                f.Rod(a - side * .112f, Y * (top + .182f) + side * .095f, .043f, .033f, Char, Wood, 7);
            }
            return f;
        }

        // A compact pushcart. Stow the sack of heavier goods between
        // the wheels, keep the mouth of the top sack within arm's reach.
        // In a flood court, stone chocks and skids make a place to brace.
        public static Fittings TradeCart(Peddler cart)
        {
            var f = new Fittings();
            float baseY = cart.Crib;
            const float x = Peddler.SackX, z = Peddler.SackZ;
            // The bindings sit outboard of the axle. Inset the wheel
            // track so the two chocks stay inside the pitch on a bend.
            const float track = x - .056f;
            var axle = new Vector3(track, baseY + .25f, z);
            if (cart.Flood)
            {
                foreach (int side in Sides)
                {
                    var bed = new Vector3(track + side * .293f, baseY, z);
                    f.Masonry(bed - Y * ((baseY + .16f) / 2), .131f, baseY + .155f, .595f, Shade, .032f);
                    foreach (int end in Sides)
                        f.Block(bed + Z * (.21f * end) + Y * .047f, .127f, .10f, .11f, Heart, Wood, .01f);
                }
            }
            f.Rod(axle - X * .334f, axle + X * .334f, .047f, .047f, Iron, Metal, 7);
            foreach (int side in Sides)
            {
                var hub = axle + side * X * .293f;
                f.Rod(hub - X * .031f, hub + X * .031f, .25f, .25f, Oak, Wood, 12);
                f.Rod(hub + side * X * .031f, hub + side * X * .055f, .066f, .059f, Bronze, Metal, 8);
                foreach (int end in Sides)
                {
                    var bolt = axle + side * .25f * X + end * .225f * Z;
                    f.Block(bolt + .242f * Y, .053f, .546f, .065f, Heart, Wood, .008f);
                }
            }
            for (int j = 0; j < 4; ++j)
                f.Block(axle + (.071f + j * .129f) * Y, .5f, .128f, .475f, (j & 1) == 0 ? Cedar : Oak, Wood, .009f);
            f.Block(new Vector3(x, baseY + Peddler.SackY - .012f, z), .537f, .032f, .524f, Cedar, Wood, .006f);
            f.Sack(new Vector3(x, baseY + Peddler.SackY, z), Peddler.SackSize, Canvas);
            f.Sack(new Vector3(.382f, baseY, .388f), .147f, Wine);
            if (cart.Flood) f.Masonry(new Vector3(.382f, baseY * .5f, .388f), .349f, baseY, .34f, Shade, .041f);
            var rail = new Vector3(Peddler.RailX, baseY + Peddler.RailY, z);
            foreach (int end in Sides)
            {
                var a = rail + Z * (end * .207f);
                f.Rod(a, a - .175f * Y + .092f * X, .019f, .027f, Wrought, Metal, 6);
            }
            f.Rod(rail - .251f * Z, rail + .251f * Z, .024f, .023f, Oak, Wood, 8);
            var stake = new Vector3(.605f, baseY, -.31f);
            f.Rod(stake + .348f * Y, stake + 2 * Y, .025f, .02f, Oak, Wood, 6);
            f.Rod(stake + 1.96f * Y, stake + 2 * Y + .206f * Z, .014f, .012f, Iron, Metal, 6);
            f.Lamp(stake + 1.665f * Y + .198f * Z, 1);
            return f;
        }
    }
}
