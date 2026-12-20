using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Start on the trunk axis even on a leaning tree. Keep the two
        // skirts buried at the foot, the knuckle and the measured toe.
        void RootFlare(in Habit g, GrowthForm kind)
        {
            if (kind == GrowthForm.Palm) return;
            var stem = g.Stem;
            V foot = stem.Foot;
            bool stilts = kind == GrowthForm.Mangrove;
            int bark = g.Bark;
            // A cleared lane can run beside an otherwise intact tree.
            // Include the width and the lateral bend of its thickest root.
            float verge = LaneDistance(Horizontal(foot),g.Roots.Span*1.5f+3)-PlantSupport.LaneMargin;
            for (int j = 0; j < g.Roots.Count; j++)
            {
                var arm = g.Roots[j];
                if (arm.Reach+g.Height*.038f > verge) continue;
                Point center = arm.Toe;
                if (!roots.Bearing(center,out V toe,out _,out _) || Abs(toe.Y-foot.Y) > .9f*arm.Reach ||
                    WallDistance(center) < .27f || WorkDistance(center) < .48f) continue;
                float rise = arm.Rise;
                V start = V.Lerp(stem.Start,stem.Waist,
                    Min(1,(foot.Y+rise-stem.Start.Y)/Max(.01f,stem.Waist.Y-stem.Start.Y)));
                if (stilts)
                {
                    V elbow = At(arm.Bend,start.Y+(toe.Y-start.Y)*.53f);
                    float girth = arm.HeelRadius;
                    Limb(start,toe-Y*(girth+.05f),girth,arm.TipRadius,bark,3,elbow);
                    if (arm.HasSpur)
                    {
                        Point next = arm.Spur;
                        if (WallDistance(next) > .27f && WorkDistance(next) > .48f &&
                            roots.Bearing(next,out V footfall,out _,out _) && footfall.Y < elbow.Y-.18f)
                            Limb(elbow,footfall-Y*girth,.72f*girth,.39f*girth,Tint(bark,.84f),3);
                    }
                    continue;
                }
                if (!roots.Bearing(arm.Bend,out V ankle,out _,out _)) continue;
                V side = V.Normalize(V.Cross(Y,toe-start));
                V ray = V.Cross(side,Y);
                V collar = new V(start.X,foot.Y,start.Z);
                int begin = vertices.Count;
                RootRib(collar,side,ray,arm.HeelRadius,start.Y-foot.Y,.31f,bark);
                RootRib(ankle,side,ray,arm.Radius,rise*.28f,.51f,bark);
                // Only the two shoulders remain as the tip runs into
                // the ground. Sink the outermost corners against slope.
                V tip = toe-Y*(.025f+arm.TipRadius*.56f);
                Add(tip-side*arm.TipRadius,V.Normalize(Y-side),Tint(bark,.48f),Wood);
                Add(tip+side*arm.TipRadius,V.Normalize(Y+side),Tint(bark,.52f),Wood);
                for (int i = begin; i <= begin+2; ++i)
                {
                    Face(i,i+4,i+5); Face(i,i+5,i+1);
                }
                int end = begin+4;
                Face(end,end+4,end+1); Face(end+1,end+4,end+5);
                Face(end+1,end+5,end+2); Face(end+2,end+5,end+3);
            }
        }

        // The wide shoulders flatten towards the ground. Carry the
        // slope of the back into its lighting to round the transition.
        void RootRib(V pivot, V side, V ray, float width, float rise, float flatten, int bark)
        {
            V basePoint = pivot-Y*(width+.052f);
            V ridge = pivot+Y*rise, edge = side*(flatten*width);
            V normal = Y*flatten+ray*.31f;
            Add(basePoint-side*width,-side,Tint(bark,.34f),Wood);
            Add(ridge-edge,V.Normalize(normal-side*.48f),Tint(bark,.82f),Wood);
            Add(ridge+edge,V.Normalize(normal+side*.48f),Tint(bark,.84f),Wood);
            Add(basePoint+side*width,side,Tint(bark,.37f),Wood);
        }
    }
}
