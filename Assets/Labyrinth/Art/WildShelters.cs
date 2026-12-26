using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The loose earth at an opening carries loam and straw colours.
        // Reserve Earth for the road and water data of the terrain.
        // See the soil cladding in Rendering/Finishes.
        const int DugSoil = 15;

        // Uneven rims and cavity walls can fold out of plane. Keep each
        // triangle's own normal and reject slivers at survey precision.
        void Lining(V a, V b, V c, V d, V outward, int colour, int material, int tip)
        {
            Tri(a, b, c, outward, colour, material, tip);
            Tri(c, d, a, outward, tip, material, colour);
        }

        void Opening(V at, V up, V front, V right, float mouth, float span, int colour)
        {
            float bank = Min(span, mouth * 2);
            int n = mouth > .09f ? 9 : 6;
            V rear = at - front * (.83f * bank) - up * (.23f * mouth);
            V dark = at - front * (.28f * mouth) - up * (.12f * mouth);
            V inner = default, outer = default, shoulder = default;
            for (int i = 0; i <= n; ++i)
            {
                float angle = PI * i / n;
                float u = Cos(angle), v = Sin(angle);
                V radial = right * u + up * (v * .91f);
                float grain = .95f + .072f * Sin(21 * angle + span);
                V lip = at + radial * (mouth * grain) + front * (mouth * .17f);
                V crest = at + radial * (mouth * 1.29f * grain) - front * (.12f * bank);
                V baseEdge = at + right * (bank * u) - front * (v * bank * .38f) - up * (.18f * mouth);
                if (i != 0)
                {
                    int c = Tint(colour, grain);
                    Tri(inner, lip, dark, front, 0x261b15, Matte, 0x0c0a09);
                    Lining(inner, lip, crest, outer, front, Tint(c, .45f), DugSoil, c);
                    Lining(outer, crest, baseEdge, shoulder, radial - front * .3f, c, DugSoil, Tint(c, .74f));
                    Tri(shoulder, baseEdge, rear, up, c, DugSoil);
                }
                inner = lip; outer = crest; shoulder = baseEdge;
            }
            if (mouth > .05f)
            {
                // Pushed-out clods straddle the route out of the burrow.
                for (int k = 0; k < 5; ++k)
                {
                    float side = (k & 1) == 0 ? 1 : -1;
                    V p = at + front * (mouth * (.27f + .32f * k)) + right * (side * mouth * (1.07f + .06f * k));
                    V tip = p + up * (mouth * (.12f + .037f * (k % 3)));
                    V a = p - right * (.13f * mouth), b = p + right * (.17f * mouth);
                    V c = p + front * (.23f * mouth);
                    Tri(a, b, tip, -front, colour, DugSoil);
                    Tri(b, c, tip, right, Tint(colour, .79f), DugSoil);
                    Tri(c, a, tip, -right, Tint(colour, 1.1f), DugSoil);
                }
            }
        }

        void Comb(V p, V up, V front, V right, float radius)
        {
            V edge = front * radius;
            V bottom = p - up * (2.51f * radius);
            const int sides = 9;
            for (int i = 1; i <= sides; ++i)
            {
                float a = Tau * i / sides;
                V next = i == sides ? front * radius :
                    (front * Cos(a) + right * Sin(a)) * (radius * (.96f + .088f * Sin(3 * a)));
                int gold = i % 3 == 1 ? 0x956331 : 0xab773b;
                V across = edge + next;
                V previous = p, other = p;
                for (int j = 1; j <= 6; ++j)
                {
                    float v = j / 7f;
                    float width = Sqrt(Sin(v * PI)) * (1.24f - .54f * v);
                    V center = p + (bottom - p) * v + right * (.17f * radius * v);
                    V u = center + edge * width, w = center + next * width;
                    int wax = Tint(gold, j % 2 == 0 ? .89f : 1.05f);
                    if (j == 1) Tri(p, u, w, up, wax, Matte);
                    else Lining(previous, other, w, u, across, wax, Matte, Tint(gold, .68f));
                    previous = u; other = w;
                }
                Tri(previous, other, bottom, -up, 0x75431f, Matte);
                edge = next;
            }
        }

        // Lay one broken stem across the previous course. Bury its
        // thick end in the lining and leave the split tip outside.
        void NestTwig(V root, V tip, V radial, float width, int wood)
        {
            V a = root + radial * width;
            V b = root + (Y - radial * .71f) * width;
            V c = root - (Y + radial * .71f) * width;
            int end = Tint(wood, 1.31f);
            Tri(a, b, tip, radial + Y, wood, Wood, end);
            Tri(b, c, tip, -radial, Tint(wood, .78f), Wood, end);
            Tri(c, a, tip, radial - Y, Tint(wood, .64f), Wood, end);
        }

        const float NestWidth = .88f;
        static float NestDepth(float radius) => radius * (NestWidth * .067f);

        void NestCup(V at, V grade, Point facing, float radius, bool branch, bool platform, float stone)
        {
            float r = radius * NestWidth;
            float phase = facing.Yaw;
            V front = At(facing, 0), right = V.Cross(Y, front), up = Y;
            // The load flattens the middle of the cup to the actual
            // support. Carry the underside past the splayed toes before
            // turning the twigs up towards the rim.
            V bottom = at - up * (branch ? NestDepth(radius) : .16f * r);
            bool hard = !float.IsNaN(stone);
            if (hard) bottom.Y = stone;
            V OverStone(V p, float clearance)
            {
                if (hard)
                {
                    float height = stone - ((p.X - at.X) * grade.X + (p.Z - at.Z) * grade.Z) / grade.Y;
                    p.Y = Max(p.Y, height + clearance);
                }
                return p;
            }
            V last = default, floor = default, baseEdge = default;
            const int n = 8;
            for (int i = 0; i <= n; ++i)
            {
                float a = Tau * (i % n) / n;
                V u = front * Cos(a) + right * Sin(a);
                V side = right * Cos(a) - front * Sin(a);
                V seat = at + u * (r * (.409f + .024f * Sin(3 * a + phase)));
                V edge = u * (r * (.524f + .023f * Cos(2 * a + phase)));
                // On a bank carry the downhill skirt to the soil. The
                // nest floor stays level with the bird's standing pose.
                float slope = V.Dot(edge, grade);
                float drop = hard ? slope / grade.Y : Max(0, slope) / Max(.5f, grade.Y);
                V keel = bottom + edge - up * drop;
                // Fishers stand on a shallow platform of heavy sticks.
                // A songbird weaves finer stems into a deeper cup.
                float crook = Sin(i * 2.23f + phase);
                float high = platform ? .132f : .259f;
                V rim = at + u * (r * (.735f + .073f * Sin(5 * a + phase))) +
                        up * (r * (high + .041f * Cos(3 * a + phase)));
                rim = OverStone(rim, .11f * r);
                if (i > 0)
                {
                    int rush = Tint(platform ? 0x916b43 : 0xa68855, 1 + .212f * crook);
                    int reed = Tint(platform ? 0x6d503a : 0x876b37, 1 - .258f * crook);
                    Tri(baseEdge, keel, bottom, -up, 0x37281d, Wood, 0x231b14);
                    Lining(baseEdge, keel, rim, last, u - up, 0x37281d, Wood, Tint(reed, .78f));
                    Lining(last, rim, seat, floor, up - u, Tint(rush, .68f), Matte, 0x4a3421);
                    Tri(floor, seat, at, up, 0x4a3421, Matte, 0x2a1f19);

                    // Long splayed ends break up the outside. The lower
                    // sticks cross the upper ones near the supporting wood.
                    float width = (platform ? .043f : .035f) * r;
                    V arm = side * ((platform ? .66f : .52f) + .114f * crook) * r;
                    V root = V.Lerp(rim, keel, .34f);
                    V tip = rim + arm + (u * .07f + up * (.083f * crook)) * r;
                    NestTwig(OverStone(root, 2 * width), OverStone(tip, 0), u, width, reed);
                    V low = V.Lerp(rim, keel, .74f);
                    V tail = low - arm + (u * .174f + up * (.041f - .062f * crook)) * r;
                    NestTwig(OverStone(low, 2 * width), OverStone(tail, 0), u, width * .86f, Tint(rush, .82f));
                    V top = V.Lerp(last, rim, .29f);
                    V point = rim + arm * .47f + (u * .11f + up * (.085f - .054f * crook)) * r;
                    NestTwig(OverStone(top, 2 * width), OverStone(point, 0), u, width * .8f, rush);
                    // A bent blade laid flat over the joins, clear of
                    // the level seat under the adult's spread toes.
                    V fold = V.Lerp(last, rim, .62f) + up * (.029f * r);
                    V a0 = fold - (u * .081f + up * .031f) * r;
                    V b0 = fold + (u * .071f + up * .009f) * r;
                    Tri(a0, b0, V.Lerp(last, floor, .25f), up, rush, Matte, reed);
                    Tri(a0, b0, V.Lerp(rim, seat, .46f), up, rush, Matte, 0x513c26);
                }
                last = rim; floor = seat; baseEdge = keel;
            }
        }

        const float ReedHalf = .013f;

        // Trim the blade along its actual lean, including its width on
        // a tilted bank. Keep exposed culms and the bed itself in place.
        internal static bool UnderSpan(in HistoricalSlab slab, V at, ref V tip)
        {
            const float pad = ReedHalf + .001f;
            if (slab.Kind != Feature.Bridge || !slab.Blocks(new Point(at.X, at.Z), at.Y - pad,
                new Point(tip.X, tip.Z), tip.Y - pad, pad, pad * 2)) return true;
            float room = slab.Bottom - at.Y - pad;
            if (room < pad || tip.Y <= at.Y) return false;
            tip = at + (tip - at) * Min(1, room / (tip.Y - at.Y));
            return true;
        }

        // Bent stems and blades of litter mark the lines of travel at
        // an open lair. Keep the actual soil exposed between the groups.
        void PressedGrass(WildRange r, V p, V up, int loam)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            int cell = r.Colony.Cell;
            var growth = atlas.Regrowth[cell];
            var soil = atlas.Land[cell];
            float use = Min(1, (r.BedCount + atlas.Wildlife.Map[cell].Trail) / 24f);
            float cover = (growth.Litter + growth.Cover) / 510f;
            int stem = Mix(loam, 0x78633b, .53f - .19f * use);
            int blade = Mix(0x987846, 0x555738, soil.Moisture / 255f);
            int fibres = 3 + (int)(4 * cover);
            if (supports != null)
            {
                // An exposed herd sleeps in separate beds at the far
                // ends of its approaches, well beyond the common fork.
                float spread = .3f * r.Species.Length;
                for (int j = 0; j < r.BedCount; ++j)
                {
                    var path = r.Bed(j);
                    var end = path[path.Count - 1];
                    if (roots.Bearing(end.At, out _, out var normal, out _) && normal.Y > .25f &&
                        PavingSeat(end.At, end.At, spread, Horizontal(normal) * (-1 / normal.Y),
                                   end.Y - .2f, end.Y + .21f, out float top))
                        supports.Rest(r, end, top + .002f, spread);
                }
            }
            // A surveyed refuge without fitted occupants still has
            // the two recorded approaches to its food and water.
            int n = r.BedCount == 0 ? 2 : System.Math.Min(6, r.BedCount);
            for (int i = 0; i < n; ++i)
            {
                var path = r.BedCount == 0 ? (i == 0 ? r.Food : r.Water) : r.Bed(i * r.BedCount / n);
                var head = path.Count > 1 ? path[1].At - path[0].At : r.Facing;
                V across = ForwardOn(head.Unit, up);
                V left = V.Cross(up, across);
                float radius = r.Site.Radius * (.71f + .23f * use);
                V side = left * (radius * (.11f + .09f * use));
                V inner = p + up * .006f;
                V outer = p + across * radius - up * .002f;
                for (int k = 0; k < fibres; ++k)
                {
                    float twist = Sin(3 * k + i * 1.72f + r.Facing.Yaw);
                    float run = .51f + .32f * Cos(5 * i + k);
                    V root = V.Lerp(inner, outer, run) + side * (1 + .96f * twist) - up * .005f;
                    V tip = root + across * (.24f * radius) + side * (.68f * twist) +
                            up * (.016f + .026f * (1 - use));
                    V edge = left * (.006f + .004f * twist);
                    int dye = Tint((k & 1) == 0 ? blade : stem, .88f + .16f * twist);
                    Point baseAt = Horizontal(root);
                    Point tilt = Horizontal(up) * (-1 / Max(.01f, up.Y));
                    if (PavingSeat(baseAt, Horizontal(tip), edge.Length(), tilt, root.Y - .05f, root.Y + .15f, out float height))
                    {
                        V lift = Y * Max(0, height + .002f - root.Y);
                        root += lift;
                        tip += lift;
                    }
                    Tri(root - edge, root + edge, tip, up, dye, Matte);
                }
            }
        }

        void Bedding(V p, V up, V front, V right, float span, float phase, bool pool)
        {
            int n = pool ? 7 : 12;
            var slabs = pool ? null : IslandRelief.For(island).Masonry;
            V previous = p + front * (span * (.92f + .16f * Sin(phase)));
            for (int i = 1; i <= n; i++)
            {
                float a = Tau * i / n;
                V radial = front * Cos(a) + right * Sin(a);
                V next = p + radial * (span * (.92f + .16f * Sin(phase + 5 * a)));
                var high = p + up * .006f;
                int baseColour = pool ? 0x6d6750 : 0x857241;
                Tri(previous - up * .009f, next - up * .009f, high, up, baseColour, DugSoil,
                    Tint(baseColour, .46f));
                previous = next;
                V tangent = V.Cross(up, radial);
                V at = next - up * (.08f * span);
                int straw = i % 3 == 0 ? 0x6f6b3b : 0xa48749;
                if (pool)
                {
                    V top = next + up * (.26f * span);
                    Tri(at - radial * (.21f * span), at + tangent * (.19f * span), top, up + radial, 0x625943, DugSoil);
                    Tri(at - radial * (.21f * span), at - tangent * (.18f * span), top, up - radial, 0x85775a, DugSoil);
                }
                else
                {
                    float rise = .24f + .165f * Cos(phase + 7 * a);
                    V tip = at + up * rise + radial * (.27f * rise);
                    bool clear = true;
                    for (int j = 0; clear && j < slabs.Count; ++j) clear = UnderSpan(slabs[j], at, ref tip);
                    if (!clear) continue;
                    V edge = tangent * ReedHalf;
                    Tri(at - edge, at + edge, tip, radial, 0x505e2c, Matte, straw);
                    Tri(at - edge, at + edge, tip, -radial, 0x6b732c, Matte, straw);
                }
            }
        }
    }
}
