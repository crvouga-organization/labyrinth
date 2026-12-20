using Labyrinth.Art;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckDrinkingBank()
        {
            // Keep the original pool and bank coordinates. Abrupt raises
            // a one-metre wall of water just beyond the same hoofprints.
            var deer = GuideForm(Creature.Deer);
            var bank = new TrailIsland(deer);
            var group = new WildlifeRoutes(bank).Ranges[0];
            var failed = new WildlifeRoutes(new TrailIsland(deer, abrupt: true)).Ranges[0];
            Require(group.Colony.Equals(failed.Colony) && group.Food.Length == failed.Food.Length &&
                    group.Water.Length == failed.Water.Length && group.Water.End == TrailEnd.Resource &&
                    group.DrinkingAt.HasValue && failed.Water.End == TrailEnd.Dry && !failed.DrinkingAt.HasValue,
                    "a vertical step changed the route or remained a drink");
            var lip = group.DrinkingAt.Value;
            var pool = bank.Sample(lip);
            Require(pool.Water > pool.Y && lip.Z > 6.4f && lip.Z < 8, "jaw missed the measured pool");
            bool sipped = false, turned = false;
            for (int t = 0; t < Rules.Day; ++t)
            {
                if (group.ObserveSlot(t, 0, out _, out var p) && p.Action == WildAction.Drink && p.Effort == 1)
                {
                    Require(Abs(p.Y + p.Waterline - pool.Water) < .0001f, "waterline changed in transit");
                    sipped = true;
                }
                if (failed.ObserveSlot(t, 0, out _, out var q))
                {
                    Require(q.Action != WildAction.Drink && float.IsNaN(q.Waterline), "inaccessible water used");
                    turned |= q.Action == WildAction.Search && q.At.Z > 6;
                }
            }
            Require(sipped && turned, "no attempt at the bank");
            foreach (var s in new[] { WildSupport.Ground, WildSupport.Water, WildSupport.Air, WildSupport.Perch })
            {
                var pose = new WildPose(default, 0, default, 0, 0, 0, WildAction.Drink, s, 1, .6f, waterline: -.02f);
                bool hanging = s == WildSupport.Perch || s == WildSupport.Air;
                Require(hanging ? pose.Roost == .6f && float.IsNaN(pose.Waterline) :
                                  pose.Roost == 0 && pose.Waterline == -.02f, "confused rotation with metres");
            }
        }

        // Follow the exposed lip independently of the skeleton. Retain
        // the measured surface as the feet descend or climb either bank.
        static void CheckBankPose(WildBody body, AnimalSkin.Frame[] rest, AnimalSkin.Frame[] frame)
        {
            float scale = body.Species.Length;
            var forward = new Point(0, 1);
            foreach (float grade in new[] { -.28f, .08f })
            {
                float lowest = 1, raised = 0;
                var previous = new V[frame.Length];
                float peak = 0;
                for (int t = 0; t <= 84; ++t)
                {
                    float effort = Rules.Ease(Min(t, 84 - t) / 17f);
                    var action = t == 0 ? WildAction.Outward : t == 84 ? WildAction.Return : WildAction.Drink;
                    float surface = scale * .039f;
                    var pose = new WildPose(default, 0, forward, grade, 0, 0, action, WildSupport.Ground, effort,
                                            waterline: surface);
                    Require(float.IsNaN(pose.Waterline) == (action != WildAction.Drink), "stale bank contact");
                    body.Pose(pose, t / 30f, 0, frame);
                    float gap = 1;
                    for (int i = 0; i < frame.Length; ++i)
                    {
                        if (rest[i].At.Z < .417f * scale) continue;
                        var p = frame[i].At;
                        if (t != 0) peak = Max(peak, V.Distance(p, previous[i]) / scale);
                        previous[i] = p;
                        gap = Min(gap, (p.Y - surface) / scale);
                    }
                    if (effort < 1) continue;
                    lowest = Min(lowest, gap);
                    raised = Max(raised, gap);
                }
                Require(lowest < .004f && lowest > -.008f && raised > lowest + .005f && peak < .154f,
                        $"{body.Species.Name} on {grade} missed water ({lowest}/{raised}) or snapped {peak} lengths");
            }
        }
    }
}
