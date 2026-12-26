using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.TimberLookout;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        static readonly Vector3 SpearShoe = new Vector3(.63f, TimberLookout.Height, -.591f);

        // Sills above the wet feet. The four shoes and the foot of the
        // ladder can be on five different contours of the hill.
        internal static Fittings Lookout(Func<float, float, float> ground, TimberLookout watch = null, Point north = default)
        {
            var f = new Fittings();
            const float h = TimberLookout.Height, upper = h + 2.04f;
            const float railY = h + Guard, ladder = Gap + RailRadius;
            foreach (int i in Sides)
            {
                foreach (int j in Sides)
                {
                    Vector3 at = new Vector3(i * Leg, 0, j * Leg);
                    float foot = ground(at.X, at.Z);
                    f.Masonry(at + Y * (foot - .042f), .325f, .37f, .325f, Shade, .046f, .036f);
                    f.Masonry(at + Y * (foot + .19f), .31f, .106f, .31f, Pale, .028f);
                    f.Rod(at + Y * (foot + .22f), at + Y * (h - .15f), .123f, .1f, Oak, Wood, 7, false, false);
                    f.Rod(at + Y * (foot + .24f), at + Y * (foot + .35f), .131f, .13f, Iron, Metal, 7);
                    // Diagonals on opposite cheeks of the same bay.
                    float low = Min(h - .95f, foot + .53f);
                    Vector3 baseA = at + Z * (.068f * i);
                    Vector3 baseB = at + X * (.068f * j);
                    f.Rod(baseA + Y * low, baseA - X * (2 * i * Leg) + Y * (h - .38f), .064f, .057f, Cedar, Wood, 5);
                    f.Rod(baseB + Y * low, baseB - Z * (2 * j * Leg) + Y * (h - .38f), .064f, .057f, Cedar, Wood, 5);
                    // Roof stanchions carry down onto the outer ends of the joists.
                    Vector3 post = new Vector3(i * Rail, 0, j * Rail);
                    f.Block(post + Y * ((upper + h) / 2), .116f, upper - h, .116f, Heart, Wood);
                    f.Rod(post + Y * (upper - .51f), post - X * (i * .53f) + Y * upper, .044f, .05f, Ash, Wood, 5);
                    f.Rod(post + Y * (upper - .51f), post - Z * (j * .53f) + Y * (upper - .08f), .044f, .05f, Ash, Wood, 5);
                    f.Block(post + Y * (railY - .105f), .13f, .059f, .13f, Copper, Metal);
                }
                f.Block(new Vector3(0, h - .295f, i * Leg), TimberLookout.Half * 2, .174f, .166f, Heart, Wood);
                f.Block(new Vector3(i * Leg, h - .141f, 0), .156f, .144f, 2 * TimberLookout.Half, Cedar, Wood);
                f.Block(new Vector3(i * Rail, railY, 0), .1f, .087f, 2 * Rail, Ash, Wood);
                f.Block(new Vector3(i * Rail, h + .08f, 0), .064f, .154f, 2 * Rail, Cedar, Wood);
                f.Rod(new Vector3(i * Rail, h + .46f, -Rail), new Vector3(i * Rail, h + .46f, Rail),
                    .034f, .034f, Oak, Wood, 6, false, false);
                f.Block(new Vector3(i * Rail, upper - .075f, 0), .14f, .14f, 2.53f, Cedar, Wood);
                f.Block(new Vector3(0, upper, i * Rail), 2.34f, .108f, .127f, Dark, Wood);
                // A separate short rail to either side leaves the head of the ladder open.
                f.Block(new Vector3(i * (Rail + Gap) / 2, railY, Rail), Rail - Gap, .087f, .098f, Ash, Wood);
            }
            f.Block(new Vector3(0, railY, -Rail), 2 * Rail, .087f, .098f, Ash, Wood);
            f.Block(new Vector3(0, h - .141f, 0), .156f, .144f, 2 * TimberLookout.Half, Heart, Wood);
            for (int n = 0; n < 10; n++)
                f.Block(new Vector3(0, h - .036f, (n - 4.5f) * (TimberLookout.Half / 5)), 2 * TimberLookout.Half, .072f, TimberLookout.Half / 5 - .004f,
                    n % 3 == 0 ? 0xa47951u : n % 3 == 1 ? 0x91694au : Ash, Wood);

            float bottom = watch == null ? 0 : watch.Floor - watch.Base;
            int count = watch?.Rungs ?? (int)Round(h / .3f);
            foreach (int side in Sides)
            {
                float foot = ground(ladder * side, RungBottom) - .1f;
                float depth = watch == null ? RungBottom : RungBottom - watch.Ladder.Offset(foot - bottom);
                Vector3 toe = new Vector3(ladder * side, foot, depth);
                Vector3 head = new Vector3(ladder * side, h, RungTop);
                f.Rod(toe, head, .06f, .052f, Oak, Wood, 7);
                f.Rod(head, head + Y * HandHeight - Z * HandLean, .052f, .045f, Cedar, Wood, 7);
                for (int n = 0; n < 5; n++)
                {
                    float grip = .67f + .038f * n;
                    f.Rod(head + (Y - Z * (HandLean / HandHeight)) * grip, head + (Y - Z * (HandLean / HandHeight)) * (grip + .033f), .054f, .054f,
                        n == 0 || n == 4 ? Brass : Canvas, n == 0 || n == 4 ? Metal : Weave, 7, false, false);
                }
            }
            for (int n = 1; n < count; n++)
            {
                float rise = watch?.Ladder.Level(n - 1) ?? h * n / count;
                float lean = watch?.Ladder.Offset(rise) ?? (RungBottom - RungTop) * n / count;
                float radius = watch?.Ladder.Radius ?? .034f;
                Vector3 mid = new Vector3(0, bottom + rise, RungBottom - lean);
                f.Rod(mid - X * .576f, mid + X * .576f, radius, radius, Ash, Wood, 8);
                foreach (int i in Sides)
                    f.Rod(mid + X * (.548f * i), mid + X * (.57f * i), .041f, .041f, Iron, Metal, 6, false, false);
            }

            f.WatchRoof(upper);
            Point needle = watch == null ? new Point(0, -1) : new Point(north.Dot(watch.Forward.Right), north.Dot(watch.Forward));
            f.WatchDesk(new Vector3(needle.X, 0, needle.Z));
            return f;
        }

        // A tapering timber ridge and broad overlapping courses. Open
        // gables leave room to stand all the way out to either rail.
        void WatchRoof(float plate)
        {
            const float width = 1.36f, end = 1.39f;
            Vector3 peak = new Vector3(0, plate + .63f, 0);
            foreach (int i in Sides)
            {
                var slope = new Vector3(width * i, -.73f, 0);
                foreach (float run in new[] { -1.27f, -.45f, .45f, 1.27f })
                    Rod(peak + Z * run, peak + slope + Z * run, .067f, .076f, Cedar, Wood, 5);
                Vector3 eave = peak + slope;
                Block(eave, .09f, .111f, 2 * end, Heart, Wood);
                for (int n = 0; n < 6; n++)
                {
                    Vector3 high = peak + slope * (n / 6f) + Y * .056f;
                    Vector3 low = peak + slope * ((n + 1) / 6f) + Y * .084f;
                    uint finish = n % 3 == 0 ? 0x446564u : n % 3 == 1 ? 0x4d716au : 0x486764u;
                    Sheer(high - Z * end, high + Z * end, low + Z * end, finish, Wood, low - Z * end);
                    Sheer(low - Z * end, low + Z * end, low + Z * end - Y * .034f, 0x263f3c, Wood, low - Z * end - Y * .034f);
                }
                Vector3 rake = Z * (end * i) + peak + Y * .035f;
                foreach (int side in Sides)
                    Rod(rake, rake + new Vector3(width * side, -.73f, 0), .082f, .072f, 0x884c2cu, Wood, 5);
                Rod(peak + Z * (i * Rail) - Y * .615f, peak + Z * (i * Rail), .058f, .065f, Oak, Wood, 6);
            }
            Rod(peak - Z * 1.52f + Y * .058f, peak + Z * 1.52f + Y * .058f, .088f, .082f, Copper, Metal, 6);
            Flag(peak + Z * Rail, .94f, 0xa7442d, .83f);
        }

        void WatchDesk(Vector3 north)
        {
            Vector3 top = new Vector3(0, TimberLookout.Height + Work, TimberLookout.Table);
            foreach (int i in Sides)
            {
                Block(top + X * (.6f * i) - Y * (Work / 2), .089f, Work, .1f, Oak, Wood);
                Block(top + X * (.6f * i) - Y * .1f - Z * .062f, .075f, .098f, .302f, Heart, Wood);
            }
            // Leave a notch in the forward corner for the shaft.
            Block(top - X * .127f - Y * .035f, 1.236f, .07f, 2 * (TableLip - TimberLookout.Table), Ash, Wood);
            Block(top + X * .616f - Y * .035f - Z * .066f, .25f, .07f, .328f, Ash, Wood);
            Block(top - X * .113f - Y * .105f + Z * .19f, 1.185f, .092f, .054f, Cedar, Wood);
            // A shallow wooden slant for the loose survey, and a raised lip.
            Block(top + Z * .176f + Y * .021f, .77f, .042f, .021f, Heart, Wood);
            Block(top - Z * .129f + Y * .083f, .758f, .166f, .039f, Cedar, Wood);
            Vector3 a = top + Z * .165f + Y * .031f;
            Vector3 b = top - Z * .17f + Y * .18f;
            Sheer(a - X * .379f, a + X * .379f, b + X * .379f, Dark, Wood, b - X * .379f);
            Vector3 compass = top - X * .55f;
            Rod(compass, compass + Y * .061f, .11f, .11f, Brass, Metal, 14);
            Rod(compass + Y * .06f, compass + Y * .064f, .094f, .094f, Bone, Weave, 14);
            Vector3 center = compass + Y * .067f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 ray = Out(i * PI / 4, .081f);
                Vector3 d = Vector3.Cross(Y, ray) * .055f;
                Sheer(center + ray * .8f, center + ray + d, center + ray - d, Dark, Weave);
            }
            Vector3 cross = Vector3.Cross(north, Y) * .017f;
            center += Y * .002f;
            Face(center - cross, center + cross, center + north * .082f, Wine, Weave);
            Face(center + cross, center - cross, center - north * .082f, Slate, Weave);
            // Brass dividers lie flat between the compass and the lip.
            Vector3 pivot = top - X * .675f + Z * .15f + Y * .011f;
            Rod(pivot - Y * .009f, pivot + Y * .012f, .016f, .016f, Bright, Metal, 7);
            foreach (int i in Sides)
            {
                Vector3 arm = new Vector3(.17f, 0, .016f + i * .037f);
                Rod(pivot, pivot + arm * .81f, .009f, .006f, Brass, Metal, 5);
                Rod(pivot + arm * .81f, pivot + arm - Y * .008f, .006f, .001f, Iron, Metal, 5);
            }
            // A catch on the frame and a bronze shoe take the spear's weight.
            Vector3 boot = SpearShoe;
            Rod(boot, boot + Y * .059f, .065f, .063f, Bronze, Metal, 8);
            Rod(boot + Y * .044f, boot + Y * .06f, .037f, .037f, Char, Matte, 8);
            Vector3 hook = boot - X * .057f + Y * (Work - .036f);
            Block(hook - Z * .05f, .19f, .036f, .052f, Bronze, Metal);
            foreach (int i in Sides) Block(hook + X * (.042f * i), .026f, .036f, .091f, Bronze, Metal);
        }


        internal static Fittings WatchSupplies(TimberLookout watch, IIsland island, Ware ware)
        {
            var f = new Fittings();
            Vector3 top = new Vector3(0, TimberLookout.Height + Work, TimberLookout.Table);
            if (ware == Ware.Chart) f.FieldChart(watch, island, top);
            else if (ware == Ware.Spear)
                f.Add(Spear(), Matrix4x4.CreateRotationX(-PI / 2) * Matrix4x4.CreateRotationZ(.085f) *
                    Matrix4x4.CreateTranslation(SpearShoe + Y * .128f));
            else if (ware is Ware.Planks or Ware.Cloak)
                f.Add(Pile(ware), new Vector3(0, TimberLookout.Height, TimberLookout.Table), PI / 2);
            else f.Add(Pile(ware), top + X * .55f - Z * .044f);
            return f;
        }

        // The lookout keeper's sheet depicts just the surrounding hillside.
        // The contours and compass share the desk's orientation in the world.
        void FieldChart(TimberLookout watch, IIsland island, Vector3 top)
        {
            Vector3 center = top + Y * .121f;
            Vector3 across = X * .32f, down = new Vector3(0, -.064f, .144f);
            Sheer(center - across + down, center + across + down, center + across - down, 0xf7db91, Weave, center - across - down);
            foreach (int i in Sides)
            {
                Vector3 roll = center + across * i + Y * .022f;
                Rod(roll - down, roll + down, .029f, .031f, Sail, Weave, 10);
                Rod(roll - down * 1.12f, roll + down * 1.12f, .016f, .016f, Copper, Metal, 8);
            }

            const int cols = 12, rows = 6;
            const float step = 10;
            Vector3 At(int x, int z) => center + across * ((x - cols / 2) * .14f) + down * ((z - rows / 2) * .28f);
            var relief = new float[cols + 1, rows + 1];
            float low = float.MaxValue, high = float.MinValue;
            for (int x = 0; x <= cols; x++)
            for (int z = 0; z <= rows; z++)
            {
                float y = island.Sample(watch.At((x - cols / 2) * step, (z - rows / 2) * step)).Y;
                relief[x, z] = y;
                low = Min(low, y); high = Max(high, y);
            }
            // Use finer ink on shallow slopes. Spacing remains in whole
            // metres and a steep ridge cannot turn into a solid patch.
            float separation = Max(1, Ceiling((high - low) / 12));

            for (int x = 0; x < cols; x++)
            for (int z = 0; z < rows; z++)
            {
                var a = At(x, z); var b = At(x + 1, z); var c = At(x + 1, z + 1); var d = At(x, z + 1);
                Contours(a, relief[x, z], b, relief[x + 1, z], c, relief[x + 1, z + 1]);
                Contours(a, relief[x, z], c, relief[x + 1, z + 1], d, relief[x, z + 1]);
            }

            // A forty-metre scale and a compass rose matching the needle.
            Vector3 inset = Y * .003f;
            Vector3 scale = center + down * .927f - across * .78f + inset;
            for (int k = 0; k < 4; k++)
            {
                Vector3 a = scale + across * (.14f * k);
                Vector3 b = a + across * .14f;
                Sheer(a, b, b - down * .048f, k % 2 == 0 ? Peat : Rust, Weave, a - down * .048f);
                Sheer(a, a - X * .003f, a - X * .003f - down * .075f, Char, Weave, a - down * .075f);
            }
            Vector3 rose = center + across * .58f - down * .42f + Y * .004f;
            Vector3 north = X * island.Frame.North.Dot(watch.Forward.Right) +
                Vector3.Normalize(down) * island.Frame.North.Dot(watch.Forward);
            Vector3 east = X * island.Frame.North.Right.Dot(watch.Forward.Right) +
                Vector3.Normalize(down) * island.Frame.North.Right.Dot(watch.Forward);
            for (int k = 0; k < 8; k++)
            {
                float angle = k * PI / 4;
                Vector3 ray = north * Cos(angle) + east * Sin(angle);
                Vector3 normal = (east * Cos(angle) - north * Sin(angle)) * .006f;
                Vector3 point = rose + ray * (k == 0 ? .061f : k % 2 == 0 ? .045f : .028f);
                Sheer(rose - normal, rose + normal, point, k == 0 ? Wine : Peat, Weave);
            }

            void Contours(Vector3 a, float lo, Vector3 b, float mid, Vector3 c, float hi)
            {
                if (lo > mid) { (lo, mid) = (mid, lo); (a, b) = (b, a); }
                if (mid > hi) { (mid, hi) = (hi, mid); (b, c) = (c, b); }
                if (lo > mid) { (lo, mid) = (mid, lo); (a, b) = (b, a); }
                for (float h = Ceiling(lo / separation) * separation; h < hi; h += separation)
                {
                    Vector3 u = Vector3.Lerp(a, c, (h - lo) / (hi - lo)) + Y * .0016f;
                    Vector3 v = (h < mid ? Vector3.Lerp(a, b, (h - lo) / (mid - lo)) :
                        Vector3.Lerp(b, c, (h - mid) / (hi - mid))) + Y * .0016f;
                    if ((u - v).LengthSquared() < .0000001f) continue;
                    bool major = h % (separation * 3) == 0;
                    Vector3 offset = Vector3.Normalize(Vector3.Cross(u - v, Y)) * (major ? .0026f : .0017f);
                    Sheer(u - offset, u + offset, v + offset, h == 0 ? Sea : major ? Wine : Bronze, Weave, v - offset);
                }
            }
        }
    }
}
