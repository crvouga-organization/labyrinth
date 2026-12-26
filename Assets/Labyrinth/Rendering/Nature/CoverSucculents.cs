using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    internal static partial class CoverPlants
    {
        // The leaves and joints of these low plants are full surfaces.
        // A narrow ridge between the two halves catches the light. Seen
        // further off the same tips and margins make a single flat blade.
        static void Fleshy(Sheaf g, V foot, V tip, V side, float width, V baseColour, V colour, bool ridge)
        {
            V axis = tip - foot;
            V face = V.Normalize(V.Cross(axis, side));
            V heart = foot + axis * .64f;
            V middle = V.Lerp(baseColour, colour, .52f);
            V normal = V.Normalize(face + V.UnitY * .3f);
            V edge = side * width;
            int start = g.Corners.Count;
            g.Flesh(foot, normal, side, baseColour);
            g.Flesh(heart + edge, V.Normalize(normal + side), side, middle);
            g.Flesh(tip, normal, side, colour);
            g.Flesh(heart - edge, V.Normalize(normal - side), side, middle);
            if (ridge)
            {
                g.Flesh(heart + face * (.47f * width), normal, side, middle * 1.14f);
                for (int i = 0; i < 4; i++) Triangle(i, 4, (i + 1) & 3);
            }
            else
            {
                Triangle(0, 2, 1); Triangle(0, 3, 2);
            }

            void Triangle(int a, int b, int c)
            {
                g.Faces.Add((ushort)(start + a));
                g.Faces.Add((ushort)(start + b));
                g.Faces.Add((ushort)(start + c));
            }
        }

        static V Outward(float angle) => new V(Sin(angle), 0, Cos(angle));
        static V Across(V dir) => new V(dir.Z, 0, -dir.X);

        static void Succulent(Sheaf g, PlantKind kind, bool near)
        {
            g.Skin = 128;
            V wax = new V(.19f, .37f, .26f), red = new V(.55f, .125f, .09f);
            if (kind == PlantKind.Rosette)
            {
                // Chalky outside leaves round an upright, pink-tipped heart.
                for (int k = 0; k < 19; k += near ? 1 : 2)
                {
                    float young = k / 18f;
                    V way = Outward(k * Golden);
                    V tip = way * (.136f - .12f * young) + V.UnitY * (.064f + .085f * young);
                    Fleshy(g,V.Zero,tip,Across(way),(.035f - .019f * young) * (near ? 1 : 1.34f),
                           wax * .49f, V.Lerp(new V(.40f,.56f,.51f), red, .66f * g.Draw(k,4)),near);
                }
                return;
            }

            V green = new V(.094f,.23f,.036f);
            for (int k = 0; k < 4; k++)
            {
                float angle = Golden * k;
                V axis = Outward(angle), side = Across(axis);
                V p = V.Zero;
                bool fig = kind == PlantKind.BeachFig;
                float height = k == 0 ? 1 : .54f + .37f * g.Draw(k,1);
                int joints = near ? 3 : 2;
                for (int j = 1; j <= joints; j++)
                {
                    float s = j / (float)joints;
                    V q = fig ? axis * (.19f * s) + V.UnitY * (.04f + .02f * s) :
                        axis * (.11f * s * (1.12f - .64f * s)) + V.UnitY * (.29f * s * height);
                    V colour = fig ? wax : V.Lerp(new V(.30f,.46f,.079f),red,s * g.Draw(k,4));
                    float wide = (near ? .015f : .023f) * (1 - .34f * s);
                    Fleshy(g,p,q,side,wide,green,colour,near && !fig);
                    // Opposite leaves on a trailing runner, or paired arms
                    // at the narrow neck of a glasswort joint.
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        V way = Outward(angle + sign * (fig ? .95f : 1.34f));
                        V tip = fig ? way * (.105f + .02f * height) + V.UnitY * (.146f * height) :
                            way * (.05f + .019f * height) + V.UnitY * (.073f * height);
                        V start = fig ? q : p;
                        Fleshy(g,start,start + tip,Across(way),fig ? wide * 1.77f : wide,
                               fig ? wax * .59f : green,colour,near && fig);
                    }
                    p = q;
                }
            }
        }
    }
}
