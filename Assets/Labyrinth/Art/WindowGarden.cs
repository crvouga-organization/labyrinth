using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The planter has 1.052 by .170 m of exposed earth. Two ranks
        // share that strip. Older leaves turn out over the rail and
        // the upright buds stand clear of the casement and both stays.
        void WindowGarden(V soil, V along, V outwards, ulong key)
        {
            int first = vertices.Count;
            float aspect = -Horizontal(outwards).Dot(island.Frame.North)*Sin(island.Climate.Latitude);
            float sun = Rules.Ease(.47f+.49f*aspect);
            // One house keeps a mixture of seed. Sample the planted
            // position in half-metres so that neighbouring windows
            // share their colours but have different open heads.
            Point at = island.Frame.ToGeographic(Horizontal(soil));
            ulong bay = unchecked((ulong)(uint)(int)Floor(at.X*2) << 32 | (uint)(int)Floor(at.Z*2));
            ulong bed = Rules.Stream(key,bay);
            float warm = Rules.Unit(key,181);
            float phase = Tau*Rules.Unit(bed,2);
            float sunward = Horizontal(along).Dot(island.Frame.North)*Sin(island.Climate.Latitude);
            for (int i = 0; i < 13; ++i)
            {
                bool flower = i%2 == 0;
                float end = (i-6)/6f;
                float leafing = .5f+.5f*Cos(phase+end*4.37f);
                float light = Rules.Ease(.28f+.42f*sun+.18f*sunward*end+.17f*leafing);
                float depth = .034f+.007f*Abs(end)+.006f*Rules.Unit(bed,(ulong)(i+97));
                float vigour = .52f*Rules.Unit(bed,(ulong)(i+67))+.31f*leafing+.17f*light;
                float height = (.114f+.251f*vigour)*(.89f+.21f*light);
                float turn = phase+1.37f*i;
                // Each mature head needs room to open. The flowers
                // lean together along the row into the light,
                // while leaf shoots fill the gaps around the roots.
                float row = .414f*end-.017f*Sin(turn);
                float reach = .434f*end+.028f*Sin(phase+end*1.88f);
                V root = soil+along*row+outwards*(depth+(flower ? 0 : .011f))-Y*.005f;
                int green = Mix(0x365c39,0x819844,.54f*vigour+.43f*light);
                V stem = root+outwards*(.021f+.003f*vigour)+Y*height+along*(reach-row);
                int leaves = flower ? 2 : 4;
                for (int j = 0; j < leaves; ++j)
                {
                    float age = j/(float)leaves;
                    float rake = 1.13f+.31f*age+.12f*Sin(turn+.43f*j);
                    float angle = (j%2 == 0) == (Cos(turn) > 0) ? rake : -rake;
                    V ray = along*Sin(angle)+outwards*Cos(angle);
                    V node = flower ? V.Lerp(root,stem,.63f+.084f*Sin(turn)-.81f*age) : root;
                    float length = .069f+.079f*age+.022f*vigour;
                    float rise = height*(flower ? .25f-.21f*age : .69f-.77f*age);
                    rise *= .94f+.14f*Cos(turn+angle);
                    V shaft = ray*length+Y*rise;
                    GardenLeaf(node,shaft,outwards,age,green);
                }
                if (!flower) continue;
                Pedicel(root,stem,.0066f,green);
                V face = V.Normalize(outwards+Y*(.31f+.44f*vigour)+along*(end*.16f+.43f*Sin(phase+i*Divergence)));
                float season = Cos(phase+end*(4.75f+1.33f*sun));
                bool ivory = season > .54f*warm+.24f*sun-.23f+.29f*Sin(turn);
                GardenFlower(stem,face,turn,ivory,.029f+.024f*vigour);
            }
            Bend(first,soil,Y,.323f,.106f);
        }

        // The petals share a shaded throat and roll out over it.
        // A ring of stamens closes around the raised golden eye.
        void GardenFlower(V stem, V face, float turn, bool ivory, float r)
        {
            V u = V.Normalize(V.Cross(Y,face));
            V v = V.Cross(face,u);
            int colour = ivory ? 0xffe4ac : 0xfa7938;
            int lobes = ivory ? 7 : 6;
            int throat = Add(stem,face,Tint(colour,.59f),Leaf);
            int eye = Add(stem+face*(.41f*r),face,Gold,Leaf);
            int ring = vertices.Count;
            V Petal(int j)
            {
                float angle = Tau*j/lobes+turn;
                return u*Cos(angle)+v*Sin(angle);
            }
            for (int j = 0; j < lobes; ++j)
            {
                V radial = Petal(j);
                Add(stem+(radial*.23f+face*.16f)*r,V.Normalize(face+radial*.59f),0x91431b,Leaf);
            }
            for (int j = 0; j < lobes; ++j)
            {
                V ray = Petal(j);
                V edge = V.Cross(face,ray);
                float angle = Tau*j/lobes+turn;
                V tip = (ray*(.93f+.12f*Sin(angle*2))+face*(.43f+.14f*Cos(angle*3)))*r;
                V side = edge*(r*(ivory ? .38f : .47f));
                V rim = stem+tip+face*(r*.081f)-ray*(r*.19f);
                int left = Add(rim-side,V.Normalize(face+edge*.35f),Tint(colour,.91f),Leaf);
                int right = Add(rim+side,V.Normalize(face-edge*.35f),colour,Leaf);
                int rib = Add(stem+tip*.62f,V.Normalize(face-ray*.46f),colour,Leaf);
                int end = Add(stem+tip,V.Normalize(face+ray*.21f),Tint(colour,1.16f),Leaf);
                Face(throat,left,rib);
                Face(throat,rib,right);
                Face(left,end,rib);
                Face(rib,end,right);
                Face(ring+j,ring+(j+1)%lobes,eye);
            }
        }

        // A leaf turns its face into the light above the sill. Lift
        // the older midrib and let its two shoulders droop towards
        // the soil. The seven shared corners keep the edges smooth.
        void GardenLeaf(V root, V shaft, V outwards, float age, int green, float spread = 1)
        {
            V axis = V.Normalize(shaft);
            V side = V.Normalize(V.Cross(outwards+Y*(.81f+1.53f*age),axis));
            V face = V.Cross(axis,side);
            V curl = face*(.019f+.039f*age);
            V width = side*((.024f+.016f*age)*spread);
            int low = Tint(green,.49f), high = Tint(green,1.28f-.18f*age);
            int baseIndex = Add(root,face,low,Leaf);
            int rib = Add(root+shaft*.48f+curl,face,high,Leaf);
            int tip = Add(root+shaft,V.Normalize(face+axis*.37f),green,Leaf);
            foreach (int flank in Sides)
            {
                V edge = width*flank;
                V normal = V.Normalize(face+side*(.32f*flank));
                int bottom = Add(root+shaft*.32f+curl*.57f+edge*.76f,
                                 normal,Tint(green,.77f+.09f*flank),Leaf);
                int rim = Add(root+shaft*.71f+curl*.53f+edge,
                              normal,Tint(green,1.04f+.15f*flank),Leaf);
                void Fold(int a, int b, int c)
                {
                    if (flank < 0) Face(a,c,b);
                    else Face(a,b,c);
                }
                Fold(baseIndex,rib,bottom);
                Fold(bottom,rib,rim);
                Fold(rib,tip,rim);
            }
        }
    }
}
