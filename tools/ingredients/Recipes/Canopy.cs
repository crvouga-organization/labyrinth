using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal IngredientFamily Canopy(ulong seed, int variants)
        {
            var pieces = new List<IngredientModel>();
            for (int i = 0; i < variants; i++)
            {
                ulong key = Rules.Stream(seed, 0xb011UL + (ulong)i);
                float moisture = (i + .5f) / variants;
                int leaf = Mix(0x94a14a, 0x387559, .67f * moisture + .33f * Rules.Unit(key, 2));
                // Use the same terminal shoot and radius for both distances.
                // The stem supplies the position and uniform scale at placement.
                Crown(V.Zero, 1, leaf, key, true);
                pieces.Add(new IngredientModel("near-" + i, key, Take()));
                Crown(V.Zero, 1, leaf, key, false);
                pieces.Add(new IngredientModel("far-" + i, key, Take()));
            }
            return new IngredientFamily(pieces.ToArray());
        }

        internal IngredientFamily Leafage(ulong seed, int variants)
        {
            var pieces = new List<IngredientModel>();
            for (int i = 0; i < variants; i++)
            {
                ulong key = Rules.Stream(seed, 0x1eafUL + (ulong)i);
                float moisture = (i + .5f) / variants;
                float length = .23f + .22f * moisture, spread = .11f + .14f * moisture;
                int green = Mix(0xa6b455, 0x328361, moisture);
                int pairs = 4 + (int)(Rules.Stream(key, 3) % 4);
                V Stem(float t) => Z * (length * t) + Y * (.105f * Sin(2.2f * t) - .06f * t * t);
                for (int j = 0; j <= pairs; j++)
                {
                    float t = j / (pairs + 1f), u = (j + 1) / (pairs + 1f);
                    Spar(Stem(t), Stem(u), .004f - .002f * t, .004f - .002f * u, 0x6e783e, Leaf, 5, false);
                    foreach (int side in Sides)
                    {
                        ulong k = Rules.Stream(key, (ulong)(j * 2 + (side > 0 ? 1 : 0)));
                        V start = Stem(u - .035f * Rules.Unit(k, 8));
                        V reach = X * (side * spread * (.96f - .68f * t * t)) +
                                  Z * (.072f + .053f * t) - Y * (.02f + .047f * Rules.Unit(k, 4));
                        V across = V.Normalize(V.Cross(Y, reach)) * (.019f + moisture * .012f);
                        V ridge = start + reach * .44f + Y * .034f;
                        V end = start + reach;
                        int color = Tint(green, .85f + .23f * t + .14f * Rules.Unit(k, 10));
                        foreach (int half in Sides)
                        {
                            V edge = ridge + across * half - Y * .011f;
                            foreach (int face in Sides)
                            {
                                int faceColor = Tint(color, (face > 0 ? 1 : .72f) + half * .042f);
                                Tri(start, edge, ridge, Y * face, faceColor, Leaf);
                                Tri(ridge, edge, end, Y * face, faceColor, Leaf, Tint(faceColor, 1.17f));
                            }
                        }
                    }
                }
                pieces.Add(new IngredientModel("frond-" + i, key, Take()));
            }
            return new IngredientFamily(pieces.ToArray());
        }
    }
}
