using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // The outer balance needs a combined load. A single cask or grazer
        // can hold the inner sluice. Keep the shapes legible without colour.
        public enum Inlay { None, Pair, Drop }
        const uint Amber = 0xffc360, Aqua = 0x84ddca;

        void Medallion(Vector3 at, Vector3 normal, Vector3 up, float radius, float depth, Inlay seal)
        {
            var right = Vector3.Cross(up, normal);
            Vector3 P(float x, float y, float z) => at + (right * x + up * y) * radius + normal * (z * depth);
            bool pair = seal == Inlay.Pair;
            uint gold = pair ? Amber : Aqua, rim = pair ? Brass : Jade;
            int sides = pair ? 8 : 16;
            var bed = P(0, 0, .56f);
            for (int i = 0; i < sides; ++i)
            {
                Vector3 Ray(int step)
                {
                    float a = 2 * PI * (step % sides) / sides;
                    return (right * Cos(a) + up * Sin(a)) * radius;
                }
                var a = Ray(i);
                var b = Ray(i + 1);
                var high = P(0, 0, .79f);
                var p = high + a * .95f;
                var q = high + b * .95f;
                var r = bed + b * .80f;
                var s = bed + a * .80f;
                Face(at + a, at + b, q, Iron, Metal, p);
                Face(p, q, r, i % 4 == 0 ? gold : rim, Metal, s);
                Face(bed, s, r, 0x152d36, Matte);
            }

            // Faceted enamel sits proud of the dark stone bedding. Avoid
            // coplanar detail even on the shallow inlay in a walking surface.
            if (pair)
            {
                foreach (int side in Sides)
                {
                    float x = side * .32f;
                    var ridge = P(x - .035f, .07f, 1);
                    var heel = P(x, -.58f, .58f);
                    var left = P(x - .255f, 0, .58f);
                    var rightTip = P(x + .255f, 0, .58f);
                    var crown = P(x, .58f, .58f);
                    Face(left, heel, ridge, Brass, Metal);
                    Face(heel, rightTip, ridge, Copper, Metal);
                    Face(rightTip, crown, ridge, gold, Metal);
                    Face(crown, left, ridge, 0xffe3a2, Metal);
                }
            }
            else
            {
                var crown = P(0, .69f, .58f);
                var keel = P(-.065f, -.12f, 1);
                var prev = crown;
                for (int i = 0; i <= 8; i++)
                {
                    float angle = PI * i / 8;
                    var next = P(-.465f * Cos(angle), -.14f - .49f * Sin(angle), .58f);
                    Face(prev, next, keel, i == 0 ? gold : i < 4 ? 0x60b49fu : Jade, Metal);
                    prev = next;
                }
                Face(prev, crown, keel, 0x4aafab, Metal);
            }
        }

        // A short pump handle rotates on the fixed axle in the gatehouse
        // footing. Local +Z points away from the door into the inner court.
        public static Fittings Lever()
        {
            var f = new Fittings();
            f.Rod(-X * .124f, X * .124f, .067f, .067f, Brass, Metal, 12);
            f.Rod(default, Z * .48f, .047f, .031f, Jade);
            f.Rod(Z * .43f, Z * .49f, .043f, .050f, Brass);
            var handle = Z * .5f;
            f.Rod(handle - X * .19f, handle + X * .19f, .039f, .039f, Dark, Wood, 12);
            foreach (int s in Sides)
                f.Rod(handle + X * (.166f * s), handle + X * (.208f * s), .046f, .041f, Aqua);
            return f;
        }
    }

    // The room publishes each contact once, but several display frames
    // can pass before the handle finishes the stroke. Retain only its tick.
    internal struct LeverMotion
    {
        ulong? start;

        public float Degrees(ulong tick, Point latch, IReadOnlyList<PlayContact> contacts)
        {
            const int down = 4, up = 9;
            const float rest = 32;
            if (start > tick) start = null;
            for (int i = contacts.Count - 1; i >= 0; i--)
            {
                PlayContact c = contacts[i];
                if (c.Tick > tick || c.Kind != ContactKind.Mechanism || !c.At.Equals(latch)) continue;
                if (!start.HasValue || c.Tick > start.Value) start = c.Tick;
                break;
            }
            if (!start.HasValue) return rest;
            ulong age = tick - start.Value;
            if (age >= down + up) return rest;
            float stroke = age <= down ? age / (float)down : (down + up - age) / (float)up;
            return rest - 34 * Rules.Ease(stroke);
        }
    }
}
