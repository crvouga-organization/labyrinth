using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static (V start, V end) OnBoard(V p, V u, V n, in BenchPiece tool) =>
            (p + u * tool.A.X + n * tool.A.Z + Y * tool.Start,
             p + u * tool.B.X + n * tool.B.Z + Y * tool.End);

        // A tool in use needs a support, a free edge to work from and
        // enough light to see what the blade, needle or scale is doing.
        // p is the top of the bench. The worker sits nearer the -u end.
        void HandTools(MarketRole role, V p, V u, V n, int dye, float wear, Residence h)
        {
            p -= u * BenchPiece.Offset(role);
            switch (role)
            {
                case MarketRole.Fisher:
                    Mend(p,u,n);
                    break;
                case MarketRole.Sailor:
                    SailLoft(p,u,n,dye);
                    break;
                case MarketRole.Farmer:
                    Thresh(p,u,n,wear,h);
                    break;
                case MarketRole.Gardener:
                    Nursery(p,u,n);
                    break;
                case MarketRole.Miller:
                    Sift(p,u,n);
                    break;
                case MarketRole.Hunter:
                    Bowyer(p,u,n);
                    break;
                case MarketRole.Forester:
                    Split(p,u,n);
                    break;
                case MarketRole.Shopkeeper:
                case MarketRole.Merchant:
                    Weigh(p,u,n,role == MarketRole.Merchant,dye);
                    break;
                case MarketRole.Innkeeper:
                    Serve(p,u,n);
                    break;
            }
        }

        // A fine cord is a narrow ribbon when supported on a surface,
        // a three-sided strand when light can come through both ways.
        void Strand(V a, V b, float r, int c = Hemp) => Spar(a,b,r,r,c,Rope,3,false);

        void Mend(V p, V u, V n)
        {
            V rail = p-n*.215f+Y*.574f;
            foreach (int s in Sides)
            {
                V post = rail+u*(s*.576f);
                Beam(post-Y*.574f,post+Y*.048f,.041f,Umber);
            }
            Beam(rail-u*.621f,rail+u*.621f,.037f,Oak);
            V Net(int x, int row)
            {
                float sag = (36-x*x)*.00092f;
                return rail+u*(.085f*x)-Y*(row*.079f+sag)+n*(.023f+row*row*.004f);
            }
            // Six diamond openings across a mending frame. Bind the
            // floats to the head rope and leave the last mesh unfinished.
            for (int j = 0; j < 6; j++)
            for (int i = -6+j%2; i <= 6; i+=2)
            {
                if (j >= 4 && i < -3) continue;
                V knot = Net(i,j);
                if (i > -6) Strand(knot,Net(i-1,j+1),.0063f);
                if (i < 6) Strand(knot,Net(i+1,j+1),.0063f);
                if (j != 0 || (i+6)%4 != 0) continue;
                Spar(knot-u*.047f,knot+u*.047f,.031f,.031f,i < 0 ? Red : Gold,Wood,5);
            }
            V hub = p+u*.39f+n*.129f;
            Spar(hub,hub+Y*.194f,.033f,.033f,Umber,Wood,6);
            Spar(hub+Y*.022f,hub+Y*.161f,.081f,.081f,0xebc275,Cloth,7);
            var (tip,heel) = OnBoard(p,u,n,BenchPiece.Needle);
            Slab((tip+heel)*.5f,heel-tip,Y*.018f,n*.040f,0xe6be7d);
            Slab((tip+heel)*.5f+Y*.01f,u*.128f+n*.022f,Y*.011f,n*.022f,Pitch,Cloth);
            Strand(tip,Net(-4,6),.0048f,Linen);
            Strand(heel,hub+Y*.024f,.0048f,Linen);
        }

        void SailLoft(V p, V u, V n, int paint)
        {
            V bolt = p+Y*.117f-n*.168f;
            Spar(bolt-u*.621f,bolt+u*.61f,.117f,.117f,0xffdf99,Cloth,9);
            foreach (int s in Sides)
            {
                V tie = bolt+u*(s*.431f);
                Spar(tie-u*.041f,tie+u*.041f,.122f,.122f,paint,Cloth,9,false);
            }
            V a = p-u*.55f+Y*.009f;
            var (b,clew) = OnBoard(p,u,n,BenchPiece.Seam);
            Tri(a,b,clew,Y,0xdba85f,Cloth,Linen);
            Tri(a,clew,clew+u*.108f+Y*.002f,Y,paint,Cloth);
            Strand(b,clew,BenchPiece.Seam.Radius);
            Strand(a,clew,.014f);
            Hoop(clew+Y*.01f+n*.036f,u,n,.062f,.013f,Gold,Metal,9);
            V mallet = p+u*.521f+n*.173f+Y*.036f;
            Spar(mallet-u*.219f,mallet+u*.059f,.019f,.023f,Umber,Wood,5);
            Spar(mallet-n*.086f,mallet+n*.086f,.042f,.042f,Oak,Wood,6);
        }

        void Sift(V p, V u, V n)
        {
            V basePoint = p+n*BenchPiece.SieveFoot;
            V drum = p+Y*BenchPiece.SieveHeight+n*BenchPiece.SieveZ;
            V slope = V.Normalize(Y-n*BenchPiece.SieveLean);
            V face = V.Normalize(n+Y*BenchPiece.SieveLean);
            V c = drum+face*BenchPiece.SieveRear;
            for (int i = 0; i < 14; ++i)
            {
                V Edge(int j) => c+(u*Cos(j*Tau/14)+slope*Sin(j*Tau/14))*BenchPiece.SieveR;
                V a = Edge(i), b = Edge(i+1), depth = face*BenchPiece.SieveDepth;
                Tri(a,b,c,face,0xd5ab6f,Cloth,Linen);
                Panel(a,b,b+depth,a+depth,c-a,Oak,Wood,Teak);
                Panel(a,b,b+depth,a+depth,a-c,Umber,Wood,Oak);
                Strand(a+depth,b+depth,BenchPiece.Binding,0xe5aa57);
            }
            foreach (int s in Sides)
            {
                V foot = basePoint+u*(s*.085f);
                Beam(foot-n*.125f+Y*.021f,foot+n*.167f+Y*.021f,.042f,Umber);
                Beam(foot-n*.079f,foot+Y*.31f,.036f,Umber);
            }
            V bowl = p+u*BenchPiece.MealAt;
            Earthenware(bowl,0xd27340,BenchPiece.MealRadius,BenchPiece.MealLip);
            Spar(bowl+Y*.12f,bowl+Y*.177f,.192f,.086f,0xffdea0,Matte,9);
            var scoop = BenchPiece.Scoop;
            var (handle,end) = OnBoard(p,u,n,scoop);
            V run = V.Normalize(end-handle);
            Slab(handle+run*.041f,run*.141f,Y*.023f,Across(run)*.082f,Oak);
            Beam(handle,end,scoop.Radius*2,Teak);
        }

        void Thresh(V p, V u, V n, float wear, Residence h)
        {
            // Several hands can share one holding. A grower without a
            // share of grain has a blade to hone but no sheaf to dry.
            V heel = p-u*.211f-n*.122f;
            if (h.Income > 0)
            {
                Sheaf(heel,wear);
                if (h.Income > h.Residents)
                {
                    V seed = p+u*.396f-n*.146f;
                    Earthenware(seed,0xa64522,.171f,.109f);
                    Spar(seed+Y*.096f,seed+Y*.135f,.149f,.071f,0xfdd38b,Matte,8);
                }
            }
            else
            {
                V stone = heel+Y*.028f;
                Slab(stone,u*.264f,Y*.056f,n*.079f,0x655654,Matte);
                Slab(stone+Y*.029f,u*.236f,Y*.006f,n*.065f,0x978b7d,Matte);
                WaterJug(p+u*.302f-n*.141f,u,.318f,0x9d5630);
            }
            // Worn hook with a bright inner cutting edge.
            var (grip,hook) = OnBoard(p,u,n,BenchPiece.Sickle);
            Beam(grip,hook,BenchPiece.Sickle.Radius*2,Umber);
            V c = hook+u*.18f;
            V Edge(int j, float r) => c+(u*Cos(PI+j*.49f)+n*Sin(PI+j*.49f))*r;
            for (int i = 0; i < 8; ++i)
                Panel(Edge(i,.19f),Edge(i+1,.19f),Edge(i+1,.136f),Edge(i,.136f),
                      Y,Iron,Metal,0xcdcfbf);
            Tri(Edge(8,.19f),Edge(9,.19f),Edge(8,.136f),Y,Iron,Metal,0xcdcfbf);
        }

        void Sheaf(V heel, float wear)
        {
            V tie = heel+Y*.317f;
            int ripe = Mix(0xffca43,0xd89e37,wear);
            Spar(heel,tie,.129f,.061f,0xb6792d,Cloth,7,false);
            Spar(tie,tie+Y*.235f,.06f,.113f,0xd8952c,Cloth,7,false);
            Spar(tie-Y*.031f,tie+Y*.042f,.074f,.079f,Pitch,Cloth,8,false);
            for (int j = 0; j < 13; ++j)
            {
                // Stalks in the outer ring bow under the grain. The
                // four sheltered ears at the centre still stand upright.
                V side = Rad(j*Tau/9);
                bool outer = j < 9;
                V spike = tie+Y*(outer ? .325f : .454f)+side*(outer ? .142f : .054f);
                V tip = spike+Y*(outer ? .093f : .149f)+side*(outer ? .102f : .033f);
                Strand(tie+side*.046f,spike,.011f,ripe);
                Spar(spike,tip,.021f,.012f,0xffcd66,Cloth,4,false);
                foreach (int s in Sides)
                {
                    V seed = (spike+tip)*.5f+V.Cross(Y,side)*(s*.034f);
                    Tri(spike,seed,tip,side,ripe,Cloth,0xffeb84);
                    Tri(spike,seed,tip,-side,ripe,Cloth,0xffeb84);
                }
            }
        }

        void Nursery(V p, V u, V n)
        {
            for (int i = -1; i <= 1; ++i)
            {
                V pot = p+u*(i*.352f)-n*(i == 0 ? .139f : .072f);
                V root = pot+Y*.202f;
                Vessel(pot,Fired,7,(0,.089f,Copper),(.174f,.138f,0xd46736),(.184f,.153f,0xffad59),
                     (.216f,.152f,Copper),(.203f,.129f,0x402715));
                // Stagger the leaf pairs. Young leaves still cup upwards.
                float height = i == 0 ? .446f : .318f;
                Spar(root,root+Y*height,.011f,.006f,0x5a8637,Matte,4,false);
                for (int j = 0; j < 6; ++j)
                {
                    V stem = root+Y*(height*(.28f+.105f*j));
                    V dir = Rad(j*2.4f), wing = V.Cross(Y,dir)*.064f;
                    V tip = stem+dir*(.211f-.012f*j)+Y*(.034f+j*.029f);
                    V spine = (stem+tip)*.5f+Y*.061f;
                    foreach (int s in Sides)
                    {
                        V blade = spine+wing*s-Y*.038f;
                        Panel(stem,blade,tip,spine,Y,0x307247,Matte,0xc8d755);
                        Panel(stem,blade,tip,spine,-Y,0x235343,Matte,0x79a142);
                    }
                }
            }
            var (grip,heel) = OnBoard(p,u,n,BenchPiece.Trowel);
            Beam(grip,heel,BenchPiece.Trowel.Radius*2,Oak);
            Tri(grip-u*.183f-n*.071f,grip-u*.183f+n*.071f,grip-u*.384f,Y,Iron,Metal,0xcaac80);
        }
    }
}
