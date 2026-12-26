using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    internal static partial class CoverPlants
    {
        // A tuft keeps a skirt of old leaves round the upright new ones.
        // Each strip represents several leaves bent together. Their ends
        // and joints stay put at the change to the broad, distant strips.
        static void RoughGrass(Sheaf g, bool near)
        {
            g.Skin = 128;
            V root = new V(.029f,.034f,.012f), old = new V(.20f,.14f,.047f);
            V green = new V(.10f,.12f,.025f), straw = new V(.325f,.238f,.119f);
            for (int j = 0; j < (near ? 16 : 5); ++j)
            {
                var axis = Outward(Golden * j + .57f * g.Draw(j,0));
                var side = Across(axis);
                float outer = j == 0 ? .06f : Sqrt(g.Draw(j,1));
                float reach = .077f + .36f * outer;
                float length = .73f - .33f * outer + .067f * g.Draw(j,2);
                var start = axis * (.123f * outer) - V.UnitY * .072f;
                var knee = start + axis * (.30f * reach) + V.UnitY * (.67f * length);
                var end = start + axis * reach + V.UnitY * (length - .14f * outer * outer);
                var shade = V.Lerp(green,old,outer * outer);
                float wide = (.016f + .021f * g.Draw(j,4)) * (near ? .58f : 1.02f);
                int at = g.Corners.Count;
                var normal = V.Normalize(V.UnitY - .6f * axis);
                g.Flesh(start - side * wide * .47f,normal,side,root);
                g.Flesh(start + side * wide * .47f,normal,side,root);
                g.Flesh(knee - side * wide,normal,side,shade);
                g.Flesh(knee + side * wide,normal,side,shade);
                var tip = V.Lerp(shade,straw,.35f + .64f * outer);
                g.Flesh(end,V.UnitY,side,tip);
                if (!near)
                    g.Flesh(V.Lerp(knee,end,.67f) + side * (wide * 1.87f),V.UnitY,side,tip);
                void Face(int a, int b, int c)
                {
                    g.Faces.Add((ushort)(at+a));
                    g.Faces.Add((ushort)(at+b));
                    g.Faces.Add((ushort)(at+c));
                }
                Face(0,2,1);
                if (near) { Face(1,2,3); Face(2,4,3); }
                else { Face(1,2,4); Face(1,3,5); }
            }
        }

        // Short grass bears a loose panicle with hanging grains. On tall
        // tussocks the narrow heads stand nearly upright, with bronze tips.
        // Keep the first two stems and their tips at the second level.
        static void Meadow(Sheaf g, bool tall, bool near)
        {
            g.Skin = 128;
            float high = tall ? 1.28f : .48f;
            float width = tall ? .019f : .012f;
            var baseColour = new V(.062f,.074f,.013f);
            var leaf = tall ? new V(.29f,.33f,.060f) : new V(.23f,.30f,.064f);
            var ripe = tall ? new V(.61f,.34f,.104f) : new V(.61f,.54f,.206f);
            var straw = tall ? new V(.80f,.61f,.30f) : new V(.78f,.69f,.35f);
            for (int i = 0; i < (near ? 4 : 2); i++)
            {
                float turn = i * Golden + .57f * g.Draw(i,1);
                var outwards = new V(Sin(turn),0,Cos(turn));
                var across = new V(outwards.Z,0,-outwards.X);
                float length = high * (i == 0 ? 1 : .65f + .30f * g.Draw(i,2));
                var root = (outwards * (.012f + .026f * g.Draw(i,3)) - V.UnitY * .043f) * high;
                var lean = length * (.12f + .18f * g.Draw(i,4));
                var top = root + outwards * lean + V.UnitY * length;
                var neck = V.Lerp(root,top,tall ? .73f : .79f);
                V shade = V.Lerp(leaf,ripe,.32f + .43f * g.Draw(i,5));
                Fleshy(g,root,neck,across,width * (near ? .55f : .91f),baseColour,shade,false);
                Fleshy(g,neck,top,across,width * (near ? 1.12f : 1.92f),ripe,straw,false);
                if (!near) continue;
                var flag = V.Lerp(root,neck,.38f);
                Fleshy(g,flag,flag + (outwards * .29f + V.UnitY * .21f) * length,
                       across,width * 1.6f,baseColour,leaf,false);
                // Alternate sides of the rachis, keeping the whole head
                // attached when the stem flexes.
                for (int j = 0; j < 3; j++)
                {
                    var fork = V.Lerp(neck,top,.12f + .27f * j);
                    var reach = across * ((j % 2 == 0 ? 1 : -1) * (tall ? .045f : .115f));
                    var end = fork + length * (reach + outwards * .035f + V.UnitY * (tall ? .104f : -.032f));
                    Fleshy(g,fork,end,outwards,width * (tall ? .86f : .74f),shade,straw,false);
                }
            }
        }
    }
}
