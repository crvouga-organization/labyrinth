using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // Local origin on the spring line. The two moulded ends belong to
        // each stone. Recess the joints at the face, leave full beds inside.
        static void Arch(Mason m, VaultRib rib)
        {
            var f = m.F;
            Vector3 origin = m.Put(rib.At, rib.Spring);
            Vector3 x = new Vector3(rib.Across.X, 0, rib.Across.Z);
            Vector3 z = Vector3.Cross(x, Y);
            uint rock = MazeStone.Fresh(rib.Rock);
            uint stain = Dye(rock, 0x455448, .15f + .52f * rib.Damp / 255);
            float wear = rib.Fracture / 255f;
            const float radius = VaultRib.Radius;
            const float depth = VaultRib.RingDepth;
            const float shoulder = VaultRib.Width * .5f;
            const int cuts = 23;
            const float pitch = PI / cuts;
            const float recessed = .087f, clearance = 6, rim = .052f;
            float rise = 0;

            // The impost is cut back into a wall. It never projects into
            // the opposite aisle or down as far as a head or raised load.
            for (int s = -1; s <= 1; s += 2)
            {
                if (m.Area == AreaKind.Heart)
                {
                    var foot = rib.At + rib.Across * (s * (radius - recessed));
                    for (int j = -1; j <= 1; j++)
                        rise = Max(rise, m.Ground(foot + rib.Across.Right * (j * (shoulder + rim))) + clearance - rib.Spring);
                }
                void Course(float y, float height, float nose, float width, uint color)
                {
                    // The survey measures the aisle. In the king's hall the
                    // full six metres must also clear the projecting course
                    // at the wall, where the ground can be markedly higher.
                    const float bevel = .009f;
                    if (rib.Spring - rib.Floor < 6.62f) nose = Min(nose, recessed);
                    else if (m.Area == AreaKind.Heart)
                    {
                        var outwards = rib.Across * s;
                        var toe = rib.At + outwards * (radius - nose);
                        float limit = rib.Spring + y - height * .5f - clearance;
                        bool high = m.Ground(toe) > limit;
                        for (int end = -1; end <= 1 && !high; end += 2)
                        {
                            var along = outwards.Right * end;
                            high = m.Ground(toe + along * (width * .5f - bevel)) > limit ||
                                   m.Ground(toe + along * (width * .5f) + outwards * bevel) > limit;
                        }
                        if (high) nose = Min(nose, recessed);
                    }
                    float longSide = depth + nose;
                    var at = origin + x * (s * (radius + (depth - nose) / 2)) + Y * y;
                    bool flat = x.X != 0;
                    f.Block(at, flat ? longSide : width, height, flat ? width : longSide, color, Matte, bevel);
                }
                Course(-.47f, .22f, .14f, 1.46f, stain);
                Course(-.29f, .14f, .24f, 1.64f, rock);
                Course(-.18f, .08f, .17f, 1.50f, stain);
                Course(-.07f, .14f, .36f, 1.76f, Dye(rock, 0xe2d8bc, .17f));
            }

            // A low spring lets a round soffit turn into the aisle before
            // clearing the bank. Widen the inner ellipse just enough for
            // the recessed line at that height. Leave the outer curve, half
            // the bearing depth, the spring and the crown where they were.
            float room = Sqrt(Max(0, 1 - rise * rise / (radius * radius)));
            float spread = room > 0 ? Rules.Clamp((radius - recessed) / room - radius, 0, depth * .5f) : depth * .5f;
            Vector3 Stone(float a, float r, float w)
            {
                var p = origin + (x * Cos(a) + Y * Sin(a)) * r + z * w;
                if (spread <= 0) return p;
                float inner = Rules.Clamp((radius + depth - r) / depth, 0, 1);
                return p + x * (Cos(a) * spread * inner);
            }
            for (int i = 0; i < cuts; i++)
            {
                bool key = i == cuts / 2;
                float a = pitch * i, b = pitch * (i + 1);
                float r = radius - (key ? .10f : 0), outer = radius + depth;
                float half = shoulder + (key ? .105f : 0);
                float chip = .025f + .060f * wear;
                float damp = 1 - Sin((a + b) * .5f);
                uint stone = Dye(rock, stain, damp * .92f);
                if (key) stone = Dye(stone, 0xd7cfb2, .32f);
                uint edge = Dye(stone, 0x393931, .55f);
                byte panel = (byte)(DistrictPanels.Stone | ((i + rib.Bay) & 3) << 2);
                // Walk counterclockwise round a section seen from downstream.
                Vector3 Corner(int n, float inset, float w)
                {
                    float t = (n & 3) == 0 || (n & 3) == 3 ? a + inset / radius : b - inset / radius;
                    return Stone(t, (n & 3) < 2 ? outer - inset : r + inset, w);
                }
                for (int j = 0; j < 4; j++)
                {
                    // Only the projecting key exposes its radial beds.
                    // Neighbouring voussoirs meet across the entire cut.
                    if ((j & 1) != 0 && !key) continue;
                    uint tint = j == 2 ? Dye(stone, stain, .3f) : j == 0 ? stone : edge;
                    f.Face(Corner(j, 0, -half), Corner(j + 1, 0, -half), Corner(j + 1, 0, half),
                        tint, Matte, Corner(j, 0, half), panel);
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    void Rim(float inset, float stand, float next, float reach, uint tone)
                    {
                        for (int j = 0; j < 4; j++)
                        {
                            int k = j + side;
                            f.Face(Corner(j, inset, stand * side), Corner(k, inset, stand * side), Corner(k, next, reach * side),
                                tone, Matte, Corner(j, next, reach * side), panel);
                        }
                    }
                    Rim(0, half, chip, half + rim, edge);
                    float seat = half + rim, face = seat, inset = chip;
                    if (key)
                    {
                        Rim(chip, seat, chip + .067f, seat, stone);
                        face += .062f;
                        Rim(chip + .067f, seat, chip + .106f, face, stain);
                        inset += .106f;
                    }
                    float w = face * side;
                    f.Face(Corner(0, inset, w), Corner(side, inset, w), Corner(2, inset, w), stone, Matte,
                        Corner(3 * side, inset, w), panel);
                }
            }
        }
    }
}
