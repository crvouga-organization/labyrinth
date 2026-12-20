using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal IngredientFamily Ashlar(ulong seed, int variants)
        {
            var pieces = new List<IngredientModel>();
            for (int i = 0; i < variants; i++)
            {
                ulong key = Rules.Stream(seed, 0xa511UL + (ulong)i);
                float w = .36f + .27f * Rules.Unit(key, 1);
                float h = .295f, d = .215f;
                float bevel = .011f + .033f * Rules.Unit(key, 2);
                int stone = Mix(0x6f7472, 0xb3a78b, Rules.Unit(key, 3));
                int chip = (int)(Rules.Stream(key,4)%4);
                // Keep both beds flat and every face inside the nominal course.
                V Corner(int j, int tier)
                {
                    j %= 8;
                    // The two ends of one upper corner lost more material.
                    // Carry the scar into the top face without moving the bed.
                    float loss = (j+1)%8/2 == chip && tier >= 2 ? .041f : 0;
                    float cut = .026f + .061f * Rules.Unit(key, (ulong)(30 + j)) + loss;
                    float inset = tier == 0 || tier == 3 ? bevel : 0;
                    float x = w - inset - (j % 4 < 2 ? cut : 0);
                    float z = d - inset - (j % 4 >= 2 ? cut : 0);
                    float edge = bevel*(.72f+.55f*Rules.Unit(key,(ulong)(40+j+8*tier)));
                    float y = tier == 0 ? 0 : tier == 1 ? edge : tier == 2 ? h-edge-loss : h;
                    return new V(j == 0 || j >= 5 ? -x : x, y, j < 3 || j >= 7 ? z : -z);
                }
                for (int j = 0; j < 8; j++)
                {
                    V a = Corner(j, 0), b = Corner(j + 1, 0);
                    Tri(V.Zero, a, b, -Y, Tint(stone, .65f));
                    Tri(Y * h, Corner(j, 3), Corner(j + 1, 3), Y, Tint(stone, 1.12f));
                    for (int tier = 0; tier < 3; tier++)
                    {
                        int color = Tint(stone, .78f + .155f * tier + .07f * Rules.Unit(key, (ulong)j));
                        V outward = V.Normalize(a+b)+Y*(tier-1);
                        Panel(Corner(j, tier), Corner(j + 1, tier), Corner(j + 1, tier + 1),
                              Corner(j, tier + 1), outward, color);
                    }
                }
                pieces.Add(new IngredientModel("block-" + i, key, Take()));
            }
            return new IngredientFamily(pieces.ToArray());
        }

        internal IngredientFamily Skerries(ulong seed, int variants)
        {
            var pieces = new List<IngredientModel>();
            for (int i = 0; i < variants; i++)
            {
                ulong key = Rules.Stream(seed, 0xcedaUL + (ulong)i);
                int sides = 6 + (int)(key % 3);
                float height = .52f + 1.55f * Rules.Unit(key, 2);
                float breadth = .58f + .5f * Rules.Unit(key, 3);
                float strike = .9f + .72f * Rules.Unit(key, 4);
                int stone = Mix(0x6c6460, 0x758680, Rules.Unit(key, 5));
                // Faceted bedding, undercut around water level. The foot extends
                // below its pivot so a surveyed bank can overlap without holes.
                V Rim(int segment, int tier)
                {
                    segment %= sides;
                    float angle = Tau * segment / sides;
                    float r = .76f + .24f * Rules.Unit(key, (ulong)segment + 8);
                    float split = Rules.Unit(key, (ulong)segment + 16);
                    float scale = tier == 0 ? 1.07f : tier == 1 ? .78f : tier == 2 ? .93f : .41f + .37f * split;
                    float y = tier == 0 ? -.47f : tier == 1 ? 0 : tier == 2 ? .25f : .91f - .26f * split;
                    V p = Rad(angle) * (r * scale);
                    return new V((p.X + .14f * y) * strike, (y + .18f * p.X - .12f * p.Z) * height, p.Z * breadth);
                }
                for (int j = 0; j < sides; j++)
                {
                    Tri(-Y * (.47f * height), Rim(j, 0), Rim(j + 1, 0), -Y, Tint(stone, .51f));
                    Tri(Y * height + X * (.14f * strike), Rim(j, 3), Rim(j + 1, 3), Y, Tint(stone, 1.18f));
                    for (int tier = 0; tier < 3; tier++)
                    {
                        int color = Tint(stone, .54f + .22f * tier + .1f * Rules.Unit(key, (ulong)j + 22));
                        V outward = Rad(Tau * (j + .5f) / sides);
                        V a = Rim(j, tier), b = Rim(j + 1, tier), c = Rim(j + 1, tier + 1), d = Rim(j, tier + 1);
                        Panel(a, b, c, d, outward, color, Matte, Tint(color, 1.11f));
                    }
                }
                pieces.Add(new IngredientModel("outcrop-" + i, key, Take()));
            }
            return new IngredientFamily(pieces.ToArray());
        }
    }
}
