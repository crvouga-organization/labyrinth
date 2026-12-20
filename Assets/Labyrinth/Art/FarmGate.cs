using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The farmer passes this exact point with the load in both hands.
        // Tie the woven hurdle back or take it off its hinges to keep
        // the whole approach open, even on a busy crossing.
        void FieldGate(Farm f, Point row, FoldStock stock, FieldMargin bed)
        {
            V n = At(row,0), u = V.Cross(Y,n), entry = Ground(f.Gate)+n*bed.Inset;
            foreach (int side in Sides)
            {
                V center = entry+u*(side*FieldMargin.Socket);
                const float step = Tau/8;
                for (int i = 0; i < 8; i++)
                {
                    V a = Rad(i*step), b = Rad((i+1)*step);
                    V left = FarmBed(center+a*.177f,.071f), right = FarmBed(center+b*.177f,.071f);
                    V l = FarmBed(center+a*.067f,.098f), r = FarmBed(center+b*.067f,.098f);
                    int stone = Tint(0xab9170,.91f+.13f*Cos(i*3.7f));
                    Panel(left,right,r,l,Y,stone,Matte,Tint(stone,.84f));
                    Panel(left,right,right-Y*.11f,left-Y*.11f,a+b,stone,Matte,Tint(stone,.64f));
                    Panel(l,r,r-Y*.088f,l-Y*.088f,-a-b,Umber,Matte,Pitch);
                    Tri(l-Y*.088f,r-Y*.088f,FarmBed(center,.008f),Y,0x3c2c22);
                }
            }

            if (bed.Raised)
            {
                OpenHurdle(bed,u,n,stock);
                return;
            }

            if (bed.LaidDown)
                Hurdle(Ground(bed.Rest),At(bed.RestAxis.Right,0),At(bed.RestAxis,0),stock);
        }

        void OpenHurdle(FieldMargin gate, V u, V n, FoldStock stock)
        {
            V head = At(gate.Center,gate.Top);
            foreach (int sign in Sides)
            {
                V post = head+n*(FieldMargin.Socket*sign);
                V toe = FarmBed(post,-.09f);
                Spar(toe,post,.061f,.056f,stock.Timber,Wood,7);
                Spar(post-Y*.037f,post,.058f,.04f,Oak,Wood,7);
                for (int loop = 0; loop < 3; loop++)
                {
                    V wrap = post-Y*(.095f+.017f*loop);
                    Spar(wrap-Y*.016f,wrap,.063f,.063f,stock.Rope,Cloth,7,false);
                }
                V rail = head-Y*(.462f+sign*.355f);
                Slab(rail,u*.067f,Y*.073f,n*2,stock.Timber);
            }
            // Weave from opposite faces on alternate uprights. Both
            // ends of every rod tuck behind the end posts.
            for (int i = -3; i <= 3; i++)
            {
                V rod = head+n*(i*.242f);
                Spar(rod-Y*.83f,rod-Y*.097f,.021f,.017f,Umber,Wood,5);
            }
            for (int i = 0; i < 10; i++)
            {
                V rod = head-Y*(.177f+i*.062f);
                int colour = Tint(Mix(stock.Timber,stock.Rope,.54f),.77f+.19f*Sin(i*1.64f));
                for (int j = -4; j < 4; j++)
                {
                    float shift = ((i+j)&1) == 0 ? .023f : -.023f;
                    V a = rod+n*(j*.242f)+u*shift, b = rod+n*((j+1)*.242f)-u*shift;
                    foreach (int face in Sides)
                        Panel(a-Y*.029f,b-Y*.029f,b+Y*.029f,a+Y*.029f,u*face,
                              Tint(colour,.74f),Wood,colour);
                }
            }
        }

        void Hurdle(V centre, V u, V n, FoldStock stock)
        {
            V AtGate(float x, float z, float h) => FarmBed(centre+u*x+n*z,h);
            foreach (int side in Sides)
            {
                float z = .98f*side;
                Beam(AtGate(-.48f,z,.039f),AtGate(.41f,z,.039f),.072f,stock.Timber);
                float x = side*.32f;
                for (int i = -2; i < 2; i++)
                    Beam(AtGate(x,i*.5f,.059f),AtGate(x,(i+1)*.5f,.059f),.054f,Oak);
                foreach (int end in Sides)
                {
                    V wrap = AtGate(.32f*end,z,.044f);
                    Spar(wrap-u*.034f,wrap+u*.034f,.046f,.046f,stock.Rope,Cloth,7);
                }
            }
            for (int j = -3; j <= 3; j++)
                Spar(AtGate(-.343f,j*.244f,.035f),AtGate(.343f,j*.244f,.035f),.016f,.018f,Teak,Wood,4);
            // Thread each new wand on the other side of the uprights.
            for (int i = -3; i <= 3; i++)
            {
                float x = i*.076f;
                for (int j = -4; j < 4; j++)
                {
                    float h = ((i+j)&1) == 0 ? .025f : -.025f;
                    V a = AtGate(x,j*.244f,.047f+h), b = AtGate(x,(j+1)*.244f,.047f-h);
                    Panel(a-u*.023f,a+u*.023f,b+u*.023f,b-u*.023f,Y,stock.Rope,Wood,stock.Straw);
                }
            }
        }
    }
}
