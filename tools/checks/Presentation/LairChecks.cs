using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Start from the same pre-occupation map. A later dwelling
        // erases part or all of the original address.
        sealed class Lair : TrailIsland, ILayeredIsland
        {
            readonly IslandAtlas history;
            IslandAtlas ILayeredIsland.Atlas => history;
            public override IReadOnlyList<Plot> Plots { get; }

            internal Lair(float width = 0, float cross = 0)
                : base(GuideForm(Creature.Deer), population: 9, crossSlope: cross)
            {
                var home = Atlas.Wildlife.Homes[0];
                home.Home = Refuge.Lair;
                var wildlife = new AnimalMap(Atlas.Wildlife.Map, new[] { home });
                history = new IslandAtlas(Atlas.Land, null, null, Atlas.Ancients, Atlas.Ruins, Atlas.Regrowth,
                                          wildlife, Atlas.Town);
                var box = new Block(new Point(.75f, 0), new Point(.88f, .53f) * Max(1, width), 4);
                Plots = width > 0 ? new[] { new Plot(box, default, Trade.Garden) } : base.Plots;
            }
        }

        // The meal lies due east, beyond the slope samples near the
        // beds. Reverse the ground across that trail without changing
        // the approach, destination or height along the middle.
        static void CheckFeedingPlane()
        {
            var body = new WildBody(GuideForm(Creature.Deer), true);
            var skin = new AnimalSkin.Frame[body.Coat.Length];
            foreach (float cross in new[] { 0f, .13f, -.13f })
            {
                var bank = new Lair(cross: cross);
                var range = new WildlifeRoutes(bank).Ranges[0];
                var reload = new WildlifeRoutes(new Lair(cross: cross)).Ranges[0];
                bool reached = false;
                for (int t = 0; t < Rules.Day; ++t)
                {
                    if (!range.ObserveSlot(t, 0, out int member, out var p) ||
                        p.Action != WildAction.Feed || p.Effort != 1) continue;
                    Require(p.Support == WildSupport.Ground && p.At.Distance(new Point(8, 0)) < .001f &&
                            Abs(p.Y - 2.64f) < .0001f && Abs(p.Slope - .08f) < .0001f &&
                            Abs(p.CrossSlope - p.Forward.Right.Z * cross) < .008f &&
                            reload.ObserveSlot(t, 0, out int again, out var q) && member == again && q.Equals(p),
                            "a distant meal lost its footing or changed the approach");
                    body.Pose(p, t * Rules.Seconds, member, skin);
                    for (int leg = 0; leg < 4; leg++)
                        Require(Abs(body.Sole(leg, bank, skin, out _)) < .012f, "unplanted hoof at a meal");
                    reached = true;
                    break;
                }
                Require(reached, "the herd skipped the sidehill meal");
            }
        }

        static void CheckLairs()
        {
            CheckFeedingPlane();
            var field = new Lair();
            var after = new Lair(1);
            var before = new WildlifeRoutes(field).Ranges[0];
            var herd = new WildlifeRoutes(after).Ranges[0];
            var replay = new WildlifeRoutes(new Lair(1)).Ranges[0];
            var blocked = new WildlifeRoutes(new Lair(6)).Ranges[0];
            static Point End(WildTrail path) => path[path.Count - 1].At;
            Point home = herd.Food[0].At;
            Require(herd.HomeStatus == TrailEnd.Resource && herd.Food.End == TrailEnd.Resource &&
                    herd.Water.End == TrailEnd.Resource &&
                    !home.Equals(before.Food[0].At) && home.Equals(herd.Water[0].At) &&
                    SurveyGrid.Index(after.Frame.ToGeographic(home)) == herd.Colony.Cell &&
                    before.Site.At.Equals(herd.Site.At) && before.Colony.Equals(herd.Colony) &&
                    End(before.Food).Equals(End(herd.Food)) && End(before.Water).Equals(End(herd.Water)) &&
                    blocked.HomeStatus == TrailEnd.Obstacle && blocked.BedCount == 0,
                    "a house over a lair changed the resources, crossed a wall or moved the historical address");
            var hillside = new WildlifeRoutes(new Lair(1, -.09f)).Ranges[0];
            const int midnight = (Rules.Day + (Rules.Dusk + Rules.Night) / 2) / 2;
            var grade = new Point(.08f, -.09f);
            Require(hillside.BedCount == herd.Colony.Population, "missing hillside bed");
            for (int i = 0; i < hillside.BedCount; ++i)
            {
                Require(hillside.Observe(midnight, i, out var rest) && rest.Action == WildAction.Rest &&
                        Abs(rest.Slope - grade.Dot(rest.Forward)) < .0002f &&
                        Abs(rest.CrossSlope - grade.Dot(rest.Forward.Right)) < .008f,
                        "sidehill stance lost the ground across the feet");
            }
            int count = herd.BedCount;
            Require(count == herd.Colony.Population && count == herd.Slots,
                    "the open lair hid a returning member");
            var bodies = new WildPose[count];
            var acted = new int[count];
            for (int i = 0; i < count; ++i)
            {
                var path = herd.Bed(i);
                Require(path[0].At.Equals(home) && path.Length > herd.Species.Length &&
                        herd.Observe(Rules.Day - 1, i, out bodies[i]), "missing bed or approach");
                for (int j = 0; j < i; ++j)
                {
                    Point asleep = End(herd.Bed(j));
                    Require(asleep.Distance(End(path)) > herd.Species.Length, "overlapping beds");
                    // Walk the entire approach, including any shared stem to
                    // the fork. Give an earlier sleeper its resting room.
                    for (int k = 1; k < path.Count; k++)
                    {
                        Point a = path[k - 1].At, d = path[k].At - a;
                        float t = d.Squared == 0 ? 0 : Rules.Clamp((asleep - a).Dot(d) / d.Squared, 0, 1);
                        Require(asleep.Distance(a + d * t) >= .98f * herd.Species.Length - .0001f,
                                "approach to a later bed crossed a sleeping deer");
                    }
                }
            }
            var old = (WildPose[])bodies.Clone();
            bool pivoted = false, drank = false;
            for (int t = 0; t < Rules.Day; ++t)
            for (int i = 0; i < count; ++i)
            {
                Require(herd.ObserveSlot(t, i, out int member, out var p) && member == i,
                        "open lair swapped or hid a body");
                if (t % 151 == 0)
                    Require(replay.Observe(t, i, out var copy) && p.Equals(copy), "resuming changed a resting animal");
                Require(!after.Plots[0].Walls.Contains(p.At, herd.Species.Length * .5f) &&
                        Abs(after.Sample(p.At).Y - p.Y) < .0002f &&
                        p.At.Distance(old[i].At) < herd.Pace * Rules.Seconds + .001f &&
                        p.Forward.Dot(old[i].Forward) > .87f, "deer snapped, floated or crossed a dwelling");
                for (int j = 0; j < i; ++j)
                    Require(p.At.Distance(bodies[j].At) > .46f * herd.Species.Length,
                            "a resting or approaching deer occupied another bed");
                if (p.Support == WildSupport.Ground && p.Action == WildAction.Drink && p.Effort == 1)
                {
                    var goal = herd.DrinkingAt.Value;
                    var across = (goal - p.At).Unit.Right * (.262f * herd.Species.Length);
                    float gradeAtFeet = (after.Sample(p.At + across).Y - after.Sample(p.At - across).Y) /
                                        (2 * across.Length);
                    Require(Abs(p.CrossSlope - gradeAtFeet) < .008f, "lost the slope under a drinking deer");
                    drank |= Abs(gradeAtFeet) > .04f;
                }
                if (!pivoted && Abs(p.Pivot) > 2.8f && old[i].Action == WildAction.Return)
                {
                    CheckPivot(herd, replay, after, i, t, true);
                    CheckPivot(herd, replay, after, i, t, false);
                    pivoted = true;
                }
                if (p.Action == WildAction.Rest)
                    Require(p.At.Equals(End(herd.Bed(i))) && p.Speed == 0, "rested away from its bed");
                acted[i] |= 1 << (int)p.Action;
                old[i] = bodies[i] = p;
            }
            Require(pivoted && drank, "unexercised pivot or wet stance");
            const int journey = 1 << (int)WildAction.Rest | 1 << (int)WildAction.Outward |
                                1 << (int)WildAction.Feed | 1 << (int)WildAction.Drink | 1 << (int)WildAction.Return;
            foreach (int seen in acted) Require((seen & journey) == journey, "missing a visit from an open lair");
        }
    }
}
