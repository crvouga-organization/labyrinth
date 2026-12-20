using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        V FarmBed(V p, float rise) => new V(p.X,HouseBed(p)+rise,p.Z);

        // An open, flared tub. The feed store belongs to Life. A rubbed lip,
        // flecks and a dark bottom describe prior use at any stock level.
        void FeedTub(Farmstead.Foot rim, FoldStock stock)
        {
            V root = At(rim.At,rim.Ground), lip = At(rim.At,rim.Top);
            V bottom = root+Y*.196f;
            const int count = 16;
            float outside = rim.Radius, inside = outside-.043f;
            int wood = stock.Timber;
            V n = At(island.Farm.Outward,0), u = V.Cross(Y,n);
            foreach (int side in Sides)
            {
                V runner = root+n*(side*.163f);
                float y = Min(HouseBed(runner-u*.208f),HouseBed(runner+u*.208f))-.08f;
                float height = runner.Y+.118f-y;
                Slab(runner+Y*(.118f-height*.5f),u*.519f,Y*height,n*.106f,Tint(wood,.72f));
            }
            Spar(root+Y*.104f,bottom,.299f,.302f,Pitch,Wood,count);
            for (int i = 0; i < count; i++)
            {
                float a = i*Tau/count, b = (i+1)*Tau/count;
                V left = Rad(a), right = Rad(b), normal = V.Normalize(left+right);
                V p = lip+left*outside, q = lip+right*outside;
                V insideP = lip+left*inside, insideQ = lip+right*inside;
                int cut = Tint(wood,.94f+.27f*Rules.Unit(stock.Grain,(ulong)i+8));
                V foot = root+Y*.109f, tongue = root+Y*.19f;
                Panel(foot+left*.304f,foot+right*.304f,q,p,normal,Tint(cut,.56f),Wood,cut);
                Panel(tongue+left*.249f,tongue+right*.249f,insideQ,insideP,-normal,
                      Tint(cut,.31f),Wood,Tint(cut,.86f));
                float wear = .33f+.45f*Max(0,V.Dot(normal,-u));
                Panel(p,q,insideQ,insideP,Y,Mix(cut,stock.Rope,wear),Wood,Tint(cut,1.1f));
                // Splayed stave seams let the cooper's work read across the yard.
                V edge = foot+left*.305f;
                Tri(edge,p+left*.001f,p+left*.001f+(q-p)*.049f,normal,Pitch,Wood,Umber);
            }
            Spar(root+Y*.151f,root+Y*.182f,.32f,.328f,Iron,Metal,count,false);
            Spar(lip-Y*.076f,lip-Y*.049f,.367f,.374f,Iron,Metal,count,false);
            Spar(lip-Y*.047f,lip-Y*.035f,.374f,.375f,stock.Rope,Cloth,count,false);
            // Knocked-back handles and two iron hoops keep the flared
            // staves together without widening the walking envelope.
            foreach (int side in Sides)
            {
                V clasp = lip+n*(side*.366f)-Y*.071f;
                foreach (int sign in Sides)
                {
                    V stud = clasp+u*(sign*.041f);
                    Spar(stud-n*(side*.014f),stud+n*(side*.008f),.012f,.011f,Iron,Metal,6);
                }
                Cord(clasp-u*.041f,clasp+u*.041f,.055f,.008f,stock.Rope,4);
            }
            ulong key = Rules.Stream(stock.Grain,71);
            for (int i = 0; i < 27; i++)
            {
                V dir = Rad(i*2.4f);
                V husk = bottom+Y*.002f+dir*(.12f+.108f*Rules.Unit(key,(ulong)i));
                V tip = V.Cross(Y,dir);
                Tri(husk-dir*.006f,husk+dir*.006f,husk+tip*.095f+Y*.007f,Y,stock.Cut,Cloth,stock.Straw);
            }
        }

        // One ellipse per saved resting position. Pressed centres are
        // darker than the loose bedding kicked up around the perimeter.
        void SheepBed(int id, FoldStock stock)
        {
            Farm f = island.Farm;
            V c = Ground(Farmstead.Bedding(f,id));
            V n = At(f.Outward,0), u = V.Cross(Y,n);
            V middle = FarmBed(c,.019f);
            ulong key = Rules.Stream(stock.Grain,(ulong)id+80);
            // Pale cereal straw from the drills dries under the palm or
            // straw roof. Wet feet and weight bruise the older layer.
            int colour = Mix(0xe9b453,0xbd7c38,stock.Damp*.57f);
            int pressed = Mix(colour,0x6a3d21,.45f+stock.Damp*.18f);
            V Spread(float angle) => n*(.49f*Cos(angle))+u*(.374f*Sin(angle));
            const int pieces = 14;
            V Edge(int i) => c+Spread(i*Tau/pieces)*(.86f+.22f*Rules.Unit(key,(ulong)(i%pieces)));
            V Rim(int i) => FarmBed(V.Lerp(c,Edge(i),.72f),.039f+.029f*Rules.Unit(key,(ulong)(i%pieces+20)));
            for (int i = 0; i < pieces; i++)
            {
                V a = Edge(i), b = Edge(i+1);
                V p = Rim(i), q = Rim(i+1);
                int straw = Tint(colour,.83f+.18f*Sin(i*1.37f));
                Tri(p,q,middle,Y,straw,Cloth,pressed);
                Panel(p,q,FarmBed(b,-.018f),FarmBed(a,-.018f),Y,straw,Cloth,Tint(pressed,.78f));
            }
            for (int i = 0; i < 132; i++)
            {
                ulong stem = Rules.Stream(key,(ulong)i+40);
                float t = .075f+.96f*Sqrt(Rules.Unit(stem,0));
                float angle = i*2.39996f;
                V at = c+Spread(angle)*t;
                // Loose wands bend over the raised rim and run into the
                // next layer at either end. Pin the outer end to the floor.
                V straight = Rad(angle+Rules.Unit(stem,1)*2.9f);
                V width = V.Cross(straight,Y)*(.006f+.012f*Rules.Unit(stem,4));
                float length = .057f+.079f*Rules.Unit(stem,2);
                float rise = .026f+.032f*(1-Abs(t-.72f)*1.8f)+.026f*Rules.Unit(stem,3);
                V joint = FarmBed(at,rise);
                V foot = FarmBed(at-straight*length,-.002f);
                V end = FarmBed(at+straight*(.7f*length),.004f);
                int reed = i%3 == 0 ? pressed : Mix(colour,0xffdb82,Rules.Unit(stem,5));
                Tri(joint-width,joint+width,foot,Y,reed,Cloth,pressed);
                Tri(joint-width,joint+width,end,Y,reed,Cloth,colour);
            }
        }
    }
}
