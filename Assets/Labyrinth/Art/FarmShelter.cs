using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The frame dimensions stay put when the supply of thatch, timber
        // or the weather changes. Read the woodland before occupation, so
        // a stand felled to clear the holding can still supply the roof.
        readonly struct FoldStock
        {
            public readonly int Timber, Straw, Cut, Rope;
            public readonly float Damp, Palm;
            public readonly ulong Grain;

            public FoldStock(IIsland map)
            {
                Farm f = map.Farm;
                Grain = Rules.Stream(map.Seed,0x466f6c64UL);
                Surface soil = map.Sample(f.Shelter);
                float rain = Rules.Ease(map.Climate.RainMm/300);
                Damp = Rules.Clamp(.39f*rain+.44f*soil.Moisture+.24f*soil.Flood,0,1);
                float palm = 0, stems = 0;
                var wood = (map as ILayeredIsland)?.Atlas?.Regrowth;
                if (wood != null)
                {
                    Point origin = map.Frame.ToGeographic(f.Shelter);
                    for (int j = -6; j <= 6; j++)
                    for (int i = -6; i <= 6; i++)
                    {
                        int cell = SurveyGrid.Index(origin+new Point(i,j)*SurveyGrid.Step);
                        if (cell < 0) continue;
                        var tree = wood[cell];
                        if (tree.Tree == 0) continue;
                        float share = tree.Canopy/(255f*(1+i*i+j*j));
                        stems += share;
                        if (FieldGuide.Plant(tree.Tree).Form == GrowthForm.Palm) palm += share;
                    }
                }
                Palm = Rules.Ease(palm/Max(.18f,stems)*2.4f);
                Timber = Mix(0x8c6540,0x9b4830,Rules.Ease(stems*.5f));
                Straw = Mix(Mix(0xcf9645,0x98723e,Damp),0x66713f,Palm);
                Cut = Mix(0xf7c673,0xbca75b,Palm);
                Rope = Mix(0xe5bf75,0xbaa173,Damp);
            }
        }

        internal void FitFarm()
        {
            var fold = new Farmstead(island);
            if (fold.Count == 0) return;
            var stock = new FoldStock(island);
            FoldFrame(fold,stock);
            FeedTub(fold[4],stock);
            for (int i = 0; i < 3; i++) SheepBed(i,stock);
            Croft(island.Farm,stock,fold.Field);
        }

        // Two pairs of lapped ties on raised feet. The short knees stay
        // high enough to carry the corners without narrowing the drove.
        void FoldFrame(Farmstead fold, FoldStock stock)
        {
            V n = At(fold.Forward,0), u = V.Cross(Y,n);
            V sill = At(fold.Center,fold.Plate);
            const float span = Farmstead.Span, bay = Farmstead.Bay;
            for (int i = 0; i < 4; ++i)
            {
                var foot = fold[i];
                V basePoint = At(foot.At,foot.Ground);
                V head = At(foot.At,fold.Plate);
                float length = head.Y-basePoint.Y;
                V across = (i&1) == 0 ? u : -u, along = i < 2 ? n : -n;
                int pole = Tint(stock.Timber,.87f+.23f*Rules.Unit(stock.Grain,(ulong)i));
                int stone = Mix(0x92826a,0x564c44,stock.Damp);
                // Stone and end grain go below both the collision floor
                // and the drawn bed, including on older unlevelled charts.
                float toe = Min(foot.Bottom,HouseBed(basePoint)-.11f)-foot.Ground;
                Turn(basePoint,Matte,7,(toe,.108f,stone),(.107f,.11f,stone),(.162f,.093f,Tint(stone,1.24f)));
                Upright(basePoint,across,along,pole,length,stock.Damp);
                Beam(head-Y*.27f,head+across*.49f+Y*.035f,.085f,Tint(pole,1.15f));
                Beam(head-Y*.235f,head+along*.48f+Y*.085f,.078f,pole);
                for (int loop = 0; loop < 3; ++loop)
                {
                    V wrap = head-Y*(.24f+loop*.023f);
                    Spar(wrap,wrap+Y*.021f,.111f,.112f,stock.Rope,Cloth,9,false);
                }
                // A drawbore peg through the lap and a short trailing
                // lashing are legible from the stock entrance.
                Spar(head-along*.079f,head-along*.133f,.029f,.026f,Oak,Wood,6);
                Cord(head-across*.08f-Y*.24f,head-along*.092f-Y*.374f,.03f,.009f,stock.Rope,3);
            }
            foreach (int sign in Sides)
            {
                V tie = sill+n*(sign*bay);
                Slab(tie,u*(2*span+.28f),Y*.162f,n*.148f,stock.Timber);
                V peak = At(fold.Center,fold.Plane(0)-.18f)+n*(sign*bay);
                Beam(tie+Y*.063f,peak,.106f,Tint(stock.Timber,.88f));
                foreach (int side in Sides)
                {
                    V cross = u*side;
                    Beam(tie+cross*.56f+Y*.052f,peak+cross*.42f-Y*(Farmstead.Pitch*.42f),.074f,Oak);
                    V seat = tie+cross*span;
                    Spar(seat+n*(sign*.085f),seat+n*(sign*.12f),.026f,.019f,Hemp,Wood,6);
                }
                Slab(sill+u*(sign*span)+Y*.083f,u*.175f,Y*.165f,n*(2*bay+.39f),stock.Timber);
            }
            Leads(sill+n*bay,u,n,stock);
            V ridge = At(fold.Center,fold.Ridge);
            Slab(ridge-Y*.222f,u*.135f,Y*.165f,n*(2*Farmstead.Gable+.083f),Tint(stock.Timber,.77f));
            foreach (int side in Sides) Thatch(fold,stock,ridge,u*side,n,side);
            // Rolled cap and twisted withies pin the uppermost course.
            V apex = ridge+Y*.103f;
            Spar(apex-n*2.426f,apex+n*2.426f,.112f,.121f,stock.Straw,Cloth,9);
            for (int knot = -5; knot <= 5; knot++)
            {
                V p = apex+n*(knot*.453f);
                foreach (int side in Sides)
                    Beam(p+Y*.125f,p+u*(side*.34f)-Y*.28f,.032f,stock.Rope,Wood,.046f);
            }
        }

        // Keep the loose lead off the bedding. The peg runs right through
        // the tie and has a raised end to keep the turns from slipping.
        void Leads(V tie, V u, V n, FoldStock stock)
        {
            V hook = tie+u*.89f;
            Spar(hook-n*.1f,hook+n*.181f+Y*.017f,.024f,.021f,Oak,Wood,7);
            Spar(hook+n*.18f,hook+n*.18f+Y*.057f,.021f,.017f,Oak,Wood,6);
            V turn = hook+n*.127f+Y*.043f;
            V Loop(float t, int layer) =>
                turn+u*(Sin(t)*(.083f+.01f*layer))-
                Y*((1-Cos(t))*(.143f+.013f*layer))+n*(.018f*layer+Sin(2*t)*.008f);
            for (int k = 0; k < 3; k++)
            for (int i = 0; i < 12; i++)
            {
                V a = Loop(i*Tau/12,k), b = Loop((i+1)*Tau/12,k);
                Spar(a,b,.011f,.011f,Tint(stock.Rope,.91f+.06f*k),Cloth,4,false);
            }
            V tail = Loop(4.9f,0);
            Cord(tail,tail-Y*.205f+u*.051f,.013f,.012f,stock.Rope,4);
            Spar(tail-Y*.198f+u*.048f,tail-Y*.224f+u*.053f,.022f,.023f,stock.Rope,Cloth,5);
        }

        // Face the rubbed areas into the pen. The dark weathered foot
        // and a few checks follow the grain, through the old polish.
        void Upright(V at, V across, V along, int pole, float height, float wet)
        {
            const int cuts = 10;
            for (int i = 0; i < cuts; ++i)
            {
                V a = Rad(i*Tau/cuts), b = Rad((i+1)*Tau/cuts), face = V.Normalize(a+b);
                float rubbed = Max(0,V.Dot(face,across)*.7f+V.Dot(face,along)*.46f);
                int dry = Tint(pole,.91f+.079f*Sin(i*3.87f));
                int damp = Tint(dry,.63f-.21f*wet);
                int worn = Mix(dry,Hemp,.69f*rubbed);
                const float h = .54f;
                V low = at+Y*.135f, belt = at+Y*.32f, middle = at+Y*h;
                V waist = at+Y*.86f, high = at+Y*(height+.041f);
                Panel(low+a*.095f,low+b*.095f,belt+b*.108f,belt+a*.108f,face,damp,Wood,dry);
                Panel(belt+a*.108f,belt+b*.108f,middle+b*.105f,middle+a*.105f,face,dry,Wood,worn);
                Panel(middle+a*.105f,middle+b*.105f,waist+b*.102f,waist+a*.102f,face,worn,Wood,dry);
                Panel(waist+a*.102f,waist+b*.102f,high+b*.094f,high+a*.094f,face,dry,Wood,Tint(dry,.81f));
                Tri(high+a*.094f,high+b*.094f,high,Y,dry,Wood);
                if (i%2 == 0)
                {
                    V v = V.Cross(face,Y)*.004f;
                    V root = waist+face*.098f;
                    Tri(root-v,root+v,root+Y*(.68f+.34f*Cos(i*1.73f))-face*.003f,face,
                        Tint(dry,.44f),Wood,Tint(dry,.93f));
                }
            }
        }

        // Local down-slope, transverse and normal directions also define
        // the two pitched contact sheets. Open gables let light reach the
        // bedding. Pole spacing is governed by the two tied frames.
        void Thatch(Farmstead fold, FoldStock stock, V ridge, V u, V n, int side)
        {
            const float depth = Farmstead.Gable, thick = Farmstead.Skin;
            V normal = (Y+u*Farmstead.Pitch)/Farmstead.Rake;
            V run = (u-Y*Farmstead.Pitch)*Farmstead.Eave;
            Slab(ridge+run*.5f,run,normal*thick,n*(2*depth),Tint(stock.Straw,.64f),Cloth);
            for (int i = -3; i <= 3; i++)
            {
                V heel = ridge+n*(Farmstead.Bay*i/3)-normal*.12f;
                Slab(heel+run*.5f,run*1.025f,normal*.103f,n*.102f,stock.Timber);
            }
            for (int i = 0; i < 5; ++i)
            {
                V lath = ridge+run*(.09f+i*.213f)-normal*.092f;
                Spar(lath-n*depth,lath+n*depth,.024f,.028f,Oak,Wood,5);
            }
            ulong key = Rules.Stream(stock.Grain,side < 0 ? 24UL : 25UL);
            int courses = stock.Palm > .46f ? 4 : 6;
            for (int row = 0; row < courses; row++)
            {
                int bundles = 18+row%2;
                float step = 2*depth/bundles;
                for (int j = 0; j < bundles; j++)
                {
                    ulong knot = Rules.Stream(key,(ulong)(row*32+j));
                    float fray = Rules.Unit(knot,1);
                    float start = row/(float)courses;
                    V left = ridge+n*(step*j-depth);
                    V top = left+run*(start-.012f)+normal*.081f;
                    V bottom = left+run*(start+1f/courses+.024f*fray)+normal*(.108f+.023f*fray);
                    V middle = bottom+n*(step*.47f)+normal*(.01f+.024f*stock.Palm);
                    V wide = n*step;
                    int colour = Tint(stock.Straw,.81f+.27f*Rules.Unit(knot,2)+.10f*(1-start));
                    int tip = Mix(colour,stock.Cut,.22f+.26f*fray);
                    Panel(top,top+wide*.5f,middle,bottom,normal,colour,Cloth,tip);
                    Panel(top+wide*.5f,top+wide,bottom+wide,middle,normal,
                          Tint(colour,.87f),Cloth,Tint(tip,.89f));
                    Panel(bottom,bottom+wide,bottom+wide-normal*.07f,bottom-normal*.07f,run,tip,Cloth,
                          Tint(colour,.54f));
                    if (j == 0 || j == bundles-1)
                    {
                        V a = j == 0 ? top : top+wide, b = j == 0 ? bottom : bottom+wide;
                        Panel(a,b,b-normal*.064f,a-normal*.03f,j == 0 ? -n : n,colour,Cloth);
                    }
                    // Shaggy cut ends below the last course, with longer
                    // splits where the nearest source is a palm.
                    if (row != courses-1) continue;
                    for (int tail = 0; tail < 5; ++tail)
                    {
                        float length = Rules.Unit(knot,(ulong)tail+3);
                        V foot = bottom+wide*((tail+.5f)*.2f)-normal*.016f;
                        V end = foot+u*.012f-Y*(.073f+length*(.092f+stock.Palm*.083f));
                        Tri(foot-n*.028f,foot+n*.028f,end,u,Tint(tip,.84f+length*.26f),Cloth,colour);
                        Tri(foot-n*.028f,foot+n*.028f,end,-u,colour,Cloth,tip);
                    }
                }
            }
        }
    }
}
