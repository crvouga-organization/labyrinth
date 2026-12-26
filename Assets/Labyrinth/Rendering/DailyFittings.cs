using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What people have about them on an ordinary day. Metres, for somebody 1.72 m tall.
    public enum Chattel : byte { Basket, Stool, Net, Mug, Broom, Rod, Mat, Knife, Herbs, Reel, Beaker, Water, Catch, Hoop, Staff, Twine, Float, Bridle, Linen, Count }

    internal sealed partial class Fittings
    {
        public static Fittings Daily(Chattel kind)
        {
            var f = new Fittings();
            const uint wicker = 0x8a6b43, withy = 0x6d5233, twine = 0x62563f, straw = 0x9b8650, clay = 0x8a5a41, wool = 0x6f5a4c, linen = 0xa99b80;
            switch (kind)
            {
                case Chattel.Linen:
                    f.Block(Y * .006f, .153f, .012f, .105f, 0xada38f, Weave, .004f);
                    float fold = TableSetting.Fold;
                    f.Block(Y * (fold - .0035f) + X * .005f, .132f, .007f, .102f, 0xdcd3ba, Weave, .002f);
                    for (int i = -1; i <= 1; i += 2)
                        f.Block(Y * fold + X * (.005f + i * .05f), .008f, .002f, .10f, 0x6e5450, Weave);
                    break;
                case Chattel.Float:
                    f.Lump(Vector3.Zero, new Vector3(.035f, .051f, .035f), 0xb76e36, Wood, 8, 6);
                    f.Rod(Y * .02f, Y * .038f, .036f, .026f, linen, Weave, 8);
                    f.Rod(-Y * .04f, -Y * LiftNet.Hook, .005f, .005f, twine, Weave, 4);
                    f.Rod(-Y * LiftNet.Hook, -Y * .086f, .012f, .012f, 0x3a4140, Metal, 5);
                    break;
                case Chattel.Twine:
                    f.Rod(Vector3.Zero, Y, LiftNet.Cord, LiftNet.Cord, 0xc4a978, Weave, 7);
                    break;
                case Chattel.Staff:
                    f.Staff(Vector3.Zero, Y);
                    break;
                case Chattel.Bridle:
                {
                    // Separate, so the three legs can fold against the rim.
                    var knot = Y * LiftNet.Branch;
                    f.Lump(knot, new Vector3(.015f, .019f, .015f), straw, Weave, 6, 4);
                    for (int i = 0; i < 12; i += 4)
                        f.Rod(CreelLip(i), knot, .005f, .005f, 0xbc9a65, Weave, 4, false, false);
                    break;
                }
                case Chattel.Knife:
                    // The tang lies along +Z from the holding fist to
                    // the working hand. Keep a blunt spine on top.
                    f.Rod(-Z * .064f, Z * .077f, .022f, .017f, withy, Wood, 8);
                    f.Rod(Z * .055f, Z * .073f, .032f, .032f, Brass, Metal, 8);
                    f.Block(Z * .167f, .014f, .036f, .187f, 0x9ea39b, Metal, .006f);
                    f.Block(Z * .172f - Y * .015f, .017f, .006f, .178f, 0xe1dac4, Metal);
                    break;
                case Chattel.Herbs:
                    for (int i = -2; i <= 2; ++i)
                    {
                        Vector3 tip = Y*(.119f+.027f*Cos(i*2)) + Z*(.076f+i*.034f) + X*(.036f*Sin(i));
                        f.Rod(-tip*.43f, tip, .005f, .003f, 0x5a703e, Matte, 4, false, false);
                        f.Lump(tip,new Vector3(.018f,.042f,.022f), i % 2 == 0 ? 0x74904aU : 0x59744bU, Matte, 5, 3);
                        if (i != 0) f.Lump(tip + Y*.036f,new Vector3(.013f,.018f,.012f),0xceaa79, Matte, 5, 3);
                    }
                    f.Rod(Y*.024f+Z*.013f, Y*.039f+Z*.023f, .029f, .026f, twine, Weave, 6);
                    break;
                case Chattel.Reel:
                    f.Rod(-Z*.057f,Z*.162f,.013f,.013f,Ash,Wood,6);
                    foreach (float z in new[] { .051f,.141f })
                        f.Rod(Z*z,Z*(z+.012f),.066f,.066f,Oak,Wood,10);
                    for (int i = 0; i < 6; ++i)
                        f.Rod(Z*(.063f+i*.013f),Z*(.075f+i*.013f),.053f,.052f,i%2 == 0 ? straw : linen,Weave,10,false,false);
                    break;
                case Chattel.Hoop:
                case Chattel.Catch:
                case Chattel.Basket:
                {
                    // Held before the belly by both rims. The origin is midway between the hands.
                    const int around = 12;
                    float[] high = { -WickerBasket.Depth, -.165f, -.09f }, wide = { .02f, .135f, .165f };
                    Vector3 On(int i, int j) => j == 3 ? CreelLip(i) :
                        new Vector3(Sin(2 * PI * i / around) * wide[j] * WickerBasket.Bow, high[j], Cos(2 * PI * i / around) * wide[j] * .9f);
                    for (int i = 0; i < around; i++)
                        for (int j = 0; j < 3; j++)
                        {
                            f.Face(On(i, j), On(i + 1, j), On(i + 1, j + 1), (i + j) % 2 == 0 ? wicker : withy, Weave, On(i, j + 1));
                            if (j == 2) f.Face(On(i + 1, j), On(i, j), On(i, j + 1), withy, Weave, On(i + 1, j + 1));
                        }
                    for (int i = 0; i < around; i++) f.Rod(On(i, 3), On(i + 1, 3), .014f, .014f, withy, Weave, 5, false, false);
                    // The dip and the carry use one lined collecting creel.
                    // Bind the twelve ribs under the heel with a weighted
                    // hoop. The fisherman takes that hoop to the slab too.
                    if (kind != Chattel.Basket)
                    {
                        for (int i = 0; i < around; i++)
                        {
                            var foot = On(i, 1);
                            f.Rod(foot, On(i + 1, 1), .007f, .007f, 0x374144, Metal, 4, false, false);
                            var highA = On(i, 2);
                            highA += .008f * Vector3.Normalize(new Vector3(highA.X, 0, highA.Z));
                            f.Cord(foot, highA, straw);
                            f.Cord(highA, On(i, 3), straw);
                            if (i % 4 == 0) f.Lump(CreelLip(i), new Vector3(.017f, .017f, .017f), withy, Weave, 5, 4);
                        }
                    }
                    f.Lump(-Y * .045f, new Vector3(.17f, .055f, .135f), linen, Weave, 9, 5, .3f, 7);
                    if (kind == Chattel.Hoop) break;
                    if (kind == Chattel.Catch)
                    {
                        // The short staff now lies across the same two grips.
                        f.Staff(X * WickerBasket.Palm, -X * WickerBasket.Palm);
                        // Little silver fish lie head to tail on the cloth.
                        // Their tails follow the same fork as the larger fish
                        // on the cutting board, clear of both handholds.
                        for (int i = -1; i <= 1; i += 2)
                        {
                            Vector3 along = X * i;
                            Vector3 at = Z * (i * .055f) + Y * .019f + along * .024f;
                            f.Lump(at, new Vector3(.126f, .033f, .047f), 0xb4d2cb, Matte, 8, 5, .08f, 3);
                            f.Rod(at - along*.10f + Y*.021f, at + along*.076f + Y*.018f,
                                  .008f,.021f,0x22515b,Matte,6);
                            Vector3 tail = at - along * .091f;
                            for (int j = -1; j <= 1; j += 2)
                            {
                                Vector3 tip = tail - along*.078f + Z*(.039f*j) + Y*.031f;
                                f.Rod(tail, tip, .014f,.003f,0x426b77,Matte,5);
                            }
                            Vector3 eye = at + along*.086f + Y*.023f;
                            f.Lump(eye, new Vector3(.012f,.008f,.012f),0xdea561,Matte,6,3);
                            f.Lump(eye + Y*.005f, new Vector3(.007f),0x142223,Matte,6,3);
                        }
                        break;
                    }
                    f.Lump(new Vector3(.05f, -.005f, .02f), new Vector3(.07f, .04f, .06f), clay, Matte, 7, 5, .2f, 9, soft: true);
                    f.Lump(new Vector3(-.06f, 0, -.02f), new Vector3(.06f, .04f, .06f), straw, Weave, 7, 5, .2f, 11);
                    break;
                }
                case Chattel.Stool:
                {
                    const float top = .245f * 1.72f;
                    f.Rod(Y * (top - .045f), Y * top, .165f, .160f, Oak, Wood, 12);
                    for (int i = 0; i < 3; i++)
                    {
                        float a = 2 * PI * i / 3 + .5f;
                        var way = new Vector3(Sin(a), 0, Cos(a));
                        f.Rod(way * .175f - Y * .06f, way * .095f + Y * (top - .03f), .019f, .024f, Ash, Wood, 6, false, false);
                    }
                    break;
                }
                case Chattel.Net:
                {
                    // Drawn over the knees and heaped on the ground before them.
                    const int cells = 7, rows = 8;
                    Vector3 On(int i, int j)
                    {
                        float across = (i / (float)cells - .5f) * (.44f + .05f * j), t = j / (float)rows;
                        float along = .16f + .62f * t, high = t < .45f ? .58f - .06f * Cos(across * 9) : .58f * (1 - (t - .45f) / .55f) + .025f;
                        return new Vector3(across + .02f * Sin(j * 2.1f + i), high + .012f * Sin(i * 1.7f + j), along);
                    }
                    for (int j = 0; j <= rows; j++)
                        for (int i = 0; i <= cells; i++)
                        {
                            if (i < cells && j < rows) { f.Cord(On(i, j), On(i + 1, j + 1), twine); f.Cord(On(i + 1, j), On(i, j + 1), twine); }
                            if (i < cells && (j == 0 || j == rows)) f.Rod(On(i, j), On(i + 1, j), .007f, .007f, withy, Weave, 4, false, false);
                        }
                    // The rest lies in a heap, loop over loop.
                    f.Lump(new Vector3(.05f, .025f, .92f), new Vector3(.25f, .055f, .17f), 0x453c2d, Weave, 13, 5, .22f, 5);
                    f.Lump(new Vector3(-.10f, .02f, .86f), new Vector3(.15f, .045f, .12f), 0x4d4332, Weave, 11, 5, .22f, 6);
                    for (int i = 0; i < 13; i++)
                    {
                        float turn = i * 2.39996f, out_ = .035f * Sqrt(i);
                        var middle = new Vector3(.02f + Sin(turn) * out_ * 1.35f, .066f - .012f * out_ / .14f, .90f + Cos(turn) * out_ * .9f);
                        Vector3 Loop(int k)
                        {
                            float a = turn * 1.7f + k * 1.15f;
                            return middle + new Vector3(Sin(a) * .085f, .014f * Sin(a * 2 + i) - .10f * out_, Cos(a) * .058f);
                        }
                        for (int k = 0; k < 5; k++) f.Rod(Loop(k), Loop(k + 1), .0042f, .0042f, i % 3 == 0 ? withy : twine, Weave, 3, false, false);
                    }
                    for (int i = 0; i < 4; i++) f.Rod(On(i * 2, rows) + Y * .01f, On(i * 2, rows) + new Vector3(.06f, .02f, .03f), .024f, .024f, clay, Matte, 7);
                    break;
                }
                case Chattel.Beaker:
                case Chattel.Water:
                {
                    // Glazed earthenware. The same rim rests on the lips
                    // and the same bow comes to the palm on either side.
                    const float h = TableSetting.HalfCup;
                    const uint glaze = 0x507d82, lip = 0xe0b370;
                    // One continuous wall from the foot through the rolled
                    // lip and back down into the cup. Preserve the interior
                    // when the last drink is gone.
                    f.Turned(Vector3.Zero,10,glaze,Fired,(0,-h),(.035f,-h),(.044f,.029f),(.042f,h-.008f));
                    f.Turned(Vector3.Zero,10,lip,Fired,(.042f,h-.008f),(.044f,h),(.038f,h),(.038f,.051f));
                    const float bottom = .009f-h;
                    f.Turned(Vector3.Zero,10,0x315253,Fired,(.038f,.051f),(.033f,bottom),(0,bottom));
                    if (kind == Chattel.Water)
                    {
                        const float surface = .048f;
                        const float rim = .033f+.005f*(surface-bottom)/(.051f-bottom);
                        f.Turned(Vector3.Zero,10,0xaac6bd,Finishes.StillWater,(rim,surface),(0,surface));
                    }
                    Vector3 grip = X*TableSetting.Handle;
                    f.Rod(X*.039f+Y*.031f, grip+Y*.025f, .008f, .008f, glaze, Fired, 6);
                    f.Rod(grip+Y*.025f, grip-Y*.021f, .008f, .008f, glaze, Fired, 6);
                    f.Rod(grip-Y*.021f, X*.038f-Y*.029f, .008f, .008f, glaze, Fired, 6);
                    break;
                }
                case Chattel.Mug:
                    f.Rod(-Y * .055f, Y * .055f, .040f, .036f, Oak, Wood, 10, true, false);
                    foreach (float y in new[] { -.035f, .03f }) f.Rod(Y * (y - .006f), Y * (y + .006f), .0425f, .0415f, Iron, Metal, 10, false, false);
                    f.Rod(Y * .038f, Y * .042f, .033f, .033f, 0xc9b98c, Matte, 10);
                    f.Rod(new Vector3(.036f, .034f, 0), new Vector3(.068f, .02f, 0), .008f, .008f, Oak, Wood, 5);
                    f.Rod(new Vector3(.068f, .024f, 0), new Vector3(.066f, -.03f, 0), .008f, .008f, Oak, Wood, 5);
                    f.Rod(new Vector3(.066f, -.026f, 0), new Vector3(.036f, -.036f, 0), .008f, .008f, Oak, Wood, 5);
                    break;
                case Chattel.Broom:
                    f.Rod(Y * .24f, Y * 1.36f, .0135f, .0125f, Ash, Wood, 6);
                    f.Rod(Y * .20f, Y * .30f, .036f, .020f, withy, Weave, 8, false, false);
                    for (int i = 0; i < 14; i++)
                    {
                        float a = i * 2.39996f, r = .017f * Sqrt(i);
                        var root = new Vector3(Sin(a) * r * .5f, .27f, Cos(a) * r * .5f);
                        f.Rod(new Vector3(Sin(a) * r * 1.9f, .004f + .012f * (i % 3), Cos(a) * r * 1.2f), root, .010f, .007f, i % 3 == 0 ? straw : withy, Weave, 4, true, false);
                    }
                    break;
                case Chattel.Rod:
                {
                    // It bends under its own weight. The line falls plumb while it is held as anglers hold it.
                    Vector3 On(float t) => new Vector3(0, -.30f + 3.1f * t, 0) + Z * (.16f * t * t);
                    for (int i = 0; i < 7; i++) f.Rod(On(i / 7f), On((i + 1) / 7f), .013f - .0014f * i, .0116f - .0014f * i, Ash, Wood, 5, i == 0, i == 6);
                    f.Rod(On(0) + Y * .02f, On(0) + Y * .34f, .018f, .017f, withy, Weave, 7);
                    const float held = .46f;
                    var down = new Vector3(0, -Sin(held), Cos(held));
                    f.Rod(On(1) + down * 3.2f, On(1), .0022f, .0022f, 0xb9b6a8, Matte, 3, false, false);
                    f.Lump(On(1) + down * 2.35f, new Vector3(.022f, .03f, .022f), 0x9a4a38, Matte, 6, 4);
                    break;
                }
                case Chattel.Mat:
                    f.Block(Y * .032f, .94f, .064f, 2.06f, linen, Weave, .05f);
                    f.Block(new Vector3(0, .078f, -.18f), .90f, .022f, 1.52f, wool, Weave, .04f);
                    f.Lump(new Vector3(0, .096f, .78f), new Vector3(.31f, .060f, .17f), linen, Weave, 12, 6, .06f, 3);
                    break;
            }
            return f;
        }

        static Vector3 CreelLip(int i)
        {
            float angle = 2 * PI * i / 12;
            return (X * (Sin(angle) * WickerBasket.Bow) + Z * (Cos(angle) * .9f)) * WickerBasket.Radius;
        }

        void Staff(Vector3 from, Vector3 eye)
        {
            var along = eye - from;
            Vector3 At(float t) => from + along * t;
            Rod(At(-.115f), eye, .021f, .014f, Ash, Wood, 7);
            Rod(At(-.085f), At(.21f), .022f, .021f, 0x6d5233, Weave, 8);
            Rod(At(.84f), At(.92f), .018f, .016f, 0x27575b, Matte, 8);
            Rod(At(.96f), At(1.044f), .022f, .023f, Brass, Metal, 8);
        }

        void Cord(Vector3 a, Vector3 b, uint dye) => Rod(a, b, .0032f, .0032f, dye, Weave, 3, false, false);
    }
}
