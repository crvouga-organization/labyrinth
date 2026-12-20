using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckTreePassage()
        {
            static float Distance(Point p, Point a, Point b)
            {
                Point line = b - a;
                return p.Distance(a + line * Rules.Clamp((p - a).Dot(line) / line.Squared, 0, 1));
            }
            static Point End(WildTrail trail) => trail[trail.Count - 1].At;
            static WildRange Mounted(TrailIsland island) => new WildlifeRoutes(island).Ranges[0];
            Point stump = new Point(4, 0);
            foreach (var form in new[] { Creature.Deer, Creature.Ant })
            {
                var s = GuideForm(form);
                var clear = Mounted(new TrailIsland(s));
                var island = new TrailIsland(s, trunk: stump);
                var r = Mounted(island);
                var stem = island.Atlas.Regrowth.Sites[0];
                Require(r.HomeStatus == TrailEnd.Resource && r.Food.End == TrailEnd.Resource &&
                        r.Food.Length > clear.Food.Length && End(r.Food).Equals(End(clear.Food)) &&
                        r.Water.End == clear.Water.End && r.Water.Length == clear.Water.Length &&
                        r.Colony.Food == clear.Colony.Food && r.Colony.Root.Equals(clear.Colony.Root),
                        "A surviving tree lost a meal, changed its owner or diverted a clear bank");
                float pad = .52f * s.Length;
                float width = PlantSupport.TrunkRadius(stem) + pad;
                var fan = new PlantSupport.RootFan(island, stem);
                foreach (var trail in new[] { r.Food, r.Food.Inbound })
                {
                    for (int i = 1; i < trail.Count; i++)
                    {
                        Point a = trail[i - 1].At, b = trail[i].At, line = b - a;
                        float t = Rules.Clamp((stump - a).Dot(line) / Max(.000001f, line.Squared), 0, 1);
                        Require(stump.Distance(a + line * t) > width, "A returning or departing body cut the stem");
                        for (int j = 0; j < fan.Count; ++j)
                        {
                            var arm = fan[j];
                            for (int part = 0; part <= 20; ++part)
                            {
                                Point p = a + line * (part / 20f);
                                Require(Distance(p, stump, arm.Bend) >= arm.HeelRadius + pad - .0001f &&
                                        Distance(p, arm.Bend, arm.Toe) >= arm.Radius + pad - .0001f,
                                        "A ground trip passed through a rising root");
                            }
                        }
                    }
                }
                var refuge = new TrailIsland(s, trunk: default(Point));
                var moved = Mounted(refuge);
                Point door = moved.Food[0].At;
                Require(moved.HomeStatus == TrailEnd.Resource && moved.Food.End == TrailEnd.Resource &&
                        moved.Water.End == TrailEnd.Resource && door.Length > width &&
                        SurveyGrid.Index(refuge.Frame.ToGeographic(door)) == clear.Colony.Cell &&
                        door.Equals(moved.Food.Inbound[0].At) && door.Equals(moved.Water[0].At) &&
                        door.Equals(moved.Water.Inbound[0].At) && End(moved.Water).Equals(End(clear.Water)),
                        "An entrance lost its owner or no longer meets the trips on the same bank");
                var wet = new TrailIsland(s, trunk: new Point(0, 3), inlet: true);
                var around = Mounted(wet);
                Require(around.Water.End == TrailEnd.Resource && End(around.Water).Distance(End(clear.Water)) < .001f &&
                        around.Water.Length > clear.Water.Length && around.Food.Length == clear.Food.Length,
                        "A detour mistook another flooded hollow for the recorded drinking bank");
            }
            // A bird can feed in its own quadrat. Opening the perch must
            // not allow it to descend through the roots of that very tree.
            var finch = GuideForm(Creature.Songbird);
            var groveBird = new TrailIsland(finch, trunk: new Point(), meal: new Point());
            var bird = Mounted(groveBird);
            var tree = groveBird.Atlas.Regrowth.Sites[0];
            PlantSupport.Perch(tree, out var seat, out float level, out _);
            Require(bird.Food[0].At.Distance(groveBird.Frame.ToWorld(seat)) < .001f &&
                    bird.Food[0].Y == level && bird.Food.End == TrailEnd.Resource &&
                    bird.Food[bird.Food.Count - 1].Support == WildSupport.Ground &&
                    End(bird.Food).Length > PlantSupport.TrunkRadius(tree) &&
                    SurveyGrid.Index(groveBird.Frame.ToGeographic(End(bird.Food))) == bird.Colony.Cell &&
                    End(bird.Food.Inbound).Equals(End(bird.Food)),
                    "A bird crossed its own trunk or abandoned the meal under its perch");
            var bee = GuideForm(Creature.Bee);
            var grove = new TrailIsland(bee, trunk: new Point(8, 0));
            var visit = Mounted(grove);
            Require(PlantSupport.VisibleFlower(grove, grove.Atlas, visit.Colony.Food, out var head),
                    "The flowering shoot was lost to the new trunk");
            PlantSupport.Bloom(head, out var tip, out float y);
            var final = visit.Food[visit.Food.Count - 1];
            Require(visit.Food.End == TrailEnd.Resource && final.Support == WildSupport.Perch &&
                    final.Y == y && final.At.Distance(grove.Frame.ToWorld(tip)) < .001f &&
                    head.Cell == visit.Colony.Food && !head.At.Equals(SurveyGrid.At(head.Cell)),
                    "A pollinator entered the tree instead of meeting the relocated head in the same cell");
        }
    }
}
