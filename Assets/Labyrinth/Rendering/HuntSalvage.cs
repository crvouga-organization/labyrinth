using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // The frames are in the same local space as the wrapping and lid.
        // The cart rides on one sound wheel and the other wheel's nave.
        internal static Vector3 WreckTilt(RunPlan plan, Wreckage kind) =>
            new Vector3(-Atan(plan.WreckGrade.Z), 0, Atan(plan.WreckGrade.X) - (kind == Wreckage.Cart ? .251f : 0));

        static Vector3 SalvageFloor(Wreckage kind) => kind switch
        {
            Wreckage.Hull => new Vector3(0, .284f, .15f),
            Wreckage.Cart => new Vector3(0, .49f, .21f),
            _ => new Vector3(0, .064f, .08f)
        };
        const float SeaChestScale = .79f;
        internal static Vector3 WreckHinge(Wreckage kind) => SalvageFloor(kind) + (Y * CasketRim + Z * CasketBack) * SeaChestScale;

        internal static Fittings WreckCover()
        {
            var f = new Fittings();
            f.Add(Casket(SpotKind.Chest, true), Matrix4x4.CreateScale(SeaChestScale));
            return f;
        }

        void Salvage(Wreckage kind)
        {
            var floor = SalvageFloor(kind);
            if (kind == Wreckage.Cart) BrokenCart();
            else if (kind == Wreckage.Hull) WashedAshore();
            else
            {
                // One heavy pack frame abandoned with the trader's box.
                foreach (int side in Sides)
                    Block(new Vector3(.34f * side, -.026f, -.24f), .11f, .18f, 1.56f, Oak, Wood);
                Block(new Vector3(0, .01f, -.68f), .83f, .1f, .6f, Heart, Wood);
                Sack(new Vector3(.69f, -.07f, .08f), .24f, Canvas);
                Coil(new Vector3(-.63f, 0, .26f), .15f, 3);
            }
            Add(Casket(SpotKind.Chest, false), Matrix4x4.CreateScale(SeaChestScale) * Matrix4x4.CreateTranslation(floor));
            foreach (int s in Sides)
            {
                // Chocks prevent the sea chest sliding out when the axle parts.
                var stop = floor + X * (s * .39f);
                Block(stop + Y * .035f, .045f, .07f, .5f, Dark, Wood);
                foreach (int end in Sides)
                {
                    var pin = stop + Z * (end * .182f);
                    Rod(pin, pin + Y * .077f, .009f, .012f, Iron, Metal, 6);
                }
            }
            Sack(floor + new Vector3(-.14f, -.006f, -.67f), .245f, Canvas);
        }

        // A length of sawn timber between two actual joints. The side
        // supplied by the frame also fixes the run of the grain on the cut.
        void Scantling(Vector3 a, Vector3 b, Vector3 side, float wide, float thick, uint tint, byte material = Wood)
        {
            Vector3 run = Vector3.Normalize(b - a);
            Vector3 n = Vector3.Normalize(Vector3.Cross(run, side));
            Vector3 s = Vector3.Cross(n, run) * (wide * .5f);
            n *= thick * .5f;
            uint log = Log(a);
            byte panel = material == Wood ? (byte)(DistrictPanels.Timber | (log & 3) << 6) : (byte)0;
            byte saw = (byte)(log >> 2 & 7);
            void Surface(Vector3 p, Vector3 q) =>
                Face(a + p, a + q, b + q, tint, material, b + p, panel, saw);
            Surface(-s - n, s - n); Surface(s - n, s + n);
            Surface(s + n, n - s); Surface(n - s, -s - n);
            Face(a - s - n, a - s + n, a + s + n, tint, material, a + s - n, panel, saw);
            Face(b - s - n, b + s - n, b + s + n, tint, material, b - s + n, panel, saw);
        }

        // The remains are rigid. Ruts, loose iron and the drift caught by
        // the keel sit on the finished ground in world bearings instead.
        internal static Fittings Spill(IIsland island, Spot load, Point[] trail)
        {
            var f = new Fittings();
            Point face = load.Facing;
            Point right = face.Right;
            Vector3 On(Point local)
            {
                var p = load.At + local;
                return new Vector3(local.X, island.Sample(p).Y - load.Y, local.Z);
            }
            Vector3 Above(float x, float z) => On(right * x + face * z);
            float Ragged(int id) => Rules.Unit(island.Seed, (ulong)(0x3657 + id));
            if ((Wreckage)load.Arg == Wreckage.Cart)
            {
                var start = trail[0] - load.At;
                // The run from the verge to the axle. The narrow iron
                // tyres bite on the approach. Earth piles up on the
                // broken side as the nave drags through the last metre.
                int steps = (int)Ceiling(start.Length / .18f);
                foreach (int s in Sides)
                {
                    (Vector3 Edge, Vector3 Mid, Vector3 Lip) Cut(int k)
                    {
                        float t = (float)k / steps;
                        float drag = s < 0 ? 0 : Max(0, 1 - t * start.Length);
                        float x = s * RunPlan.AxleHalf + .08f * Sin(PI * t);
                        float width = .025f + .037f * Ragged(2 * k + s) + .05f * drag;
                        Point p = start * t + face * ((1 - t) * RunPlan.AxleZ) + right * x;
                        return (On(p - right * width) + Y * .009f, On(p) + Y * .014f,
                                On(p + right * width) + Y * (.016f + .019f * drag));
                    }
                    var a = Cut(0);
                    for (int i = 1; i <= steps; i++)
                    {
                        var b = Cut(i);
                        if (i < 7 || Ragged(i + 9 * s) < 1.1f - .56f * i / steps)
                        {
                            f.Face(a.Edge, b.Edge, b.Mid, 0x55422d, Matte, a.Mid);
                            f.Face(a.Mid, b.Mid, b.Lip, i % 3 == 0 ? 0x7f603fU : 0x6a5136, Matte, a.Lip);
                        }
                        a = b;
                    }
                }
                // An arc of felloe and its iron tyre, ripped free on
                // the low side. Dished, broken spokes still in the rim.
                Vector3 Rim(int i, float r) => Above(.81f + r * Cos(i * PI / 12), r * Sin(i * PI / 12) - .22f);
                for (int k = -3; k <= 2; k++)
                {
                    f.Scantling(Rim(k, .454f) + Y * .019f, Rim(k + 1, .454f) + Y * .019f, Y, .066f, .056f, Cedar);
                    f.Scantling(Rim(k, .486f) + Y * .019f, Rim(k + 1, .486f) + Y * .019f, Y, .063f, .012f, Iron, Metal);
                    if (k % 2 == 0)
                        f.Scantling(Rim(k, .43f) + Y * .019f, Rim(k, .241f + .071f * Ragged(k)) + Y * .016f, Y, .034f, .039f, Ash);
                }
            }
            else
            {
                // The keel dammed the last wrack line. Tangle brown weed
                // through the damaged side. A torn board is half under it.
                f.Scantling(Above(.71f, .86f), Above(1.18f, -.49f), Y, .064f, .175f, Heart);
                for (int i = 0; i < 38; i++)
                {
                    float x = .64f + Ragged(i + 48) * .55f;
                    float z = -.91f + 1.72f * Ragged(i + 112);
                    var p = Above(x, z);
                    var q = Above(x - Ragged(i + 186) * .23f, z + .1f);
                    var r = Above(x - .035f, z + .23f);
                    f.Bent(i % 2 == 0 ? 0x43341eU : 0x66512e, Weave, 4, .012f, .006f,
                           p - Y * .007f, q + Y * (.04f * Ragged(i)), r - Y * .008f);
                }
            }
            return f;
        }

        void BrokenCart()
        {
            const uint red = 0x843e2c, rail = 0x514131;
            var axle = new Vector3(0, .309f, RunPlan.AxleZ);
            Rod(axle - X * .826f, axle + X * .826f, .066f, .066f, Iron, Metal, 10);
            foreach (int s in Sides)
            {
                Vector3 hub = axle + X * (s * RunPlan.AxleHalf);
                Rod(hub - X * .112f, hub + X * .112f, .12f, .12f, Heart, Wood, 12);
                Rod(hub + X * (s * .09f), hub + X * (s * .126f), .125f, .111f, Iron, Metal, 12);
                Rod(hub + X * (s * .12f), hub + X * (s * .159f), .065f, .058f, Bronze, Metal, 8);
                Vector3 Radial(int i) => Y * Cos(i * PI / 12) + Z * Sin(i * PI / 12);
                for (int i = -12; i < 12; i++)
                {
                    bool missing = s > 0 && (i < -6 || i >= 5);
                    Vector3 d = Radial(i), e = Radial(i + 1);
                    if (i % 2 == 0 && (!missing || i == -8 || i == 8))
                        Scantling(hub + d * .09f, hub + d * (missing ? .176f : .443f), X, .043f, .034f, Ash);
                    if (missing) continue;
                    Scantling(hub + d * .454f, hub + e * .454f, X, .074f, .056f, i % 4 < 2 ? red : Cedar);
                    Scantling(hub + d * .486f, hub + e * .486f, X, .079f, .014f, Iron, Metal);
                }
                // Both shafts go under the box. The splintered one ends
                // short of the remaining grip and carries its loose trace.
                Vector3 tail = new Vector3(s * .37f, .395f, -1.04f);
                Vector3 toe = new Vector3(s * .37f, .395f, .59f);
                Vector3 end = new Vector3(s * .42f, .27f, s < 0 ? 1.31f : .91f);
                Scantling(tail, toe, X, .094f, .095f, Dark);
                Scantling(toe, end, X, .079f, .075f, Oak);
                if (s < 0) Rod(end - Z * .19f + Y * .034f, end, .046f, .043f, rail, Wood, 8);
                else Bent(Dark, Weave, 6, .019f, .014f, end, new Vector3(.48f, .167f, .94f), new Vector3(.64f, .21f, .94f));
                foreach (float z in new[] { -.92f, -.17f, .53f })
                {
                    Block(new Vector3(.545f * s, .673f, z), .055f, .51f, .064f, rail, Wood);
                    foreach (float y in new[] { .53f, .79f })
                        Rod(new Vector3(.56f * s, y, z), new Vector3(.58f * s, y, z), .015f, .013f, Iron, Metal, 6);
                }
                for (int i = 0; i < 3; i++)
                {
                    float length = s > 0 && i == 2 ? .86f : 1.59f;
                    Block(new Vector3(.506f * s, .545f + i * .125f, length * .5f - .98f),
                          .038f, .111f, length, i == 1 ? Oak : red, Wood);
                }
            }
            for (int i = 0; i < 7; ++i)
                Block(new Vector3(.14f * (i - 3), .462f, -.19f), .136f, .056f, 1.57f, i % 2 == 0 ? Cedar : Oak, Wood);
            for (int i = 0; i < 3; ++i)
                Block(new Vector3(0, .55f + i * .125f, -.98f), 1.02f, .11f, .042f, i == 1 ? Cedar : red, Wood);
            Coil(new Vector3(.295f, .512f, -.52f), .144f, 2);
        }

        void WashedAshore()
        {
            // A short length of open boat. The port sheer survives, the
            // opposite frames broke above the turn of the bilge. Along -Z
            // the hood ends of the planks still meet the raking stem.
            const uint pitch = 0x3c3830, salt = 0x93846a, stripe = 0x3c6863;
            Scantling(new Vector3(0, .014f, -1.22f), new Vector3(0, .014f, 1.29f), X, .165f, .28f, pitch);
            Scantling(new Vector3(0, .04f, -1.08f), new Vector3(0, 1.145f, -1.4f), X, .11f, .133f, Heart);
            for (int k = -2; k <= 2; ++k)
                Block(new Vector3(.211f * k, .254f, .06f), .206f, .06f, 1.81f, k % 2 == 0 ? Oak : Heart, Wood);
            foreach (int s in Sides)
            {
                Vector3 Frame(int i, float height)
                {
                    float u = i / 6f;
                    float beam = i == 0 ? .018f : .82f * (1 - Pow(1 - u, 3)) - .21f * u * u;
                    return new Vector3(s * (beam + height * .16f * u), .148f + beam * .17f + height * (.724f - .32f * u),
                                       -1.16f + u * 2.265f - height * .197f * (1 - u));
                }
                for (int i = 1; i <= 6; i++)
                {
                    Vector3 foot = Frame(i, 0);
                    float high = s < 0 ? 1.08f : i == 1 ? 1 : .23f + .14f * (i % 3);
                    Scantling(new Vector3(0, .136f, foot.Z), foot, Z, .096f, .094f, Heart);
                    Scantling(foot - Y * .044f, Frame(i, high), Z, .087f, .068f, i % 3 == 0 ? Oak : salt);
                    if (s > 0 && i > 1)
                        Rod(Frame(i, high - .04f), Frame(i, high) + new Vector3(-.024f, .069f, .016f),
                            .024f, .004f, Ash, Wood, 4);
                }
                for (int j = 0; j < 5; j++)
                {
                    float v = .225f * j;
                    int end = s < 0 ? j == 4 ? 5 : 6 : j == 0 ? 6 : j == 1 ? 3 : 1;
                    for (int i = 0; i < end; i++)
                    {
                        Vector3 a = Frame(i, v) + X * (s * .046f);
                        Vector3 b = Frame(i + 1, v) + X * (s * .046f);
                        Vector3 over = Vector3.Normalize(b - a) * .008f;
                        Scantling(a - over, b + over, Frame(i, v + .1f) - Frame(i, v),
                                  .157f - .009f * i, .044f, j == 4 ? stripe : j < 2 ? pitch : j == 2 ? Oak : salt);
                        Vector3 peg = b + X * (s * .021f);
                        Rod(peg, peg + X * (s * .01f), .013f, .012f, Copper, Metal, 5);
                    }
                }
            }
            Scantling(new Vector3(-.62f, .36f, .88f), new Vector3(.79f, -.03f, .61f), Z, .17f, .064f, salt);
            Coil(new Vector3(.259f, .303f, -.52f), .141f, 3);
            Bent(Rope, Weave, 6, .021f, .018f, new Vector3(.32f, .34f, -.43f),
                 new Vector3(.49f, .31f, -.31f), new Vector3(.76f, .54f, -.365f),
                 new Vector3(.87f, .39f, -.34f), new Vector3(.93f, -.043f, -.11f));
        }
    }
}
