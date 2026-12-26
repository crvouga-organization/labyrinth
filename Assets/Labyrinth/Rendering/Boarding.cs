using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        const float AxeTurn = .46f;

        // Weapons share the spear's grip: +Z runs out through the closed fist.
        public static Fittings Weapon(Ware ware)
        {
            if (ware == Ware.Spear) return Spear();
            var f = new Fittings();
            switch (ware)
            {
                case Ware.Axe:
                    var axe = new Fittings();
                    axe.BoardingAxe();
                    f.Add(axe, default, roll: AxeTurn);
                    break;
                case Ware.Maul:
                    f.Rod(-Z * .14f, Z * .66f, .024f, .022f, Heart, Wood);
                    f.Rod(-Z * .06f, Z * .12f, .029f, .029f, Dark, Matte);
                    f.Rod(Z * .62f - Y * .115f, Z * .62f + Y * .115f, .058f, .058f, 0x56646a, Metal, 8);
                    foreach (int s in Sides) f.Rod(Z * .62f + Y * (s * .115f), Z * .62f + Y * (s * .14f), .064f, .054f, Iron, Metal, 8);
                    f.Rod(Z * .54f, Z * .7f, .034f, .034f, Brass, Metal, 8);
                    break;
                case Ware.Count: // the rivals' cudgel
                    f.Rod(-Z * .1f, Z * .3f, .02f, .026f, Oak, Wood);
                    f.Rod(Z * .3f, Z * .56f, .026f, .05f, Oak, Wood);
                    f.Rod(Z * .46f, Z * .5f, .052f, .054f, Iron, Metal);
                    break;
                case Ware.Cutlass: case Ware.Billhook: f.Hooked(ware); break;
                default:
                    f.Rod(-Z * .07f, Z * .06f, .02f, .019f, Dark, Wood);
                    f.Rod(Z * .06f, Z * .075f, .032f, .03f, Brass, Metal);
                    f.Face(Z * .07f + Y * .021f + X * .004f, Z * .07f - Y * .018f + X * .004f, Z * .25f - Y * .008f, 0xb9c4c2, Metal, Z * .2f + Y * .02f);
                    f.Face(Z * .07f - Y * .018f - X * .004f, Z * .07f + Y * .021f - X * .004f, Z * .2f + Y * .02f, 0x93a3a5, Metal, Z * .25f - Y * .008f);
                    break;
            }
            return f;
        }

        // Let an abandoned weapon lie on its broad face. Find the common
        // tangent under the grip and the working end, including ferrules,
        // knuckle bow and bindings. This is fitted once with the loose mesh.
        void LayWeapon(Ware ware, Vector3 center, float yaw)
        {
            var part = Weapon(ware);
            var fit = WeaponFit.Of(ware);
            float middle = (fit.Tip - fit.Butt) * .5f;
            float turn = ware == Ware.Spear ? 0 : PI * .5f - (ware == Ware.Axe ? AxeTurn : 0);
            float c = Cos(turn), s = Sin(turn), slope = 0;
            for (int pass = 0; pass < 8; pass++)
            {
                var heel = new Vector2(0, float.PositiveInfinity);
                var toe = heel;
                foreach (var vertex in part.Vertices)
                {
                    var p = vertex.Position;
                    float height = p.X * s + p.Y * c - slope * p.Z;
                    if (p.Z < middle)
                    {
                        if (height < heel.Y) heel = new Vector2(p.Z, height);
                    }
                    else if (height < toe.Y) toe = new Vector2(p.Z, height);
                }
                if (Abs(heel.Y - toe.Y) < .00001f) break;
                slope += (toe.Y - heel.Y) / (toe.X - heel.X);
            }
            var rotation = Matrix4x4.CreateFromYawPitchRoll(yaw, Atan(slope), turn);
            float floor = float.PositiveInfinity;
            foreach (var v in part.Vertices) floor = Min(floor, Vector3.Transform(v.Position, rotation).Y);
            var offset = Vector3.Transform(Z * middle, rotation);
            Add(part, rotation * Matrix4x4.CreateTranslation(center - new Vector3(offset.X, floor, offset.Z)));
        }

        // The concave heel leaves room between the bit and the haft. Two
        // iron straps run from the eye down to a pin through the timber.
        void BoardingAxe()
        {
            var fit = WeaponFit.Of(Ware.Axe);
            const float grip = Harbor.RailThickness;
            const uint steel = 0x465159, scale = 0x303943, honed = 0xbfc5bc;
            Rod(-Z * .116f, Z * .625f, .021f, .018f, 0x8b5432, Wood);
            Rod(-Z * fit.Butt, -Z * .10f, .028f, .031f, Iron, Metal);
            Rod(-Z * .115f, -Z * .105f, .031f, .032f, Brass);
            Rod(-Z * .10f, -Z * .072f, .03f, .022f, Cedar, Wood);
            Rod(-Z * .07f, Z * .145f, grip, grip, 0x482721, Matte, 12);
            // The turns of the binding above the index finger are worn
            // smooth. Two brass ferrules keep the ends of the leather in.
            foreach (float end in new[] { -.072f, .141f })
                Rod(Z * end, Z * (end + .011f), grip + .002f, grip + .002f, Bright);
            for (int i = 0; i < 5; i++)
            {
                float a = .072f + .014f * i;
                Rod(Z * a, Z * (a + .010f), grip + .001f, grip + .0004f, i == 4 ? Wine : Dark, Matte, 10, false, false);
            }
            Rod(Z * .152f, Z * .185f, .026f, .020f, Cedar, Wood);
            Rod(Z * .307f, Z * .333f, .0205f, .023f, Iron);
            Rod(Z * .314f, Z * .321f, .0225f, .023f, Brass);
            Rod(Z * .50f, Z * .62f, .028f, .028f, scale, Metal, 8);
            Rod(Z * .62f, Z * .634f, .022f, .020f, Ash, Wood, 8);
            foreach (int side in Sides)
            {
                Block(X * (side * .019f) + Z * .42f, .008f, .028f, .194f, scale, Metal, .002f);
                foreach (float z in new[] { .358f, .474f, .562f })
                {
                    var pin = X * (side * (z > .5f ? .027f : .022f)) + Z * z;
                    Rod(pin, pin + X * (side * .004f), .009f, .006f, Bright, Metal, 8, false);
                }
            }

            // The eye forks into a swept, four-sided pick and a flaring
            // blade. Forge the cheeks, the ground band and the cutting
            // edge as contiguous strips on both faces of the same iron.
            const int steps = 9;
            Vector3 Blade(int row, int k, int side)
            {
                float t = (float)k / steps;
                float curve = 4 * t * (1 - t);
                float edge = -.13f - (fit.Radius - .13f) * curve + .006f * t;
                float z = fit.Neck + (fit.Tip - fit.Neck) * t;
                return row switch
                {
                    0 => new Vector3(side * .020f, -.010f, .511f + .097f * t),
                    1 => new Vector3(side * .013f, -.073f - .003f * curve, .504f + .119f * t),
                    2 => new Vector3(side * .006f, edge + .025f, z + .010f - .015f * t),
                    3 => new Vector3(side * .003f, edge + .008f, z + .003f - .005f * t),
                    _ => new Vector3(0, edge, z)
                };
            }
            for (int row = 0; row < 4; row++)
            {
                uint tint = row == 0 ? steel : row == 1 ? 0x657177u : row == 2 ? 0x879497u : honed;
                foreach (int side in Sides)
                {
                    for (int i = 0; i < steps; i++)
                    {
                        int a = side > 0 ? i : i + 1, b = side > 0 ? i + 1 : i;
                        Face(Blade(row, a, side), Blade(row, b, side), Blade(row + 1, b, side),
                             tint, Metal, Blade(row + 1, a, side));
                    }
                    int k = side > 0 ? steps : 0;
                    var a0 = Blade(row, k, -side);
                    var a1 = Blade(row, k, side);
                    var b0 = Blade(row + 1, k, -side);
                    var b1 = Blade(row + 1, k, side);
                    if (row == 3) Face(a0, b0, a1, steel, Metal);
                    else Face(a0, b0, b1, steel, Metal, a1);
                }
            }
            var point = Y * .106f + Z * .512f;
            Vector3 Pick(int i, int tier)
            {
                float a = i * PI * .5f;
                var center = tier == 0 ? Y * .012f + Z * .56f : Y * .066f + Z * .545f;
                return center + X * (Cos(a) * (tier == 0 ? .022f : .013f))
                    + Z * (Sin(a) * (tier == 0 ? .049f : .025f));
            }
            for (int i = 0; i < 4; i++)
            {
                Face(Pick(i, 0), Pick(i, 1), Pick(i + 1, 1), steel, Metal, Pick(i + 1, 0));
                Face(Pick(i, 1), point, Pick(i + 1, 1), 0x808d90, Metal);
            }
        }
    }
}
