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
            // A bend fitted beside the roots can run into low branches
            // on the uphill side. Keep the true dry bank on that slope.
            var boar = GuideForm(Creature.Boar);
            var hillside = Mounted(new TrailIsland(boar, crossSlope: .36f));
            var rising = Mounted(new TrailIsland(boar, trunk: stump, crossSlope: .36f));
            Require(rising.Food.End == TrailEnd.Resource && End(rising.Food).Equals(End(hillside.Food)) &&
                    rising.Food.Length > hillside.Food.Length && rising.Water.End == TrailEnd.Dry &&
                    rising.Water.Length == hillside.Water.Length, "low bough lost a meal or wetted a dry bank");

            var fold = new TrailIsland(boar, sill: true);
            var crest = Mounted(fold);
            Require(crest.Food.End == TrailEnd.Resource && crest.Water.End == TrailEnd.Resource,
                    "A crossable lip became a barrier");
            foreach (var trail in new[] { crest.Food, crest.Food.Inbound })
            for (int i = 1; i < trail.Count; ++i)
            for (int j = 1; j <= 4; ++j)
            {
                float at = trail[i - 1].Along + (trail[i].Along - trail[i - 1].Along) * (.25f * j);
                trail.At(at, out var pose, out _, out _);
                Require(Abs(pose.Y - fold.Sample(pose.At).Y) < .0251f,
                        "level endpoints and midpoint concealed the raised lip");
            }

            // This ground nest fits a resting bird. It needs the same
            // open span as its first stroke to reach either target.
            var teal = GuideForm(Creature.Waterbird);
            var shore = new TrailIsland(teal, trunk: new Point(0, -1));
            var launch = Mounted(shore);
            Point takeoff = launch.Food[0].At;
            Require(launch.Food.End == TrailEnd.Resource && launch.Water.End == TrailEnd.Resource &&
                    takeoff.Length > 0 && takeoff.Equals(launch.Water[0].At) &&
                    SurveyGrid.Index(shore.Frame.ToGeographic(takeoff)) == launch.Colony.Cell,
                    "a ground nest trapped an opening wing or left its home cell");

            var wolf = GuideForm(Creature.Wolf);
            var plain = Mounted(new TrailIsland(wolf));
            var beside = Mounted(new TrailIsland(wolf, trunk: new Point(8, 1.75f)));
            var doorTree = Mounted(new TrailIsland(wolf, trunk: new Point(0, 1.75f)));
            Require(!plain.Food.TurnLeft && beside.Food.TurnLeft &&
                    beside.Food.Length == plain.Food.Length && End(beside.Food).Equals(End(plain.Food)) &&
                    beside.Facing.Equals(plain.Facing) && !doorTree.Facing.Equals(plain.Facing) &&
                    doorTree.Food[0].At.Equals(plain.Food[0].At) && doorTree.Food.Length == plain.Food.Length,
                    "a turning tail lost its clear side or changed a settled contact");
            CheckWolfTurn(plain, beside);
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

        static void CheckWolfTurn(WildRange plain, WildRange beside)
        {
            // Same clock, approach and stop. Only the angular sweep
            // changes. The first pose after the turn must reunite.
            bool turned = false;
            for (int tick = 0; tick < Rules.Day; tick++)
            {
                if (!plain.ObserveSlot(tick, 0, out var member, out var p)) continue;
                Require(beside.ObserveSlot(tick, 0, out var other, out var q) && member == other &&
                        p.At.Equals(q.At) && p.Action == q.Action, "a tree beside the meal changed its timing");
                if (p.Action == WildAction.Feed && p.Forward.Z < -.8f && q.Forward.Z > .8f) turned = true;
                if (turned && p.Action == WildAction.Return)
                {
                    Require(p.Forward.Equals(q.Forward), "the tail detour changed the inbound tangent");
                    return;
                }
            }
            throw new System.InvalidOperationException("No clear turn at the end of the wolf's trail");
        }
    }
}
