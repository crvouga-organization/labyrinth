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
            V aim = stem.Reach, foot = stem.Foot;
            float h = g.Height;
            bool stilts = kind == GrowthForm.Mangrove;
            bool tall = g.Species == 7;
            int rays = stilts ? (g.Species == 16 ? 6 : 4) : tall ? 5 : h > 8 ? 4 : 3;
            int bark = g.Bark;
            // A cleared lane can run beside an otherwise intact tree.
            // Include the width and the lateral bend of its thickest root.
            float verge = LaneDistance(Horizontal(foot),g.Radius+3)-PlantSupport.LaneMargin;
            for (int j = 0; j < rays; j++)
            {
                float phase = j*Tau/rays;
                float twist = Sin(phase+g.Turn);
                V ray = Turn(aim,phase+.39f*twist);
                float pull = .16f*V.Dot(ray,stem.Lee)+.21f*V.Dot(ray,aim)+.13f*Cos(phase*2+g.Turn);
                float reach = Min(g.Radius*.61f,h*(stilts ? .161f : tall ? .138f : .121f))*(1+pull);
                if (reach+h*.038f > verge) continue;
                Point center = Horizontal(foot+ray*reach);
                if (!roots.Bearing(center,out V toe,out _,out _) || Abs(toe.Y-foot.Y) > .9f*reach ||
                    WallDistance(center) < .27f || WorkDistance(center) < .48f) continue;
                float rise = h*(stilts ? .19f : tall ? .157f : .091f)*(1+pull*.83f);
                V start = V.Lerp(stem.Start,stem.Waist,
                    Min(1,(foot.Y+rise-stem.Start.Y)/Max(.01f,stem.Waist.Y-stem.Start.Y)));
                if (stilts)
                {
                    V sideward = V.Cross(Y,ray);
                    V elbow = V.Lerp(start,toe,.53f)+(ray*.21f+sideward*(.17f*twist))*reach;
                    float girth = .016f*h*(1+pull*.58f);
                    Limb(start,toe-Y*(girth+.05f),girth,girth*.53f,bark,3,elbow);
                    if (j%2 == 0)
                    {
                        Point next = Horizontal(toe+(sideward*.38f-ray*.17f)*reach);
                        if (WallDistance(next) > .27f && WorkDistance(next) > .48f &&
                            roots.Bearing(next,out V footfall,out _,out _) && footfall.Y < elbow.Y-.18f)
                            Limb(elbow,footfall-Y*girth,.72f*girth,.39f*girth,Tint(bark,.84f),3);
                    }
                    continue;
                }
                Point half = Horizontal(V.Lerp(start,toe,.61f)+V.Cross(Y,ray)*(.085f*reach*twist));
                if (!roots.Bearing(half,out V ankle,out _,out _)) continue;
                V side = V.Normalize(V.Cross(Y,toe-start));
                V collar = new V(start.X,foot.Y,start.Z);
                float breadth = h*(.024f+.009f*pull);
                int begin = vertices.Count;
                RootRib(collar,side,breadth,start.Y-foot.Y,bark);
                RootRib(ankle,side,breadth*.74f,rise*.27f,bark);
                RootRib(toe-Y*.047f,side,breadth*.4f,.026f,bark);
                for (int row = begin; row <= begin+3; row += 3)
                for (int i = row; i <= row+1; ++i)
                {
                    Face(i,i+3,i+4); Face(i,i+4,i+1);
                }
            }
        }

        void RootRib(V pivot, V side, float width, float rise, int bark)
        {
            V basePoint = pivot-Y*(width+.052f);
            Add(basePoint-side*width,-side,Tint(bark,.49f),Wood);
            Add(pivot+Y*rise,Y,Tint(bark,.89f),Wood);
            Add(basePoint+side*width,side,Tint(bark,.53f),Wood);
        }
    }
}
