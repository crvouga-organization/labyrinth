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
            for (int i = 0; i < 13; ++i)
            {
                bool flower = i%2 == 0;
                float end = (i-6)/6f;
                float depth = .034f+.011f*Abs(end)+.009f*Rules.Unit(key,(ulong)(i+97));
                float vigour = Rules.Unit(key,(ulong)(i+67));
                float height = (.163f+.171f*vigour)*(.91f+.17f*sun);
                V root = soil+along*(.421f*end-.019f*Sin(Divergence*i))+outwards*(depth+(flower ? 0 : .013f))-Y*.005f;
                int green = Mix(0x356439,0x93a341,.51f*vigour+.43f*sun);
                V stem = root+outwards*(.020f+.004f*vigour)+Y*height+along*(.052f*Sin(1.37f*i));
                int leaves = flower ? 2 : 4;
                for (int j = 0; j < leaves; ++j)
                {
                    float age = j/(float)leaves;
                    // A shallow fold follows the midrib. The rim curls
                    // down on an old leaf and still cups the young tip.
                    float rake = 1.04f+.31f*age+.13f*Sin(i*Divergence+.43f*j);
                    float angle = j%2 == 0 ? rake : -rake;
                    V ray = along*Sin(angle)+outwards*Cos(angle);
                    V node = flower ? V.Lerp(root,stem,.64f-.81f*age) : root;
                    float length = .068f+.089f*age+.024f*vigour;
                    float rise = height*(flower ? .31f-.27f*age : .71f-.75f*age);
                    V shaft = ray*length+Y*rise;
                    V across = V.Cross(Y,ray)*(.028f+.013f*age);
                    V middle = node+shaft*.47f+Y*(.022f+.047f*age);
                    V heel = node+shaft*.32f+Y*(.013f+.03f*age);
                    V rim = node+shaft*.78f+Y*(.019f+.02f*age);
                    V tip = node+shaft+across*(.37f*Sin(angle*3));
                    int low = Tint(green,.59f), high = Tint(green,1.41f-.38f*age);
                    foreach (int flank in Sides)
                    {
                        V bottom = heel+across*flank;
                        V shoulder = rim+across*(flank*.73f);
                        int tint = Tint(green,.84f+.11f*flank);
                        Tri(node,bottom,middle,outwards,low,Leaf,tint);
                        Tri(bottom,shoulder,middle,outwards,tint,Leaf,high);
                        Tri(middle,shoulder,tip,outwards,high,Leaf,tint);
                    }
                }
                if (!flower) continue;
                Pedicel(root,stem,.0066f,green);
                V face = V.Normalize(outwards+Y*(.31f+.44f*vigour)+along*(end*.16f+.38f*Sin(i*Divergence)));
                V u = V.Normalize(V.Cross(Y,face));
                V v = V.Cross(face,u);
                int colour = i%3 == 0 ? 0xffe4ac : 0xfa7938;
                float r = .039f+.012f*vigour;
                V eye = stem+face*(.38f*r);
                int lobes = i%3 == 0 ? 7 : 6;
                for (int j = 0; j < lobes; ++j)
                {
                    float angle = Tau*j/lobes+i;
                    V ray = u*Cos(angle)+v*Sin(angle);
                    V edge = V.Cross(face,ray);
                    V tip = stem+(ray*(.93f+.12f*Sin(angle*2))+face*(.43f+.14f*Cos(angle*3)))*r;
                    V side = edge*(r*.37f);
                    V rim = tip+face*(r*.19f)-ray*(r*.24f);
                    V basePoint = stem+ray*(r*.2f)+face*(r*.18f);
                    V next = stem+((ray*Cos(Tau/lobes)+edge*Sin(Tau/lobes))*.2f+face*.18f)*r;
                    // The rolled lobes spring from a closed, raised eye.
                    V fold = stem+(tip-stem)*.63f-face*(r*.14f);
                    Tri(stem,rim-side,fold,face,Tint(colour,.79f),Leaf,colour);
                    Tri(stem,fold,rim+side,face,Tint(colour,.87f),Leaf,colour);
                    Tri(rim-side,fold,tip,face,colour,Leaf,Tint(colour,1.18f));
                    Tri(fold,rim+side,tip,face,colour,Leaf,Tint(colour,1.13f));
                    Tri(basePoint,next,eye,face,0x91431b,Leaf,Gold);
                }
            }
            Bend(first,soil,Y,.323f,.106f);
        }
    }
}
