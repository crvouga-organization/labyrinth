using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        const uint Willow = 0xc3995d, Bark = 0x805537, Tarred = 0x493627;
        const float BenchTop = .83f;

        // A ribbed willow pot, open on its broad left end. The rods
        // turn back inwards into a smaller mouth, clear of the tail plug.
        void Pot(Vector3 centre, bool working, bool soaked)
        {
            const int reeds = 18;
            const float length = Fishery.Length, rim = Fishery.Radius;
            Point Section(float t) => new Point((t - .5f) * length,
                rim * (1 - .44f * t * t) * (.91f + .13f * Sin(t * PI)));
            Vector3 At(float n, float t, float lift = 0)
            {
                var s = Section(t);
                float angle = n * (2 * PI / reeds);
                return centre + X * s.X + (Y * Cos(angle) + Z * Sin(angle)) * (s.Z + lift);
            }
            for (int i = 0; i < reeds; i++)
            {
                uint colour = soaked ? 0x74553a : i % 3 == 1 ? 0xd6ad71 : Willow;
                for (int j = 0; j < 4; j++)
                    Rod(At(i, j * .25f), At(i, j * .25f + .25f, working && j == 3 ? .026f : 0),
                        .006f, .005f, colour, Wood, 4, false, working && j == 3);
                if (working) continue;
                Vector3 inside = centre - X * .18f + (At(i, 0) - centre + X * (.5f * length)) * .32f;
                Rod(At(i, 0), inside, .0055f, .003f, soaked ? Tarred : Bark, Wood, 4, false, false);
            }
            for (int row = 0; row <= (working ? 5 : 9); row++)
            {
                float t = row / 9f;
                for (int k = 0; k < reeds; k++)
                {
                    Vector3 A(int i, float side) => At(i, t + side, ((i + row) & 1) == 0 ? .007f : -.007f);
                    var dye = row % 4 == 0 ? Tarred : soaked ? Bark : row % 2 == 0 ? 0xb08248 : Willow;
                    Sheer(A(k, -.013f), A(k + 1, -.013f), A(k + 1, .013f), dye, Weave, A(k, .013f));
                }
            }
            if (!working)
                Rod(centre + X * .343f, centre + X * .4f, .071f, .08f, soaked ? Tarred : Oak, Wood, 12);
        }

        internal static Fittings NetBench(bool fishing)
        {
            var f = new Fittings();
            foreach (int i in Sides)
            {
                foreach (int j in Sides)
                {
                    var foot = X * (i * .59f) + Z * (j * .29f);
                    f.Block(foot + Y * .395f, .083f, .80f, .08f, Oak, Wood);
                }
                f.Block(X * (i * .59f) + Y * .715f, .105f, .10f, .79f, Heart, Wood);
                f.Rod(X * (i * .59f) + Y * .23f - Z * .29f, X * (i * .28f) + Y * .73f - Z * .29f, .037f, .036f, Cedar, Wood, 5);
                f.Rod(X * (i * .59f) - Z * .30f + Y * .735f, X * (i * .59f) - Z * .30f + Y * 1.77f, .035f, .026f, Heart, Wood, 7);
            }
            for (int k = -1; k <= 1; k++)
                f.Block(Y * (BenchTop - .032f) + Z * (.263f * k), 1.43f, .064f, .256f, k == 0 ? Oak : Cedar, Wood);
            f.Block(Y * .23f - Z * .29f, 1.21f, .075f, .07f, Heart, Wood);
            f.Rod(-X * .68f + Y * 1.66f - Z * .30f, X * .68f + Y * 1.66f - Z * .30f, .031f, .027f, Oak, Wood, 8);
            // The mended panel hangs at its selvage. Leave a split in
            // the lower corner, with loose ends on either side of it.
            Vector3 Knot(int i, int j)
            {
                float u = (i + (j & 1) * .5f) / 10f;
                float sag = 4 * u * (1 - u);
                return X * (-.55f + u * .80f) + Y * (1.66f - j * .052f - .087f * sag)
                     - Z * (.265f + .027f * Sin(7 * u + j * .47f));
            }
            for (int j = 0; j < 9; j++)
            for (int i = 0; i <= 10 - (j & 1); i++)
            for (int leg = 0; leg < 2; leg++)
            {
                int n = i + ((j & 1) == 0 ? -leg : leg);
                if (n < 0 || n > 10 - ((j + 1) & 1) || j >= 6 && i == 7) continue;
                f.Rod(Knot(i, j), Knot(n, j + 1), .0036f, .0036f, j == 0 ? Sea : 0x9b8b69, Weave, 3, false, false);
            }
            for (int i = 0; i <= 10; i += 2)
                f.Lump(Knot(i, 0), new Vector3(.025f,.033f,.034f), i % 4 == 0 ? Sea : Bone, Wood, 7, 4);
            f.Pot(new Vector3(-.19f, BenchTop + .152f, .067f), true, false);
            f.Coil(new Vector3(.473f, BenchTop + .018f, -.067f), .113f, 3);
            // A handful of stripped rods is laid across the front lip.
            for (int i = 0; i < 6; i++)
                f.Rod(new Vector3(.052f, BenchTop + .009f, .252f + i * .011f),
                      new Vector3(.657f - i * .007f, BenchTop + .01f, .204f + .022f * i),
                      .007f, .004f, i % 2 == 0 ? Bark : Willow, Wood, 4);
            if (!fishing)
            {
                f.Pot(new Vector3(0, .425f, -.016f), false, false);
                for (int i = -1; i <= 1; i++)
                    f.Block(new Vector3(0,.25f,i * .137f), 1.28f, .049f, .13f, Oak, Wood);
            }
            return f;
        }

        internal static Fittings LoopOnHook()
        {
            var f = new Fittings();
            for (int j = 0; j < 3; j++)
            {
                Vector3 Loop(int i)
                {
                    float angle = i * (PI / 9);
                    return X * (.084f * Sin(angle) + j * .006f) + Y * ((Cos(angle) - 1) * .133f) + Z * (.016f * j);
                }
                for (int i = 0; i < 18; i++)
                    f.Rod(Loop(i), Loop(i + 1), .0073f, .0073f, j == 0 ? Willow : Bark, Weave, 5, false, false);
            }
            f.Block(new Vector3(0,-.04f,.016f), .135f,.042f,.056f, Sea, Weave);
            return f;
        }

        // Local forward is the actual direction from the bank to the
        // basket. The float carries the painter down to the submerged rim.
        internal static Fittings SetBasket(Fishery set, float toe)
        {
            var f = new Fittings();
            float reach = set.Bank.Distance(set.Wet), surface = set.Water - set.Foot;
            Vector3 post = Z * Fishery.Stake, cork = Z * reach + Y * surface;
            f.Rod(post + Y * (toe - .22f), post + Y * Fishery.Head, Fishery.Girth, .047f, Heart, Wood, 8);
            f.Rod(post + Y * .84f, post + Y * .91f, .049f, .049f, Sea, Weave, 8);
            f.Rod(post + Y * (Fishery.PegHook - .01f), post - Z * .15f + Y * (Fishery.PegHook + .01f), .018f, .014f, Oak, Wood, 6);
            for (int j = 0; j < 4; j++) f.Hoop(post + Y * (.58f + .02f * j), .057f, .011f, Willow, Weave, 10, 4);
            Vector3 centre = Z * reach + Y * (set.Bed - set.Foot + Fishery.Radius - .016f);
            f.Pot(centre, false, true);
            f.Rod(post + Y * .63f, cork, .009f, .008f, Willow, Weave, 5);
            f.Rod(centre + Y * .09f, cork, .009f, .009f, Tarred, Weave, 5);
            f.Lump(cork + Y * .033f, new Vector3(.069f, .119f, .069f), Bone, Wood, 9, 6, .08f);
            f.Rod(cork + Y * .03f, cork + Y * .096f, .071f, .062f, Sea, Weave, 10);
            return f;
        }
    }
}
