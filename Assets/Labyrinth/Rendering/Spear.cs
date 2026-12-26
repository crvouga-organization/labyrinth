using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // Local +Z runs through the closed fist toward the point. Fit the
        // bound grip to the same fingers that curl around the Tideglass.
        public static Fittings Spear()
        {
            var f = new Fittings();
            const float tip = Outfitter.SpearLength, throat = tip - 0.31f;
            const float grip = WeaponFit.HandleRadius;
            // The butt ends just behind the little finger. At full extension
            // a long counterweight would pass down the forearm.
            f.Rod(-Z * 0.066f, Z * throat, 0.018f, 0.016f, Ash, Wood);
            f.Rod(-Z * 0.081f, -Z * 0.065f, 0.018f, 0.022f, Iron);
            f.Rod(-Z * 0.068f, -Z * 0.058f, 0.023f, 0.023f, Brass);
            f.Rod(-Z * 0.060f, Z * 0.16f, grip, grip, Dark, Matte);
            for (int i = 0; i < 6; i++)
            {
                float start = i * 0.019f + 0.053f;
                f.Rod(Z * start, Z * (start + 0.016f), grip + 0.001f, grip + 0.003f,
                    i == 0 || i == 5 ? Brass : Jade, i == 0 || i == 5 ? Metal : Matte);
            }
            f.Rod(Z * (throat - 0.103f), Z * (throat + 0.021f), 0.022f, 0.015f, Iron);
            f.Rod(Z * (throat - 0.109f), Z * (throat - 0.083f), 0.024f, 0.024f, Brass);
            f.Rod(Z * (throat - 0.039f), Z * (throat - 0.028f), 0.022f, 0.022f, Bright);
            // Four forged facets, with a narrow polished bevel on either edge.
            var root = Z * (throat - 0.012f);
            var point = Z * tip;
            var widest = Z * (throat + 0.064f);
            foreach (int side in Sides)
                foreach (int face in Sides)
                {
                    var ridge = widest + Y * (face * 0.015f);
                    var edge = widest + X * (side * 0.056f);
                    var bevel = widest + X * (side * 0.044f) + Y * (face * 0.007f);
                    var inner = side == face ? edge : ridge;
                    var outer = side == face ? ridge : edge;
                    uint iron = side == face ? 0x73979bu : 0x456572u;
                    uint a = side == face ? 0xe6dfbau : iron;
                    uint b = side == face ? iron : 0xe6dfbau;
                    f.Face(inner, bevel, point, a, Metal);
                    f.Face(bevel, outer, point, b, Metal);
                    f.Face(root, bevel, inner, a, Metal);
                    f.Face(root, outer, bevel, b, Metal);
                }
            return f;
        }
    }
}
