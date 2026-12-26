using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The business occupies a particular counter. Cut the same device
        // over its door and into the facing on the customer's side. A
        // vacant house or a shop too small to take a desk has no device.
        internal void ShopBoard(in Interior room, float eave, int dye, float wear)
        {
            var bay = room.Service;
            if (!bay.Fitted || island.Port.Abandoned) return;
            V n = At(room.Outward,0), u = V.Cross(Y,n);
            // Respect the low edge of the roof (26 cm below the plate).
            // The back is let into the lintel, clear of the door leaf.
            float scale = Min(1.19f,(eave-.26f-2.197f)/.32f);
            V rise = Y*(.16f*scale);
            V p = At(room.Door,room.Sill+2.197f)+rise+n*.257f;
            Slab(p-n*.046f,u*1.094f,2*rise,n*.092f,Tint(Teak,.82f));
            int ground = bay.Seller switch
            {
                Person.Healer => 0x28503a,
                Person.Smith => 0x413c42,
                Person.Keeper => 0x812f22,
                _ => 0x254659
            };
            int paint = Mix(Mix(ground,dye,.28f),Umber,.46f*wear);
            Batten(p+n*.004f,u*1.042f,rise*1.82f,n*.008f,paint);
            foreach (int s in Sides)
            {
                V cap = p+rise*(.94f*s);
                Slab(cap,u*1.121f,rise*.12f,n*.043f,Oak);
                V end = p+u*(s*.479f)+n*.012f;
                V tip = p+u*(s*.239f*scale)+n*.012f;
                V ridge = end-u*(s*.064f);
                Tri(end,ridge+rise*.24f,tip,n,Gold,Wood,Linen);
                Tri(end,ridge-rise*.24f,tip,n,Brass,Wood,Hemp);
            }
            ShopMark(bay.Seller,p+n*.013f,n,scale,wear);
        }

        // Short strokes of worn gilt and lime, in centimetres. The
        // pale faces are proud of the shaded ones at overlaps.
        void ShopMark(Person seller, V p, V n, float scale, float wear)
        {
            V u = V.Cross(Y,n)*(.01f*scale), v = Y*(.01f*scale);
            V P(int x, int y) => p+u*x+v*y;
            int light = Mix(0xffedbe,Hemp,.62f*wear), dark = Mix(0xe1ab56,Brass,.57f*wear);
            if (seller == Person.Smith)
            {
                // The ironworker's horned anvil and its shoe.
                Tri(P(-22,7),P(-8,7),P(-8,0),n,light,Wood,dark);
                Panel(P(-8,0),P(9,0),P(16,7),P(-8,7),n,dark,Wood,light);
                Panel(P(-8,-8),P(9,-8),P(5,0),P(-4,0),n,dark,Wood,light);
                Panel(P(-13,-11),P(14,-11),P(14,-8),P(-13,-8),n,light,Wood);
                Panel(P(-10,7),P(16,7),P(16,10),P(-10,10),n,light,Wood);
            }
            else if (seller == Person.Healer)
            {
                // Mortar, pestle and a divided sprig.
                Panel(P(-5,-8),P(5,-8),P(12,1),P(-12,1),n,dark,Wood,light);
                Panel(P(-8,-11),P(8,-11),P(8,-8),P(-8,-8),n,light,Wood);
                Panel(P(1,1),P(6,1),P(17,10),P(13,13),n,dark,Wood,light);
                Tri(P(-4,1),P(-10,8),P(-19,7),n,dark,Wood,light);
                Tri(P(-3,2),P(-8,12),P(-2,9),n,dark,Wood,light);
            }
            else if (seller == Person.Keeper)
            {
                // A coopered cup and its handle.
                Panel(P(-10,-10),P(7,-10),P(6,7),P(-9,7),n,dark,Wood,light);
                Panel(P(-12,-12),P(9,-12),P(9,-10),P(-12,-10),n,light,Wood);
                Panel(P(-11,7),P(8,7),P(8,10),P(-11,10),n,light,Wood);
                Panel(P(6,3),P(12,3),P(15,6),P(6,6),n,dark,Wood,light);
                Panel(P(12,-3),P(15,-5),P(15,6),P(12,3),n,light,Wood);
                Panel(P(7,-6),P(15,-5),P(12,-3),P(7,-3),n,dark,Wood,light);
            }
            else
            {
                // The joiner's square and mallet.
                Panel(P(-16,-12),P(16,-12),P(16,-8),P(-16,-8),n,dark,Wood,light);
                Panel(P(-16,-8),P(-11,-8),P(-11,11),P(-16,11),n,light,Wood);
                Panel(P(-5,-7),P(-2,-7),P(7,5),P(4,6),n,dark,Wood,light);
                p += n*.002f;
                Panel(P(-2,8),P(13,0),P(16,6),P(1,13),n,light,Wood);
            }
        }
    }
}
