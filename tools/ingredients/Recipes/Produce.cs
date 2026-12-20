using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Three displays of fresh produce for the existing 626 × 479 mm
        // crate. Each profile is in millimetres, from calyx to stem. Bake
        // individual colours, lobes and the contact darkening into the tray.
        internal void Produce(int kind)
        {
            (int Radius, int Height)[] profile = kind switch
            {
                0 => new[] { (17, 0), (33, 6), (47, 29), (51, 54), (46, 77), (30, 88), (14, 87) },
                1 => new[] { (16, 0), (35, 7), (48, 30), (46, 55), (29, 84), (20, 113), (12, 121) },
                _ => new[] { (17, 0), (36, 8), (47, 29), (50, 54), (42, 80), (26, 95), (12, 96) }
            };
            int blush = kind == 0 ? 0xa32c1f : kind == 1 ? 0xbd6124 : 0x687533;
            int baseDye = kind == 0 ? 0xef8a42 : kind == 1 ? 0xe5bd57 : 0xb5be5b;
            const int sides = 12;
            // A staggered layer leaves shallow pockets for a few extra
            // apples. Keep the taller, easily bruised pears in a single
            // layer, with each neck inclining independently.
            int count = kind == 1 ? 20 : 25;
            for (int j = 0; j < count; ++j)
            {
                ulong fruit = Rules.Stream(0x43726f70UL + (ulong)kind, (ulong)j);
                float TurnOf(ulong tag) => Rules.Unit(fruit, tag);
                float angle = TurnOf(0) * Tau;
                int row = j / 5, column = j % 5;
                V at = new V((column - 2) * .115f + (TurnOf(1) - .5f) * .012f + (row % 2 == 0 ? .016f : -.016f), 0,
                             (row - 1.5f) * .105f + (TurnOf(2) - .5f) * .014f);
                if (j >= 20)
                {
                    int pocket = (j - 20) * 2 + (kind == 0 ? 1 : 0);
                    at = new V((pocket % 4 - 1.5f) * .115f, .061f, (pocket / 4 - 1) * .105f);
                }
                float scale = .00090f + TurnOf(3) * .00010f;
                float height = scale * (.94f + TurnOf(4) * .14f);
                float ripeness = .2f + .65f * TurnOf(5);
                V lean = Rad(angle) * (kind == 1 ? .012f+.023f*TurnOf(94) : .009f);
                float span = profile[profile.Length - 1].Height;
                int first = vertices.Count;
                for (int k = 0; k < profile.Length; ++k)
                {
                    var (radius, h) = profile[k];
                    float t = h / span;
                    var lo = profile[System.Math.Max(0, k - 1)];
                    var hi = profile[System.Math.Min(profile.Length - 1, k + 1)];
                    float dr = (hi.Radius - lo.Radius) * scale;
                    float dh = (hi.Height - lo.Height) * height;
                    for (int l = 0; l < sides; ++l)
                    {
                        float theta = angle + Tau * l / sides;
                        float rib = Cos(5 * theta) * .033f;
                        V radial = Rad(theta);
                        float r = radius * scale * (1 + rib + .036f * Cos(theta));
                        float y = h * height * (1 + rib * t * .52f);
                        V p = at + Y * y + radial * r + lean * (t * t);
                        V normal = V.Normalize(radial * dh - Y * dr);
                        float side = .5f + .5f * Cos(theta - angle);
                        float coverage = ripeness * (.52f + .64f * side);
                        int skin = Mix(baseDye, blush, coverage + rib * 2);
                        int pigment = Tint(skin, (.57f + .43f * Min(1f, t * 2.4f)) * (.95f + .10f * TurnOf((ulong)(6 + k*sides + l))));
                        Add(p, normal, pigment, Leaf);
                    }
                }
                int last = first + sides * (profile.Length - 1);
                var stem = at + lean + Y * ((span - 6) * height);
                int basePoint = Add(at + Y * .002f, -Y, Tint(blush, .49f), Leaf);
                int topPoint = Add(stem, Y, Tint(blush, .52f), Leaf);
                for (int l = 0; l < sides; ++l)
                {
                    int next = (l + 1) % sides;
                    Face(basePoint, first + next, first + l);
                    Face(topPoint, last + l, last + next);
                    for (int a = first; a < last; a += sides)
                    {
                        Face(a + l, a + next, a + next + sides);
                        Face(a + l, a + next + sides, a + l + sides);
                    }
                }
                // Short crooked stems. A few fresh sprigs cast a folded,
                // two-tone silhouette against the shoulder of the fruit.
                V end = stem + Y * (.019f + TurnOf(95) * .022f) + Rad(angle) * .009f;
                Spar(stem - Y * .004f, end, .0034f, .002f, 0x65452c, Wood, 4);
                if (TurnOf(96) < .69f) continue;
                V from = V.Lerp(stem, end, .86f);
                V tip = from + Rad(angle + .8f) * .047f + Y * (.006f + .014f * TurnOf(97));
                V spine = V.Lerp(from, tip, .47f) + Y * .007f;
                V cross = Rad(angle + .8f + PI * .5f) * .012f;
                foreach (int side in Sides)
                {
                    V mid = spine + cross * side - Y * .004f;
                    int green = side < 0 ? 0x516636 : 0x7f8c3f;
                    Tri(from, mid, spine, Y, green, Leaf);
                    Tri(spine, mid, tip, Y, green, Leaf, 0x8e9b47);
                }
            }
        }
    }
}
