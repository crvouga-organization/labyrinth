using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        // Observe each skinned sole in the final world coordinates.
        internal float Sole(int leg, IIsland island, AnimalSkin.Frame[] drawn, out Point centre)
        {
            float gap = float.PositiveInfinity;
            centre = default;
            int count = 0;
            for (int i = 0; i < bind.Length; ++i)
            {
                if (bind[i].Joint != Leg + 4 * leg + 3) continue;
                var v = drawn[i].At;
                var foot = new Point(v.X, v.Z);
                gap = Min(gap, v.Y - island.Sample(foot).Y);
                centre += foot;
                ++count;
            }
            centre *= 1f / count;
            return gap;
        }
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckPivot(WildRange herd, WildRange replay, IIsland island, int member, int start, bool fine)
        {
            var body = new WildBody(herd.Species, fine);
            var drawn = new AnimalSkin.Frame[body.Coat.Length];
            var old = new Point[4];
            var planted = new bool[4];
            var raised = new float[4];
            var slide = new float[4];
            var moved = new float[4];
            int count = 0;
            for (int i = 0; i < 60; ++i)
            {
                float tick = start + .5f * i;
                Require(herd.Observe(tick, member, out var p) && replay.Observe(tick, member, out var q) &&
                        p.Equals(q), "changed the turning foot on reload");
                if (p.Pivot == 0) break;
                ++count;
                body.Pose(p, tick / Rules.Hz, member, drawn);
                int held = 0;
                for (int j = 0; j < 4; ++j)
                {
                    float h = body.Sole(j, island, drawn, out var centre);
                    bool loaded = h < .009f;
                    if (loaded) ++held;
                    Require(h > -.012f, "pivoting pad below the bed");
                    raised[j] = Max(raised[j], h);
                    if (i > 0)
                    {
                        float step = old[j].Distance(centre);
                        moved[j] += step;
                        if (loaded && planted[j]) slide[j] += step;
                    }
                    old[j] = centre;
                    planted[j] = loaded;
                }
                Require(held >= 2, "all feet lost contact while settling");
            }
            void Revisit()
            {
                for (int t = start; t < start + 24; ++t)
                {
                    herd.Observe(t, member, out var pose);
                    body.Pose(pose, t / (float)Rules.Hz, member, drawn);
                }
            }
            Require(MeasuredBytes(Revisit) == 0, "settling stance allocated");
            Require(count > 36 && count < 60, "rest turn did not begin and end");
            for (int j = 0; j < 4; ++j)
                Require(raised[j] > .04f && moved[j] > .3f && slide[j] < .025f, "sliding through the half-turn");
        }
    }
}
