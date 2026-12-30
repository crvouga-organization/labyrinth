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
            const float grip = WeaponFit.HandleRadius;
            var f = new Fittings();
            switch (ware)
            {
                case Ware.Knife:
                    f.KnifeHilt();
                    f.Blade(ware);
                    break;
                case Ware.Axe:
                    var axe = new Fittings();
                    axe.BoardingAxe();
                    f.Add(axe, default, roll: AxeTurn);
                    break;
                case Ware.Maul:
                    f.Rod(-Z * .14f, Z * .66f, .0175f, .022f, Heart, Wood);
                    f.Rod(-Z * .06f, Z * .12f, grip, grip, Dark, Matte, 12);
                    f.Rod(Z * .62f - Y * .115f, Z * .62f + Y * .115f, .058f, .058f, 0x56646a, Metal, 8);
                    foreach (int s in Sides) f.Rod(Z * .62f + Y * (s * .115f), Z * .62f + Y * (s * .14f), .064f, .054f, Iron, Metal, 8);
                    f.Rod(Z * .54f, Z * .7f, .034f, .034f, Brass, Metal, 8);
                    break;
                case Ware.Count: // the rivals' cudgel
                    f.Rod(-Z * .1f, Z * .08f, grip, grip, Oak, Wood);
                    f.Rod(Z * .08f, Z * .3f, grip, .026f, Oak, Wood);
                    f.Rod(Z * .3f, Z * .56f, .026f, .05f, Oak, Wood);
                    f.Rod(Z * .46f, Z * .5f, .052f, .054f, Iron, Metal);
                    break;
                case Ware.Cutlass:
                    f.Rod(-Z * .08f, Z * .09f, grip, grip, Dark, Wood, 12);
                    f.Basket();
                    f.Blade(ware);
                    break;
                case Ware.Billhook:
                    f.Rod(-Z * .14f, Z * .34f, grip, grip, Ash, Wood, 12);
                    f.Rod(-Z * .14f, -Z * .124f, .023f, .022f, Iron, Metal, 10);
                    f.Rod(Z * .29f, Z * .36f, .028f, .031f, Iron, Metal, 10);
                    f.Rod(Z * .315f, Z * .324f, .030f, .031f, Bright, Metal, 10);
                    f.Blade(ware);
                    break;
                default:
                    f.Rod(-Z * .07f, Z * .06f, grip, grip, Dark, Wood, 12);
                    f.Rod(Z * .06f, Z * .075f, .032f, .03f, Brass, Metal);
                    f.Blade(ware);
                    break;
            }
            return f;
        }

        // The grip runs right up to the fingers. Peen the tang through
        // a brass cap behind the little finger and turn a lip in front
        // of the index finger. Only the two exposed ends need caps.
        void KnifeHilt()
        {
            var fit = WeaponFit.Of(Ware.Knife);
            const float grip = WeaponFit.HandleRadius;
            float z = -fit.Butt, r = .004f;
            void To(float next, float radius, uint tint, byte kind, bool end = false)
            {
                Rod(Z * z, Z * next, r, radius, tint, kind, 16, z == -fit.Butt, end);
                z = next;
                r = radius;
            }
            To(-fit.Butt + .002f, .006f, Iron, Metal);
            To(-fit.Butt + .003f, grip, Brass, Metal);
            To(-fit.Butt + .006f, grip + .002f, Bright, Metal);
            To(-fit.Butt + .011f, grip + .002f, Brass, Metal);
            To(-fit.Butt + .014f, grip, Copper, Metal);
            To(fit.Neck - .006f, grip, Dark, Wood);
            To(fit.Neck, grip + .002f, Copper, Metal);
            To(fit.Neck + .003f, fit.Radius, Brass, Metal);
            To(fit.Neck + .008f, fit.Radius, Bright, Metal);
            To(fit.Neck + .013f, grip + .002f, Brass, Metal, true);
        }

        // A narrow knuckle bow at the pommel flares into a brass shell
        // at the quillon. It curves outside the whole closed hand.
        void Basket()
        {
            Rod(-Z * .10f, -Z * .081f, .018f, .027f, Brass, Metal, 12);
            Rod(-Z * .081f, -Z * .060f, .027f, .022f, Bright, Metal, 12);
            Rod( Z * .070f,  Z * .095f, .023f, .027f, Brass, Metal, 12);
            Rod( Z * .094f,  Z * .106f, .044f, .041f, Bright, Metal, 12);
            Rod( Z * .100f, Z * .096f + Y * .058f, .018f, .01f, Brass, Metal, 8);
            const int steps = 14;
            Vector3 Bow(int i, int edge)
            {
                float t = i / (float)steps;
                float a = PI * t;
                float half = .009f + .023f * t * t * t;
                float radius = edge == 0 || edge == 1 ? 1 : .92f;
                return new Vector3(edge == 0 || edge == 3 ? -half : half,
                    -.010f - .066f * Sin(a) * radius, .010f - .090f * Cos(a) * radius);
            }
            for (int i = 0; i < steps; i++)
            for (int j = 0; j < 4; j++)
            {
                int k = (j + 1) % 4;
                Face(Bow(i, j), Bow(i, k), Bow(i + 1, k), j == 0 ? Brass : j == 2 ? Copper : Bright,
                     Metal, Bow(i + 1, j));
            }
        }

        // Form the spine, flats and polished bevels of one solid blade.
        // The brush hook curves into the cut, the sea blade away from it.
        void Blade(Ware ware)
        {
            bool sea = ware == Ware.Cutlass, hook = ware == Ware.Billhook;
            var fit = WeaponFit.Of(ware);
            float heel = sea ? .10f : hook ? .34f : .07f;
            int steps = sea ? 13 : hook ? 11 : 6;
            const int sides = 7;
            Vector3 Edge(int i, int j)
            {
                float t = i / (float)steps;
                float rise = hook ? Sin(t * PI * .5f) : t;
                float z = heel + (fit.Tip - heel) * rise;
                float y = hook ? -.189f * t * t * t : sea ? .116f * t * t : -.007f * t * t;
                float taper = Min(1, (1 - t) * (sea ? 5 : 3));
                float broad = hook ? .052f + .015f * Sin(PI * t) : sea ? .046f - .012f * t : .035f;
                float width = broad * taper;
                float thick = (hook ? .0055f : .004f) * (1 - .32f * t) * taper;
                float side = j <= 2 ? -1 : 1;
                int band = j <= 3 ? j : sides - j;
                float x = band == 0 ? .65f * thick : band == 1 ? thick : band == 2 ? .56f * thick : 0;
                float level = band == 0 ? .45f : band == 1 ? .29f : band == 2 ? -.34f : -.55f;
                return new Vector3(x * side, y + level * width, z);
            }
            for (int i = 0; i < steps; i++)
            for (int j = 0; j < sides; j++)
            {
                int k = (j + 1) % sides;
                uint tint = j == 2 || j == 3 ? 0xd4d8cau : j == 1 || j == 4 ? 0x84959au : 0x495863u;
                var a = Edge(i, j);
                var b = Edge(i, k);
                var c = Edge(i + 1, k);
                if (i == steps - 1) Face(a, b, c, tint, Metal);
                else Face(a, b, c, tint, Metal, Edge(i + 1, j));
            }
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
            const float grip = WeaponFit.HandleRadius;
            const uint steel = 0x465159, scale = 0x303943, honed = 0xbfc5bc;
            Rod(-Z * .116f, Z * .625f, .017f, .018f, 0x8b5432, Wood);
            Rod(-Z * fit.Butt, -Z * .10f, .028f, .031f, Iron, Metal);
            Rod(-Z * .115f, -Z * .105f, .031f, .032f, Brass);
            Rod(-Z * .10f, -Z * .072f, .03f, grip, Cedar, Wood, 12);
            Rod(-Z * .07f, Z * .145f, grip, grip, 0x482721, Matte, 12);
            // The turns of the binding above the index finger are worn
            // smooth. Two brass ferrules keep the ends of the leather in.
            foreach (float end in new[] { -.072f, .141f })
                Rod(Z * end, Z * (end + .011f), grip + .002f, grip + .002f, Bright, Metal, 12);
            for (int i = 0; i < 5; i++)
            {
                float a = .072f + .014f * i;
                Rod(Z * a, Z * (a + .010f), grip + .001f, grip + .0004f, i == 4 ? Wine : Dark, Matte, 12, false, false);
            }
            Rod(Z * .152f, Z * .185f, grip, .018f, Cedar, Wood, 12);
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
