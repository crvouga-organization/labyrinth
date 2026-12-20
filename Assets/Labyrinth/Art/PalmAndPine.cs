using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void Whorls(in Habit g)
        {
            var tree = g.Stem;
            float r = g.Radius, h = g.Height;
            bool fir = g.Species == 10, pine = g.Species == 9;
            float spire = fir ? 1 : pine ? .76f : g.Species == 12 ? .61f : .22f;
            V peak = tree.Leader(tree.Fork+Y*(h*.27f)+
                                 (tree.Reach*.047f+tree.Lee*(.31f-.19f*spire))*r);
            Limb(tree.Fork,peak,tree.Throat*1.32f,tree.Throat*.27f,g.Bark,3);
            // Fir keeps its shaded lower skirts. Pitch pine loses the
            // lower whorls and invests in a broad lit table above them.
            int tiers = fir ? 8 : g.Species == 11 ? 4 : 5;
            float depth = fir ? 2.13f : pine ? 1.44f : 2.26f;
            for (int j = 0; j < tiers; ++j)
            {
                float age = j/(tiers-1f);
                int arms = j == 0 ? 3 : pine ? 4 : 3;
                for (int i = 0; i < arms; ++i)
                {
                    float phase = g.Turn+Divergence*j+Tau*i/arms;
                    float level = 1-depth*age-.084f*Sin(phase);
                    V knot = level > 0 ? V.Lerp(tree.Fork,peak,Min(.99f,level)) :
                        level >= -1 ? V.Lerp(tree.Fork,tree.Waist,-level) :
                                      V.Lerp(tree.Waist,tree.Start,-1-level);
                    V ray = Turn(tree.Reach,phase+.15f*Sin(phase*2));
                    V side = V.Cross(Y,ray);
                    float room = ClearLight(g,ray);
                    float length = r*(1-(.1f+.61f*spire)*(1-age))*(.72f+.38f*room);
                    float lift = h*(.021f*Cos(phase)+(fir ? -.038f*age : pine ? .016f : .039f));
                    V bud = knot+ray*(length*.49f)+tree.Lee*(length*.054f)+Y*lift;
                    float girth = tree.Throat*(.34f+.51f*age);
                    if (tree.Crowded(knot,bud,girth)) continue;
                    Spur(knot,bud,girth,g.Bark);
                    float light = (.97f+.18f*room)*(1-.24f*age);
                    float spread = (.32f+.23f*age)*r;
                    float flex = .43f+.41f*age;
                    V tip = bud+ray*(.56f*length)+Y*((fir ? -.037f : .028f)*h+lift);
                    // Short secondary shoots near the trunk fill the
                    // shadowed space under the needles at the outer tip.
                    V rise = Y*(h*(fir ? .115f : pine ? .15f : .24f));
                    Sprout(g,knot,bud+rise+ray*(length*.18f),side,spread,.54f*Sin(phase),
                           light*.88f,flex,1);
                    Sprout(g,V.Lerp(knot,bud,.38f),tip+rise*.62f,side,spread*1.17f,
                           .84f*Cos(phase),light,flex,13);
                    Sprout(g,bud,tip,side,spread*1.08f,-.77f*Cos(phase),light*.79f,flex,13);
                }
            }
            if (tree.Seat == 0)
            {
                V tip = tree.Perch+tree.Reach*(.49f*r)+Y*(.114f*h);
                Sprout(g,tree.Perch,tip,V.Cross(Y,tree.Reach),.42f*r,.42f,.91f,.63f,13);
            }
            Sprout(g,peak,peak+Y*(g.Top-peak.Y),tree.Reach,.21f*r,0,1,.72f,13);
        }

        void PalmFronds(in Habit g)
        {
            var tree = g.Stem;
            float r = g.Radius, h = g.Height;
            bool fan = g.Species == 14;
            V heart = tree.Leader(tree.Fork+Y*(h*.117f)+tree.Lee*(r*.135f));
            Limb(tree.Fork,heart,tree.Throat*1.36f,tree.Throat,g.Bark,5);
            int blades = 13+(int)(3*g.Sun+3*g.Vigour);
            for (int i = 0; i < blades; i++)
            {
                float age = i/(blades-1f), phase = Divergence*i+g.Turn;
                V ray = Turn(tree.Reach,phase);
                V side = V.Cross(Y,ray);
                float reach = r*(.85f+.16f*ClearLight(g,ray));
                V bend = heart+ray*reach*(.086f+.34f*age)+Y*(h*(.11f-.116f*age));
                V end = heart+ray*reach*(.18f+.78f*Sin(2.38f*age))+
                    tree.Lee*(reach*.083f)+Y*((g.Top-heart.Y)-h*.442f*age);
                float rib = tree.Throat*.35f;
                if (tree.Crowded(heart,bend,rib)) continue;
                Spur(heart,bend,rib,g.Bark);
                float width = (fan ? .42f : g.Species == 15 ? .31f : .22f)*reach;
                float tone = 1-.35f*age;
                float roll = .53f*Sin(phase);
                Sprout(g,bend,end,side,width,roll,tone,.89f,13);
                V tip = V.Lerp(bend,end,.66f)+Y*(h*.049f*age);
                Sprout(g,V.Lerp(heart,bend,fan ? .34f : .08f),tip,side,width*.97f,
                       -roll-.24f,tone*.95f,.45f,13);
                if (fan)
                {
                    // Fold the second half about the rachis of the fan.
                    V edge = V.Lerp(bend,end,.91f)+side*(.33f*width);
                    Sprout(g,bend,edge,side,width*.84f,roll+.8f,tone*.91f,.84f,13);
                }
            }

            // Spent lower leaf bases remain attached to the stem.
            for (int i = 0; i < 5; ++i)
            {
                if (i == 0 && tree.Seat > 0) continue;
                V ray = Turn(tree.Reach,i*Divergence);
                V start = i == 0 ? tree.Perch : V.Lerp(tree.Fork,heart,i*.2f);
                V tip = start+ray*r*.27f-Y*h*(.092f+.013f*i);
                Sprout(g,start,tip,V.Cross(Y,ray),r*.18f,0,.27f,.43f,13,spent:true);
            }
        }
    }
}
